import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { disabled, form, FormField, max, min, required } from '@angular/forms/signals';
import { FaroApiClient, SpaceType } from '../../api/faro-api.generated';
import { Session } from '../../core/session';
import { nextBusinessDay, ZonedPipe } from '../../shared/format';
import { ProblemAlert } from '../../shared/problem-alert';

/** UC-21: free slots for a day, in the time zone of the location. / UC-21: franjas libres de un día, en la zona horaria de la sede. */
@Component({
  selector: 'app-availability-page',
  imports: [FormField, RouterLink, ZonedPipe, ProblemAlert],
  template: `
    <h1>Disponibilidad</h1>
    <form class="filters" (submit)="$event.preventDefault()" aria-label="Filtros de disponibilidad">
      <label>
        Fecha
        <input type="date" [formField]="filters.date" />
      </label>
      <label>
        Tipo
        <select [formField]="filters.type">
          <option [value]="meetingRoom">Sala de reuniones</option>
          <option [value]="phoneBooth">Cabina telefónica</option>
          <option [value]="flexDesk">Puesto flexible</option>
        </select>
      </label>
      <label>
        Duración (minutos)
        <input type="number" step="30" [formField]="filters.durationMinutes" />
      </label>
    </form>
    @for (e of filters.durationMinutes().errors(); track e.kind) {
      <p class="field-error" role="alert">{{ e.message }}</p>
    }
    @if (spaceId()) {
      <p class="meta">Mostrando un solo espacio. <a routerLink="/disponibilidad">Ver todos</a></p>
    }

    <app-problem-alert [error]="availability.error()" />

    @if (availability.isLoading()) {
      <p role="status">Buscando franjas…</p>
    } @else if (availability.hasValue()) {
      @for (s of availability.value()?.spaces; track s.spaceId) {
        <section
          class="card"
          [attr.aria-label]="'Franjas de ' + s.spaceName"
          data-testid="space-slots"
        >
          <h2>{{ s.spaceName }}</h2>
          @if (s.slots.length === 0) {
            <p>Sin franjas libres ese día.</p>
          } @else {
            <ul class="slots">
              @for (slot of s.slots; track slot.start) {
                <li>
                  <a
                    class="slot"
                    [routerLink]="['/reservar']"
                    [queryParams]="{ spaceId: s.spaceId, start: slot.start, end: slot.end }"
                    [attr.aria-label]="
                      (slot.start | zoned: s.timeZone : 'time') +
                      ' a ' +
                      (slot.end | zoned: s.timeZone : 'time') +
                      ', reservar ' +
                      s.spaceName
                    "
                    >{{ slot.start | zoned: s.timeZone : 'time' }} a
                    {{ slot.end | zoned: s.timeZone : 'time' }}</a
                  >
                </li>
              }
            </ul>
          }
        </section>
      } @empty {
        <p>No hay espacios para esa búsqueda.</p>
      }
    }
  `,
})
export class AvailabilityPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);

  /** Bound from the query string (?spaceId=...). / Enlazado desde la query string (?spaceId=...). */
  readonly spaceId = input<string>();

  protected readonly meetingRoom = SpaceType.MeetingRoom;
  protected readonly phoneBooth = SpaceType.PhoneBooth;
  protected readonly flexDesk = SpaceType.FlexDesk;

  private readonly model = signal({
    date: nextBusinessDay(new Date()),
    type: SpaceType.MeetingRoom as string,
    durationMinutes: 60,
  });
  protected readonly filters = form(this.model, (p) => {
    disabled(p.type, () => !!this.spaceId());
    required(p.date, { message: 'Elegí una fecha' });
    min(p.durationMinutes, 30, { message: 'La duración mínima es de 30 minutos' });
    max(p.durationMinutes, 480, { message: 'La duración máxima es de 480 minutos' });
  });

  private readonly valid = computed(() => this.filters().valid());
  protected readonly availability = rxResource({
    // The API wants exactly one of spaceId or type (400 otherwise). / La API pide exactamente uno de spaceId o type (si no, 400).
    params: () => (this.valid() ? { ...this.model(), spaceId: this.spaceId() } : undefined),
    stream: ({ params }) =>
      this.api.availability(
        this.session.tenantId,
        params.date,
        params.spaceId,
        params.spaceId ? null : (params.type as SpaceType),
        params.durationMinutes,
      ),
  });
}
