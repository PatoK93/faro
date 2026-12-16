import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { settle, tick } from '../../testing/settle';
import { testProviders } from '../../testing/test-providers';
import { AssistantPage } from './assistant.page';

describe('AssistantPage (FE-23, FE-24)', () => {
  let ctrl: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [AssistantPage], providers: testProviders() });
    ctrl = TestBed.inject(HttpTestingController);
  });

  async function ask(
    fixture: ReturnType<typeof TestBed.createComponent<AssistantPage>>,
    text: string,
    reply: unknown,
  ): Promise<HTMLElement> {
    const el = fixture.nativeElement as HTMLElement;
    const box = el.querySelector<HTMLTextAreaElement>('textarea')!;
    box.value = text;
    box.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    el.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await settle(fixture, ctrl, { 'POST /assistant/ask': reply });
    return el;
  }

  it('shows the answer with its sources', async () => {
    const fixture = TestBed.createComponent(AssistantPage);
    fixture.detectChanges();
    const el = await ask(fixture, '¿Cuánto reembolsan?', {
      answer: 'Se reembolsa el 100% con más de 24 horas.',
      grounded: true,
      citations: [{ source: 'politica-cancelacion', snippet: 'Cancelación de reservas…' }],
    });
    expect(el.querySelector('[data-testid=answer]')!.textContent).toContain('100%');
    expect(el.querySelector('[data-testid=citation]')!.textContent).toContain(
      'politica-cancelacion',
    );
    expect(el.querySelector('[data-testid=no-evidence]')).toBeNull();
  });

  it('says there is no evidence instead of inventing, and shows no sources', async () => {
    const fixture = TestBed.createComponent(AssistantPage);
    fixture.detectChanges();
    const el = await ask(fixture, '¿Capital de Francia?', {
      answer: 'No lo sé.',
      grounded: false,
      citations: [],
    });
    expect(el.querySelector('[data-testid=no-evidence]')).not.toBeNull();
    expect(el.querySelector('[data-testid=citation]')).toBeNull();
  });

  it('explains an unavailable provider in plain language', async () => {
    const fixture = TestBed.createComponent(AssistantPage);
    fixture.detectChanges();
    const el = await ask(fixture, 'hola', {
      status: 503,
      body: { type: 'urn:faro:problem:assistant-unavailable', title: 'Assistant unavailable' },
    });
    expect(el.querySelector('[data-testid=assistant-error]')!.textContent).toContain(
      'no está disponible por ahora',
    );
  });

  it('does not call the API with an empty or over-long question', async () => {
    const fixture = TestBed.createComponent(AssistantPage);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const box = el.querySelector<HTMLTextAreaElement>('textarea')!;
    box.value = 'a'.repeat(501);
    box.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    el.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    await tick();
    ctrl.expectNone((r) => r.urlWithParams.includes('/assistant/ask'));
    expect(el.textContent).toContain('hasta 500 caracteres');
  });

  it('keeps the conversation only in memory (nothing in web storage)', async () => {
    sessionStorage.clear();
    localStorage.clear();
    const fixture = TestBed.createComponent(AssistantPage);
    fixture.detectChanges();
    await ask(fixture, 'una pregunta privada', { answer: 'ok', grounded: true, citations: [] });
    const all = JSON.stringify({ ...sessionStorage }) + JSON.stringify({ ...localStorage });
    expect(all).not.toContain('una pregunta privada');
  });

  describe('booking mode (FE-25, FE-26)', () => {
    const proposal = {
      threadId: 't1',
      status: 'awaitingApproval',
      answer: 'Te propongo Sala Aurora. ¿Aprobás la reserva?',
      proposal: {
        spaceId: 's1',
        spaceName: 'Sala Aurora',
        start: '2026-12-08T12:00:00+00:00',
        end: '2026-12-08T13:00:00+00:00',
        timeZone: 'America/Argentina/Buenos_Aires',
        attendees: 4,
        adjusted: true,
      },
      citations: [],
    };

    async function askAgent(
      fixture: ReturnType<typeof TestBed.createComponent<AssistantPage>>,
      reply: unknown,
    ): Promise<HTMLElement> {
      const el = fixture.nativeElement as HTMLElement;
      el.querySelector<HTMLInputElement>('input[value=agent]')!.click();
      fixture.detectChanges();
      const box = el.querySelector<HTMLTextAreaElement>('textarea')!;
      box.value = 'Reservá una sala para 4 mañana a las 9';
      box.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      el.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
      await settle(fixture, ctrl, { 'POST /assistant/agent$': reply });
      return el;
    }

    function click(el: HTMLElement, label: string): void {
      [...el.querySelectorAll('button')].find((b) => b.textContent!.trim() === label)!.click();
    }

    it('shows the proposal and books nothing until the person approves', async () => {
      const fixture = TestBed.createComponent(AssistantPage);
      fixture.detectChanges();
      const el = await askAgent(fixture, proposal);
      expect(el.querySelector('[data-testid=proposal-space]')!.textContent).toContain(
        'Sala Aurora',
      );
      expect(el.querySelector('[data-testid=proposal-when]')!.textContent).toContain('09:00');
      expect(el.querySelector('[data-testid=proposal-adjusted]')).not.toBeNull();
      ctrl.expectNone((r) => r.urlWithParams.includes('/decision'));
    });

    it('approving sends the decision, shows the result and moves the focus to it', async () => {
      const fixture = TestBed.createComponent(AssistantPage);
      document.body.appendChild(fixture.nativeElement);
      fixture.detectChanges();
      const el = await askAgent(fixture, proposal);
      click(el, 'Aprobar');
      await settle(fixture, ctrl, {
        'POST /decision': {
          threadId: 't1',
          status: 'completed',
          answer: 'Reserva creada en Sala Aurora.',
          booking: { bookingId: 'b1', status: 'Pending', start: 'x', end: 'y' },
          citations: [],
        },
      });
      await tick();
      expect(el.querySelector('[data-testid=proposal]')).toBeNull();
      expect(el.querySelector('[data-testid=answer]')!.textContent).toContain('Reserva creada');
      expect(document.activeElement).toBe(el.querySelector('[data-testid=answer]'));
      fixture.nativeElement.remove();
    });

    it('rejecting says nothing was created', async () => {
      const fixture = TestBed.createComponent(AssistantPage);
      fixture.detectChanges();
      const el = await askAgent(fixture, proposal);
      click(el, 'Rechazar');
      await settle(fixture, ctrl, {
        'POST /decision': {
          threadId: 't1',
          status: 'completed',
          answer: 'Listo: no se creó ninguna reserva.',
          citations: [],
        },
      });
      expect(el.querySelector('[data-testid=answer]')!.textContent).toContain('no se creó');
      expect(el.querySelector('[data-testid=proposal]')).toBeNull();
    });

    it('explains an expired proposal in plain language', async () => {
      const fixture = TestBed.createComponent(AssistantPage);
      fixture.detectChanges();
      const el = await askAgent(fixture, proposal);
      click(el, 'Aprobar');
      await settle(fixture, ctrl, {
        'POST /decision': { status: 404, body: { title: 'Not found', status: 404 } },
      });
      expect(el.querySelector('[data-testid=assistant-error]')!.textContent).toContain('venció');
      expect(el.querySelector('[data-testid=proposal]')).toBeNull();
    });
  });
});
