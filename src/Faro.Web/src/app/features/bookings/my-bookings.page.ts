import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom, tap } from 'rxjs';
import { form, FormField, required, submit } from '@angular/forms/signals';
import {
  BookingResponse,
  BookingStatus,
  FaroApiClient,
  OperatorReason,
  OperatorReason2,
  PaymentStatus,
  RefundResponse,
} from '../../api/faro-api.generated';
import { AuthService } from '../../core/auth.service';
import { Catalog } from '../../core/catalog';
import { Session } from '../../core/session';
import { MoneyPipe, ZonedPipe } from '../../shared/format';
import {
  PAYMENT_LABEL,
  PAYMENT_POLL_MAX,
  PAYMENT_POLL_MS,
  waitForPayment,
} from '../../shared/payment';
import { ProblemAlert } from '../../shared/problem-alert';

/** FE-34: bookings per slice of the cursor listing. / FE-34: reservas por porción del listado por cursor. */
const FEED_LIMIT = 20;

const STATUS_LABEL: Record<BookingStatus, string> = {
  [BookingStatus.Pending]: 'Pendiente',
  [BookingStatus.Confirmed]: 'Confirmada',
  [BookingStatus.CheckedIn]: 'Con check-in',
  [BookingStatus.Completed]: 'Completada',
  [BookingStatus.Expired]: 'Vencida',
  [BookingStatus.Cancelled]: 'Cancelada',
  [BookingStatus.NoShow]: 'No asistió',
};

/**
 * UC-23: my bookings, with filters, confirm and cancel; before cancelling it shows the refund (preview).
 * UC-23: mis reservas, con filtros, confirmar y cancelar; antes de cancelar muestra el reembolso (vista previa).
 */
@Component({
  selector: 'app-my-bookings-page',
  imports: [FormField, MoneyPipe, ZonedPipe, ProblemAlert],
  template: `
    <h1>{{ staff() ? 'Reservas del tenant' : 'Mis reservas' }}</h1>
    <form class="filters" (submit)="$event.preventDefault()" aria-label="Filtros de reservas">
      <label>
        Estado
        <select [formField]="filters.status">
          <option value="">Todos</option>
          @for (s of statuses; track s) {
            <option [value]="s">{{ label(s) }}</option>
          }
        </select>
      </label>
      <label>
        Desde
        <input type="date" [formField]="filters.from" />
      </label>
      <label>
        Hasta
        <input type="date" [formField]="filters.to" />
      </label>
    </form>

    <app-problem-alert [error]="bookings.error()" />
    @if (bookings.isLoading()) {
      <p role="status">Cargando reservas…</p>
    } @else if (bookings.hasValue()) {
      @if (items().length === 0) {
        <p>No tenés reservas con esos filtros.</p>
      } @else {
        <table [attr.aria-label]="staff() ? 'Reservas del tenant' : 'Mis reservas'">
          <thead>
            <tr>
              <th scope="col">Espacio</th>
              <th scope="col">Inicio</th>
              <th scope="col">Estado</th>
              <th scope="col">Total</th>
              <th scope="col">Acciones</th>
            </tr>
          </thead>
          <tbody>
            @for (b of items(); track b.id) {
              <tr data-testid="booking-row">
                <td>{{ catalog.spaceName(b.spaceId) }}</td>
                <td>{{ b.start | zoned: catalog.timeZone(b.spaceId) }}</td>
                <td>
                  <span class="badge" [attr.data-status]="b.status">{{ label(b.status) }}</span>
                  @if (payment(b)) {
                    <span class="meta" data-testid="payment-status">{{ payment(b) }}</span>
                  }
                  @if (b.needsRelocation) {
                    <span class="meta" data-testid="needs-relocation"
                      >Reubicación pendiente: el espacio entró en mantenimiento; el equipo te lo va a
                      mover o cancelar sin costo.</span
                    >
                  }
                  @if (b.invoiceNumber) {
                    <span class="meta" data-testid="invoice">Factura {{ b.invoiceNumber }}</span>
                  }
                </td>
                <td>{{ b.price.total | money: b.price.currency }}</td>
                <td>
                  @if (b.status === pending && b.paymentStatus === none) {
                    <button type="button" (click)="confirm(b)">
                      Confirmar {{ catalog.spaceName(b.spaceId) }}
                    </button>
                  }
                  <!-- FE-13: staff actions appear only with the Operator or TenantAdmin role. / FE-13: las acciones del personal aparecen solo con el rol Operator o TenantAdmin. -->
                  @if (staff() && b.status === confirmed) {
                    <button type="button" (click)="checkIn(b)">
                      Check-in {{ catalog.spaceName(b.spaceId) }}
                    </button>
                  }
                  @if (b.status === pending || b.status === confirmed) {
                    <button type="button" class="secondary" (click)="startCancel(b)">
                      Cancelar {{ catalog.spaceName(b.spaceId) }}
                    </button>
                  }
                  @if (b.refund) {
                    <span class="meta"
                      >Reembolso: {{ b.refund.amount | money: b.price.currency }}</span
                    >
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
        @if (nextCursor()) {
          <button
            type="button"
            class="secondary"
            data-testid="load-more"
            [disabled]="busy()"
            (click)="loadMore()"
          >
            Cargar más reservas
          </button>
        }
      }
    }

    @if (cancelling(); as c) {
      <section class="card" aria-label="Cancelar reserva" data-testid="cancel-panel">
        <h2>Cancelar {{ catalog.spaceName(c.spaceId) }}</h2>
        @if (refund(); as r) {
          <p data-testid="refund-notice">
            Si cancelás ahora te reembolsamos
            <strong>{{ r.amount | money: c.price.currency }}</strong> ({{ r.rate * 100 }}%).
            {{ r.explanation }}
          </p>
        }
        <form (submit)="$event.preventDefault(); cancel()" aria-label="Formulario de cancelación">
          <label>
            Motivo
            <input type="text" [formField]="cancelForm.reason" />
          </label>
          @if (staff()) {
            <label>
              Motivo del operador
              <select [formField]="cancelForm.operatorReason">
                <option [value]="maintenance">Mantenimiento</option>
                <option [value]="forceMajeure">Fuerza mayor</option>
              </select>
            </label>
          }
          @for (e of cancelForm.reason().errors(); track e.kind) {
            <p class="field-error" role="alert">{{ e.message }}</p>
          }
          <button type="submit" [disabled]="busy()">Confirmar cancelación</button>
          <button type="button" class="secondary" (click)="cancelling.set(null)">Volver</button>
        </form>
      </section>
    }
    @if (notice(); as n) {
      <p role="status" class="notice" data-testid="notice">{{ n }}</p>
    }
    <app-problem-alert [error]="error()" />
  `,
})
export class MyBookingsPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  protected readonly staff = inject(AuthService).isStaff;
  protected readonly maintenance = OperatorReason.Maintenance;
  protected readonly forceMajeure = OperatorReason.ForceMajeure;
  protected readonly catalog = inject(Catalog);

  protected readonly statuses = Object.values(BookingStatus);
  protected readonly pending = BookingStatus.Pending;
  protected readonly confirmed = BookingStatus.Confirmed;
  protected readonly none = PaymentStatus.None;
  private readonly pollMs = inject(PAYMENT_POLL_MS);
  private readonly pollMax = inject(PAYMENT_POLL_MAX);

  private readonly model = signal({ status: '', from: '', to: '' });
  protected readonly filters = form(this.model);

  protected readonly bookings = rxResource({
    params: () => this.model(),
    stream: ({ params }) =>
      this.feed(params, undefined).pipe(
        tap((page) => {
          this.more.set([]);
          this.nextCursor.set(page.nextCursor ?? null);
        }),
      ),
  });
  /** FE-34: slices appended by Cargar más, and the cursor of the next one (null at the end). / FE-34: porciones sumadas por Cargar más y cursor de la siguiente (null al final). */
  private readonly more = signal<BookingResponse[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly items = computed(() => [...(this.bookings.value()?.items ?? []), ...this.more()]);

  protected readonly cancelling = signal<BookingResponse | null>(null);
  protected readonly refund = signal<RefundResponse | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<unknown>(null);
  protected readonly busy = signal(false);

  private readonly cancelModel = signal({
    reason: '',
    operatorReason: OperatorReason.Maintenance as string,
  });
  protected readonly cancelForm = form(this.cancelModel, (p) => {
    required(p.reason, { message: 'Contanos el motivo de la cancelación' });
  });

  private feed(f: { status: string; from: string; to: string }, cursor: string | undefined) {
    return this.api.listBookingsFeed(
      this.session.tenantId,
      this.session.memberId,
      (f.status || undefined) as BookingStatus | undefined,
      f.from ? new Date(`${f.from}T00:00:00`).toISOString() : undefined,
      f.to ? new Date(`${f.to}T23:59:59`).toISOString() : undefined,
      cursor,
      FEED_LIMIT,
      undefined,
    );
  }

  /** FE-34: the next slice, appended to the list already shown (no reload, so the slices stay). / FE-34: la siguiente porción, sumada a la lista ya mostrada (sin recargar, así las porciones se quedan). */
  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor) {
      return;
    }
    this.error.set(null);
    this.busy.set(true);
    try {
      const page = await firstValueFrom(this.feed(this.model(), cursor));
      this.more.update((m) => [...m, ...page.items]);
      this.nextCursor.set(page.nextCursor ?? null);
    } catch (e) {
      this.error.set(e);
    } finally {
      this.busy.set(false);
    }
  }

  protected label(s: BookingStatus | string): string {
    return STATUS_LABEL[s as BookingStatus] ?? s;
  }

  /** FE-09: the payment state next to the booking state, only when there is one. / FE-09: el estado del pago junto al de la reserva, solo si existe. */
  protected payment(b: BookingResponse): string {
    return PAYMENT_LABEL[b.paymentStatus] ?? '';
  }

  protected async confirm(b: BookingResponse): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.confirmBooking(this.session.tenantId, b.id));
      const settled = await waitForPayment(
        () => firstValueFrom(this.api.getBooking(this.session.tenantId, b.id)),
        this.pollMs,
        this.pollMax,
      );
      this.notice.set(
        settled.paymentStatus === PaymentStatus.Paid
          ? 'Reserva confirmada.'
          : settled.paymentStatus === PaymentStatus.AwaitingPayment
            ? 'El pago sigue en proceso. Volvé a mirar en unos minutos.'
            : 'El pago no se pudo completar: la reserva se canceló y no se te cobró.',
      );
    });
  }

  protected async checkIn(b: BookingResponse): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.checkInBooking(this.session.tenantId, b.id));
      this.notice.set('Check-in registrado.');
    });
  }

  protected async startCancel(b: BookingResponse): Promise<void> {
    this.notice.set(null);
    this.error.set(null);
    this.refund.set(null);
    this.cancelModel.set({ reason: '', operatorReason: OperatorReason.Maintenance });
    this.cancelling.set(b);
    try {
      this.refund.set(
        await firstValueFrom(
          this.api.previewRefund(
            this.session.tenantId,
            b.id,
            this.staff() ? OperatorReason.Maintenance : undefined,
          ),
        ),
      );
    } catch (e) {
      this.error.set(e);
    }
  }

  protected cancel(): Promise<boolean> {
    return submit(this.cancelForm, async () => {
      const b = this.cancelling()!;
      await this.run(async () => {
        const done = await firstValueFrom(
          this.api.cancelBooking(this.session.tenantId, b.id, {
            reason: this.cancelModel().reason.trim(),
            // Who cancels comes from the token; staff add why (BR-33). The cast is NSwag's quirk with a nullable enum reference. / Quién cancela sale del token; el personal agrega por qué (BR-33). El cast es una rareza de NSwag con una referencia a enum anulable.
            operatorReason: this.staff()
              ? (this.cancelModel().operatorReason as unknown as OperatorReason2)
              : undefined,
          }),
        );
        this.cancelling.set(null);
        this.notice.set(
          `Reserva cancelada. Reembolso: ${done.refund ? done.refund.amount : 0} ${done.price.currency.toUpperCase()}.`,
        );
      });
    });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      await action();
      this.bookings.reload();
    } catch (e) {
      this.error.set(e);
    } finally {
      this.busy.set(false);
    }
  }
}
