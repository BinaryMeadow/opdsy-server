import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { initialiseI18n } from './i18n';
import { applyAppearance } from './store/appearance';
import { usePreferences } from './store/preferences';
import './styles/tokens.css';
import './styles/global.css';

async function start(): Promise<void> {
  const preferences = usePreferences.getState();
  applyAppearance(preferences.accent);
  await initialiseI18n(preferences.locale).catch(() => undefined);
  const container = document.getElementById('root');
  if (container === null) {
    return;
  }
  createRoot(container).render(
    <StrictMode>
      <App />
    </StrictMode>,
  );
}

void start();
