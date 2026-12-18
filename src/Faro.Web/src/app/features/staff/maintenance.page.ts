import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import {
  BookingResponse,
  FaroApiClient,
  SpaceResponse,
  SpaceStatus,
} from '../../api/faro-api.generated';
import { AuthService } from '../../core/auth.service';
import { Catalog } from '../../core/catalog';
import { Session } from '../../core/session';
import { ZonedPipe } from '../../shared/format';
import { ProblemAlert } from '../../shared/problem-alert';

/**
 * UC-217 (staff): put a space under maintenance or bring it back (BR-07), and move each marked booking to a free space of the same kind and location or cancel it (BR-57, UC-212 to UC-214).
 * UC-217 (personal): poner un espacio en mantenimiento o devolverlo (BR-07), y mover cada reserva marcada a un espacio libre del mismo tipo y sede o cancelarla (BR-57, UC-212 a UC-214).
 */
@Component({
  selector: 'app-maintenance-page',
  imports: [ZonedPipe, ProblemAlert],
  template: `
    <h1>Mantenimiento y reubicación</h1>
    @if (!staff()) {
      <p data-testid="staff-only" role="alert">
        Esta pantalla es del personal (Operator o TenantAdmin).
      </p>
    } @else {
      <section aria-labelledby="spaces-h">
        <h2 id="spaces-h">Espacios</h2>
        <table aria-label="Espacios">
          <thead>
            <tr>
              <th scope="col">Espacio</th>
              <th scope="col">Estado</th>
              <th scope="col">Acciones</th>
            </tr>
          </thead>
          <tbody>
            @for (s of spaces(); track s.id) {
              <tr data-testid="space-row">
                <td>{{ s.name }}</td>
                <td>
                  <span class="badge" [attr.data-status]="s.status">{{ statusLabel(s) }}</span>
                </td>
                <td>
                  @if (s.status === active) {
                    <button type="button" [disabled]="busy()" (click)="setMaintenance(s, true)">
                      Poner {{ s.name }} en mantenimiento
                    </button>
                  } @else if (s.status === underMaintenance) {
                    <button type="button" [disabled]="busy()" (click)="setMaintenance(s, false)">
                      Terminar mantenimiento de {{ s.name }}
                    </button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </section>

      <section aria-labelledby="marked-h">
        <h2 id="marked-h">Reservas a reubicar</h2>
        @if (marked().length === 0) {
          <p data-testid="nothing-to-relocate">No hay reservas marcadas para reubicar.</p>
        } @else {
          <table aria-label="Reservas a reubicar">
            <thead>
              <tr>
                <th scope="col">Espacio</th>
                <th scope="col">Inicio</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (b of marked(); track b.id) {
                <tr data-testid="marked-row">
                  <td>{{ catalog.spaceName(b.spaceId) }}</td>
                  <td>{{ b.start | zoned: catalog.timeZone(b.spaceId) }}</td>
                  <td>
                    <button type="button" [disabled]="busy()" (click)="loadOptions(b)">
                      Ver opciones de {{ catalog.spaceName(b.spaceId) }}
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
        @if (choosing(); as b) {
          <section aria-label="Opciones de reubicación" data-testid="options">
            <h3>Opciones para {{ catalog.spaceName(b.spaceId) }}</h3>
            @if (options().length === 0) {
              <p data-testid="no-options">
                No hay un espacio libre del mismo tipo y sede. Cancelá la reserva con motivo
                Mantenimiento: se reembolsa todo.
              </p>
            }
            @for (o of options(); track o.id) {
              <button type="button" [disabled]="busy()" (click)="relocate(b, o)">
                Mover a {{ o.name }}
              </button>
            }
            <button type="button" class="secondary" (click)="choosing.set(null)">Volver</button>
          </section>
        }
      </section>
    }
    @if (notice(); as n) {
      <p role="status" class="notice" data-testid="notice">{{ n }}</p>
    }
    <app-problem-alert [error]="error()" />
  `,
})
export class MaintenancePage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  protected readonly staff = inject(AuthService).isStaff;
  protected readonly catalog = inject(Catalog);
  protected readonly active = SpaceStatus.Active;
  protected readonly underMaintenance = SpaceStatus.UnderMaintenance;

  private readonly spaceList = rxResource({
    params: () => (this.staff() ? true : undefined),
    stream: () => this.api.listSpaces(this.session.tenantId, null, undefined, false, 1, 100),
  });
  private readonly markedList = rxResource({
    params: () => (this.staff() ? true : undefined),
    stream: () =>
      this.api.listBookings(
        this.session.tenantId,
        undefined,
        undefined,
        undefined,
        undefined,
        1,
        100,
        true,
      ),
  });
  protected readonly spaces = computed(() => this.spaceList.value()?.items ?? []);
  protected readonly marked = computed(() => this.markedList.value()?.items ?? []);

  protected readonly choosing = signal<BookingResponse | null>(null);
  protected readonly options = signal<SpaceResponse[]>([]);
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<unknown>(null);
  protected readonly busy = signal(false);

  protected statusLabel(s: SpaceResponse): string {
    return s.status === SpaceStatus.Active
      ? 'Activo'
      : s.status === SpaceStatus.UnderMaintenance
        ? 'En mantenimiento'
        : 'Inactivo';
  }

  protected setMaintenance(s: SpaceResponse, start: boolean): Promise<void> {
    return this.run(async () => {
      const t = this.session.tenantId;
      await firstValueFrom(
        start ? this.api.startSpaceMaintenance(t, s.id) : this.api.endSpaceMaintenance(t, s.id),
      );
      this.notice.set(
        start
          ? `${s.name} en mantenimiento. Las reservas que no empezaron quedaron marcadas.`
          : `${s.name} volvió a estar activo.`,
      );
      this.spaceList.reload();
      this.markedList.reload();
    });
  }

  protected loadOptions(b: BookingResponse): Promise<void> {
    return this.run(async () => {
      this.options.set(await firstValueFrom(this.api.relocationOptions(this.session.tenantId, b.id)));
      this.choosing.set(b);
    });
  }

  protected relocate(b: BookingResponse, target: SpaceResponse): Promise<void> {
    return this.run(async () => {
      await firstValueFrom(
        this.api.relocateBooking(this.session.tenantId, b.id, { spaceId: target.id }),
      );
      this.choosing.set(null);
      this.notice.set(`Reserva movida a ${target.name}.`);
      this.markedList.reload();
    });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.error.set(null);
    this.notice.set(null);
    this.busy.set(true);
    try {
      await action();
    } catch (e) {
      this.error.set(e);
    } finally {
      this.busy.set(false);
    }
  }
}
