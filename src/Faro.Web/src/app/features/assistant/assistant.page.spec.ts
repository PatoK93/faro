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
});
