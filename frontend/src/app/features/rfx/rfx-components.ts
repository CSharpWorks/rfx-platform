import { Component, inject, signal, computed, OnInit, DestroyRef } from '@angular/core';
import { CommonModule }       from '@angular/common';
import { RouterModule, Router, ActivatedRoute } from '@angular/router';
import { FormsModule }        from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ApiService }         from '../../core/services/api.service';

// ─── RFX LIST ────────────────────────────────────────────────────────────────
@Component({
  selector:   'rfx-rfx-list',
  standalone: true,
  imports:    [CommonModule, RouterModule, FormsModule],
  template: `
<div>
  <div class="ph">
    <div>
      <h1 class="pt">RFX Events</h1>
      <p class="ps">{{ total() }} total events</p>
    </div>
    <a routerLink="/rfx/new" class="btn btn-primary">
      <span class="mi">add</span> Create RFX
    </a>
  </div>
  <div class="tab-bar">
    @for (tab of tabs; track tab.value) {
      <button class="tab" [class.active]="filter.status === tab.value"
              (click)="setStatus(tab.value)">
        {{ tab.label }}
      </button>
    }
  </div>
  <div class="search-row">
    <div class="search-wrap">
      <span class="mi">search</span>
      <input class="search-input" [(ngModel)]="filter.search" placeholder="Search RFX events…"
             (ngModelChange)="load()">
    </div>
    <select class="filter-sel" [(ngModel)]="filter.rfxType" (ngModelChange)="load()">
      <option value="">All Types</option>
      <option value="RFP">RFP</option>
      <option value="RFQ">RFQ</option>
      <option value="RFI">RFI</option>
    </select>
  </div>
  <div class="rfx-table">
    @if (loading()) {
      <div class="loading">Loading…</div>
    } @else if (items().length === 0) {
      <div class="empty">No RFX events found. <a routerLink="/rfx/new">Create your first →</a></div>
    } @else {
      @for (item of items(); track item.id) {
        <a class="rfx-row" [routerLink]="'/rfx/' + item.id"
           [class.urgent]="isUrgent(item)">
          <div class="rfx-main">
            <div class="rfx-title-row">
              <span class="rfx-title">{{ item.title }}</span>
              <span class="badge badge-status" [class]="'s-' + item.status.toLowerCase()">
                {{ item.status }}
              </span>
              <span class="badge badge-type" [class]="'t-' + item.rfxType.toLowerCase()">
                {{ item.rfxType }}
              </span>
            </div>
            <div class="rfx-meta">
              <span class="mono">{{ item.referenceNumber }}</span>
              @for (n of item.naicsCodes.slice(0,3); track n) {
                <span class="chip">{{ n }}</span>
              }
              @for (r of item.regions.slice(0,3); track r) {
                <span class="rchip">{{ r }}</span>
              }
            </div>
          </div>
          <div class="rfx-stats">
            <div class="stat">
              <span class="sv" [class.low]="item.bidCount < 3">{{ item.bidCount }}</span>
              <span class="sl">Bids</span>
            </div>
            <div class="stat">
              <span class="sv">{{ item.invitedCount }}</span>
              <span class="sl">Invited</span>
            </div>
            <div class="stat">
              <span class="sv" [class.urgent-val]="isUrgent(item)">
                {{ daysLeft(item) }}
              </span>
              <span class="sl">Days Left</span>
            </div>
          </div>
          <span class="mi chevron">chevron_right</span>
        </a>
      }
    }
  </div>
</div>`,
  styles: [`
    .ph{display:flex;align-items:flex-start;justify-content:space-between;margin-bottom:20px;}
    .pt{font-size:1.571rem;font-weight:700;color:#2066B2;margin-bottom:4px;}
    .ps{font-size:.875rem;color:#718096;}
    .tab-bar{display:flex;border-bottom:2px solid #E2E8F0;margin-bottom:16px;}
    .tab{padding:9px 16px;border:none;background:none;font-size:.875rem;cursor:pointer;
      color:#718096;border-bottom:2px solid transparent;margin-bottom:-2px;}
    .tab.active{color:#2066B2;border-bottom-color:#2066B2;font-weight:600;}
    .search-row{display:flex;gap:12px;margin-bottom:14px;}
    .search-wrap{flex:1;position:relative;}
    .search-wrap .mi{position:absolute;left:10px;top:50%;transform:translateY(-50%);
      font-family:'Material Icons',sans-serif;color:#A0AEC0;font-size:18px;}
    .search-input{width:100%;height:36px;padding:0 12px 0 36px;border:1.5px solid #E2E8F0;
      border-radius:6px;font-family:inherit;font-size:.875rem;}
    .filter-sel{height:36px;padding:0 12px;border:1.5px solid #E2E8F0;border-radius:6px;
      font-family:inherit;font-size:.875rem;background:#fff;}
    .rfx-table{border:1px solid #E2E8F0;border-radius:12px;overflow:hidden;background:#fff;}
    .rfx-row{display:flex;align-items:center;gap:20px;padding:16px 20px;
      border-bottom:1px solid #EDF2F7;text-decoration:none;cursor:pointer;transition:.12s;}
    .rfx-row:last-child{border:none;}
    .rfx-row:hover{background:#F7F9FC;}
    .rfx-row.urgent{background:#FEF6EC;border-left:3px solid #B85C00;}
    .rfx-main{flex:1;display:flex;flex-direction:column;gap:6px;}
    .rfx-title-row{display:flex;align-items:center;gap:8px;flex-wrap:wrap;}
    .rfx-title{font-size:.875rem;font-weight:600;color:#1A202C;}
    .rfx-meta{display:flex;align-items:center;gap:6px;flex-wrap:wrap;}
    .mono{font-size:.786rem;color:#A0AEC0;font-family:monospace;}
    .chip{font-size:.75rem;background:#EDF2F7;color:#718096;padding:1px 6px;border-radius:3px;}
    .rchip{font-size:.75rem;background:rgba(167,40,140,.08);color:#A7288C;padding:1px 6px;border-radius:3px;}
    .rfx-stats{display:flex;gap:28px;flex-shrink:0;}
    .stat{text-align:center;}
    .sv{display:block;font-size:1.1rem;font-weight:700;color:#2066B2;}
    .sv.low{color:#8B1A1A;}
    .sv.urgent-val{color:#B85C00;}
    .sl{display:block;font-size:.686rem;color:#A0AEC0;text-transform:uppercase;letter-spacing:.04em;}
    .badge{font-size:.714rem;font-weight:700;padding:2px 7px;border-radius:3px;
      text-transform:uppercase;letter-spacing:.04em;}
    .s-published{background:#E8F0FA;color:#1D5FA6;}
    .s-draft{background:#EDF2F7;color:#4A5568;}
    .s-evaluation{background:#FEF6EC;color:#B85C00;}
    .s-awarded{background:#EAF6ED;color:#1A6B3A;}
    .s-cancelled{background:#FDF0EE;color:#8B1A1A;}
    .s-qa_open{background:rgba(0,192,255,.1);color:#2066B2;}
    .t-rfp{background:#E8F0FA;color:#1D5FA6;}
    .t-rfq{background:rgba(167,40,140,.1);color:#A7288C;}
    .t-rfi{background:#EDF2F7;color:#4A5568;}
    .chevron{font-family:'Material Icons',sans-serif;color:#CBD5E0;font-size:20px;flex-shrink:0;}
    .mi{font-family:'Material Icons',sans-serif;}
    .loading,.empty{padding:40px;text-align:center;color:#718096;}
    .empty a{color:#2066B2;}
    .btn{display:inline-flex;align-items:center;gap:6px;height:40px;padding:0 16px;
      border-radius:6px;font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
    .btn-primary{background:#2066B2;color:#fff;}
  `]
})
export class RfxListComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);

  loading = signal(true);
  items   = signal<any[]>([]);
  total   = signal(0);

  filter = { status: '', rfxType: '', search: '', page: 1, pageSize: 25 };

  tabs = [
    { label: 'All',        value: '' },
    { label: 'Draft',      value: 'DRAFT' },
    { label: 'Active',     value: 'PUBLISHED' },
    { label: 'Q&A Open',   value: 'QA_OPEN' },
    { label: 'Evaluation', value: 'EVALUATION' },
    { label: 'Awarded',    value: 'AWARDED' },
    { label: 'Cancelled',  value: 'CANCELLED' },
  ];

  ngOnInit() { this.load(); }

  load() {
    this.loading.set(true);
    this.api.getData<any>('/rfx', this.filter as any)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({
        next: d => { this.items.set(d?.items ?? []); this.total.set(d?.total ?? 0); this.loading.set(false); },
        error: () => this.loading.set(false)
      });
  }

  setStatus(s: string) { this.filter.status = s; this.load(); }

  daysLeft(item: any): string {
    if (!item.submissionDeadline) return '—';
    const d = Math.ceil((new Date(item.submissionDeadline).getTime() - Date.now()) / 86400000);
    return d < 0 ? '—' : String(d);
  }

  isUrgent(item: any) {
    if (!item.submissionDeadline) return false;
    return (new Date(item.submissionDeadline).getTime() - Date.now()) < 3 * 86400000;
  }
}

// ─── RFX WIZARD ──────────────────────────────────────────────────────────────
@Component({
  selector:   'rfx-rfx-wizard',
  standalone: true,
  imports:    [CommonModule, FormsModule, RouterModule],
  template: `
<div class="wizard-wrap">
  <a routerLink="/rfx" class="back-link">← All RFX Events</a>
  <h1 class="pt">{{ isEditMode ? 'Edit Draft RFX' : 'Create New RFX' }}</h1>

  <!-- STEP PROGRESS -->
  <div class="step-track">
    @for (s of steps; track s.n) {
      <div class="step-item">
        <div class="sdot" [class.active]="step() === s.n" [class.done]="step() > s.n">
          {{ step() > s.n ? '✓' : s.n }}
        </div>
        <span class="slbl" [class.active]="step() === s.n">{{ s.label }}</span>
        @if (!$last) { <div class="sline" [class.done]="step() > s.n"></div> }
      </div>
    }
  </div>

  <div class="wiz-body">
    @if (step() === 1) {
      <h2>Let's build your RFX</h2>
      <p class="wiz-sub">Choose how to start building your RFX event.</p>
      <div class="start-cards">
        <div class="start-card" [class.selected]="useAi" (click)="useAi = true">
          <span class="mi big">auto_awesome</span>
          <div class="rec-tag">Recommended</div>
          <h3>Start with AI</h3>
          <p>Describe your need — AI generates a complete RFX in ~60 seconds.</p>
        </div>
        <div class="start-card" [class.selected]="!useAi" (click)="useAi = false">
          <span class="mi big">description</span>
          <h3>Start from Scratch</h3>
          <p>Fill in the form fields manually.</p>
        </div>
      </div>
      @if (useAi) {
        <div class="ai-box">
          <label class="form-label">Describe what you need to procure</label>
          <textarea class="form-input ta" rows="4" [(ngModel)]="aiDescription"
                    placeholder="e.g. We need a vendor to manage IT services for 3 data centers — 24/7 monitoring, helpdesk, hardware maintenance…"></textarea>
          <button class="btn btn-cyan" (click)="generateDraft()" [disabled]="aiLoading()">
            <span class="mi">auto_awesome</span>
            {{ aiLoading() ? 'Generating…' : 'Generate RFX →' }}
          </button>
        </div>
      }
    }

    @if (step() === 2) {
      <h2>Event Details</h2>
      <div class="fg">
        <label class="form-label">RFX Title *</label>
        <input class="form-input" [(ngModel)]="form.title"
               placeholder="IT Managed Services — Data Center Operations">
      </div>
      <div class="fg">
        <label class="form-label">Type *</label>
        <select class="form-input" [(ngModel)]="form.rfxType">
          <option value="RFP">RFP — Request for Proposal</option>
          <option value="RFQ">RFQ — Request for Quotation</option>
          <option value="RFI">RFI — Request for Information</option>
        </select>
      </div>
      <div class="form-row">
        <div class="fg">
          <label class="form-label">Estimated Value Min</label>
          <input class="form-input" type="number" [(ngModel)]="form.estimatedValueMin" placeholder="0">
        </div>
        <div class="fg">
          <label class="form-label">Estimated Value Max</label>
          <input class="form-input" type="number" [(ngModel)]="form.estimatedValueMax" placeholder="0">
        </div>
      </div>
      <div class="fg">
        <label class="form-label">NAICS Codes *</label>
        <div class="region-grid">
          @for (n of allNaicsCodes(); track n.code) {
            <label class="region-check">
              <input type="checkbox"
                     [checked]="form.naicsCodes.includes(n.code)"
                     (change)="toggleNaics(n.code)">
              {{ n.code }} — {{ n.title }}
            </label>
          }
        </div>
        <div class="tags-row" style="margin-top:8px">
          @for (c of form.naicsCodes; track c) {
            <span class="tag">{{ c }} <button (click)="toggleNaics(c)">×</button></span>
          }
        </div>
      </div>
      <div class="fg">
        <label class="form-label">Service Regions *</label>
        <div class="region-grid">
          @for (r of allRegions(); track r.code) {
            <label class="region-check">
              <input type="checkbox"
                     [checked]="form.regions.includes(r.code)"
                     (change)="toggleRegion(r.code)">
              {{ r.displayName }}
            </label>
          }
        </div>
      </div>
    }

    @if (step() === 3) {
      <div style="display:flex;align-items:center;justify-content:space-between;margin-bottom:6px">
        <h2 style="margin:0">Scope of Work</h2>
        @if (aiGenerated()) {
          <span class="ai-badge"><span class="mi" style="font-size:14px">auto_awesome</span>
            AI Generated — edit freely
          </span>
        }
      </div>
      <textarea class="form-input ta" rows="12" [(ngModel)]="form.scopeOfWork"></textarea>
      <div class="word-count" [class.ok]="wordCount() >= 100">
        {{ wordCount() }} words (100 minimum)
      </div>
    }

    @if (step() === 4) {
      <h2>Evaluation Criteria</h2>
      <p class="wiz-sub">Add criteria with weights that sum to exactly 100.</p>
      @for (c of form.evalCriteria; track $index; let i = $index) {
        <div class="crit-row">
          <input class="form-input" style="flex:1" [(ngModel)]="c.name" placeholder="Criterion name">
          <input class="form-input" type="number" style="width:80px" [(ngModel)]="c.weight"
                 min="1" max="100">
          <span style="color:#718096">%</span>
          <button class="icon-btn-sm" (click)="removeCriterion(i)">×</button>
        </div>
      }
      <button class="btn btn-secondary btn-sm" (click)="addCriterion()" style="margin-top:8px">
        + Add Criterion
      </button>
      <div class="weight-total" [class.valid]="totalWeight() === 100">
        Total: {{ totalWeight() }}% (must equal 100)
      </div>
    }

    @if (step() === 5) {
      <h2>Timeline</h2>
      <div class="fg">
        <label class="form-label">Submission Deadline *</label>
        <input class="form-input" type="datetime-local" [(ngModel)]="form.submissionDeadline">
      </div>
      <div class="fg">
        <label class="form-label">Q&A Close Date (optional)</label>
        <input class="form-input" type="datetime-local" [(ngModel)]="form.qaCloseDeadline">
      </div>
    }

    @if (step() === 6) {
      <h2>Required Documents</h2>
      @for (doc of form.requiredDocuments; track $index; let i = $index) {
        <div class="doc-row">
          <input class="form-input" style="flex:1" [(ngModel)]="doc.label" placeholder="e.g. Certificate of Insurance">
          <label class="req-check">
            <input type="checkbox" [(ngModel)]="doc.required"> Required
          </label>
          <button class="icon-btn-sm" (click)="removeDoc(i)">×</button>
        </div>
      }
      <button class="btn btn-secondary btn-sm" (click)="addDoc()" style="margin-top:8px">
        + Add Document
      </button>
    }

    @if (step() === 7) {
      <h2>Review & Publish</h2>
      <div class="review-card">
        <div class="rr"><span>Title</span><strong>{{ form.title || '—' }}</strong></div>
        <div class="rr"><span>Type</span><strong>{{ form.rfxType }}</strong></div>
        <div class="rr"><span>Scope Words</span><strong>{{ wordCount() }}</strong></div>
        <div class="rr"><span>Criteria</span><strong>{{ form.evalCriteria.length }} criteria · {{ totalWeight() }}% total</strong></div>
        <div class="rr"><span>Deadline</span><strong>{{ form.submissionDeadline || '—' }}</strong></div>
        <div class="rr"><span>NAICS Codes</span><strong>{{ form.naicsCodes.length || 'None' }}</strong></div>
        <div class="rr"><span>Regions</span><strong>{{ form.regions.length || 'None' }}</strong></div>
      </div>
      @if (publishError()) {
        <div class="alert-error">{{ publishError() }}</div>
      }
      <button class="btn btn-primary btn-lg" style="width:100%;margin-top:16px"
              (click)="publish()" [disabled]="saving()">
        {{ saving() ? 'Publishing…' : '🚀 Publish RFX' }}
      </button>
    }

    <!-- WIZARD NAV -->
    <div class="wiz-nav">
      <button class="btn btn-ghost" [disabled]="step() <= 1"
              (click)="step.update(s => s - 1)">← Back</button>
      @if (step() < 7) {
        <button class="btn btn-primary" (click)="nextStep()">
          Save & Continue →
        </button>
      }
    </div>
  </div>
</div>`,
  styles: [`
    .wizard-wrap{max-width:820px;}
    .back-link{font-size:.857rem;color:#2066B2;text-decoration:none;display:inline-flex;
      align-items:center;gap:4px;margin-bottom:12px;}
    .pt{font-size:1.571rem;font-weight:700;color:#2066B2;margin-bottom:20px;}
    .step-track{display:flex;align-items:center;background:#fff;border:1px solid #E2E8F0;
      border-radius:12px;padding:16px 24px;margin-bottom:20px;}
    .step-item{display:flex;align-items:center;flex:1;}
    .sdot{width:28px;height:28px;border-radius:50%;background:#E2E8F0;color:#718096;
      font-size:.786rem;font-weight:600;display:flex;align-items:center;justify-content:center;
      flex-shrink:0;}
    .sdot.active{background:#2066B2;color:#fff;box-shadow:0 0 0 4px rgba(32,102,178,.12);}
    .sdot.done{background:#1A6B3A;color:#fff;}
    .slbl{font-size:.714rem;color:#A0AEC0;margin-left:6px;}
    .slbl.active{color:#2066B2;font-weight:600;}
    .sline{flex:1;height:2px;background:#E2E8F0;margin:0 6px;}
    .sline.done{background:#00C0FF;}
    .wiz-body{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:32px;}
    .wiz-body h2{font-size:1.3rem;font-weight:700;color:#1A202C;margin-bottom:6px;}
    .wiz-sub{font-size:.875rem;color:#718096;margin-bottom:20px;}
    .start-cards{display:grid;grid-template-columns:1fr 1fr;gap:16px;margin-bottom:20px;}
    .start-card{border:2px solid #E2E8F0;border-radius:12px;padding:22px;cursor:pointer;position:relative;}
    .start-card.selected{border-color:#2066B2;background:#E8F0FA;}
    .mi{font-family:'Material Icons',sans-serif;}
    .mi.big{font-size:32px;color:#A0AEC0;display:block;margin-bottom:10px;}
    .start-card.selected .mi.big{color:#2066B2;}
    .rec-tag{position:absolute;top:12px;right:12px;background:#00C0FF;color:#fff;
      font-size:.686rem;font-weight:700;padding:2px 8px;border-radius:20px;}
    .start-card h3{font-size:.929rem;font-weight:600;color:#1A202C;margin-bottom:4px;}
    .start-card p{font-size:.857rem;color:#718096;}
    .ai-box{display:flex;flex-direction:column;gap:12px;border-top:1px solid #EDF2F7;padding-top:20px;}
    .fg{display:flex;flex-direction:column;gap:5px;margin-bottom:14px;}
    .form-row{display:grid;grid-template-columns:1fr 1fr;gap:12px;}
    .form-label{font-size:.714rem;font-weight:600;color:#718096;
      text-transform:uppercase;letter-spacing:.06em;}
    .form-input{height:40px;padding:0 12px;border:1.5px solid #CBD5E0;border-radius:6px;
      font-family:inherit;font-size:.929rem;color:#1A202C;}
    .form-input:focus{outline:none;border-color:#2066B2;}
    .ta{height:auto;padding:10px 12px;resize:vertical;}
    .ai-badge{display:inline-flex;align-items:center;gap:5px;background:#E8F0FA;color:#2066B2;
      font-size:.786rem;font-weight:600;padding:4px 10px;border-radius:20px;}
    .word-count{font-size:.786rem;color:#A0AEC0;margin-top:4px;}
    .word-count.ok{color:#1A6B3A;}
    .crit-row{display:flex;align-items:center;gap:10px;margin-bottom:10px;}
    .weight-total{font-size:.875rem;font-weight:500;margin-top:10px;padding:8px 12px;
      border-radius:6px;background:#FDF0EE;color:#8B1A1A;}
    .weight-total.valid{background:#EAF6ED;color:#1A6B3A;}
    .doc-row{display:flex;align-items:center;gap:10px;margin-bottom:8px;}
    .req-check{display:flex;align-items:center;gap:5px;font-size:.857rem;cursor:pointer;}
    .review-card{border:1px solid #E2E8F0;border-radius:8px;overflow:hidden;}
    .rr{display:flex;justify-content:space-between;padding:10px 14px;
      border-bottom:1px solid #F7F9FC;font-size:.875rem;}
    .rr:last-child{border:none;}
    .rr span{color:#718096;} .rr strong{color:#1A202C;}
    .alert-error{background:#FDF0EE;color:#8B1A1A;border-radius:6px;padding:10px 14px;
      font-size:.875rem;margin-top:12px;}
    .wiz-nav{display:flex;justify-content:space-between;margin-top:28px;
      padding-top:20px;border-top:1px solid #EDF2F7;}
    .btn{display:inline-flex;align-items:center;gap:6px;height:40px;padding:0 16px;
      border-radius:6px;font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
    .btn-primary{background:#2066B2;color:#fff;}
    .btn-primary:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
    .btn-secondary{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
    .btn-ghost{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
    .btn-ghost:disabled{opacity:.4;cursor:not-allowed;}
    .btn-cyan{background:#00C0FF;color:#fff;}
    .btn-cyan:disabled{opacity:.5;cursor:not-allowed;}
    .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
    .btn-lg{height:48px;font-size:1rem;}
    .icon-btn-sm{background:none;border:none;cursor:pointer;color:#A0AEC0;font-size:18px;padding:0 4px;}
    .tags-row{display:flex;flex-wrap:wrap;gap:6px;}
    .tag{background:#E8F0FA;color:#2066B2;border-radius:20px;padding:3px 10px;
      font-size:.857rem;display:inline-flex;align-items:center;gap:5px;}
    .tag button{background:none;border:none;cursor:pointer;color:#2066B2;font-size:14px;}
    .region-grid{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;
      border:1px solid #E2E8F0;border-radius:8px;padding:12px;max-height:160px;overflow-y:auto;}
    .region-check{display:flex;align-items:center;gap:6px;font-size:.857rem;cursor:pointer;}
    .region-check input{accent-color:#2066B2;}
  `]
})
export class RfxWizardComponent implements OnInit {
  private api    = inject(ApiService);
  private router = inject(Router);
  private route  = inject(ActivatedRoute);
  private dr     = inject(DestroyRef);

  step         = signal(1);
  aiLoading    = signal(false);
  aiGenerated  = signal(false);
  saving       = signal(false);
  publishError = signal<string | null>(null);
  rfxId        = signal<string | null>(null);

  useAi        = true;
  aiDescription= '';

  form = {
    title: '', rfxType: 'RFP', scopeOfWork: '',
    evalCriteria: [
      { name: 'Technical Approach', weight: 40, description: '' },
      { name: 'Price & Value',       weight: 30, description: '' },
      { name: 'Past Performance',    weight: 20, description: '' },
      { name: 'Team Qualifications', weight: 10, description: '' },
    ],
    requiredDocuments: [
      { label: 'Certificate of Insurance (COI)', required: true },
      { label: 'W-9 Form', required: true },
    ],
    estimatedValueMin: null as number | null,
    estimatedValueMax: null as number | null,
    submissionDeadline: '',
    qaCloseDeadline:    '',
    naicsCodes:  [] as string[],
    regions:     [] as string[],
  };

  // Fetched from /reference/* — real seeded values, so a selection here can
  // never fail the FK_RfxNaics_Code / FK_RfxRegions_Region check at save time.
  allNaicsCodes = signal<{ code: string; title: string }[]>([]);
  allRegions    = signal<{ code: string; displayName: string }[]>([]);

  steps = [
    { n: 1, label: 'Start' }, { n: 2, label: 'Details' }, { n: 3, label: 'Scope' },
    { n: 4, label: 'Criteria' }, { n: 5, label: 'Timeline' },
    { n: 6, label: 'Docs' }, { n: 7, label: 'Review' }
  ];

  wordCount = computed(() => this.form.scopeOfWork.trim().split(/\s+/).filter(Boolean).length);
  totalWeight = computed(() => this.form.evalCriteria.reduce((sum, c) => sum + (c.weight || 0), 0));

  toggleNaics(code: string) {
    this.form.naicsCodes = this.form.naicsCodes.includes(code)
      ? this.form.naicsCodes.filter(c => c !== code)
      : [...this.form.naicsCodes, code];
  }

  toggleRegion(code: string) {
    this.form.regions = this.form.regions.includes(code)
      ? this.form.regions.filter(r => r !== code)
      : [...this.form.regions, code];
  }

  isEditMode = false;

  ngOnInit() {
    const editId = this.route.snapshot.paramMap.get('id');
    this.isEditMode = !!editId;

    if (editId) {
      // Resume an existing DRAFT instead of creating a new one — the RFX Detail
      // page's "Continue Editing" action (for DRAFT status) routes here.
      this.rfxId.set(editId);
      this.api.getData<any>(`/rfx/${editId}`)
        .pipe(takeUntilDestroyed(this.dr))
        .subscribe({ next: rfx => { if (rfx) this.loadIntoForm(rfx); } });
    } else {
      // Create draft RFX on first load
      this.api.post<any>('/rfx', { title: 'Draft RFX', rfxType: 'RFP' })
        .pipe(takeUntilDestroyed(this.dr))
        .subscribe({ next: r => this.rfxId.set(r.data?.id) });
    }

    this.api.getData<any>('/reference/naics-codes')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.allNaicsCodes.set(Array.isArray(d) ? d : []) });

    this.api.getData<any>('/reference/service-regions')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.allRegions.set(Array.isArray(d) ? d : []) });
  }

  // datetime-local inputs need "yyyy-MM-ddTHH:mm" — trim the ISO string EF returns
  private toLocalInput(iso: string | null | undefined): string {
    return iso ? iso.slice(0, 16) : '';
  }

  private loadIntoForm(rfx: any): void {
    this.form.title              = rfx.title ?? this.form.title;
    this.form.rfxType             = rfx.rfxType ?? this.form.rfxType;
    this.form.scopeOfWork         = rfx.scopeOfWork ?? '';
    this.form.estimatedValueMin   = rfx.estimatedValueMin ?? null;
    this.form.estimatedValueMax   = rfx.estimatedValueMax ?? null;
    this.form.submissionDeadline  = this.toLocalInput(rfx.submissionDeadline);
    this.form.qaCloseDeadline     = this.toLocalInput(rfx.qaCloseDeadline);
    this.form.naicsCodes          = rfx.naicsCodes ?? [];
    this.form.regions             = rfx.regions ?? [];
    if (rfx.evalCriteria?.length)      this.form.evalCriteria = rfx.evalCriteria;
    if (rfx.requiredDocuments?.length) this.form.requiredDocuments = rfx.requiredDocuments;
  }

  generateDraft() {
    if (!this.aiDescription.trim()) return;
    this.aiLoading.set(true);
    this.api.post<any>('/ai/generate-rfx-draft', {
      title: this.form.title || 'New RFX',
      naicsCodes: [],
      description: this.aiDescription
    }).pipe(takeUntilDestroyed(this.dr)).subscribe({
      next: r => {
        if (r.data) {
          this.form.scopeOfWork  = r.data.scopeOfWork ?? '';
          this.form.evalCriteria = r.data.evalCriteria ?? this.form.evalCriteria;
          this.aiGenerated.set(true);
        }
        this.aiLoading.set(false);
        this.step.set(2);
      },
      error: () => this.aiLoading.set(false)
    });
  }

  nextStep() { this.step.update(s => s + 1); }

  addCriterion() { this.form.evalCriteria.push({ name: '', weight: 0, description: '' }); }
  removeCriterion(i: number) { this.form.evalCriteria.splice(i, 1); }
  addDoc() { this.form.requiredDocuments.push({ label: '', required: false }); }
  removeDoc(i: number) { this.form.requiredDocuments.splice(i, 1); }

  publish() {
    this.saving.set(true);
    this.publishError.set(null);
    const id = this.rfxId();
    if (!id) return;

    this.api.put<any>(`/rfx/${id}`, this.form)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({
        next: () => {
          this.api.post<any>(`/rfx/${id}/publish`, {})
            .pipe(takeUntilDestroyed(this.dr))
            .subscribe({
              next: () => { this.saving.set(false); this.router.navigate(['/rfx', id]); },
              error: err => {
                this.saving.set(false);
                this.publishError.set(err?.error?.error ?? 'Publish failed. Check all required fields.');
              }
            });
        },
        error: err => {
          this.saving.set(false);
          this.publishError.set(err?.error?.error ?? 'Save failed.');
        }
      });
  }
}

// ─── RFX DETAIL ──────────────────────────────────────────────────────────────
@Component({
  selector:   'rfx-rfx-detail',
  standalone: true,
  imports:    [CommonModule, RouterModule],
  template: `
<div>
  <a routerLink="/rfx" class="back-link">← All RFX Events</a>
  @if (loading()) {
    <div class="loading">Loading…</div>
  } @else if (rfx()) {
    <div class="detail-header">
      <div>
        <div class="title-row">
          <h1 class="rfx-title">{{ rfx()!.title }}</h1>
          <span class="badge s-{{ rfx()!.status.toLowerCase() }}">{{ rfx()!.status }}</span>
          <span class="badge t-{{ rfx()!.rfxType.toLowerCase() }}">{{ rfx()!.rfxType }}</span>
        </div>
        <div class="meta-row">
          <span class="mono">{{ rfx()!.referenceNumber }}</span>
          @for (n of rfx()!.naicsCodes; track n) { <span class="chip">{{ n }}</span> }
          @for (r of rfx()!.regions; track r) { <span class="rchip">{{ r }}</span> }
        </div>
      </div>
      <div class="actions">
        @if (rfx()!.status === 'DRAFT') {
          <a [routerLink]="['/rfx', rfx()!.id, 'edit']" class="btn btn-primary btn-sm">
            Continue Editing →
          </a>
        }
        @if (rfx()!.status === 'PUBLISHED') {
          <button class="btn btn-secondary btn-sm" (click)="openQa()">Open Q&A</button>
          <button class="btn btn-danger-outline btn-sm" (click)="cancel()">Cancel</button>
          <a [routerLink]="['/rfx', rfx()!.id, 'submissions']" class="btn btn-primary btn-sm">
            Review Submissions ({{ rfx()!.bidCount }})
          </a>
        }
        @if (rfx()!.status === 'EVALUATION') {
          <a [routerLink]="['/rfx', rfx()!.id, 'evaluation']" class="btn btn-primary btn-sm">
            Evaluation Workspace →
          </a>
        }
      </div>
    </div>

    <!-- METRICS -->
    <div class="metrics-row">
      <div class="metric-card" [class.urgent]="isUrgent()">
        <span class="metric-val">{{ rfx()!.bidCount }}</span>
        <span class="metric-lbl">Bids Received</span>
      </div>
      <div class="metric-card">
        <span class="metric-val">{{ rfx()!.invitedCount }}</span>
        <span class="metric-lbl">Invited Suppliers</span>
      </div>
      <div class="metric-card" [class.urgent]="isUrgent()">
        <span class="metric-val small">{{ deadlineDisplay() }}</span>
        <span class="metric-lbl">Submission Deadline</span>
      </div>
      <div class="metric-card">
        <span class="metric-val small">
          {{ rfx()!.estimatedValueMin && rfx()!.estimatedValueMax
             ? ('$' + (rfx()!.estimatedValueMin! / 1000000).toFixed(1) + 'M–$' + (rfx()!.estimatedValueMax! / 1000000).toFixed(1) + 'M')
             : 'Not Disclosed' }}
        </span>
        <span class="metric-lbl">Est. Contract Value</span>
      </div>
    </div>

    <!-- TABS -->
    <div class="tab-bar">
      <button class="tab active">Overview</button>
      <a class="tab" [routerLink]="['/rfx', rfx()!.id, 'submissions']">
        Submissions ({{ rfx()!.bidCount }})
      </a>
      <a class="tab" [routerLink]="['/rfx', rfx()!.id, 'qa']">Q&A</a>
      <a class="tab" [routerLink]="['/rfx', rfx()!.id, 'evaluation']">Evaluation</a>
    </div>

    <!-- SCOPE -->
    <div class="content-card">
      <h3>Scope of Work</h3>
      <div class="scope-text">{{ rfx()!.scopeOfWork || 'No scope defined.' }}</div>
    </div>
  }
</div>`,
  styles: [`
    .back-link{font-size:.857rem;color:#2066B2;text-decoration:none;display:inline-flex;
      align-items:center;gap:4px;margin-bottom:12px;}
    .loading{padding:40px;text-align:center;color:#718096;}
    .detail-header{display:flex;align-items:flex-start;justify-content:space-between;
      gap:20px;margin-bottom:20px;}
    .title-row{display:flex;align-items:center;gap:10px;margin-bottom:8px;flex-wrap:wrap;}
    .rfx-title{font-size:1.4rem;font-weight:700;color:#1A202C;margin:0;}
    .meta-row{display:flex;align-items:center;gap:6px;flex-wrap:wrap;}
    .mono{font-size:.786rem;color:#A0AEC0;font-family:monospace;}
    .chip{font-size:.75rem;background:#EDF2F7;color:#718096;padding:1px 6px;border-radius:3px;}
    .rchip{font-size:.75rem;background:rgba(167,40,140,.08);color:#A7288C;padding:1px 6px;border-radius:3px;}
    .actions{display:flex;align-items:center;gap:10px;flex-shrink:0;}
    .metrics-row{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin-bottom:20px;}
    .metric-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:18px;
      text-align:center;box-shadow:0 1px 3px rgba(32,102,178,.08);}
    .metric-card.urgent{border-color:#B85C00;background:#FEF6EC;}
    .metric-val{display:block;font-size:1.857rem;font-weight:700;color:#2066B2;line-height:1;}
    .metric-val.small{font-size:1.1rem;}
    .metric-lbl{font-size:.75rem;color:#718096;text-transform:uppercase;letter-spacing:.04em;
      display:block;margin-top:4px;}
    .tab-bar{display:flex;border-bottom:2px solid #E2E8F0;margin-bottom:20px;}
    .tab{padding:9px 16px;border:none;background:none;font-size:.875rem;cursor:pointer;
      color:#718096;border-bottom:2px solid transparent;margin-bottom:-2px;text-decoration:none;}
    .tab.active{color:#2066B2;border-bottom-color:#2066B2;font-weight:600;}
    .content-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:22px;}
    .content-card h3{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:12px;}
    .scope-text{font-size:.875rem;color:#2D3748;line-height:1.75;white-space:pre-wrap;}
    .badge{font-size:.714rem;font-weight:700;padding:2px 7px;border-radius:3px;
      text-transform:uppercase;letter-spacing:.04em;}
    .s-published{background:#E8F0FA;color:#1D5FA6;}
    .s-evaluation{background:#FEF6EC;color:#B85C00;}
    .s-awarded{background:#EAF6ED;color:#1A6B3A;}
    .t-rfp{background:#E8F0FA;color:#1D5FA6;}
    .t-rfq{background:rgba(167,40,140,.1);color:#A7288C;}
    .btn{display:inline-flex;align-items:center;gap:6px;height:40px;padding:0 16px;
      border-radius:6px;font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
    .btn-primary{background:#2066B2;color:#fff;}
    .btn-secondary{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
    .btn-danger-outline{background:transparent;color:#8B1A1A;border:1.5px solid #8B1A1A;}
    .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  `]
})
export class RfxDetailComponent implements OnInit {
  private api   = inject(ApiService);
  private route = inject(ActivatedRoute);
  private dr    = inject(DestroyRef);

  loading = signal(true);
  rfx     = signal<any>(null);

  ngOnInit() {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) return;
    this.api.getData<any>(`/rfx/${id}`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => { this.rfx.set(d); this.loading.set(false); },
                   error: () => this.loading.set(false) });
  }

  deadlineDisplay() {
    const dl = this.rfx()?.submissionDeadline;
    if (!dl) return '—';
    return new Date(dl).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' });
  }

  isUrgent() {
    const dl = this.rfx()?.submissionDeadline;
    if (!dl) return false;
    return (new Date(dl).getTime() - Date.now()) < 3 * 86400000;
  }

  openQa() {
    const id = this.rfx()?.id;
    if (!id) return;
    this.api.post(`/rfx/${id}/qa/open`, {}).subscribe();
  }

  cancel() {
    const id = this.rfx()?.id;
    if (!id) return;
    const reason = prompt('Enter cancellation reason (minimum 10 characters):');
    if (!reason || reason.length < 10) return;
    this.api.post(`/rfx/${id}/cancel`, { reason }).subscribe();
  }
}
