import { computed, inject, Service } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { forkJoin } from 'rxjs';
import { FaroApiClient, LocationResponse, SpaceResponse } from '../api/faro-api.generated';
import { Session } from './session';

/**
 * Tenant, locations and spaces loaded once; screens look names and time zones up here.
 * Tenant, sedes y espacios cargados una vez; las pantallas buscan acá nombres y zonas horarias.
 */
@Service()
export class Catalog {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);

  readonly data = rxResource({
    stream: () =>
      forkJoin({
        tenant: this.api.getTenant(this.session.tenantId),
        locations: this.api.listLocations(this.session.tenantId, false, 1, 100),
        spaces: this.api.listSpaces(this.session.tenantId, null, undefined, false, 1, 100),
      }),
  });

  readonly currency = computed(() => this.data.value()?.tenant.currency ?? 'Ars');
  private readonly spacesById = computed(
    () =>
      new Map<string, SpaceResponse>((this.data.value()?.spaces.items ?? []).map((s) => [s.id, s])),
  );
  private readonly locationsById = computed(
    () =>
      new Map<string, LocationResponse>(
        (this.data.value()?.locations.items ?? []).map((l) => [l.id, l]),
      ),
  );

  spaceName(id: string): string {
    return this.spacesById().get(id)?.name ?? 'Espacio';
  }

  timeZone(spaceId: string): string {
    const space = this.spacesById().get(spaceId);
    return (
      (space && this.locationsById().get(space.locationId)?.timeZone) ||
      'America/Argentina/Buenos_Aires'
    );
  }

  locationName(locationId: string): string {
    return this.locationsById().get(locationId)?.name ?? '';
  }
}
