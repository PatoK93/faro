import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router';
import { App } from './App';
import { ApiProvider } from './core/api-context';
import { AuthProvider } from './core/auth';
import { environment, loadRuntimeConfig } from './core/env';
import './styles.css';

// /config.json is applied before the first render (FE-19). / /config.json se aplica antes del primer render (FE-19).
await loadRuntimeConfig();

// Browser telemetry is loaded only when an OTLP endpoint is configured: with it off, not a byte of the SDK is downloaded (FE-21, NFR-56).
// La telemetría se carga solo si hay endpoint OTLP: apagada, no se descarga ni un byte del SDK (FE-21, NFR-56).
if (environment.telemetry.otlpEndpoint) {
  const { startTelemetry } = await import('./core/telemetry');
  startTelemetry({ otlpEndpoint: environment.telemetry.otlpEndpoint, apiBaseUrl: environment.apiBaseUrl, version: environment.version });
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <AuthProvider>
      <BrowserRouter>
        <ApiProvider>
          <App />
        </ApiProvider>
      </BrowserRouter>
    </AuthProvider>
  </StrictMode>,
);
