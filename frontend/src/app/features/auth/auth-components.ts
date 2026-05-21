// ─────────────────────────────────────────────────────────────────────────────
// ANGULAR 21.2.x FEATURE COMPONENTS
// All components use Angular 21 patterns:
//   - Standalone components
//   - Signal-based state (signal(), computed(), effect())
//   - @if / @for control flow (Angular 17+ syntax)
//   - inject() for DI
//   - takeUntilDestroyed() for subscription cleanup
//   - Lazy-loaded via app.routes.ts
// ─────────────────────────────────────────────────────────────────────────────

// ─── LOGIN COMPONENT ─────────────────────────────────────────────────────────
// File: features/auth/login/login.component.ts
import {
  Component, inject, signal, computed, OnInit
} from '@angular/core';
import { CommonModule }                 from '@angular/common';
import { FormsModule }                  from '@angular/forms';
import { RouterModule, Router, ActivatedRoute } from '@angular/router';
import { AuthService }                  from '../../core/services/auth.service';
import { ApiService }                   from '../../core/services/api.service';


import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

@Component({
  selector:    'rfx-login',
  standalone:  true,
  imports:     [CommonModule, FormsModule, RouterModule],
  template: `
<div class="auth-page">
  <div class="auth-container">
    <div class="auth-logo">
      <div class="logo-mark">P</div>
      <span class="brand">Rfx</span>
      <span class="tagline">Enterprise Procurement Intelligence</span>
    </div>
    <div class="auth-card">
      <h2>Sign in to your account</h2>
      @if (error()) {
        <div class="alert alert-error">{{ error() }}</div>
      }
      <div class="form-group">
        <label class="form-label">Email address</label>
        <input class="form-input" type="email" [(ngModel)]="email" placeholder="you@company.com">
      </div>
      <div class="form-group">
        <label class="form-label">Password</label>
        <input class="form-input" type="password" [(ngModel)]="password"
               (keyup.enter)="login()">
        <a routerLink="/auth/password-reset" class="forgot-link">Forgot password?</a>
      </div>
      <button class="btn btn-primary btn-full btn-lg"
              (click)="login()"
              [disabled]="loading()">
        {{ loading() ? 'Signing in…' : 'Sign in' }}
      </button>
      <div class="auth-footer">
        New to Rfx?
        <a routerLink="/register">Create a free supplier account</a>
      </div>
    </div>
    <div class="auth-note">
      Are you a buyer?
      <a routerLink="/register/enterprise">Create an enterprise account →</a>
    </div>
  </div>
</div>`,
  styles: [`
    .auth-page{min-height:100vh;background:linear-gradient(135deg,#0a1628,#0d2041);
      display:flex;align-items:center;justify-content:center;padding:40px 20px;}
    .auth-container{width:440px;}
    .auth-logo{text-align:center;margin-bottom:32px;}
    .logo-mark{width:48px;height:48px;background:linear-gradient(135deg,#2066B2,#00C0FF);
      border-radius:12px;display:inline-flex;align-items:center;justify-content:center;
      font-size:24px;font-weight:900;color:#fff;margin-bottom:12px;}
    .brand{font-size:1.5rem;font-weight:700;color:#fff;display:block;}
    .tagline{font-size:.875rem;color:rgba(255,255,255,.5);display:block;margin-top:4px;}
    .auth-card{background:rgba(255,255,255,.97);border-radius:12px;
      box-shadow:0 16px 48px rgba(0,0,0,.3);padding:40px;}
    .auth-card h2{font-size:1.286rem;font-weight:700;color:#1A202C;margin-bottom:24px;}
    .form-group{display:flex;flex-direction:column;gap:6px;margin-bottom:16px;}
    .form-label{font-size:.786rem;font-weight:600;color:#718096;
      text-transform:uppercase;letter-spacing:.06em;}
    .form-input{height:42px;padding:0 12px;border:1.5px solid #CBD5E0;border-radius:6px;
      font-family:inherit;font-size:.929rem;color:#1A202C;}
    .form-input:focus{outline:none;border-color:#2066B2;
      box-shadow:0 0 0 3px rgba(32,102,178,.12);}
    .forgot-link{font-size:.857rem;color:#2066B2;text-decoration:none;
      display:block;text-align:right;margin-top:4px;}
    .btn{display:inline-flex;align-items:center;justify-content:center;
      height:40px;padding:0 18px;border-radius:6px;font-family:inherit;
      font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
    .btn-primary{background:#2066B2;color:#fff;}
    .btn-primary:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
    .btn-full{width:100%;}
    .btn-lg{height:48px;font-size:1rem;}
    .alert-error{background:#FDF0EE;color:#8B1A1A;border-radius:6px;
      padding:10px 14px;font-size:.875rem;margin-bottom:16px;}
    .auth-footer{text-align:center;margin-top:20px;font-size:.857rem;color:#4A5568;}
    .auth-footer a{color:#2066B2;text-decoration:none;}
    .auth-note{text-align:center;margin-top:14px;font-size:.786rem;
      color:rgba(255,255,255,.4);}
    .auth-note a{color:rgba(255,255,255,.6);text-decoration:none;}
  `]
})
export class LoginComponent {
  private auth   = inject(AuthService);
  private router = inject(Router);
  private route  = inject(ActivatedRoute);

  email    = '';
  password = '';
  error    = signal<string | null>(null);
  loading  = this.auth.loading;

  login() {
    if (!this.email || !this.password) {
      this.error.set('Please enter your email and password.');
      return;
    }
    this.error.set(null);
    this.auth.login(this.email, this.password).subscribe(res => {
      if (!res.success) {
        this.error.set(res.error ?? 'Login failed.');
        return;
      }
      const returnUrl = this.route.snapshot.queryParams['returnUrl'] ?? '/dashboard';
      this.router.navigateByUrl(returnUrl);
    });
  }
}

// ─── REGISTER ────────────────────────────────────────────────────────────────
@Component({
  selector:   'rfx-register',
  standalone: true,
  imports:    [CommonModule, FormsModule, RouterModule],
  template: `
<div class="auth-page">
  <div class="auth-container" style="width:560px">
    <div class="auth-logo">
      <div class="logo-mark">P</div>
      <span class="brand">Rfx</span>
      <span class="tagline">Start discovering enterprise opportunities today</span>
    </div>
    <div class="step-bar">
      @for (s of steps; track s.n) {
        <div class="step-item">
          <div class="step-dot"
               [class.active]="step() === s.n"
               [class.done]="step() > s.n">{{ step() > s.n ? '✓' : s.n }}</div>
          <span class="step-lbl" [class.active]="step() === s.n">{{ s.label }}</span>
          @if (!$last) { <div class="step-line" [class.done]="step() > s.n"></div> }
        </div>
      }
    </div>
    <div class="auth-card">
      @if (error()) { <div class="alert alert-error">{{ error() }}</div> }

      @if (step() === 1) {
        <h2>Create your account</h2>
        <div class="form-row">
          <div class="form-group">
            <label class="form-label">Company Name *</label>
            <input class="form-input" [(ngModel)]="form.companyName" placeholder="Carter Technology Solutions">
          </div>
          <div class="form-group">
            <label class="form-label">Your Full Name *</label>
            <input class="form-input" [(ngModel)]="form.fullName" placeholder="Renée Carter">
          </div>
        </div>
        <div class="form-group">
          <label class="form-label">Work Email *</label>
          <input class="form-input" type="email" [(ngModel)]="form.email" placeholder="you@company.com">
        </div>
        <div class="form-row">
          <div class="form-group">
            <label class="form-label">Password *</label>
            <input class="form-input" type="password" [(ngModel)]="form.password">
          </div>
          <div class="form-group">
            <label class="form-label">Confirm Password *</label>
            <input class="form-input" type="password" [(ngModel)]="form.confirmPassword">
          </div>
        </div>
        <div class="free-banner">
          <span>✓</span>
          <div>
            <strong>Free account — no credit card required</strong>
            <p>Browse opportunities, see match levels, and receive alerts immediately.</p>
          </div>
        </div>
        <label class="terms-check">
          <input type="checkbox" [(ngModel)]="form.termsAccepted"> I agree to the
          <a href="#">Terms of Service</a> and <a href="#">Privacy Policy</a>
        </label>
        <button class="btn btn-primary btn-full btn-lg"
                (click)="next()" style="margin-top:16px">
          Continue →
        </button>
      }

      @if (step() === 2) {
        <h2>Your capabilities</h2>
        <p style="color:#718096;font-size:.875rem;margin-bottom:20px">
          Add NAICS codes and service regions to power your opportunity matching.
        </p>
        <div class="form-group">
          <label class="form-label">NAICS Codes</label>
          <div style="display:flex;gap:8px;margin-bottom:8px">
            <input class="form-input" style="flex:1" [(ngModel)]="naicsInput"
                   placeholder="e.g. 541512" (keyup.enter)="addNaics()">
            <button class="btn btn-secondary" (click)="addNaics()">Add</button>
          </div>
          <div class="tags-row">
            @for (c of form.naicsCodes; track c) {
              <span class="tag">{{ c }} <button (click)="removeNaics(c)">×</button></span>
            }
          </div>
        </div>
        <div class="form-group">
          <label class="form-label">Service Regions</label>
          <div class="region-grid">
            @for (r of allRegions; track r.code) {
              <label class="region-check">
                <input type="checkbox"
                       [checked]="form.regions.includes(r.code)"
                       (change)="toggleRegion(r.code)">
                {{ r.name }}
              </label>
            }
          </div>
        </div>
        <div style="display:flex;gap:10px;margin-top:20px">
          <button class="btn btn-ghost" (click)="step.set(1)">← Back</button>
          <button class="btn btn-primary" style="flex:1" (click)="next()">Continue →</button>
        </div>
      }

      @if (step() === 3) {
        <h2>Confirm your account</h2>
        <div class="confirm-list">
          <div class="confirm-row"><span>Company</span><strong>{{ form.companyName }}</strong></div>
          <div class="confirm-row"><span>Name</span><strong>{{ form.fullName }}</strong></div>
          <div class="confirm-row"><span>Email</span><strong>{{ form.email }}</strong></div>
          <div class="confirm-row"><span>NAICS Codes</span>
            <strong>{{ form.naicsCodes.length || 'None' }}</strong></div>
          <div class="confirm-row"><span>Regions</span>
            <strong>{{ form.regions.length || 'None' }}</strong></div>
          <div class="confirm-row"><span>Plan</span><strong>Free Account</strong></div>
        </div>
        <div style="display:flex;gap:10px;margin-top:20px">
          <button class="btn btn-ghost" (click)="step.set(2)">← Back</button>
          <button class="btn btn-primary btn-lg" style="flex:1"
                  (click)="register()" [disabled]="loading()">
            {{ loading() ? 'Creating account…' : 'Create Free Account →' }}
          </button>
        </div>
      }

      <div class="auth-footer" style="margin-top:20px">
        Already have an account? <a routerLink="/login">Sign in</a>
      </div>
    </div>
  </div>
</div>`,
  styles: [`
    .auth-page{min-height:100vh;background:linear-gradient(135deg,#0a1628,#0d2041);
      display:flex;align-items:center;justify-content:center;padding:48px 20px;}
    .auth-container{width:100%;}
    .auth-logo{text-align:center;margin-bottom:24px;}
    .logo-mark{width:44px;height:44px;background:linear-gradient(135deg,#2066B2,#00C0FF);
      border-radius:11px;display:inline-flex;align-items:center;justify-content:center;
      font-size:22px;font-weight:900;color:#fff;margin-bottom:10px;}
    .brand{font-size:1.4rem;font-weight:700;color:#fff;display:block;}
    .tagline{font-size:.857rem;color:rgba(255,255,255,.5);display:block;margin-top:3px;}
    .step-bar{display:flex;align-items:center;margin-bottom:20px;}
    .step-item{display:flex;align-items:center;flex:1;}
    .step-dot{width:30px;height:30px;border-radius:50%;background:#E2E8F0;color:#718096;
      font-size:.786rem;font-weight:600;display:flex;align-items:center;justify-content:center;
      flex-shrink:0;}
    .step-dot.active{background:#2066B2;color:#fff;box-shadow:0 0 0 4px rgba(32,102,178,.15);}
    .step-dot.done{background:#1A6B3A;color:#fff;}
    .step-lbl{font-size:.75rem;color:rgba(255,255,255,.4);margin-left:6px;}
    .step-lbl.active{color:#fff;font-weight:600;}
    .step-line{flex:1;height:2px;background:#E2E8F0;margin:0 6px;}
    .step-line.done{background:#1A6B3A;}
    .auth-card{background:rgba(255,255,255,.97);border-radius:12px;
      box-shadow:0 16px 48px rgba(0,0,0,.3);padding:36px;}
    .auth-card h2{font-size:1.25rem;font-weight:700;color:#1A202C;margin-bottom:4px;}
    .form-group{display:flex;flex-direction:column;gap:5px;margin-bottom:14px;}
    .form-row{display:grid;grid-template-columns:1fr 1fr;gap:12px;}
    .form-label{font-size:.714rem;font-weight:600;color:#718096;
      text-transform:uppercase;letter-spacing:.06em;}
    .form-input{height:40px;padding:0 12px;border:1.5px solid #CBD5E0;border-radius:6px;
      font-family:inherit;font-size:.929rem;color:#1A202C;}
    .form-input:focus{outline:none;border-color:#2066B2;}
    .free-banner{display:flex;gap:12px;background:#EAF6ED;border-radius:8px;
      padding:14px;margin-bottom:14px;align-items:flex-start;}
    .free-banner span{color:#1A6B3A;font-size:1.1rem;flex-shrink:0;}
    .free-banner strong{display:block;font-size:.929rem;color:#1A202C;}
    .free-banner p{font-size:.857rem;color:#4A5568;margin-top:2px;}
    .terms-check{display:flex;align-items:flex-start;gap:8px;font-size:.857rem;
      color:#2D3748;cursor:pointer;}
    .terms-check a{color:#2066B2;text-decoration:none;}
    .tags-row{display:flex;flex-wrap:wrap;gap:6px;}
    .tag{background:#E8F0FA;color:#2066B2;border-radius:20px;padding:3px 10px;
      font-size:.857rem;display:inline-flex;align-items:center;gap:5px;}
    .tag button{background:none;border:none;cursor:pointer;color:#2066B2;font-size:14px;}
    .region-grid{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;
      border:1px solid #E2E8F0;border-radius:8px;padding:12px;max-height:160px;overflow-y:auto;}
    .region-check{display:flex;align-items:center;gap:6px;font-size:.857rem;cursor:pointer;}
    .region-check input{accent-color:#2066B2;}
    .confirm-list{border:1px solid #E2E8F0;border-radius:8px;overflow:hidden;}
    .confirm-row{display:flex;justify-content:space-between;align-items:center;
      padding:10px 14px;border-bottom:1px solid #F7F9FC;font-size:.875rem;}
    .confirm-row:last-child{border:none;}
    .confirm-row span{color:#718096;}
    .confirm-row strong{color:#1A202C;}
    .alert-error{background:#FDF0EE;color:#8B1A1A;border-radius:6px;
      padding:10px 14px;font-size:.875rem;margin-bottom:14px;}
    .btn{display:inline-flex;align-items:center;justify-content:center;
      height:40px;padding:0 16px;border-radius:6px;font-family:inherit;
      font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
    .btn-primary{background:#2066B2;color:#fff;}
    .btn-primary:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
    .btn-secondary{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
    .btn-ghost{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
    .btn-lg{height:48px;font-size:1rem;}
    .auth-footer{text-align:center;font-size:.857rem;color:#4A5568;}
    .auth-footer a{color:#2066B2;text-decoration:none;}
  `]
})
export class RegisterComponent {
  private auth   = inject(AuthService);
  private router = inject(Router);

  step    = signal(1);
  error   = signal<string | null>(null);
  loading = this.auth.loading;

  naicsInput = '';
  form = {
    email: '', password: '', confirmPassword: '', fullName: '', companyName: '',
    naicsCodes: [] as string[], regions: [] as string[], termsAccepted: false
  };

  steps = [
    { n: 1, label: 'Account' },
    { n: 2, label: 'Profile' },
    { n: 3, label: 'Confirm' }
  ];

  allRegions = [
    { code: 'IL', name: 'Illinois' }, { code: 'OH', name: 'Ohio' },
    { code: 'IN', name: 'Indiana' }, { code: 'MI', name: 'Michigan' },
    { code: 'WI', name: 'Wisconsin' }, { code: 'MN', name: 'Minnesota' },
    { code: 'TX', name: 'Texas' }, { code: 'CA', name: 'California' },
    { code: 'NY', name: 'New York' }, { code: 'FL', name: 'Florida' },
    { code: 'GA', name: 'Georgia' }, { code: 'PA', name: 'Pennsylvania' },
    { code: 'VA', name: 'Virginia' }, { code: 'NC', name: 'North Carolina' },
    { code: 'WA', name: 'Washington' }, { code: 'CO', name: 'Colorado' },
    { code: 'NATIONAL', name: 'National' }
  ];

  next() {
    this.error.set(null);
    if (this.step() === 1) {
      if (!this.form.email || !this.form.password || !this.form.fullName || !this.form.companyName)
        return this.error.set('All fields are required.');
      if (this.form.password !== this.form.confirmPassword)
        return this.error.set('Passwords do not match.');
      if (this.form.password.length < 8)
        return this.error.set('Password must be at least 8 characters.');
      if (!this.form.termsAccepted)
        return this.error.set('You must accept the terms to continue.');
    }
    this.step.update(s => s + 1);
  }

  addNaics() {
    const code = this.naicsInput.trim();
    if (code && !this.form.naicsCodes.includes(code))
      this.form.naicsCodes = [...this.form.naicsCodes, code];
    this.naicsInput = '';
  }

  removeNaics(code: string) {
    this.form.naicsCodes = this.form.naicsCodes.filter(c => c !== code);
  }

  toggleRegion(code: string) {
    this.form.regions = this.form.regions.includes(code)
      ? this.form.regions.filter(r => r !== code)
      : [...this.form.regions, code];
  }

  register() {
    this.error.set(null);
    this.auth.register({
      email:       this.form.email,
      password:    this.form.password,
      fullName:    this.form.fullName,
      companyName: this.form.companyName
    }).subscribe(res => {
      if (!res.success) return this.error.set(res.error ?? 'Registration failed.');

      // Save NAICS codes and regions collected in step 2 before navigating.
      // These are silently dropped if not saved here — user would lose their
      // capability profile selections from the registration wizard.
      const hasCapabilities = this.form.naicsCodes.length > 0 || this.form.regions.length > 0;
      if (hasCapabilities) {
        // Inject ApiService to save capabilities immediately after registration
        const api = inject(ApiService);
        api.put('/supplier/profile', {
          naicsCodes: this.form.naicsCodes,
          regions:    this.form.regions
        }).subscribe(); // Fire-and-forget — OnboardingComponent will load and merge
      }

      this.router.navigate(['/onboarding']);
    });
  }
}

// ─── REGISTER ENTERPRISE (BUYER/TENANT) ──────────────────────────────────────
// Self-serve signup for enterprise buyers — creates a real tenant_admin account
// and logs the user straight in. No "contact sales" step, no manual approval.
@Component({
  selector:   'rfx-register-enterprise',
  standalone: true,
  imports:    [CommonModule, FormsModule, RouterModule],
  template: `
<div class="auth-page">
  <div class="auth-container">
    <div class="auth-logo">
      <div class="logo-mark">P</div>
      <span class="brand">Rfx</span>
      <span class="tagline">Enterprise Procurement Intelligence</span>
    </div>
    <div class="auth-card">
      <h2>Create your enterprise account</h2>
      @if (error()) {
        <div class="alert alert-error">{{ error() }}</div>
      }
      <div class="form-group">
        <label class="form-label">Organization Name *</label>
        <input class="form-input" [(ngModel)]="form.companyName" placeholder="Acme Corporation">
      </div>
      <div class="form-group">
        <label class="form-label">Your Full Name *</label>
        <input class="form-input" [(ngModel)]="form.fullName" placeholder="Jordan Lee">
      </div>
      <div class="form-group">
        <label class="form-label">Work Email *</label>
        <input class="form-input" type="email" [(ngModel)]="form.email" placeholder="you@company.com">
      </div>
      <div class="form-group">
        <label class="form-label">Password *</label>
        <input class="form-input" type="password" [(ngModel)]="form.password">
      </div>
      <div class="form-group">
        <label class="form-label">Confirm Password *</label>
        <input class="form-input" type="password" [(ngModel)]="form.confirmPassword"
               (keyup.enter)="register()">
      </div>
      <label class="terms-check">
        <input type="checkbox" [(ngModel)]="form.termsAccepted"> I agree to the
        <a href="#">Terms of Service</a> and <a href="#">Privacy Policy</a>
      </label>
      <button class="btn btn-primary btn-full btn-lg"
              (click)="register()" [disabled]="loading()" style="margin-top:16px">
        {{ loading() ? 'Creating account…' : 'Create Enterprise Account →' }}
      </button>
      <div class="auth-footer">
        Already have an account? <a routerLink="/login">Sign in</a>
      </div>
    </div>
  </div>
</div>`,
  styles: [`
    .auth-page{min-height:100vh;background:linear-gradient(135deg,#0a1628,#0d2041);
      display:flex;align-items:center;justify-content:center;padding:40px 20px;}
    .auth-container{width:440px;}
    .auth-logo{text-align:center;margin-bottom:32px;}
    .logo-mark{width:48px;height:48px;background:linear-gradient(135deg,#2066B2,#00C0FF);
      border-radius:12px;display:inline-flex;align-items:center;justify-content:center;
      font-size:24px;font-weight:900;color:#fff;margin-bottom:12px;}
    .brand{font-size:1.5rem;font-weight:700;color:#fff;display:block;}
    .tagline{font-size:.875rem;color:rgba(255,255,255,.5);display:block;margin-top:4px;}
    .auth-card{background:rgba(255,255,255,.97);border-radius:12px;
      box-shadow:0 16px 48px rgba(0,0,0,.3);padding:40px;}
    .auth-card h2{font-size:1.286rem;font-weight:700;color:#1A202C;margin-bottom:24px;}
    .form-group{display:flex;flex-direction:column;gap:6px;margin-bottom:16px;}
    .form-label{font-size:.786rem;font-weight:600;color:#718096;
      text-transform:uppercase;letter-spacing:.06em;}
    .form-input{height:42px;padding:0 12px;border:1.5px solid #CBD5E0;border-radius:6px;
      font-family:inherit;font-size:.929rem;color:#1A202C;}
    .form-input:focus{outline:none;border-color:#2066B2;
      box-shadow:0 0 0 3px rgba(32,102,178,.12);}
    .terms-check{display:flex;align-items:flex-start;gap:8px;font-size:.857rem;
      color:#2D3748;cursor:pointer;margin-bottom:4px;}
    .terms-check a{color:#2066B2;text-decoration:none;}
    .btn{display:inline-flex;align-items:center;justify-content:center;
      height:40px;padding:0 18px;border-radius:6px;font-family:inherit;
      font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
    .btn-primary{background:#2066B2;color:#fff;}
    .btn-primary:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
    .btn-full{width:100%;}
    .btn-lg{height:48px;font-size:1rem;}
    .alert-error{background:#FDF0EE;color:#8B1A1A;border-radius:6px;
      padding:10px 14px;font-size:.875rem;margin-bottom:16px;}
    .auth-footer{text-align:center;margin-top:20px;font-size:.857rem;color:#4A5568;}
    .auth-footer a{color:#2066B2;text-decoration:none;}
  `]
})
export class RegisterEnterpriseComponent {
  private auth   = inject(AuthService);
  private router = inject(Router);

  error   = signal<string | null>(null);
  loading = this.auth.loading;

  form = {
    email: '', password: '', confirmPassword: '', fullName: '', companyName: '',
    termsAccepted: false
  };

  register() {
    this.error.set(null);
    if (!this.form.email || !this.form.password || !this.form.fullName || !this.form.companyName)
      return this.error.set('All fields are required.');
    if (this.form.password !== this.form.confirmPassword)
      return this.error.set('Passwords do not match.');
    if (this.form.password.length < 8)
      return this.error.set('Password must be at least 8 characters.');
    if (!this.form.termsAccepted)
      return this.error.set('You must accept the terms to continue.');

    this.auth.registerEnterprise({
      email:       this.form.email,
      password:    this.form.password,
      fullName:    this.form.fullName,
      companyName: this.form.companyName
    }).subscribe(res => {
      if (!res.success) return this.error.set(res.error ?? 'Registration failed.');
      this.router.navigate(['/dashboard']);
    });
  }
}

// ─── ONBOARDING COMPONENT ────────────────────────────────────────────────────
@Component({
  selector:   'rfx-onboarding',
  standalone: true,
  imports:    [CommonModule, FormsModule, RouterModule],
  template:   `<div class="ob-wrap"><p>Onboarding wizard — Step {{ step() }} of 5</p></div>`,
  styles:     [`.ob-wrap{padding:32px;font-family:inherit;}`]
})
export class OnboardingComponent implements OnInit {
  private readonly api    = inject(ApiService);
  private readonly router = inject(Router);

  step        = signal(1);
  loading     = signal(false);
  form        = signal({
    companyName:       '',
    description:       '',
    website:           '',
    yearFounded:       null as number | null,
    companySize:       '',
    naicsCodes:        [] as string[],
    regions:           [] as string[],
  });

  ngOnInit(): void {
    // Load existing profile if partially saved
    this.api.getData<any>('/supplier/profile')
      .subscribe({ next: p => { if (p) this.form.set({ ...this.form(), ...p }); } });
  }

  next(): void {
    if (this.step() < 5) this.step.set(this.step() + 1);
  }

  prev(): void {
    if (this.step() > 1) this.step.set(this.step() - 1);
  }

  save(): void {
    this.loading.set(true);
    this.api.put<any>('/supplier/profile', this.form())
      .subscribe({
        next: () => {
          if (this.step() < 5) {
            this.next();
          } else {
            this.router.navigate(['/dashboard']);
          }
          this.loading.set(false);
        },
        error: () => this.loading.set(false)
      });
  }
}

// ─── SHELL COMPONENT ─────────────────────────────────────────────────────────
@Component({
  selector:   'rfx-shell',
  standalone: true,
  imports:    [CommonModule, RouterModule],
  template: `
<div class="shell">
  <nav class="sidebar">
    <div class="sb-header">
      <div class="logo">
        <div class="logo-mark">P</div>
        <span class="logo-text">Rfx</span>
      </div>
    </div>
    <ul class="nav-list">
      @for (item of navItems(); track item.route) {
        <li>
          <a class="nav-link"
             [routerLink]="item.route"
             routerLinkActive="active">
            <span class="nav-icon material-icons">{{ item.icon }}</span>
            <span>{{ item.label }}</span>
            @if (item.badge) {
              <span class="nav-badge">{{ item.badge }}</span>
            }
          </a>
        </li>
      }
    </ul>
    <div class="sb-footer">
      <div class="avatar">{{ userInitials() }}</div>
      <div>
        <div class="user-name">{{ auth.user()?.fullName || auth.user()?.email }}</div>
        <div class="user-role">{{ roleLabel() }}</div>
      </div>
    </div>
  </nav>
  <div class="main">
    <div class="topbar">
      <div class="topbar-spacer"></div>
      <button class="icon-btn" title="Notifications">
        <span class="material-icons">notifications</span>
      </button>
      <div class="avatar sm" (click)="confirmLogout()">{{ userInitials() }}</div>
    </div>
    <div class="content">
      <router-outlet />
    </div>
  </div>
</div>`,
  styles: [`
    .shell{display:flex;min-height:100vh;background:#F7F9FC;}
    .sidebar{width:240px;background:#0F1923;display:flex;flex-direction:column;flex-shrink:0;
      position:sticky;top:0;height:100vh;}
    .sb-header{display:flex;align-items:center;height:64px;padding:0 16px;
      border-bottom:1px solid rgba(255,255,255,.06);}
    .logo{display:flex;align-items:center;gap:10px;}
    .logo-mark{width:32px;height:32px;background:linear-gradient(135deg,#2066B2,#00C0FF);
      border-radius:8px;display:flex;align-items:center;justify-content:center;
      font-size:16px;font-weight:900;color:#fff;}
    .logo-text{font-size:1.1rem;font-weight:700;color:#fff;}
    .nav-list{list-style:none;padding:12px 8px;flex:1;display:flex;flex-direction:column;gap:2px;}
    .nav-link{display:flex;align-items:center;gap:10px;padding:9px 10px;border-radius:6px;
      color:rgba(255,255,255,.55);text-decoration:none;font-size:.875rem;font-weight:500;
      position:relative;transition:.15s;}
    .nav-link.active{background:rgba(32,102,178,.25);color:#fff;}
    .nav-link.active::before{content:'';position:absolute;left:0;top:6px;bottom:6px;
      width:3px;background:#00C0FF;border-radius:0 3px 3px 0;}
    .nav-icon{font-size:20px;flex-shrink:0;}
    .nav-badge{margin-left:auto;background:#2066B2;color:#fff;font-size:.686rem;font-weight:700;
      height:18px;min-width:18px;border-radius:9px;display:flex;align-items:center;
      justify-content:center;padding:0 5px;}
    .sb-footer{padding:12px 8px;border-top:1px solid rgba(255,255,255,.06);
      display:flex;align-items:center;gap:10px;}
    .avatar{width:32px;height:32px;background:linear-gradient(135deg,#2066B2,#00C0FF);
      border-radius:50%;display:flex;align-items:center;justify-content:center;
      font-size:.786rem;font-weight:700;color:#fff;flex-shrink:0;cursor:pointer;}
    .avatar.sm{width:32px;height:32px;font-size:.75rem;}
    .user-name{font-size:.857rem;font-weight:600;color:#fff;}
    .user-role{font-size:.714rem;color:rgba(255,255,255,.4);}
    .main{flex:1;display:flex;flex-direction:column;min-width:0;}
    .topbar{height:64px;background:#fff;border-bottom:1px solid #E2E8F0;
      display:flex;align-items:center;padding:0 24px;gap:12px;
      box-shadow:0 1px 3px rgba(32,102,178,.08);}
    .topbar-spacer{flex:1;}
    .icon-btn{width:36px;height:36px;border:none;background:none;cursor:pointer;
      border-radius:6px;display:flex;align-items:center;justify-content:center;
      color:#718096;}
    .content{padding:28px 32px;flex:1;}
  `]
})
export class ShellComponent {
  auth = inject(AuthService);

  navItems = computed(() => {
    const isBuyer = this.auth.isBuyer();
    if (isBuyer) return [
      { route: '/dashboard',  label: 'Dashboard', icon: 'grid_view',    badge: null },
      { route: '/rfx',        label: 'RFX Events', icon: 'description',  badge: null },
      { route: '/suppliers',  label: 'Suppliers',  icon: 'people',       badge: null },
      { route: '/analytics',  label: 'Analytics',  icon: 'bar_chart',    badge: null },
      { route: '/notifications', label: 'Notifications', icon: 'notifications', badge: null },
      { route: '/settings',   label: 'Settings',   icon: 'settings',     badge: null },
    ];
    return [
      { route: '/dashboard',   label: 'Dashboard',      icon: 'grid_view',   badge: null },
      { route: '/marketplace', label: 'Bid Board',     icon: 'storefront',  badge: null },
      { route: '/bids',        label: 'My Bids',        icon: 'assignment',  badge: null },
      { route: '/watchlist',   label: 'Watchlist',      icon: 'bookmark',    badge: null },
      { route: '/profile',     label: 'My Profile',     icon: 'person',      badge: null },
      { route: '/subscription',label: 'Subscription',   icon: 'credit_card', badge: null },
      { route: '/notifications',label: 'Notifications', icon: 'notifications',badge: null },
      { route: '/settings',    label: 'Settings',       icon: 'settings',    badge: null },
    ];
  });

  userInitials = computed(() => {
    const name = this.auth.user()?.fullName || this.auth.user()?.email || '';
    return name.split(' ').map(w => w[0]).join('').toUpperCase().slice(0, 2);
  });

  roleLabel = computed(() => {
    const r = this.auth.user()?.role;
    return { tenant_admin: 'Tenant Admin', buyer_user: 'Buyer',
             evaluator: 'Evaluator', supplier: 'Supplier',
             free_account: 'Free Account', rfx_admin: 'Platform Admin' }[r ?? ''] ?? r;
  });

  confirmLogout(): void {
    if (confirm('Are you sure you want to sign out?')) {
      this.auth.logout();
    }
  }
}
