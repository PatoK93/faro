import { InjectionToken } from '@angular/core';
import { BookingResponse, PaymentStatus } from '../api/faro-api.generated';

/**
 * FE-08: milliseconds between looks at a booking whose payment is being processed. Tests set it to 0.
 * FE-08: milisegundos entre consultas a una reserva cuyo pago se está procesando. Los tests lo ponen en 0.
 */
export const PAYMENT_POLL_MS = new InjectionToken<number>('PAYMENT_POLL_MS', {
  providedIn: 'root',
  factory: () => 1000,
});

/** Tries before the screen stops waiting and tells the member to look later. Tests lower it. / Intentos antes de que la pantalla deje de esperar y avise que mire más tarde. Los tests lo bajan. */
export const PAYMENT_POLL_MAX = new InjectionToken<number>('PAYMENT_POLL_MAX', {
  providedIn: 'root',
  factory: () => 30,
});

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
 * FE-08: confirming starts a payment that finishes on its own (the API answers 202). This asks for the booking until its payment leaves
 * AwaitingPayment, and returns the booking as it ends, or the last one seen if it keeps waiting after <paramref name="maxTries"/> looks.
 * FE-08: confirmar inicia un pago que termina solo (la API responde 202). Esto consulta la reserva hasta que su pago deja AwaitingPayment, y devuelve
 * la reserva como termina, o la última vista si sigue esperando tras <paramref name="maxTries"/> consultas.
 */
export async function waitForPayment(
  read: () => Promise<BookingResponse>,
  delayMs: number,
  maxTries: number,
): Promise<BookingResponse> {
  let last = await read();
  for (let i = 0; i < maxTries && last.paymentStatus === PaymentStatus.AwaitingPayment; i++) {
    await new Promise((r) => setTimeout(r, delayMs));
    last = await read();
  }
  return last;
}
