import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { asBlob, catalogReplies, settle, tick } from '../../testing/settle';
import { space, testProviders } from '../../testing/test-providers';
import { SpacesPage } from './spaces.page';

describe('SpacesPage (UC-20)', () => {
  let ctrl: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [SpacesPage], providers: testProviders() });
    ctrl = TestBed.inject(HttpTestingController);
  });

  it('lists the spaces with price and a link to their availability', async () => {
    const fixture = TestBed.createComponent(SpacesPage);
    await settle(fixture, ctrl, catalogReplies([space]));
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelectorAll('[data-testid="space-card"]').length).toBe(1);
    expect(el.textContent).toContain('Room A');
    expect(el.textContent).toContain('Sala de reuniones');
    expect(el.querySelector('a')?.getAttribute('href')).toContain('spaceId=s1');
  });

  it('sends the type and minimum capacity filters to the API', async () => {
    const fixture = TestBed.createComponent(SpacesPage);
    await settle(fixture, ctrl, catalogReplies([space]));
    const el = fixture.nativeElement as HTMLElement;

    const select = el.querySelector('select') as HTMLSelectElement;
    select.value = 'MeetingRoom';
    select.dispatchEvent(new Event('input'));
    const capacity = el.querySelector('input[type=number]') as HTMLInputElement;
    capacity.value = '4';
    capacity.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await tick();

    const urls = ctrl
      .match((r) => r.url.endsWith('/spaces') || r.urlWithParams.includes('/spaces?'))
      .map((r) => r.request.urlWithParams);
    expect(urls.some((u) => u.includes('type=MeetingRoom') && u.includes('minCapacity=4'))).toBe(
      true,
    );
  });

  it('shows the Problem Details when the API fails', async () => {
    const fixture = TestBed.createComponent(SpacesPage);
    await settle(fixture, ctrl, {
      'GET /spaces': {
        status: 400,
        body: { title: 'Bad request', detail: 'pageSize out of range' },
      },
    });
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[data-testid="problem-alert"]')
        ?.textContent,
    ).toContain('pageSize out of range');
  });
});
