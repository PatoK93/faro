import { useState } from 'react';
import { SpaceStatus, type BookingResponse, type SpaceResponse } from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { useCatalog } from '../../core/catalog';
import { useAsync } from '../../core/hooks';
import { formatDateTime } from '../../shared/format';
import { ProblemAlert } from '../../shared/ProblemAlert';

const STATUS: Record<string, string> = { Active: 'Activo', UnderMaintenance: 'En mantenimiento', Inactive: 'Inactivo' };

/**
 * UC-217 (staff): put a space under maintenance or bring it back (BR-07), and move each marked booking to a free space of the same kind and location or cancel it (BR-57, UC-212 to UC-214).
 * UC-217 (personal): poner un espacio en mantenimiento o devolverlo (BR-07), y mover cada reserva marcada a un espacio libre del mismo tipo y sede o cancelarla (BR-57, UC-212 a UC-214).
 */
export function MaintenancePage() {
  const api = useApi();
  const auth = useAuth();
  const catalog = useCatalog();
  const tenantId = auth.tenantId ?? '';
  const staff = auth.isStaff;

  const spaces = useAsync(() => (staff ? api.listSpaces(tenantId, null, undefined, false, 1, 100) : undefined), [api, tenantId, staff]);
  const marked = useAsync(
    () => (staff ? api.listBookings(tenantId, undefined, undefined, undefined, undefined, 1, 100, true) : undefined),
    [api, tenantId, staff],
  );
  const [choosing, setChoosing] = useState<BookingResponse | null>(null);
  const [options, setOptions] = useState<SpaceResponse[]>([]);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  async function run(action: () => Promise<void>) {
    setError(null);
    setNotice(null);
    setBusy(true);
    try {
      await action();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  const setMaintenance = (s: SpaceResponse, start: boolean) =>
    run(async () => {
      await (start ? api.startSpaceMaintenance(tenantId, s.id) : api.endSpaceMaintenance(tenantId, s.id));
      setNotice(start ? `${s.name} en mantenimiento. Las reservas que no empezaron quedaron marcadas.` : `${s.name} volvió a estar activo.`);
      spaces.reload();
      marked.reload();
    });

  const loadOptions = (b: BookingResponse) =>
    run(async () => {
      setOptions(await api.relocationOptions(tenantId, b.id));
      setChoosing(b);
    });

  const relocate = (b: BookingResponse, target: SpaceResponse) =>
    run(async () => {
      await api.relocateBooking(tenantId, b.id, { spaceId: target.id });
      setChoosing(null);
      setNotice(`Reserva movida a ${target.name}.`);
      marked.reload();
    });

  const rows = marked.data?.items ?? [];
  return (
    <>
      <h1>Mantenimiento y reubicación</h1>
      {!staff ? (
        <p data-testid="staff-only" role="alert">
          Esta pantalla es del personal (Operator o TenantAdmin).
        </p>
      ) : (
        <>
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
                {(spaces.data?.items ?? []).map((s) => (
                  <tr key={s.id} data-testid="space-row">
                    <td>{s.name}</td>
                    <td>
                      <span className="badge" data-status={s.status}>
                        {STATUS[s.status] ?? s.status}
                      </span>
                    </td>
                    <td>
                      {s.status === SpaceStatus.Active && (
                        <button type="button" disabled={busy} onClick={() => setMaintenance(s, true)}>
                          Poner {s.name} en mantenimiento
                        </button>
                      )}
                      {s.status === SpaceStatus.UnderMaintenance && (
                        <button type="button" disabled={busy} onClick={() => setMaintenance(s, false)}>
                          Terminar mantenimiento de {s.name}
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>

          <section aria-labelledby="marked-h">
            <h2 id="marked-h">Reservas a reubicar</h2>
            {rows.length === 0 ? (
              <p data-testid="nothing-to-relocate">No hay reservas marcadas para reubicar.</p>
            ) : (
              <table aria-label="Reservas a reubicar">
                <thead>
                  <tr>
                    <th scope="col">Espacio</th>
                    <th scope="col">Inicio</th>
                    <th scope="col">Acciones</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((b) => (
                    <tr key={b.id} data-testid="marked-row">
                      <td>{catalog.spaceName(b.spaceId)}</td>
                      <td>{formatDateTime(b.start, catalog.timeZone(b.spaceId))}</td>
                      <td>
                        <button type="button" disabled={busy} onClick={() => loadOptions(b)}>
                          Ver opciones de {catalog.spaceName(b.spaceId)}
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
            {choosing && (
              <section aria-label="Opciones de reubicación" data-testid="options">
                <h3>Opciones para {catalog.spaceName(choosing.spaceId)}</h3>
                {options.length === 0 && (
                  <p data-testid="no-options">
                    No hay un espacio libre del mismo tipo y sede. Cancelá la reserva con motivo Mantenimiento: se reembolsa todo.
                  </p>
                )}
                {options.map((o) => (
                  <button key={o.id} type="button" disabled={busy} onClick={() => relocate(choosing, o)}>
                    Mover a {o.name}
                  </button>
                ))}
                <button type="button" className="secondary" onClick={() => setChoosing(null)}>
                  Volver
                </button>
              </section>
            )}
          </section>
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
