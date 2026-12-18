import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router';
import { App } from './App';
import { ApiProvider } from './core/api-context';
import { AuthProvider } from './core/auth';
import { loadRuntimeConfig } from './core/env';
import './styles.css';

// /config.json is applied before the first render (FE-19). / /config.json se aplica antes del primer render (FE-19).
await loadRuntimeConfig();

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
