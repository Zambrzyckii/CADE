import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withInMemoryScrolling, withViewTransitions } from '@angular/router';

import { routes } from './app.routes';

// The visitor asked the system for less motion.
const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
if (calm) {
  document.documentElement.classList.add('still');
}

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withInMemoryScrolling({ scrollPositionRestoration: 'top' }),
      withViewTransitions({
        skipInitialTransition: true,
        onViewTransitionCreated: ({ transition }) => {
          if (calm) {
            transition.skipTransition();
          }
        },
      }),
    ),
  ],
};
