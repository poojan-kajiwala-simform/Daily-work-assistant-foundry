import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { ToastService } from '../services/toast.service';

/** Set on requests whose errors are handled by the caller (e.g. background polling). */
export const SILENT_ERRORS = new HttpContextToken<boolean>(() => false);

export function problemMessage(err: HttpErrorResponse): string {
  if (err.status === 0) return 'Cannot reach the server. Is the API running?';
  const body = err.error;
  if (body && typeof body === 'object') {
    if (body.errors && typeof body.errors === 'object') {
      const first = Object.values(body.errors as Record<string, string[]>)[0];
      if (first?.length) return first[0];
    }
    if (body.detail) return body.detail;
    if (body.title) return body.title;
  }
  return 'Something went wrong. Please try again.';
}

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toasts = inject(ToastService);
  return next(req).pipe(
    catchError((err: HttpErrorResponse) => {
      if (!req.context.get(SILENT_ERRORS)) toasts.error(problemMessage(err));
      return throwError(() => err);
    }),
  );
};
