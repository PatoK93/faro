import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { firstValueFrom, of } from 'rxjs';
import { form, FormField, max, min, submit } from '@angular/forms/signals';
import {
  BookingResponse,
  BookingStatus,
  FaroApiClient,
  PaymentStatus,
} from '../../api/faro-api.generated';
import { Catalog } from '../../core/catalog';
import { Session } from '../../core/session';
import { MoneyPipe, ZonedPipe } from '../../shared/format';
import { PAYMENT_POLL_MAX, PAYMENT_POLL_MS, waitForPayment } from '../../shared/payment';
import { ProblemAlert } from '../../shared/problem-alert';

/**
 * UC-22: new booking. "Reservar" creates a Pending booking (held 15 minutes, BR-09) and shows the full price;
 * the member then confirms or cancels. Errors come as Problem Details and are shown as they are.
 * UC-22: nueva reserva. "Reservar" crea una reserva Pendiente (retenida 15 minutos, BR-09) y muestra el precio completo;
 * después se confirma o se cancela. Los errores llegan como Problem Details y se muestran tal cual.
 */
@Component({
  selector: 'app-new-booking-page',
  imports: [FormField, RouterLink, MoneyPipe, ZonedPipe, ProblemAlert],
  template: `
    <h1>Nueva reserva</h1>
    @if (!memberId) {
      <!-- FE-13: a staff account has no member id, so it cannot book for itself. / FE-13: una cuenta del personal no tiene miembro, así que no puede reservar para sí. -->
      <p role="status" data-testid="needs-member">
        Las reservas se crean desde una cuenta de miembro. Tu cuenta es del personal.
      </p>
    } @else if (!spaceId() || !start() || !end()) {
      <p>Elegí primero una franja en <a routerLink="/disponibilidad">Disponibilidad</a>.</p>
    } @else {
      @if (space.value(); as sp) {
        <section class="card" aria-label="Resumen de la reserva">
          <h2>{{ sp.name }}</h2>
          <p>
            {{ start()! | zoned: zone() }} a {{ end()! | zoned: zone() : 'time' }} ({{ zone() }})
          </p>
          <p>
            {{ sp.hourlyRate | money: catalog.currency() }} por hora · capacidad {{ sp.capacity }}
          </p>
        </section>
      }
      <app-problem-alert [error]="space.error()" />

      @if (!booking()) {
        <form (submit)="$event.preventDefault(); reserve()" aria-label="Datos de la reserva">
          <label>
            Asistentes
            <input type="number" [formField]="f.attendees" />
          </label>
          @for (e of f.attendees().errors(); track e.kind) {
            <p class="field-error" role="alert">{{ e.message }}</p>
          }
          <label>
            Código promocional (opcional)
            <input type="text" [formField]="f.promoCode" />
          </label>
          <button type="submit" [disabled]="busy()">Reservar</button>
        </form>
      } @else {
        @let b = booking()!;
        <section class="card" aria-label="Precio de la reserva" data-testid="price">
          <h2>Reserva {{ statusLabel(b.status) }}</h2>
          @if (b.paymentStatus === awaiting) {
            <p role="status" data-testid="paying">
              Procesando el pago… no cierres esta pantalla, se actualiza sola.
            </p>
          } @else if (b.status === pending) {
            <p>La reservamos para vos por 15 minutos. Confirmala para dejarla firme.</p>
          }
          @if (b.invoiceNumber) {
            <p data-testid="invoice">Factura {{ b.invoiceNumber }}</p>
          }
          @if (b.paymentStatus === rejected) {
            <p role="alert" data-testid="payment-failed">
              El pago fue rechazado, así que la reserva se canceló y el espacio quedó libre.
            </p>
          }
          @if (b.paymentStatus === timedOut) {
            <p role="alert" data-testid="payment-failed">
              El proveedor de pagos no respondió, así que la reserva se canceló. No se te cobró
              nada.
            </p>
          }
          @if (stillWaiting()) {
            <p role="status" data-testid="still-waiting">
              El pago sigue en proceso. Mirá Mis reservas en unos minutos.
            </p>
          }
          <table>
            <caption>
              Detalle del precio
            </caption>
            <thead>
              <tr>
                <th scope="col">Concepto</th>
                <th scope="col">Importe</th>
              </tr>
            </thead>
            <tbody>
              @for (l of b.price.lines; track $index) {
                <tr>
                  <td>{{ l.description }}</td>
                  <td>{{ l.amount | money: b.price.currency }}</td>
                </tr>
              }
            </tbody>
            <tfoot>
              <tr>
                <th scope="row">Neto</th>
                <td>{{ b.price.netAmount | money: b.price.currency }}</td>
              </tr>
              <tr>
                <th scope="row">IVA</th>
                <td>{{ b.price.vatAmount | money: b.price.currency }}</td>
              </tr>
              <tr>
                <th scope="row">Total</th>
                <td data-testid="total">{{ b.price.total | money: b.price.currency }}</td>
              </tr>
            </tfoot>
          </table>
          @if (b.status === pending && b.paymentStatus === none) {
            <button type="button" (click)="confirm()" [disabled]="busy()">Confirmar reserva</button>
          } @else {
            <a routerLink="/mis-reservas">Ir a Mis reservas</a>
          }
        </section>
      }
      <app-problem-alert [error]="error()" />
    }
  `,
})
export class NewBookingPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  protected readonly catalog = inject(Catalog);

  /** Bound from the query string. / Enlazados desde la query string. */
  readonly spaceId = input<string>();
  readonly start = input<string>();
  readonly end = input<string>();

  private readonly pollMs = inject(PAYMENT_POLL_MS);
  private readonly pollMax = inject(PAYMENT_POLL_MAX);

  protected readonly pending = BookingStatus.Pending;
  protected readonly none = PaymentStatus.None;
  protected readonly awaiting = PaymentStatus.AwaitingPayment;
  protected readonly rejected = PaymentStatus.Rejected;
  protected readonly timedOut = PaymentStatus.TimedOut;
  protected readonly stillWaiting = signal(false);
  protected readonly booking = signal<BookingResponse | null>(null);
  protected readonly error = signal<unknown>(null);
  protected readonly busy = signal(false);

  // One key per screen visit: a retry after a lost answer returns the first booking, never a second one.
  // Una clave por visita a la pantalla: reintentar tras perder la respuesta devuelve la primera reserva, nunca una segunda.
  private readonly idempotencyKey = crypto.randomUUID();

  protected readonly memberId = this.session.memberId;

  private readonly model = signal({ attendees: 1, promoCode: '' });
  protected readonly f = form(this.model, (p) => {
    min(p.attendees, 1, { message: 'Tiene que haber al menos 1 asistente' });
    max(p.attendees, 500, { message: 'Máximo 500 asistentes' });
  });

  protected readonly space = rxResource({
    params: () => this.spaceId(),
    stream: ({ params }) =>
      params ? this.api.getSpace(this.session.tenantId, params) : of(undefined),
  });
  protected readonly zone = computed(() => this.catalog.timeZone(this.spaceId() ?? ''));

  protected reserve(): Promise<boolean> {
    return submit(this.f, async () => {
      const memberId = this.memberId;
      if (!memberId) {
        return;
      }
      this.error.set(null);
      this.busy.set(true);
      try {
        const m = this.model();
        this.booking.set(
          await firstValueFrom(
            this.api.createBooking(this.session.tenantId, this.idempotencyKey, {
              memberId,
              spaceId: this.spaceId()!,
              start: this.start()!,
              end: this.end()!,
              attendees: m.attendees,
              promoCode: m.promoCode.trim() || undefined,
            }),
          ),
        );
      } catch (e) {
        this.error.set(e);
      } finally {
        this.busy.set(false);
      }
    });
  }

  protected async confirm(): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    this.stillWaiting.set(false);
    try {
      // 202: the booking stays Pending while Billing charges; look again until the payment settles (FE-08).
      // 202: la reserva sigue Pendiente mientras Facturación cobra; consultar de nuevo hasta que el pago se resuelva (FE-08).
      const id = this.booking()!.id;
      this.booking.set(await firstValueFrom(this.api.confirmBooking(this.session.tenantId, id)));
      const settled = await waitForPayment(
        () => firstValueFrom(this.api.getBooking(this.session.tenantId, id)),
        this.pollMs,
        this.pollMax,
      );
      this.booking.set(settled);
      this.stillWaiting.set(settled.paymentStatus === PaymentStatus.AwaitingPayment);
    } catch (e) {
      this.error.set(e);
    } finally {
      this.busy.set(false);
    }
  }

  protected statusLabel(s: BookingStatus): string {
    return s === BookingStatus.Pending
      ? 'pendiente'
      : s === BookingStatus.Confirmed
        ? 'confirmada'
        : s === BookingStatus.Cancelled
          ? 'cancelada'
          : s.toLowerCase();
  }
}
