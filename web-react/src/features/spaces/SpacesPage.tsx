import { useState } from 'react';
import { Link } from 'react-router';
import { SpaceType } from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { useCatalog } from '../../core/catalog';
import { useAsync } from '../../core/hooks';
import { formatMoney } from '../../shared/format';
import { ProblemAlert } from '../../shared/ProblemAlert';

export const SPACE_TYPES = [
  { value: SpaceType.FlexDesk, label: 'Puesto flexible' },
  { value: SpaceType.DedicatedDesk, label: 'Puesto dedicado' },
  { value: SpaceType.PrivateOffice, label: 'Oficina privada' },
  { value: SpaceType.MeetingRoom, label: 'Sala de reuniones' },
  { value: SpaceType.PhoneBooth, label: 'Cabina telefónica' },
];

/** UC-185: spaces with filters by type and capacity. / UC-185: espacios con filtros por tipo y capacidad. */
export function SpacesPage() {
  const api = useApi();
  const tenantId = useAuth().tenantId ?? '';
  const catalog = useCatalog();
  const [type, setType] = useState('');
  const [minCapacity, setMinCapacity] = useState('');

  const spaces = useAsync(
    () =>
      api.listSpaces(
        tenantId,
        (type || null) as SpaceType | null,
        minCapacity === '' ? undefined : Number(minCapacity),
        false,
        1,
        100,
      ),
    [api, tenantId, type, minCapacity],
  );
  const items = spaces.data?.items ?? [];

  return (
    <>
      <h1>Espacios</h1>
      <form className="filters" onSubmit={(e) => e.preventDefault()} aria-label="Filtros de espacios">
        <label>
          Tipo
          <select value={type} onChange={(e) => setType(e.target.value)}>
            <option value="">Todos</option>
            {SPACE_TYPES.map((t) => (
              <option key={t.value} value={t.value}>
                {t.label}
              </option>
            ))}
          </select>
        </label>
        <label>
          Capacidad mínima
          <input type="number" value={minCapacity} onChange={(e) => setMinCapacity(e.target.value)} />
        </label>
      </form>

      <ProblemAlert error={spaces.error} />

      {spaces.loading ? (
        <p role="status">Cargando espacios…</p>
      ) : spaces.data ? (
        items.length === 0 ? (
          <p>No hay espacios con esos filtros.</p>
        ) : (
          <>
            <ul className="cards" aria-label="Lista de espacios">
              {items.map((s) => (
                <li className="card" data-testid="space-card" key={s.id}>
                  <h2>{s.name}</h2>
                  <p>
                    {SPACE_TYPES.find((x) => x.value === s.type)?.label ?? String(s.type ?? '')} · hasta {s.capacity}{' '}
                    personas
                  </p>
                  <p>{formatMoney(s.hourlyRate, catalog.currency)} por hora</p>
                  <Link to={`/disponibilidad?spaceId=${encodeURIComponent(s.id)}`}>
                    Ver disponibilidad de {s.name}
                  </Link>
                </li>
              ))}
            </ul>
            <p className="meta">{spaces.data.total} espacios en total</p>
          </>
        )
      ) : null}
    </>
  );
}
