import { useState } from 'react';
import { type MonthlyInvoiceDto } from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { useAsync } from '../../core/hooks';
import { formatMoney } from '../../shared/format';
import { ProblemAlert } from '../../shared/ProblemAlert';

const STATUS: Record<string, string> = { Paid: 'Pagada', Voided: 'Rechazada', Draft: 'En proceso' };

/**
 * UC-215 and UC-216 (staff): monthly plan fees of a period (BR-58) and a new charge of a rejected one.
 * UC-215 y UC-216 (personal): cuotas mensuales de un período (BR-58) y nuevo cobro de una rechazada.
 */
export function MonthlyFeesPage() {
  const api = useApi();
  const auth = useAuth();
  const tenantId = auth.tenantId ?? '';
  const staff = auth.isStaff;
  const [period, setPeriod] = useState(new Date().toISOString().slice(0, 7));
  const fees = useAsync(() => (staff ? api.listMonthlyInvoices(tenantId, period) : undefined), [api, tenantId, staff, period]);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  async function retry(f: MonthlyInvoiceDto) {
    setError(null);
    setNotice(null);
    setBusy(true);
    try {
      await api.retryMonthlyInvoice(tenantId, f.id);
      setNotice('Nuevo cobro pedido. Actualizá en unos segundos.');
      fees.reload();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  const items = fees.data ?? [];
  return (
    <>
      <h1>Cuotas mensuales</h1>
      {!staff ? (
        <p data-testid="staff-only" role="alert">
          Esta pantalla es del personal (Operator o TenantAdmin).
        </p>
      ) : (
        <>
          <label>
            Período
            <input type="month" value={period} onChange={(e) => setPeriod(e.target.value)} />
          </label>
          {fees.loading ? (
            <p role="status">Cargando cuotas…</p>
          ) : items.length === 0 ? (
            <p data-testid="no-fees">No hay cuotas en {period}.</p>
          ) : (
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
                {items.map((f) => (
                  <tr key={f.id} data-testid="fee-row">
                    <td>{f.memberId}</td>
                    <td>
                      <span className="badge" data-status={f.status}>
                        {STATUS[f.status] ?? f.status}
                      </span>
                      {f.number && (
                        <span className="meta" data-testid="invoice">
                          Factura {f.number}
                        </span>
                      )}
                      {f.voidReason && (
                        <span className="meta" data-testid="void-reason">
                          {f.voidReason}
                        </span>
                      )}
                    </td>
                    <td>{formatMoney(f.total, f.currency)}</td>
                    <td>
                      {f.status === 'Voided' && (
                        <button type="button" disabled={busy} onClick={() => retry(f)}>
                          Cobrar de nuevo a {f.memberId}
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </>
      )}
      {notice && (
        <p role="status" className="notice" data-testid="notice">
          {notice}
        </p>
      )}
      <ProblemAlert error={error} />
    </>
  );
}
