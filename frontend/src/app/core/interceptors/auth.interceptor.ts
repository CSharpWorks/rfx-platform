import { HttpInterceptorFn, HttpRequest, HttpHandlerFn, HttpErrorResponse }
  from '@angular/common/http';
import { inject }       from '@angular/core';
import { Router }       from '@angular/router';
import { catchError, switchMap, throwError }  from 'rxjs';
import { AuthService }  from '../services/auth.service';

// ── AUTH INTERCEPTOR: attach Bearer token ─────────────────────────────────────
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth  = inject(AuthService);
  const token = auth.accessToken();

  if (token && !req.url.includes('/auth/login') && !req.url.includes('/auth/register')) {
    req = req.clone({
      setHeaders: { Authorization: `Bearer ${token}` },
      withCredentials: true
    });
  }
  return next(req);
};

// ── ERROR INTERCEPTOR: handle 401, refresh token ──────────────────────────────
export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  return next(req).pipe(
    catchError((err: HttpErrorResponse) => {
      if (err.status === 401 && !req.url.includes('/auth/')) {
        // Attempt token refresh
        return auth.refresh().pipe(
          switchMap(ok => {
            if (!ok) {
              auth.clearSession();
              router.navigate(['/login']);
              return throwError(() => err);
            }
            // Retry original request with new token
            const retried = req.clone({
              setHeaders: { Authorization: `Bearer ${auth.accessToken()}` }
            });
            return next(retried);
          })
        );
      }
      return throwError(() => err);
    })
  );
};
