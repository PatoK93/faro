import { vi } from 'vitest';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { computed, signal } from '@angular/core';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { PAYMENT_POLL_MAX, PAYMENT_POLL_MS } from '../shared/payment';
import { API_BASE_URL } from '../api/faro-api.generated';
import { authInterceptor } from '../core/auth.interceptor';
import { AuthService } from '../core/auth.service';
import { problemInterceptor } from '../core/problem.interceptor';
import { environment } from '../../environments/environment';

/** The synthetic ids of the realm's users and the seed (tools/keycloak). / Los ids sintéticos de los usuarios del realm y de la semilla (tools/keycloak). */
export const TEST_TENANT = '11111111-1111-4111-8111-111111111111';
export const TEST_MEMBER = '22222222-2222-4222-8222-222222222222';

/**
 * A stand-in for AuthService: same surface, no provider. By default a signed-in Member of the seeded tenant.
 * Un reemplazo de AuthService: misma superficie, sin proveedor. Por defecto un Member con sesión del tenant de la semilla.
 */
export function fakeAuth(
  opts: {
    roles?: string[];
    member?: string | null;
    token?: string | null;
    tenant?: string | null;
  } = {},
) {
  const token = signal(opts.token === undefined ? 'test-token' : opts.token);
  const roles = signal(opts.roles ?? ['Member']);
  return {
    token,
    isLoggedIn: computed(() => token() !== null),
    tenantId: signal(opts.tenant === undefined ? TEST_TENANT : opts.tenant),
    memberId: signal(opts.member === undefined ? TEST_MEMBER : opts.member),
    userName: signal('ana'),
    roles,
    isStaff: computed(() => roles().includes('Operator') || roles().includes('TenantAdmin')),
    login: vi.fn(),
    logout: vi.fn(),
    refresh: vi.fn(() => Promise.resolve()),
  };
}

/** Real generated client + real interceptors; only the network is replaced. / Cliente generado e interceptores reales; solo se reemplaza la red. */
export const testProviders = (auth = fakeAuth()) => [
  { provide: AuthService, useValue: auth },
  { provide: PAYMENT_POLL_MS, useValue: 0 },
  { provide: PAYMENT_POLL_MAX, useValue: 2 },
  provideRouter([]),
  provideHttpClient(withInterceptors([authInterceptor, problemInterceptor])),
  provideHttpClientTesting(),
  { provide: API_BASE_URL, useValue: environment.apiBaseUrl },
];

export const base = `${environment.apiBaseUrl}/api/v1/tenants/${TEST_TENANT}`;

export const space = {
  id: 's1',
  locationId: 'l1',
  name: 'Room A',
  type: 'MeetingRoom',
  capacity: 6,
  hourlyRate: 5000,
  attributes: 'Screen',
  status: 'Active',
};

export const price = {
  currency: 'Ars',
  lines: [{ kind: 'Base', description: 'Room A, 1 h', amount: 5000 }],
  netAmount: 5000,
  vatAmount: 1050,
  total: 6050,
  includedHoursCovered: 0,
};

export const booking = (over: object = {}) => ({
  id: 'b1',
  spaceId: 's1',
  memberId: TEST_MEMBER,
  start: '2026-12-08T10:00:00-03:00',
  end: '2026-12-08T11:00:00-03:00',
  attendees: 1,
  status: 'Pending',
  paymentStatus: 'None',
  invoiceNumber: undefined,
  createdAt: '2026-12-07T12:00:00Z',
  expiresAt: '2026-12-07T12:15:00Z',
  price,
  ...over,
});
