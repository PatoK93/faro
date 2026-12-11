import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { PAYMENT_POLL_MAX, PAYMENT_POLL_MS } from '../shared/payment';
import { API_BASE_URL } from '../api/faro-api.generated';
import { authInterceptor } from '../core/auth.interceptor';
import { problemInterceptor } from '../core/problem.interceptor';
import { environment } from '../../environments/environment';

/** Real generated client + real interceptors; only the network is replaced. / Cliente generado e interceptores reales; solo se reemplaza la red. */
export const testProviders = () => [
  { provide: PAYMENT_POLL_MS, useValue: 0 },
  { provide: PAYMENT_POLL_MAX, useValue: 2 },
  provideRouter([]),
  provideHttpClient(withInterceptors([authInterceptor, problemInterceptor])),
  provideHttpClientTesting(),
  { provide: API_BASE_URL, useValue: environment.apiBaseUrl },
];

export const base = `${environment.apiBaseUrl}/api/v1/tenants/${environment.tenantId}`;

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
  memberId: environment.memberId,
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
