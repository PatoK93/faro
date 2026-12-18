import { PaymentStatus, type BookingResponse } from '../api/faro-api.generated';

/** FE-08: milliseconds between looks at a booking whose payment is being processed, and tries before giving up. Tests lower them. / FE-08: milisegundos entre consultas y intentos antes de rendirse. Los tests los bajan. */
export const paymentPolling = { delayMs: 1000, maxTries: 30 };

export const PAYMENT_LABEL: Record<PaymentStatus, string> = {
  [PaymentStatus.None]: '',
  [PaymentStatus.AwaitingPayment]: 'Procesando el pago',
  [PaymentStatus.Paid]: 'Pagada',
  [PaymentStatus.Rejected]: 'Pago rechazado',
  [PaymentStatus.TimedOut]: 'Pago sin respuesta',
  [PaymentStatus.Refunding]: 'Devolviendo el pago',
  [PaymentStatus.Refunded]: 'Pago devuelto',
};

/**
 * FE-08: confirming starts a payment that finishes on its own (the API answers 202). Asks for the booking until its payment leaves AwaitingPayment and returns it
 * as it ends, or the last one seen after `maxTries` looks.
 * FE-08: confirmar inicia un pago que termina solo (la API responde 202). Consulta la reserva hasta que su pago deja AwaitingPayment y la devuelve como termina, o la última vista tras `maxTries`.
 */
export async function waitForPayment(
  read: () => Promise<BookingResponse>,
  delayMs = paymentPolling.delayMs,
  maxTries = paymentPolling.maxTries,
): Promise<BookingResponse> {
  let last = await read();
  for (let i = 0; i < maxTries && last.paymentStatus === PaymentStatus.AwaitingPayment; i++) {
    await new Promise((r) => setTimeout(r, delayMs));
    last = await read();
  }
  return last;
}
