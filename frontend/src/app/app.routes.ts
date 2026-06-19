import { Routes } from '@angular/router';
import { authGuard, buyerGuard, supplierGuard, tenantAdminGuard } from './core/guards/auth.guard';

// =============================================================================
// RFX — ANGULAR 21.2.x ROUTE CONFIGURATION
//
// Component file layout:
//   Auth + Shell     → features/auth/auth-components.ts
//   Buyer Dashboard  → features/dashboard/buyer-dashboard/buyer-dashboard.component.ts
//   RFX screens      → features/rfx/rfx-components.ts
//   All other screens→ features/all-components.ts
//
// All paths point to the EXACT file where the class is exported.
// Angular lazy-loading requires the import path to resolve to a file that
// re-exports the named component.
//
// The Shell (sidebar + topbar) is NOT gated behind authGuard at the parent
// level. Marketplace/opportunity-detail must stay reachable by anonymous
// visitors while sharing the exact same shell chrome authenticated users get
// everywhere else — previously marketplace was a top-level route outside the
// Shell, so navigating to it from the sidebar dropped the sidebar/topbar
// entirely. Every other child route below applies authGuard individually
// instead of relying on one guard at the Shell's parent route.
// =============================================================================

export const routes: Routes = [

  // ── PUBLIC ──────────────────────────────────────────────────────────────────
  { path: '', redirectTo: 'dashboard', pathMatch: 'full' },

  {
    path: 'login',
    loadComponent: () =>
      import('./features/auth/auth-components')
        .then(m => m.LoginComponent)
  },
  {
    path: 'register',
    loadComponent: () =>
      import('./features/auth/auth-components')
        .then(m => m.RegisterComponent)
  },
  {
    path: 'register/enterprise',
    loadComponent: () =>
      import('./features/auth/auth-components')
        .then(m => m.RegisterEnterpriseComponent)
  },

  // ── SHELL ─────────────────────────────────────────────────────────────────────
  {
    path: '',
    loadComponent: () =>
      import('./features/auth/auth-components')
        .then(m => m.ShellComponent),
    children: [

      // Public marketplace — visible to anonymous users (redacted for free).
      // Logged-in suppliers reach the same page via the sidebar "Bid Board" link,
      // so it must stay inside the Shell to keep the sidebar/topbar consistent.
      {
        path: 'marketplace',
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.BidBoardComponent)
      },
      {
        path: 'marketplace/:id',
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.OpportunityDetailComponent)
      },

      // Dashboard — role-aware (buyer vs supplier handled inside component)
      {
        path: 'dashboard',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/dashboard/buyer-dashboard/buyer-dashboard.component')
            .then(m => m.BuyerDashboardComponent)
      },

      // Onboarding — supplier only, post-registration profile setup
      {
        path: 'onboarding',
        loadComponent: () =>
          import('./features/auth/auth-components')
            .then(m => m.OnboardingComponent),
        canActivate: [authGuard, supplierGuard]
      },

      // ── BUYER ROUTES ────────────────────────────────────────────────────────
      {
        path: 'rfx',
        canActivate: [authGuard, buyerGuard],
        children: [
          {
            path: '',
            loadComponent: () =>
              import('./features/rfx/rfx-components')
                .then(m => m.RfxListComponent)
          },
          {
            path: 'new',
            loadComponent: () =>
              import('./features/rfx/rfx-components')
                .then(m => m.RfxWizardComponent)
          },
          {
            path: ':id/edit',
            loadComponent: () =>
              import('./features/rfx/rfx-components')
                .then(m => m.RfxWizardComponent)
          },
          {
            path: ':id',
            loadComponent: () =>
              import('./features/rfx/rfx-components')
                .then(m => m.RfxDetailComponent)
          },
          {
            path: ':id/submissions',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.RfxSubmissionsComponent)
          },
          {
            path: ':id/evaluation',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.RfxEvaluationComponent)
          },
          {
            path: ':id/qa',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.RfxQaComponent)
          },
          {
            path: ':id/award',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.RfxAwardComponent),
            canActivate: [tenantAdminGuard]
          },
        ]
      },

      {
        path: 'suppliers',
        canActivate: [authGuard, buyerGuard],
        children: [
          {
            path: '',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.SupplierDirectoryComponent)
          },
        ]
      },

      // ── SUPPLIER ROUTES ─────────────────────────────────────────────────────
      {
        path: 'bids',
        canActivate: [authGuard, supplierGuard],
        children: [
          {
            path: '',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.MyBidsComponent)
          },
          {
            path: ':id',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.BidEditorComponent)
          },
        ]
      },
      {
        path: 'watchlist',
        canActivate: [authGuard, supplierGuard],
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.WatchlistComponent)
      },
      {
        path: 'profile',
        canActivate: [authGuard, supplierGuard],
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.SupplierProfileComponent)
      },
      {
        path: 'subscription',
        canActivate: [authGuard, supplierGuard],
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.SubscriptionComponent)
      },

      // ── SHARED ROUTES ───────────────────────────────────────────────────────
      {
        path: 'analytics',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.AnalyticsDashboardComponent)
      },
      {
        path: 'notifications',
        canActivate: [authGuard],
        children: [
          {
            path: '',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.NotificationsComponent)
          },
          {
            path: 'preferences',
            loadComponent: () =>
              import('./features/all-components')
                .then(m => m.NotificationPreferencesComponent)
          },
        ]
      },
      {
        path: 'settings',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/all-components')
            .then(m => m.SettingsComponent)
      },
    ]
  },

  // ── CATCH-ALL ────────────────────────────────────────────────────────────────
  { path: '**', redirectTo: 'dashboard' }
];
