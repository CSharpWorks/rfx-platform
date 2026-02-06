import { inject }            from '@angular/core';
import { CanActivateFn, Router, ActivatedRouteSnapshot } from '@angular/router';
import { AuthService }        from '../services/auth.service';

// ── AUTH GUARD ────────────────────────────────────────────────────────────────
export const authGuard: CanActivateFn = (route, state) => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) return true;

  router.navigate(['/login'], { queryParams: { returnUrl: state.url } });
  return false;
};

// ── BUYER GUARD ───────────────────────────────────────────────────────────────
export const buyerGuard: CanActivateFn = () => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  if (auth.isBuyer()) return true;
  router.navigate(['/dashboard']);
  return false;
};

// ── SUPPLIER GUARD ────────────────────────────────────────────────────────────
export const supplierGuard: CanActivateFn = () => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  if (auth.isSupplier()) return true;
  router.navigate(['/dashboard']);
  return false;
};

// ── TENANT ADMIN GUARD ────────────────────────────────────────────────────────
export const tenantAdminGuard: CanActivateFn = () => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  if (auth.isTenantAdmin() || auth.isAdmin()) return true;
  router.navigate(['/dashboard']);
  return false;
};
