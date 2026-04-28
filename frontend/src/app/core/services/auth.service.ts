import { Injectable, signal, computed, inject } from '@angular/core';
import { HttpClient }                            from '@angular/common/http';
import { Router }                                from '@angular/router';
import { Observable, tap, catchError, of, map } from 'rxjs';
import { environment }                            from '../../../environments/environment';

export interface User {
  id:               string;
  email:            string;
  fullName:         string | null;
  role:             string;
  tenantId:         string | null;
  supplierId:       string | null;
  tenantName:       string | null;
  companyName:      string | null;
  subscriptionTier: string | null;
}

export interface AuthResponse {
  success: boolean;
  data: {
    accessToken: string;
    user: User;
  } | null;
  error: string | null;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http   = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly base   = environment.apiUrl;

  // ── STATE (Angular 21 Signals) ─────────────────────────────────────────────
  private readonly _user         = signal<User | null>(this.loadStoredUser());
  private readonly _accessToken  = signal<string | null>(this.loadStoredToken());
  private readonly _loading      = signal(false);

  // Public read-only
  readonly user         = this._user.asReadonly();
  readonly accessToken  = this._accessToken.asReadonly();
  readonly loading      = this._loading.asReadonly();

  // Derived state
  readonly isAuthenticated = computed(() => this._user() !== null);
  readonly isBuyer         = computed(() =>
    ['tenant_admin', 'buyer_user', 'evaluator'].includes(this._user()?.role ?? ''));
  readonly isSupplier      = computed(() =>
    ['supplier', 'free_account'].includes(this._user()?.role ?? ''));
  readonly isAdmin         = computed(() => this._user()?.role === 'rfx_admin');
  readonly isTenantAdmin   = computed(() => this._user()?.role === 'tenant_admin');
  readonly isPaidSupplier  = computed(() =>
    ['regional', 'national'].includes(this._user()?.subscriptionTier ?? ''));

  // ── LOGIN ─────────────────────────────────────────────────────────────────
  login(email: string, password: string): Observable<AuthResponse> {
    this._loading.set(true);
    return this.http.post<AuthResponse>(`${this.base}/auth/login`, { email, password })
      .pipe(
        tap(res => {
          if (res.success && res.data) {
            this.setSession(res.data.accessToken, res.data.user);
          }
          this._loading.set(false);
        }),
        catchError(err => {
          this._loading.set(false);
          return of({ success: false, data: null, error: err.error?.error ?? 'Login failed.' });
        })
      );
  }

  // ── REGISTER ──────────────────────────────────────────────────────────────
  register(payload: {
    email: string; password: string; fullName: string; companyName: string;
  }): Observable<AuthResponse> {
    this._loading.set(true);
    return this.http.post<AuthResponse>(`${this.base}/auth/register/supplier`, payload)
      .pipe(
        tap(res => {
          if (res.success && res.data) {
            this.setSession(res.data.accessToken, res.data.user);
          }
          this._loading.set(false);
        }),
        catchError(err => {
          this._loading.set(false);
          return of({ success: false, data: null, error: err.error?.error ?? 'Registration failed.' });
        })
      );
  }

  // ── REGISTER ENTERPRISE (TENANT/BUYER) ────────────────────────────────────
  registerEnterprise(payload: {
    email: string; password: string; fullName: string; companyName: string;
  }): Observable<AuthResponse> {
    this._loading.set(true);
    return this.http.post<AuthResponse>(`${this.base}/auth/register/tenant`, payload)
      .pipe(
        tap(res => {
          if (res.success && res.data) {
            this.setSession(res.data.accessToken, res.data.user);
          }
          this._loading.set(false);
        }),
        catchError(err => {
          this._loading.set(false);
          return of({ success: false, data: null, error: err.error?.error ?? 'Registration failed.' });
        })
      );
  }

  // ── REFRESH ───────────────────────────────────────────────────────────────
  refresh(): Observable<boolean> {
    return this.http.post<AuthResponse>(
        `${this.base}/auth/refresh`, {}, { withCredentials: true })
      .pipe(
        map(res => {
          if (res.success && res.data) {
            this.setSession(res.data.accessToken, res.data.user);
            return true;
          }
          this.clearSession();
          return false;
        }),
        catchError(() => {
          this.clearSession();
          return of(false);
        })
      );
  }

  // ── LOGOUT ────────────────────────────────────────────────────────────────
  logout(): void {
    // Local session teardown below doesn't wait on this — if the access token
    // already expired, the server call 401s, which is expected and harmless.
    this.http.post(`${this.base}/auth/logout`, {}, { withCredentials: true })
      .subscribe({ error: () => {} });
    this.clearSession();
    this.router.navigate(['/login']);
  }

  // ── SESSION MANAGEMENT ────────────────────────────────────────────────────
  private setSession(token: string, user: User): void {
    this._accessToken.set(token);
    this._user.set(user);
    // localStorage persists across tab close — enterprise UX requirement.
    // Security: access tokens are short-lived (15 min); refresh tokens are
    // HttpOnly cookies so they are not accessible from JS regardless.
    localStorage.setItem('access_token', token);
    localStorage.setItem('user', JSON.stringify(user));
  }

  clearSession(): void {
    this._accessToken.set(null);
    this._user.set(null);
    localStorage.removeItem('access_token');
    localStorage.removeItem('user');
  }

  private loadStoredToken(): string | null {
    return localStorage.getItem('access_token');
  }

  private loadStoredUser(): User | null {
    try {
      const raw = localStorage.getItem('user');
      return raw ? JSON.parse(raw) : null;
    } catch {
      localStorage.removeItem('user');
      return null;
    }
  }
}
