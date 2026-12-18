import { useRef, useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import { BookingStatus, PaymentStatus, type BookingResponse } from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { useCatalog } from '../../core/catalog';
import { useAsync } from '../../core/hooks';
import { formatDateTime, formatMoney, formatTime } from '../../shared/format';
import { waitForPayment } from '../../shared/payment';
import { ProblemAlert } from '../../shared/ProblemAlert';

const statusLabel = (s: BookingStatus): string =>
  s === BookingStatus.Pending
    ? 'pendiente'
    : s === BookingStatus.Confirmed
      ? 'confirmada'
      : s === BookingStatus.Cancelled
        ? 'cancelada'
        : s.toLowerCase();

/**
 * UC-186: new booking. "Reservar" creates a Pending booking (held 15 minutes, BR-09) and shows the full price; the member then confirms. Errors come as Problem Details.
 * UC-186: nueva reserva. "Reservar" crea una reserva Pendiente (retenida 15 minutos, BR-09) y muestra el precio completo; después se confirma. Los errores llegan como Problem Details.
 */
export function NewBookingPage() {
  const api = useApi();
  const auth = useAuth();
  const catalog = useCatalog();
  const [params] = useSearchParams();
  const spaceId = params.get('spaceId');
  const start = params.get('start');
  const end = params.get('end');
  const tenantId = auth.tenantId ?? '';
  const memberId = auth.memberId;

  const [attendees, setAttendees] = useState('1');
  const [promoCode, setPromoCode] = useState('');
  const [booking, setBooking] = useState<BookingResponse | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [stillWaiting, setStillWaiting] = useState(false);
  // One key per screen visit: a retry after a lost answer returns the first booking, never a second one. / Una clave por visita a la pantalla: reintentar tras perder la respuesta devuelve la primera reserva.
  const idempotencyKey = useRef(crypto.randomUUID());

  const space = useAsync(() => (spaceId && memberId ? api.getSpace(tenantId, spaceId) : undefined), [api, tenantId, spaceId, memberId]);

  const count = Number(attendees);
  const attendeesError =
    attendees === '' || Number.isNaN(count) || count < 1
      ? 'Tiene que haber al menos 1 asistente'
      : count > 500
        ? 'Máximo 500 asistentes'
        : null;

  if (!memberId) {
    // FE-13: a staff account has no member id, so it cannot book for itself. / FE-13: una cuenta del personal no tiene miembro, así que no puede reservar para sí.
    return (
      <>
        <h1>Nueva reserva</h1>
        <p role="status" data-testid="needs-member">
          Las reservas se crean desde una cuenta de miembro. Tu cuenta es del personal.
        </p>
      </>
    );
  }
  if (!spaceId || !start || !end) {
    return (
      <>
        <h1>Nueva reserva</h1>
        <p>
          Elegí primero una franja en <Link to="/disponibilidad">Disponibilidad</Link>.
        </p>
      </>
    );
  }
  const zone = catalog.timeZone(spaceId);

  async function reserve(e: FormEvent) {
    e.preventDefault();
    if (attendeesError || busy || !memberId || !spaceId || !start || !end) return;
    setError(null);
    setBusy(true);
    try {
      setBooking(
        await api.createBooking(tenantId, idempotencyKey.current, {
          memberId,
          spaceId,
          start,
          end,
          attendees: count,
          promoCode: promoCode.trim() || undefined,
        }),
      );
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  async function confirm() {
    if (!booking) return;
    setError(null);
    setBusy(true);
    setStillWaiting(false);
    try {
      // 202: the booking stays Pending while Billing charges; look again until the payment settles (FE-08). / 202: la reserva sigue Pendiente mientras Facturación cobra; consultar hasta que el pago se resuelva (FE-08).
      const id = booking.id;
      setBooking(await api.confirmBooking(tenantId, id));
      const settled = await waitForPayment(() => api.getBooking(tenantId, id));
      setBooking(settled);
      setStillWaiting(settled.paymentStatus === PaymentStatus.AwaitingPayment);
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <h1>Nueva reserva</h1>
      {space.data && (
        <section className="card" aria-label="Resumen de la reserva">
          <h2>{space.data.name}</h2>
          <p>
            {formatDateTime(start, zone)} a {formatTime(end, zone)} ({zone})
          </p>
          <p>
            {formatMoney(space.data.hourlyRate, catalog.currency)} por hora · capacidad {space.data.capacity}
          </p>
        </section>
      )}
      <ProblemAlert error={space.error} />

      {!booking ? (
        <form onSubmit={reserve} aria-label="Datos de la reserva">
          <label>
            Asistentes
            <input type="number" value={attendees} onChange={(e) => setAttendees(e.target.value)} />
          </label>
          {attendeesError && (
            <p className="field-error" role="alert">
              {attendeesError}
            </p>
          )}
          <label>
            Código promocional (opcional)
            <input type="text" value={promoCode} onChange={(e) => setPromoCode(e.target.value)} />
          </label>
          <button type="submit" disabled={busy}>
            Reservar
          </button>
        </form>
      ) : (
        <section className="card" aria-label="Precio de la reserva" data-testid="price">
          <h2>Reserva {statusLabel(booking.status)}</h2>
          {booking.paymentStatus === PaymentStatus.AwaitingPayment ? (
            <p role="status" data-testid="paying">
              Procesando el pago… no cierres esta pantalla, se actualiza sola.
            </p>
          ) : booking.status === BookingStatus.Pending ? (
            <p>La reservamos para vos por 15 minutos. Confirmala para dejarla firme.</p>
          ) : null}
          {booking.invoiceNumber && <p data-testid="invoice">Factura {booking.invoiceNumber}</p>}
          {booking.paymentStatus === PaymentStatus.Rejected && (
            <p role="alert" data-testid="payment-failed">
              El pago fue rechazado, así que la reserva se canceló y el espacio quedó libre.
            </p>
          )}
          {booking.paymentStatus === PaymentStatus.TimedOut && (
            <p role="alert" data-testid="payment-failed">
              El proveedor de pagos no respondió, así que la reserva se canceló. No se te cobró nada.
            </p>
          )}
          {stillWaiting && (
            <p role="status" data-testid="still-waiting">
              El pago sigue en proceso. Mirá Mis reservas en unos minutos.
            </p>
          )}
          <table>
            <caption>Detalle del precio</caption>
            <thead>
              <tr>
                <th scope="col">Concepto</th>
                <th scope="col">Importe</th>
              </tr>
            </thead>
            <tbody>
              {booking.price.lines.map((l, i) => (
                <tr key={i}>
                  <td>{l.description}</td>
                  <td>{formatMoney(l.amount, booking.price.currency)}</td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr>
                <th scope="row">Neto</th>
                <td>{formatMoney(booking.price.netAmount, booking.price.currency)}</td>
              </tr>
              <tr>
                <th scope="row">IVA</th>
                <td>{formatMoney(booking.price.vatAmount, booking.price.currency)}</td>
              </tr>
              <tr>
                <th scope="row">Total</th>
                <td data-testid="total">{formatMoney(booking.price.total, booking.price.currency)}</td>
              </tr>
            </tfoot>
          </table>
          {booking.status === BookingStatus.Pending && booking.paymentStatus === PaymentStatus.None ? (
            <button type="button" onClick={confirm} disabled={busy}>
              Confirmar reserva
            </button>
          ) : (
            <Link to="/mis-reservas">Ir a Mis reservas</Link>
          )}
        </section>
      )}
      <ProblemAlert error={error} />
    </>
  );
}
