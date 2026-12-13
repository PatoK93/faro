import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { loadRuntimeConfig } from './app/core/runtime-config';

// One image for every environment: the settings come from /config.json at start (FE-19). / Una imagen para todos los entornos: la config sale de /config.json al iniciar (FE-19).
loadRuntimeConfig()
  .then(() => bootstrapApplication(App, appConfig))
  .catch((err) => console.error(err));
