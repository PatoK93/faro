import { createContext, useContext, useMemo, type ReactNode } from 'react';
import { useApi } from './api-context';
import { useAuth } from './auth';
import { useAsync } from './hooks';

const DEFAULT_ZONE = 'America/Argentina/Buenos_Aires';

export interface CatalogState {
  loading: boolean;
  error: unknown;
  currency: string;
  spaceName(id: string): string;
  timeZone(spaceId: string): string;
  locationName(locationId: string): string;
}

const CatalogContext = createContext<CatalogState | null>(null);

export function useCatalog(): CatalogState {
  const c = useContext(CatalogContext);
  if (!c) throw new Error('useCatalog needs <CatalogProvider> / useCatalog necesita <CatalogProvider>');
  return c;
}

/** Tenant, locations and spaces loaded once; screens look names and time zones up here. / Tenant, sedes y espacios cargados una vez; las pantallas buscan acá nombres y zonas horarias. */
export function CatalogProvider({ children }: { children: ReactNode }) {
  const api = useApi();
  const tenantId = useAuth().tenantId ?? '';
  const res = useAsync(
    () =>
      tenantId
        ? Promise.all([
            api.getTenant(tenantId),
            api.listLocations(tenantId, false, 1, 100),
            api.listSpaces(tenantId, null, undefined, false, 1, 100),
          ])
        : undefined,
    [api, tenantId],
  );
  const value = useMemo<CatalogState>(() => {
    const [tenant, locations, spaces] = res.data ?? [];
    const spacesById = new Map((spaces?.items ?? []).map((s) => [s.id, s]));
    const locationsById = new Map((locations?.items ?? []).map((l) => [l.id, l]));
    return {
      loading: res.loading,
      error: res.error,
      currency: tenant?.currency ?? 'Ars',
      spaceName: (id) => spacesById.get(id)?.name ?? 'Espacio',
      timeZone: (spaceId) => {
        const space = spacesById.get(spaceId);
        return (space && locationsById.get(space.locationId)?.timeZone) || DEFAULT_ZONE;
      },
      locationName: (id) => locationsById.get(id)?.name ?? '',
    };
  }, [res.data, res.loading, res.error]);
  return <CatalogContext.Provider value={value}>{children}</CatalogContext.Provider>;
}

export { CatalogContext };
