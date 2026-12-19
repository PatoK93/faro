import { useEffect, useState, type FormEvent } from 'react';
import {
  BookingStatus,
  OperatorReason,
  PaymentStatus,
  type BookingResponse,
  type OperatorReason2,
  type RefundResponse,
} from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { useCatalog } from '../../core/catalog';
import { useAsync } from '../../core/hooks';
import { formatDateTime, formatMoney } from '../../shared/format';
import { PAYMENT_LABEL, waitForPayment } from '../../shared/payment';
import { ProblemAlert } from '../../shared/ProblemAlert';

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
const label = (s: BookingStatus | string) => STATUS_LABEL[s as BookingStatus] ?? s;

/**
 * UC-187: my bookings, with filters, confirm and cancel; before cancelling it shows the refund (preview). Staff see the whole tenant.
 * UC-187: mis reservas, con filtros, confirmar y cancelar; antes de cancelar muestra el reembolso (vista previa). El personal ve todo el tenant.
 */
export function MyBookingsPage() {
  const api = useApi();
  const auth = useAuth();
  const catalog = useCatalog();
  const tenantId = auth.tenantId ?? '';
  const staff = auth.isStaff;

  const [status, setStatus] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const feed = (cursor: string | undefined) =>
    api.listBookingsFeed(
      tenantId,
      auth.memberId ?? undefined,
      (status || undefined) as BookingStatus | undefined,
      from ? new Date(`${from}T00:00:00`).toISOString() : undefined,
      to ? new Date(`${to}T23:59:59`).toISOString() : undefined,
      cursor,
      FEED_LIMIT,
      undefined,
    );
  const bookings = useAsync(() => feed(undefined), [api, tenantId, auth.memberId, status, from, to]);
  // FE-34: slices appended by Cargar más and the cursor of the next one; a new first slice (filters, reload) starts over. / FE-34: porciones sumadas por Cargar más y cursor de la siguiente; una primera porción nueva (filtros, recarga) empieza de cero.
  const [more, setMore] = useState<BookingResponse[]>([]);
  const [nextCursor, setNextCursor] = useState<string | null>(null);
  useEffect(() => {
    setMore([]);
    setNextCursor(bookings.data?.nextCursor ?? null);
  }, [bookings.data]);
  const items = [...(bookings.data?.items ?? []), ...more];

  async function loadMore() {
    if (!nextCursor) {
      return;
    }
    setError(null);
    setBusy(true);
    try {
      const page = await feed(nextCursor);
      setMore((m) => [...m, ...page.items]);
      setNextCursor(page.nextCursor ?? null);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  const [cancelling, setCancelling] = useState<BookingResponse | null>(null);
  const [refund, setRefund] = useState<RefundResponse | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState('');
  const [reasonError, setReasonError] = useState(false);
  const [operatorReason, setOperatorReason] = useState<string>(OperatorReason.Maintenance);

  async function run(action: () => Promise<void>) {
    setError(null);
    setBusy(true);
    try {
      await action();
      bookings.reload();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  const confirm = (b: BookingResponse) =>
    run(async () => {
      await api.confirmBooking(tenantId, b.id);
      const settled = await waitForPayment(() => api.getBooking(tenantId, b.id));
      setNotice(
        settled.paymentStatus === PaymentStatus.Paid
          ? 'Reserva confirmada.'
          : settled.paymentStatus === PaymentStatus.AwaitingPayment
            ? 'El pago sigue en proceso. Volvé a mirar en unos minutos.'
            : 'El pago no se pudo completar: la reserva se canceló y no se te cobró.',
      );
    });

  const checkIn = (b: BookingResponse) =>
    run(async () => {
      await api.checkInBooking(tenantId, b.id);
      setNotice('Check-in registrado.');
    });

  async function startCancel(b: BookingResponse) {
    setNotice(null);
    setError(null);
    setRefund(null);
    setReason('');
    setReasonError(false);
    setOperatorReason(OperatorReason.Maintenance);
    setCancelling(b);
    try {
      setRefund(await api.previewRefund(tenantId, b.id, staff ? OperatorReason.Maintenance : undefined));
    } catch (e) {
      setError(e);
    }
  }

  async function cancel(e: FormEvent) {
    e.preventDefault();
    if (!cancelling) return;
    if (!reason.trim()) {
      setReasonError(true);
      return;
    }
    const b = cancelling;
    await run(async () => {
      const done = await api.cancelBooking(tenantId, b.id, {
        reason: reason.trim(),
        // Who cancels comes from the token; staff add why (BR-33). The cast is NSwag's quirk with a nullable enum reference. / Quién cancela sale del token; el personal agrega por qué (BR-33). El cast es una rareza de NSwag.
        operatorReason: staff ? (operatorReason as unknown as OperatorReason2) : undefined,
      });
      setCancelling(null);
      setNotice(`Reserva cancelada. Reembolso: ${done.refund ? done.refund.amount : 0} ${done.price.currency.toUpperCase()}.`);
    });
  }

  const title = staff ? 'Reservas del tenant' : 'Mis reservas';
  return (
    <>
      <h1>{title}</h1>
      <form className="filters" onSubmit={(e) => e.preventDefault()} aria-label="Filtros de reservas">
        <label>
          Estado
          <select value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">Todos</option>
            {Object.values(BookingStatus).map((s) => (
              <option key={s} value={s}>
                {label(s)}
              </option>
            ))}
          </select>
        </label>
        <label>
          Desde
          <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
        </label>
        <label>
          Hasta
          <input type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </label>
      </form>

      <ProblemAlert error={bookings.error} />
      {bookings.loading ? (
        <p role="status">Cargando reservas…</p>
      ) : bookings.data ? (
        items.length === 0 ? (
          <p>No tenés reservas con esos filtros.</p>
        ) : (
          <table aria-label={title}>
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
              {items.map((b) => {
                const name = catalog.spaceName(b.spaceId);
                const pay = PAYMENT_LABEL[b.paymentStatus] ?? '';
                return (
                  <tr data-testid="booking-row" key={b.id}>
                    <td>{name}</td>
                    <td>{formatDateTime(b.start, catalog.timeZone(b.spaceId))}</td>
                    <td>
                      <span className="badge" data-status={b.status}>
                        {label(b.status)}
                      </span>
                      {pay && (
                        <>
                          {' '}
                          <span className="meta" data-testid="payment-status">
                            {pay}
                          </span>
                        </>
                      )}
                      {b.needsRelocation && (
                        <>
                          {' '}
                          <span className="meta" data-testid="needs-relocation">
                            Reubicación pendiente: el espacio entró en mantenimiento; el equipo te lo va a mover o cancelar sin costo.
                          </span>
                        </>
                      )}
                      {b.invoiceNumber && (
                        <>
                          {' '}
                          <span className="meta" data-testid="invoice">
                            Factura {b.invoiceNumber}
                          </span>
                        </>
                      )}
                    </td>
                    <td>{formatMoney(b.price.total, b.price.currency)}</td>
                    <td>
                      {b.status === BookingStatus.Pending && b.paymentStatus === PaymentStatus.None && (
                        <button type="button" onClick={() => confirm(b)}>
                          Confirmar {name}
                        </button>
                      )}
                      {/* FE-13: staff actions appear only with the Operator or TenantAdmin role. / FE-13: las acciones del personal aparecen solo con el rol Operator o TenantAdmin. */}
                      {staff && b.status === BookingStatus.Confirmed && (
                        <button type="button" onClick={() => checkIn(b)}>
                          Check-in {name}
                        </button>
                      )}
                      {(b.status === BookingStatus.Pending || b.status === BookingStatus.Confirmed) && (
                        <button type="button" className="secondary" onClick={() => startCancel(b)}>
                          Cancelar {name}
                        </button>
                      )}
                      {b.refund && (
                        <span className="meta"> Reembolso: {formatMoney(b.refund.amount, b.price.currency)}</span>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        )
      ) : null}
      {nextCursor && (
        <button type="button" className="secondary" data-testid="load-more" disabled={busy} onClick={() => void loadMore()}>
          Cargar más reservas
        </button>
      )}

      {cancelling && (
        <section className="card" aria-label="Cancelar reserva" data-testid="cancel-panel">
          <h2>Cancelar {catalog.spaceName(cancelling.spaceId)}</h2>
          {refund && (
            <p data-testid="refund-notice">
              Si cancelás ahora te reembolsamos <strong>{formatMoney(refund.amount, cancelling.price.currency)}</strong> (
              {refund.rate * 100}%). {refund.explanation}
            </p>
          )}
          <form onSubmit={cancel} aria-label="Formulario de cancelación">
            <label>
              Motivo
              <input type="text" value={reason} onChange={(e) => setReason(e.target.value)} />
            </label>
            {staff && (
              <label>
                Motivo del operador
                <select value={operatorReason} onChange={(e) => setOperatorReason(e.target.value)}>
                  <option value={OperatorReason.Maintenance}>Mantenimiento</option>
                  <option value={OperatorReason.ForceMajeure}>Fuerza mayor</option>
                </select>
              </label>
            )}
            {reasonError && !reason.trim() && (
              <p className="field-error" role="alert">
                Contanos el motivo de la cancelación
              </p>
            )}
            <button type="submit" disabled={busy}>
              Confirmar cancelación
            </button>
            <button type="button" className="secondary" onClick={() => setCancelling(null)}>
              Volver
            </button>
          </form>
        </section>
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
