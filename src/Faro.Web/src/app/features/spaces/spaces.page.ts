import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { form, FormField, min } from '@angular/forms/signals';
import { FaroApiClient, SpaceType } from '../../api/faro-api.generated';
import { Catalog } from '../../core/catalog';
import { Session } from '../../core/session';
import { MoneyPipe } from '../../shared/format';
import { ProblemAlert } from '../../shared/problem-alert';

/** UC-20: spaces with filters by type and capacity. / UC-20: espacios con filtros por tipo y capacidad. */
@Component({
  selector: 'app-spaces-page',
  imports: [FormField, RouterLink, MoneyPipe, ProblemAlert],
  template: `
    <h1>Espacios</h1>
    <form class="filters" (submit)="$event.preventDefault()" aria-label="Filtros de espacios">
      <label>
        Tipo
        <select [formField]="filters.type">
          <option value="">Todos</option>
          @for (t of types; track t.value) {
            <option [value]="t.value">{{ t.label }}</option>
          }
        </select>
      </label>
      <label>
        Capacidad mínima
        <input type="number" [formField]="filters.minCapacity" />
      </label>
    </form>

    <app-problem-alert [error]="spaces.error()" />

    @if (spaces.isLoading()) {
      <p role="status">Cargando espacios…</p>
    } @else if (spaces.hasValue()) {
      @if (items().length === 0) {
        <p>No hay espacios con esos filtros.</p>
      } @else {
        <ul class="cards" aria-label="Lista de espacios">
          @for (s of items(); track s.id) {
            <li class="card" data-testid="space-card">
              <h2>{{ s.name }}</h2>
              <p>{{ typeLabel(s.type) }} · hasta {{ s.capacity }} personas</p>
              <p>{{ s.hourlyRate | money: catalog.currency() }} por hora</p>
              <a [routerLink]="['/disponibilidad']" [queryParams]="{ spaceId: s.id }"
                >Ver disponibilidad de {{ s.name }}</a
              >
            </li>
          }
        </ul>
        <p class="meta">{{ spaces.value()?.total }} espacios en total</p>
      }
    }
  `,
})
export class SpacesPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  protected readonly catalog = inject(Catalog);

  protected readonly types = [
    { value: SpaceType.FlexDesk, label: 'Puesto flexible' },
    { value: SpaceType.DedicatedDesk, label: 'Puesto dedicado' },
    { value: SpaceType.PrivateOffice, label: 'Oficina privada' },
    { value: SpaceType.MeetingRoom, label: 'Sala de reuniones' },
    { value: SpaceType.PhoneBooth, label: 'Cabina telefónica' },
  ];

  private readonly model = signal<{ type: string; minCapacity: number | null }>({
    type: '',
    minCapacity: null,
  });
  protected readonly filters = form(this.model, (p) => {
    min(p.minCapacity, 1, { message: 'La capacidad mínima es 1' });
  });

  protected readonly spaces = rxResource({
    params: () => this.model(),
    stream: ({ params }) =>
      this.api.listSpaces(
        this.session.tenantId,
        (params.type || null) as SpaceType | null,
        params.minCapacity ?? undefined,
        false,
        1,
        100,
      ),
  });
  protected readonly items = computed(() => this.spaces.value()?.items ?? []);

  protected typeLabel(t: SpaceType | null | undefined): string {
    return this.types.find((x) => x.value === t)?.label ?? String(t ?? '');
  }
}
