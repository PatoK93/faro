import { trace } from '@opentelemetry/api';
import { InMemorySpanExporter, SimpleSpanProcessor } from '@opentelemetry/sdk-trace-web';
import { apiUrlPattern, otlpUrlPattern, recordError, startTelemetry } from './telemetry';
import { loadRuntimeConfig } from './runtime-config';
import { environment } from '../../environments/environment';

describe('browser telemetry (FE-21, FE-22, NFR-55)', () => {
  it('traceparent goes only to the API origin: not to another host, not to a look-alike host', () => {
    const api = apiUrlPattern('http://localhost:5080');
    expect(api.test('http://localhost:5080/api/v1/tenants')).toBe(true);
    expect(api.test('http://localhost:5080')).toBe(true);
    expect(api.test('http://localhost:5080.evil.test/api')).toBe(false);
    expect(api.test('http://localhost:8180/realms/faro')).toBe(false);
    expect(api.test('https://cdn.example.com/x.js')).toBe(false);
  });

  it('never traces its own exports', () => {
    expect(otlpUrlPattern('http://localhost:4318').test('http://localhost:4318/v1/traces')).toBe(true);
  });

  it('unhandled errors become a span with the error name and a truncated message, and nothing else', () => {
    const exporter = new InMemorySpanExporter();
    const stop = startTelemetry({ otlpEndpoint: 'http://localhost:4318', apiBaseUrl: 'http://localhost:5080', version: 't' }, [new SimpleSpanProcessor(exporter)]);
    try {
      expect(trace.getTracer('faro-web')).toBeDefined();
      recordError(new TypeError('x'.repeat(500)), 'window.error');
      window.dispatchEvent(new ErrorEvent('error', { error: new RangeError('boom'), message: 'boom' }));
      const spans = exporter.getFinishedSpans().filter((s) => s.name === 'frontend.error');
      expect(spans).toHaveLength(2);
      const ev = spans[0].events[0];
      expect(ev.attributes?.['exception.type']).toBe('TypeError');
      expect(String(ev.attributes?.['exception.message']).length).toBe(200);
      expect(Object.keys(spans[0].attributes)).toEqual(['faro.error.source']);
      expect(spans[1].events[0].attributes?.['exception.type']).toBe('RangeError');
    } finally {
      stop();
    }
  });

  it('is off by default and /config.json turns it on, only with a string', async () => {
    expect(environment.telemetry.otlpEndpoint).toBe('');
    const on = structuredClone(environment);
    await loadRuntimeConfig((() => Promise.resolve({ ok: true, json: () => Promise.resolve({ telemetry: { otlpEndpoint: 'http://localhost:4318' } }) } as Response)) as typeof fetch, on);
    expect(on.telemetry.otlpEndpoint).toBe('http://localhost:4318');
    const bad = structuredClone(environment);
    await loadRuntimeConfig((() => Promise.resolve({ ok: true, json: () => Promise.resolve({ telemetry: { otlpEndpoint: 42 } }) } as Response)) as typeof fetch, bad);
    expect(bad.telemetry.otlpEndpoint).toBe('');
  });
});
