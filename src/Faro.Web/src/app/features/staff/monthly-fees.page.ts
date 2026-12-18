import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { FaroApiClient, MonthlyInvoiceDto } from '../../api/faro-api.generated';
import { AuthService } from '../../core/auth.service';
import { Session } from '../../core/session';
import { MoneyPipe } from '../../shared/format';
import { ProblemAlert } from '../../shared/problem-alert';

const thisMonth = (): string => new Date().toISOString().slice(0, 7);

/**
 * UC-215 and UC-216 (staff): monthly plan fees of a period (BR-58) and a new charge of a rejected one.
 * UC-215 y UC-216 (personal): cuotas mensuales de un período (BR-58) y nuevo cobro de una rechazada.
 */
@Component({
  selector: 'app-monthly-fees-page',
  imports: [MoneyPipe, ProblemAlert],
  template: `
    <h1>Cuotas mensuales</h1>
    @if (!staff()) {
      <p data-testid="staff-only" role="alert">
        Esta pantalla es del personal (Operator o TenantAdmin).
      </p>
    } @else {
      <label>
        Período
        <input
          type="month"
          [value]="period()"
          (change)="period.set($any($event.target).value)"
          aria-label="Período"
        />
      </label>
      @if (fees.isLoading()) {
        <p role="status">Cargando cuotas…</p>
      } @else if (items().length === 0) {
        <p data-testid="no-fees">No hay cuotas en {{ period() }}.</p>
      } @else {
        <table aria-label="Cuotas mensuales">
          <thead>
            <tr>
              <th scope="col">Miembro</th>
              <th scope="col">Estado</th>
              <th scope="col">Total</th>
              <th scope="col">Acciones</th>
            </tr>
          </thead>
          <tbody>
            @for (f of items(); track f.id) {
              <tr data-testid="fee-row">
                <td>{{ f.memberId }}</td>
                <td>
                  <span class="badge" [attr.data-status]="f.status">{{ statusLabel(f) }}</span>
                  @if (f.number) {
                    <span class="meta" data-testid="invoice">Factura {{ f.number }}</span>
                  }
                  @if (f.voidReason) {
                    <span class="meta" data-testid="void-reason">{{ f.voidReason }}</span>
                  }
                </td>
                <td>{{ f.total | money: f.currency }}</td>
                <td>
                  @if (f.status === voided) {
                    <button type="button" [disabled]="busy()" (click)="retry(f)">
                      Cobrar de nuevo a {{ f.memberId }}
                    </button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
    }
    @if (notice(); as n) {
      <p role="status" class="notice" data-testid="notice">{{ n }}</p>
    }
    <app-problem-alert [error]="error()" />
  `,
})
export class MonthlyFeesPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  protected readonly staff = inject(AuthService).isStaff;
  protected readonly voided = 'Voided';
  protected readonly period = signal(thisMonth());

  protected readonly fees = rxResource({
    params: () => (this.staff() ? this.period() : undefined),
    stream: ({ params }) => this.api.listMonthlyInvoices(this.session.tenantId, params),
  });
  protected readonly items = computed(() => this.fees.value() ?? []);
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<unknown>(null);
  protected readonly busy = signal(false);

  protected statusLabel(f: MonthlyInvoiceDto): string {
    return (
      ({ Paid: 'Pagada', Voided: 'Rechazada', Draft: 'En proceso' } as Record<string, string>)[
        f.status
      ] ?? f.status
    );
  }

  protected async retry(f: MonthlyInvoiceDto): Promise<void> {
    this.error.set(null);
    this.notice.set(null);
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.retryMonthlyInvoice(this.session.tenantId, f.id));
      this.notice.set('Nuevo cobro pedido. Actualizá en unos segundos.');
      this.fees.reload();
    } catch (e) {
      this.error.set(e);
    } finally {
      this.busy.set(false);
    }
  }
}
