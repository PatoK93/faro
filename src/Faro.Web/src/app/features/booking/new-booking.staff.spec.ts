import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { catalogReplies, settle } from '../../testing/settle';
import { fakeAuth, space, testProviders } from '../../testing/test-providers';
import { NewBookingPage } from './new-booking.page';

describe('NewBookingPage with a staff account (FE-13)', () => {
  it('explains that bookings are made from a member account and shows no form', async () => {
    TestBed.configureTestingModule({
      imports: [NewBookingPage],
      providers: testProviders(fakeAuth({ roles: ['TenantAdmin'], member: null })),
    });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(NewBookingPage);
    await settle(fixture, ctrl, catalogReplies([space]));
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="needs-member"]')).not.toBeNull();
    expect(el.querySelector('form')).toBeNull();
  });
});
