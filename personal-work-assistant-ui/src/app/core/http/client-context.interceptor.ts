import { HttpInterceptorFn } from '@angular/common/http';

const timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone;

/** Tells the API which time zone defines "today" (storage stays UTC). */
export const clientContextInterceptor: HttpInterceptorFn = (req, next) =>
  req.url.startsWith('/api') && timeZone ? next(req.clone({ setHeaders: { 'X-Time-Zone': timeZone } })) : next(req);
