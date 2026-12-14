import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { loadRuntimeConfig } from './app/core/runtime-config';
import { environment } from './environments/environment';

// One image for every environment: the settings come from /config.json at start (FE-19). / Una imagen para todos los entornos: la config sale de /config.json al iniciar (FE-19).
loadRuntimeConfig()
  .then(async () => {
    // Browser telemetry is loaded only when an OTLP endpoint is configured: with it off, not a byte of the SDK is downloaded (FE-21, NFR-56).
    // La telemetría del navegador se carga solo si hay endpoint OTLP: apagada, no se descarga ni un byte del SDK (FE-21, NFR-56).
    if (environment.telemetry.otlpEndpoint) {
      const { startTelemetry } = await import('./app/core/telemetry');
      startTelemetry({ otlpEndpoint: environment.telemetry.otlpEndpoint, apiBaseUrl: environment.apiBaseUrl, version: environment.version });
    }
    return bootstrapApplication(App, appConfig);
  })
  .catch((err) => console.error(err));
