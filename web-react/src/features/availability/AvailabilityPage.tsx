import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { SpaceType } from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { useAsync } from '../../core/hooks';
import { formatTime, nextBusinessDay } from '../../shared/format';
import { ProblemAlert } from '../../shared/ProblemAlert';

/** UC-185: free slots for a day, in the time zone of the location. / UC-185: franjas libres de un día, en la zona horaria de la sede. */
export function AvailabilityPage() {
  const api = useApi();
  const tenantId = useAuth().tenantId ?? '';
  const [params] = useSearchParams();
  const spaceId = params.get('spaceId') ?? undefined;

  const [date, setDate] = useState(() => nextBusinessDay(new Date()));
  const [type, setType] = useState<string>(SpaceType.MeetingRoom);
  const [duration, setDuration] = useState('60');

  const minutes = Number(duration);
  const durationError =
    duration === '' || Number.isNaN(minutes)
      ? 'Elegí una duración'
      : minutes < 30
        ? 'La duración mínima es de 30 minutos'
        : minutes > 480
          ? 'La duración máxima es de 480 minutos'
          : null;
  const valid = !durationError && date !== '';

  const availability = useAsync(
    // The API wants exactly one of spaceId or type (400 otherwise). / La API pide exactamente uno de spaceId o type (si no, 400).
    () =>
      valid
        ? api.availability(tenantId, date, spaceId, spaceId ? null : (type as SpaceType), minutes)
        : undefined,
    [api, tenantId, valid, date, spaceId, type, minutes],
  );

  return (
    <>
      <h1>Disponibilidad</h1>
      <form className="filters" onSubmit={(e) => e.preventDefault()} aria-label="Filtros de disponibilidad">
        <label>
          Fecha
          <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
        </label>
        <label>
          Tipo
          <select value={type} disabled={!!spaceId} onChange={(e) => setType(e.target.value)}>
            <option value={SpaceType.MeetingRoom}>Sala de reuniones</option>
            <option value={SpaceType.PhoneBooth}>Cabina telefónica</option>
            <option value={SpaceType.FlexDesk}>Puesto flexible</option>
          </select>
        </label>
        <label>
          Duración (minutos)
          <input type="number" step={30} value={duration} onChange={(e) => setDuration(e.target.value)} />
        </label>
      </form>
      {durationError && (
        <p className="field-error" role="alert">
          {durationError}
        </p>
      )}
      {spaceId && (
        <p className="meta">
          Mostrando un solo espacio. <Link to="/disponibilidad">Ver todos</Link>
        </p>
      )}

      <ProblemAlert error={availability.error} />

      {availability.loading ? (
        <p role="status">Buscando franjas…</p>
      ) : availability.data ? (
        availability.data.spaces.length === 0 ? (
          <p>No hay espacios para esa búsqueda.</p>
        ) : (
          availability.data.spaces.map((s) => (
            <section className="card" aria-label={`Franjas de ${s.spaceName}`} data-testid="space-slots" key={s.spaceId}>
              <h2>{s.spaceName}</h2>
              {s.slots.length === 0 ? (
                <p>Sin franjas libres ese día.</p>
              ) : (
                <ul className="slots">
                  {s.slots.map((slot) => {
                    const from = formatTime(slot.start, s.timeZone);
                    const to = formatTime(slot.end, s.timeZone);
                    const q = new URLSearchParams({ spaceId: s.spaceId, start: slot.start, end: slot.end });
                    return (
                      <li key={slot.start}>
                        <Link
                          className="slot"
                          to={`/reservar?${q.toString()}`}
                          aria-label={`${from} a ${to}, reservar ${s.spaceName}`}
                        >
                          {from} a {to}
                        </Link>
                      </li>
                    );
                  })}
                </ul>
              )}
            </section>
          ))
        )
      ) : null}
    </>
  );
}
