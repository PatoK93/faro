import { ComponentFixture } from '@angular/core/testing';
import { environment } from '../../environments/environment';
import { HttpTestingController } from '@angular/common/http/testing';

export type Reply = unknown | { status: number; body: unknown };

// The generated client asks for blobs (responseType 'blob'), as in a real browser. / El cliente generado pide blobs, como en un navegador real.
export const asBlob = (body: unknown): Blob =>
  new Blob([JSON.stringify(body)], { type: 'application/json' });

const isError = (r: unknown): r is { status: number; body: unknown } =>
  typeof r === 'object' && r !== null && 'status' in r && 'body' in r;

/**
 * Answers every pending HTTP request by "METHOD url-fragment" (most specific fragment wins) until the screen is stable.
 * Responde cada pedido HTTP pendiente por "MÉTODO fragmento-de-url" (gana el fragmento más específico) hasta que la pantalla se estabiliza.
 */
export async function settle(
  fixture: ComponentFixture<unknown>,
  ctrl: HttpTestingController,
  replies: Record<string, Reply>,
): Promise<void> {
  const keys = Object.keys(replies).sort((a, b) => b.length - a.length);
  for (let i = 0; i < 8; i++) {
    fixture.detectChanges();
    await tick();
    const pending = ctrl.match(() => true);
    if (pending.length === 0) {
      break;
    }
    for (const req of pending) {
      const key = keys.find((k) => {
        const [method, fragment] = k.split(' ');
        const url = req.request.urlWithParams;
        // A trailing "$" means "the URL ends here". / Un "$" al final significa "la URL termina ahí".
        return (
          req.request.method === method &&
          (fragment.endsWith('$') ? url.endsWith(fragment.slice(0, -1)) : url.includes(fragment))
        );
      });
      const reply = key ? replies[key] : {};
      if (isError(reply)) {
        req.flush(asBlob(reply.body), { status: reply.status, statusText: 'error' });
      } else {
        req.flush(asBlob(reply));
      }
    }
  }
  fixture.detectChanges();
  await tick();
  fixture.detectChanges();
}

/** A short wait: effects start requests, and the generated client reads blob bodies with FileReader (async). whenStable() would hang while a request is pending. / Una macrotarea: deja que los effects inicien pedidos y las promesas resuelvan. whenStable() se cuelga con un pedido pendiente. */
export const tick = (): Promise<void> => new Promise((r) => setTimeout(r, 15));

export const catalogReplies = (spaces: object[]): Record<string, Reply> => ({
  [`GET ${environment.tenantId}$`]: {
    id: 't',
    name: 'Nido Cowork',
    currency: 'Ars',
    vatRate: 0.21,
    cleaningBufferMinutes: 10,
    status: 'Active',
  },
  'GET /locations': {
    items: [
      {
        id: 'l1',
        name: 'Palermo',
        address: 'x',
        timeZone: 'America/Argentina/Buenos_Aires',
        status: 'Active',
      },
    ],
    page: 1,
    pageSize: 100,
    total: 1,
  },
  'GET /spaces': { items: spaces, page: 1, pageSize: 100, total: spaces.length },
});
