import {provideHttpClient,withInterceptors} from '@angular/common/http';
import {ApplicationConfig,provideBrowserGlobalErrorListeners} from '@angular/core';
import {provideRouter} from '@angular/router';
import {routes} from './app.routes';
import {portalInterceptor} from './session';

export const appConfig:ApplicationConfig={
 providers:[provideBrowserGlobalErrorListeners(),provideHttpClient(withInterceptors([portalInterceptor])),provideRouter(routes)]
};
