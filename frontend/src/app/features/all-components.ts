import { Component, inject, signal, computed, OnInit, OnDestroy, DestroyRef } from '@angular/core';
import { CommonModule }       from '@angular/common';
import { RouterModule, Router, ActivatedRoute } from '@angular/router';
import { FormsModule }        from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ApiService }         from '../core/services/api.service';
import { AuthService }        from '../core/services/auth.service';

// ─── SHARED IMPORTS ───────────────────────────────────────────────────────────
const SHARED = [CommonModule, RouterModule, FormsModule];

// ─── RFX SUBMISSIONS ─────────────────────────────────────────────────────────
@Component({ selector:'rfx-rfx-submissions', standalone:true, imports:SHARED, template:`
<div>
  <a [routerLink]="['/rfx', rfxId]" class="back">← Back to RFX</a>
  <div class="ph"><h1 class="pt">Bid Submissions</h1>
    <a [routerLink]="['/rfx', rfxId, 'evaluation']" class="btn bp">Open Evaluation →</a>
  </div>
  <div class="sub-layout">
    <div class="bid-list">
      @for (bid of bids(); track bid.id) {
        <div class="bid-card" [class.sel]="selected()?.id === bid.id" (click)="selected.set(bid)">
          <div class="bc-name">{{ bid.supplierName }}</div>
          <div class="bc-score-row">
            <div class="sc-track"><div class="sc-fill" [style.width]="bid.bidStrengthScore + '%'"
              [style.background]="scoreColor(bid.bidStrengthScore)"></div></div>
            <span class="sc-val">{{ bid.bidStrengthScore | number:'1.0-0' }}/100</span>
          </div>
          <div class="bc-chips">
            <span class="win-chip">{{ bid.winProbabilityMin }}–{{ bid.winProbabilityMax }}% win</span>
          </div>
        </div>
      }
    </div>
    <div class="bid-detail" >
      <div class="bd-header">
        <div><h2>{{ selected()?.supplierName }}</h2>
          <p class="bd-sub">Bid Strength: {{ selected()?.bidStrengthScore | number:'1.0-0' }}/100</p>
        </div>
      </div>
      @if (selected()?.aiEvalBrief) {
        <div class="ai-brief">
          <div class="ai-hdr">AI Evaluation Brief</div>
          <div class="ai-text">{{ selected()?.aiEvalBrief }}</div>
        </div>
      }
    </div>
  </div>
</div>`, styles:[`
  .back{font-size:.857rem;color:#2066B2;text-decoration:none;display:block;margin-bottom:12px;}
  .ph{display:flex;align-items:center;justify-content:space-between;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .sub-layout{display:grid;grid-template-columns:260px 1fr;gap:20px;}
  .bid-card{background:#fff;border:2px solid #E2E8F0;border-radius:12px;padding:14px;
    cursor:pointer;margin-bottom:8px;}
  .bid-card.sel{border-color:#2066B2;background:#E8F0FA;}
  .bc-name{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:8px;}
  .bc-score-row{display:flex;align-items:center;gap:10px;margin-bottom:6px;}
  .sc-track{flex:1;height:6px;background:#EDF2F7;border-radius:3px;overflow:hidden;}
  .sc-fill{height:100%;border-radius:3px;}
  .sc-val{font-size:.857rem;font-weight:700;color:#2066B2;}
  .win-chip{font-size:.714rem;background:#EAF6ED;color:#1A6B3A;padding:2px 6px;border-radius:3px;}
  .bid-detail{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:24px;}
  .bd-header{display:flex;justify-content:space-between;padding-bottom:16px;
    border-bottom:1px solid #E2E8F0;margin-bottom:16px;}
  .bd-header h2{font-size:1.2rem;font-weight:700;color:#1A202C;}
  .bd-sub{font-size:.857rem;color:#718096;margin-top:4px;}
  .ai-brief{background:rgba(32,102,178,.04);border:1px solid rgba(32,102,178,.15);
    border-radius:12px;padding:16px;}
  .ai-hdr{font-size:.857rem;font-weight:600;color:#2066B2;margin-bottom:8px;}
  .ai-text{font-size:.875rem;color:#2D3748;line-height:1.7;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .bp{background:#2066B2;color:#fff;}
`]})
export class RfxSubmissionsComponent implements OnInit {
  private api   = inject(ApiService);
  private route = inject(ActivatedRoute);
  private dr    = inject(DestroyRef);
  rfxId   = this.route.snapshot.paramMap.get('id');
  bids    = signal<any[]>([]);
  selected= signal<any>(null);
  ngOnInit() {
    this.api.getData<any>(`/rfx/${this.rfxId}/submissions`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.bids.set(d ?? []) });
  }
  scoreColor(s: number) { return s >= 70 ? '#1A6B3A' : s >= 45 ? '#2066B2' : '#B85C00'; }
}

// ─── RFX EVALUATION ──────────────────────────────────────────────────────────
@Component({ selector:'rfx-rfx-evaluation', standalone:true, imports:SHARED, template:`
<div>
  <a [routerLink]="['/rfx', rfxId]" class="back">← Back to RFX</a>
  <div class="ph">
    <div><h1 class="pt">Evaluation Workspace</h1>
      <p class="ps">Your scores are private until all evaluators submit</p>
    </div>
    <button class="btn bp" (click)="submitAll()" [disabled]="!allScored()">
      Submit My Scores →
    </button>
  </div>
  <div class="blind-notice">
    Blind Evaluation Active — scores are hidden from other evaluators and enforced at the database level.
  </div>
  <div class="eval-layout">
    <div>
      @for (bid of progress(); track bid.bidId) {
        <div class="eval-card" [class.active]="selectedBid() === bid.bidId"
             (click)="selectedBid.set(bid.bidId)">
          <div class="eval-name">{{ bid.supplierName }}</div>
          <div style="font-size:.786rem;color:#718096">
            {{ bid.criteriaScoredCount }}/{{ bid.criteriaTotalCount }} scored
          </div>
          <div class="prog-bar"><div class="prog-fill"
            [style.width]="(bid.criteriaScoredCount/bid.criteriaTotalCount*100)+'%'"></div></div>
        </div>
      }
    </div>
    <div class="score-panel">
      <p style="color:#718096;font-size:.875rem">Select a bid from the left to score it.</p>
    </div>
  </div>
</div>`, styles:[`
  .back{font-size:.857rem;color:#2066B2;text-decoration:none;display:block;margin-bottom:12px;}
  .ph{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:16px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;} .ps{font-size:.875rem;color:#718096;}
  .blind-notice{background:rgba(32,102,178,.06);border:1px solid rgba(32,102,178,.15);
    border-radius:12px;padding:12px 16px;font-size:.875rem;color:#2D3748;margin-bottom:20px;}
  .eval-layout{display:grid;grid-template-columns:240px 1fr;gap:20px;}
  .eval-card{background:#fff;border:1px solid #E2E8F0;border-radius:8px;padding:12px;
    margin-bottom:8px;cursor:pointer;}
  .eval-card.active{border-color:#2066B2;background:#E8F0FA;}
  .eval-name{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:6px;}
  .prog-bar{height:4px;background:#EDF2F7;border-radius:2px;margin-top:4px;overflow:hidden;}
  .prog-fill{height:100%;background:#00C0FF;border-radius:2px;}
  .score-panel{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:24px;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
  .bp{background:#2066B2;color:#fff;}
`]})
export class RfxEvaluationComponent implements OnInit {
  private api   = inject(ApiService);
  private route = inject(ActivatedRoute);
  private dr    = inject(DestroyRef);
  rfxId      = this.route.snapshot.paramMap.get('id');
  progress   = signal<any[]>([]);
  selectedBid= signal<string|null>(null);
  allScored  = computed(() => this.progress().every(b => b.isComplete));
  ngOnInit() {
    this.api.getData<any>(`/rfx/${this.rfxId}/evaluation/progress`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.progress.set(d ?? []) });
  }
  submitAll() {
    this.api.post(`/rfx/${this.rfxId}/evaluation/submit`, {}).subscribe();
  }
}

// ─── RFX AWARD ───────────────────────────────────────────────────────────────
@Component({ selector:'rfx-rfx-award', standalone:true, imports:SHARED, template:`
<div>
  <a [routerLink]="['/rfx', rfxId, 'evaluation']" class="back">← Back to Evaluation</a>
  <h1 class="pt">Award Decision</h1>
  <p class="ps">This action is final and will notify all participating suppliers.</p>
  <div class="award-layout">
    <div>
      <h3 class="panel-lbl">Evaluation Rankings</h3>
      @for (r of rankings(); track r.bidId; let i = $index) {
        <div class="rank-card" [class.sel]="selectedSupplierId() === r.supplierId"
             (click)="selectedSupplierId.set(r.supplierId)">
          <span class="rank-num" [style.color]="i===0?'#1A6B3A':'#A0AEC0'">#{{ i+1 }}</span>
          <div style="flex:1">
            <div class="rank-name">{{ r.supplierName }}</div>
            <div class="rank-score">{{ r.weightedScore | number:'1.1-1' }}/100</div>
          </div>
          @if (selectedSupplierId() === r.supplierId) { <span style="color:#1A6B3A">✓ Selected</span> }
        </div>
      }
    </div>
    <div class="award-form">
      <h3 class="panel-lbl">Award Details</h3>
      <div class="fg">
        <label class="fl">Award Rationale *
          <span class="hint">(minimum 100 characters)</span>
        </label>
        <textarea class="fi ta" rows="5" [(ngModel)]="rationale"
                  placeholder="Describe why this supplier was selected…"></textarea>
        <span class="char-count" [class.ok]="rationale.length >= 100">
          {{ rationale.length }} characters
        </span>
      </div>
      <div class="fg">
        <label class="fl">Award Letter Delivery</label>
        <label class="radio-opt" [class.sel]="deliveryMethod==='DOCUSIGN'"
               (click)="deliveryMethod='DOCUSIGN'">
          <input type="radio" [checked]="deliveryMethod==='DOCUSIGN'">
          <div><strong>DocuSign e-Signature</strong><p>Award letter sent for digital signature</p></div>
        </label>
        <label class="radio-opt" [class.sel]="deliveryMethod==='MANUAL'"
               (click)="deliveryMethod='MANUAL'">
          <input type="radio" [checked]="deliveryMethod==='MANUAL'">
          <div><strong>Manual Delivery</strong><p>I will send the award letter separately</p></div>
        </label>
      </div>
      <div class="confirm-strip">
        <label class="confirm-chk">
          <input type="checkbox" [(ngModel)]="confirmed">
          I confirm this award decision is final. All suppliers will be notified. This cannot be undone.
        </label>
      </div>
      <div class="award-actions">
        <a [routerLink]="['/rfx', rfxId, 'evaluation']" class="btn bg">Cancel</a>
        <button class="btn bmag btn-lg" (click)="award()"
                [disabled]="!canAward() || saving()">
          {{ saving() ? 'Processing…' : 'Confirm Award →' }}
        </button>
      </div>
    </div>
  </div>
</div>`, styles:[`
  .back{font-size:.857rem;color:#2066B2;text-decoration:none;display:block;margin-bottom:12px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;margin-bottom:4px;}
  .ps{font-size:.875rem;color:#718096;margin-bottom:20px;}
  .award-layout{display:grid;grid-template-columns:300px 1fr;gap:20px;}
  .panel-lbl{font-size:.786rem;font-weight:600;color:#718096;text-transform:uppercase;
    letter-spacing:.04em;margin-bottom:14px;}
  .rank-card{display:flex;align-items:center;gap:12px;background:#fff;
    border:2px solid #E2E8F0;border-radius:12px;padding:14px;margin-bottom:8px;cursor:pointer;}
  .rank-card.sel{border-color:#1A6B3A;background:#EAF6ED;}
  .rank-num{font-size:1.3rem;font-weight:700;width:28px;text-align:center;}
  .rank-name{font-size:.875rem;font-weight:600;color:#1A202C;}
  .rank-score{font-size:.786rem;font-weight:600;color:#2066B2;margin-top:4px;}
  .award-form{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:28px;}
  .fg{display:flex;flex-direction:column;gap:6px;margin-bottom:16px;}
  .fl{font-size:.786rem;font-weight:600;color:#718096;text-transform:uppercase;letter-spacing:.06em;}
  .hint{font-size:.714rem;color:#A0AEC0;text-transform:none;letter-spacing:0;font-weight:400;}
  .fi{border:1.5px solid #CBD5E0;border-radius:6px;font-family:inherit;font-size:.875rem;padding:10px 12px;}
  .ta{resize:vertical;}
  .char-count{font-size:.786rem;color:#A0AEC0;}
  .char-count.ok{color:#1A6B3A;font-weight:500;}
  .radio-opt{display:flex;align-items:flex-start;gap:12px;padding:12px;
    border:2px solid #E2E8F0;border-radius:12px;cursor:pointer;margin-bottom:8px;}
  .radio-opt.sel{border-color:#2066B2;background:#E8F0FA;}
  .radio-opt strong{display:block;font-size:.875rem;color:#1A202C;}
  .radio-opt p{font-size:.786rem;color:#718096;margin-top:2px;}
  .confirm-strip{background:#FEF6EC;border-radius:6px;padding:12px;margin:16px 0;}
  .confirm-chk{display:flex;align-items:flex-start;gap:8px;font-size:.857rem;cursor:pointer;}
  .award-actions{display:flex;justify-content:space-between;align-items:center;margin-top:16px;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .btn:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
  .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
  .bmag{background:#A7288C;color:#fff;}
  .btn-lg{height:48px;font-size:1rem;}
`]})
export class RfxAwardComponent implements OnInit {
  private api    = inject(ApiService);
  private route  = inject(ActivatedRoute);
  private router = inject(Router);
  private dr     = inject(DestroyRef);
  rfxId             = this.route.snapshot.paramMap.get('id');
  rankings          = signal<any[]>([]);
  selectedSupplierId= signal<string|null>(null);
  rationale         = '';
  deliveryMethod    = 'DOCUSIGN';
  confirmed         = false;
  saving            = signal(false);
  canAward = computed(() =>
    !!this.selectedSupplierId() && this.rationale.length >= 100 && this.confirmed);
  ngOnInit() {
    this.api.getData<any>(`/rfx/${this.rfxId}/evaluation/rankings`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.rankings.set(d ?? []) });
  }
  award() {
    if (!this.canAward()) return;
    this.saving.set(true);
    this.api.post(`/rfx/${this.rfxId}/award`, {
      winningSupplierId: this.selectedSupplierId(),
      awardRationale: this.rationale,
      deliveryMethod: this.deliveryMethod
    }).pipe(takeUntilDestroyed(this.dr)).subscribe({
      next: () => { this.saving.set(false); this.router.navigate(['/rfx', this.rfxId]); },
      error: () => this.saving.set(false)
    });
  }
}

// ─── RFX Q&A ─────────────────────────────────────────────────────────────────
@Component({ selector:'rfx-rfx-qa', standalone:true, imports:SHARED, template:`
<div>
  <a [routerLink]="['/rfx', rfxId]" class="back">← Back to RFX</a>
  <div class="ph"><h1 class="pt">Q&A Management</h1>
    <button class="btn bs">Close Q&A Period</button>
  </div>
  <div class="qa-list">
    @for (q of questions(); track q.id) {
      <div class="qa-card" [class.answered]="q.answer">
        <div class="qa-hdr">
          <span class="q-num">Q{{ q.sequenceNumber }}</span>
          @if (q.topicClassification) {
            <span class="topic">{{ q.topicClassification }}</span>
          }
          <span style="font-size:.786rem;color:#A0AEC0;margin-left:auto">
            {{ q.createdAt | date:'MMM d' }}
          </span>
          <span [class]="q.answer ? 'answered' : 'pending'">
            {{ q.answer ? '✓ Answered' : '⏳ Pending' }}
          </span>
        </div>
        <p class="q-text">{{ q.questionText }}</p>
        @if (q.answer) {
          <div class="ans-block">
            <div class="ans-lbl">Published Answer</div>
            <div class="ans-text">{{ q.answer.answerText }}</div>
          </div>
        } @else {
          <textarea class="fi ta" rows="3" [(ngModel)]="q._draft"
                    placeholder="Write official answer…"></textarea>
          <button class="btn bp btn-sm" (click)="publishAnswer(q)">Publish Answer →</button>
        }
      </div>
    }
  </div>
</div>`, styles:[`
  .back{font-size:.857rem;color:#2066B2;text-decoration:none;display:block;margin-bottom:12px;}
  .ph{display:flex;justify-content:space-between;align-items:center;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .qa-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:20px;margin-bottom:14px;}
  .qa-card.answered{border-left:4px solid #1A6B3A;}
  .qa-hdr{display:flex;align-items:center;gap:10px;margin-bottom:12px;flex-wrap:wrap;}
  .q-num{background:#2066B2;color:#fff;font-size:.714rem;font-weight:700;padding:2px 8px;border-radius:3px;}
  .topic{background:#E8F0FA;color:#2066B2;font-size:.714rem;padding:2px 8px;border-radius:3px;}
  .q-text{font-size:.929rem;color:#1A202C;line-height:1.65;margin-bottom:12px;}
  .ans-block{background:#EAF6ED;border-radius:8px;padding:14px;}
  .ans-lbl{font-size:.714rem;font-weight:700;color:#1A6B3A;text-transform:uppercase;margin-bottom:6px;}
  .ans-text{font-size:.875rem;color:#2D3748;line-height:1.65;}
  .answered{font-size:.786rem;font-weight:600;color:#1A6B3A;}
  .pending{font-size:.786rem;color:#B85C00;}
  .fi{border:1.5px solid #CBD5E0;border-radius:6px;font-family:inherit;font-size:.875rem;padding:10px 12px;width:100%;margin-bottom:8px;}
  .ta{resize:vertical;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;}
  .bs{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
`]})
export class RfxQaComponent implements OnInit {
  private api   = inject(ApiService);
  private route = inject(ActivatedRoute);
  private dr    = inject(DestroyRef);
  rfxId     = this.route.snapshot.paramMap.get('id');
  questions = signal<any[]>([]);
  ngOnInit() {
    this.api.getData<any>(`/rfx/${this.rfxId}/qa`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.questions.set(d ?? []) });
  }
  publishAnswer(q: any) {
    if (!q._draft?.trim()) return;
    this.api.post(`/rfx/${this.rfxId}/qa/${q.id}/answer`,
      { answerText: q._draft, modifiesScope: false })
      .subscribe({ next: () => this.ngOnInit() });
  }
}

// ─── BID BOARD ───────────────────────────────────────────────────────────────
@Component({ selector:'rfx-bid-board', standalone:true, imports:SHARED, template:`
<div>
  <div class="ph"><div><h1 class="pt">Bid Board</h1>
    <p class="ps">{{ total() }} opportunities matching your profile</p>
  </div></div>
  <div class="bb-layout">
    <div class="filters">
      <div class="ff-title">Match Level</div>
      <select class="fsel" [(ngModel)]="filter.matchLevel" (ngModelChange)="load()">
        <option value="">All</option>
        <option value="HIGH">HIGH MATCH</option>
        <option value="MEDIUM">MEDIUM MATCH</option>
      </select>
      <div class="ff-title" style="margin-top:14px">Type</div>
      <select class="fsel" [(ngModel)]="filter.rfxType" (ngModelChange)="load()">
        <option value="">All Types</option>
        <option value="RFP">RFP</option>
        <option value="RFQ">RFQ</option>
        <option value="RFI">RFI</option>
      </select>
    </div>
    <div>
      @if (loading()) { <div class="loading">Loading…</div> }
      @for (opp of opportunities(); track opp.id) {
        <div class="opp-card" [class]="'opp-' + (opp.matchLevel ?? 'low').toLowerCase()">
          <div class="oc-row1">
            <a [routerLink]="['/marketplace', opp.id]" class="opp-title">{{ opp.title }}</a>
            <span class="match-pill mp-{{ (opp.matchLevel ?? 'low').toLowerCase() }}">
              ● {{ opp.matchLevel ?? 'MATCH' }}
            </span>
          </div>
          <div class="oc-row2">
            <span class="badge bt-{{ opp.rfxType.toLowerCase() }}">{{ opp.rfxType }}</span>
            @for (n of opp.naicsCodes.slice(0,2); track n) {
              <span class="chip">{{ n }}</span>
            }
            @for (r of opp.serviceRegions.slice(0,2); track r) {
              <span class="rchip">{{ r }}</span>
            }
          </div>
          <div class="oc-row3">
            <span class="dl">Closes {{ opp.submissionDeadline | date:'MMM d' }}</span>
            <a [routerLink]="['/marketplace', opp.id]" class="btn bp btn-sm">
              {{ opp.existingBidId ? 'Continue Response' : 'View →' }}
            </a>
          </div>
        </div>
      }
    </div>
  </div>
</div>`, styles:[`
  .ph{display:flex;justify-content:space-between;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;margin-bottom:4px;}
  .ps{font-size:.875rem;color:#718096;}
  .bb-layout{display:grid;grid-template-columns:200px 1fr;gap:20px;}
  .filters{display:flex;flex-direction:column;gap:8px;}
  .ff-title{font-size:.714rem;font-weight:700;color:#718096;text-transform:uppercase;letter-spacing:.06em;}
  .fsel{height:36px;padding:0 10px;border:1.5px solid #E2E8F0;border-radius:6px;
    font-family:inherit;font-size:.857rem;background:#fff;}
  .opp-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:16px 18px;
    margin-bottom:10px;cursor:pointer;}
  .opp-high{border-left:4px solid #1A6B3A;}
  .opp-medium{border-left:4px solid #2066B2;}
  .oc-row1{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;margin-bottom:8px;}
  .opp-title{font-size:.929rem;font-weight:600;color:#2066B2;text-decoration:none;}
  .match-pill{font-size:.786rem;font-weight:700;padding:4px 10px;border-radius:20px;flex-shrink:0;}
  .mp-high{background:#EAF6ED;color:#1A6B3A;}
  .mp-medium{background:#E8F0FA;color:#2066B2;}
  .mp-low{background:#EDF2F7;color:#718096;}
  .oc-row2{display:flex;align-items:center;gap:6px;flex-wrap:wrap;margin-bottom:8px;}
  .oc-row3{display:flex;align-items:center;justify-content:space-between;}
  .dl{font-size:.786rem;color:#718096;}
  .chip{font-size:.75rem;background:#EDF2F7;color:#718096;padding:1px 6px;border-radius:3px;}
  .rchip{font-size:.75rem;background:rgba(167,40,140,.08);color:#A7288C;padding:1px 6px;border-radius:3px;}
  .badge{font-size:.714rem;font-weight:700;padding:2px 7px;border-radius:3px;text-transform:uppercase;}
  .bt-rfp{background:#E8F0FA;color:#1D5FA6;}
  .bt-rfq{background:rgba(167,40,140,.1);color:#A7288C;}
  .loading{padding:40px;text-align:center;color:#718096;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;}
`]})
export class BidBoardComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  loading      = signal(true);
  opportunities= signal<any[]>([]);
  total        = signal(0);
  filter       = { matchLevel: '', rfxType: '', page: 1, pageSize: 25 };
  ngOnInit() { this.load(); }
  load() {
    this.loading.set(true);
    this.api.getData<any>('/marketplace/opportunities', this.filter as any)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({
        next: d => {
          // Defensive against any non-array response shape (e.g. an empty object) —
          // @for requires a real iterable and throws "not a function" otherwise.
          const items = Array.isArray(d?.items) ? d.items : Array.isArray(d) ? d : [];
          this.opportunities.set(items);
          this.total.set(d?.total ?? items.length);
          this.loading.set(false);
        },
        error: () => this.loading.set(false)
      });
  }
}

// ─── OPPORTUNITY DETAIL ───────────────────────────────────────────────────────
@Component({ selector:'rfx-opportunity-detail', standalone:true, imports:SHARED, template:`
<div>
  <a routerLink="/marketplace" class="back">← Bid Board</a>
  @if (opp()) {
    <div class="od-header">
      <div class="title-row">
        <h1 class="opp-title">{{ opp()!.title }}</h1>
        <span class="match-pill mp-{{ (opp()!.matchLevel??'low').toLowerCase() }}">
          ● {{ opp()!.matchLevel ?? 'MATCH' }}
        </span>
      </div>
      <div class="meta-row">
        <span class="mono">{{ opp()!.referenceNumber }}</span>
        <span class="badge bt-{{ opp()!.rfxType.toLowerCase() }}">{{ opp()!.rfxType }}</span>
        @for (n of opp()!.naicsCodes; track n) { <span class="chip">{{ n }}</span> }
        @for (r of opp()!.serviceRegions; track r) { <span class="rchip">{{ r }}</span> }
      </div>
    </div>
    @if (!opp()!.isRedacted) {
      <div class="cc"><h3>Scope of Work</h3>
        <p class="scope-text">{{ opp()!.scopeOfWork }}</p>
      </div>
      <div class="cc" style="margin-top:14px">
        <a [routerLink]="opp()!.existingBidId ? ['/bids', opp()!.existingBidId] : null"
           class="btn bp btn-lg" style="width:100%">
          {{ opp()!.existingBidId ? 'Continue Response →' : 'Start Bid Response' }}
        </a>
      </div>
    } @else {
      <div class="upgrade-box">
        Upgrade to a Regional or National subscription to see the full scope and submit your response.
        <a routerLink="/subscription" class="btn bmag btn-sm" style="margin-top:12px;display:inline-flex">Upgrade →</a>
      </div>
    }
  }
</div>`, styles:[`
  .back{font-size:.857rem;color:#2066B2;text-decoration:none;display:block;margin-bottom:12px;}
  .od-header{margin-bottom:16px;}
  .title-row{display:flex;align-items:flex-start;gap:12px;margin-bottom:8px;}
  .opp-title{font-size:1.4rem;font-weight:700;color:#1A202C;flex:1;}
  .meta-row{display:flex;align-items:center;gap:6px;flex-wrap:wrap;}
  .mono{font-size:.786rem;color:#A0AEC0;font-family:monospace;}
  .chip{font-size:.75rem;background:#EDF2F7;color:#718096;padding:1px 6px;border-radius:3px;}
  .rchip{font-size:.75rem;background:rgba(167,40,140,.08);color:#A7288C;padding:1px 6px;border-radius:3px;}
  .match-pill{font-size:.786rem;font-weight:700;padding:4px 10px;border-radius:20px;flex-shrink:0;}
  .mp-high{background:#EAF6ED;color:#1A6B3A;}
  .mp-medium{background:#E8F0FA;color:#2066B2;}
  .cc{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:22px;}
  .cc h3{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:10px;}
  .scope-text{font-size:.875rem;color:#2D3748;line-height:1.75;white-space:pre-wrap;}
  .upgrade-box{background:rgba(167,40,140,.06);border:1px solid rgba(167,40,140,.2);
    border-radius:12px;padding:24px;text-align:center;font-size:.929rem;color:#2D3748;}
  .badge{font-size:.714rem;font-weight:700;padding:2px 7px;border-radius:3px;text-transform:uppercase;}
  .bt-rfp{background:#E8F0FA;color:#1D5FA6;} .bt-rfq{background:rgba(167,40,140,.1);color:#A7288C;}
  .btn{display:inline-flex;align-items:center;justify-content:center;height:40px;padding:0 16px;
    border-radius:6px;font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .btn-lg{height:48px;font-size:1rem;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bmag{background:#A7288C;color:#fff;}
`]})
export class OpportunityDetailComponent implements OnInit {
  private api   = inject(ApiService);
  private route = inject(ActivatedRoute);
  private dr    = inject(DestroyRef);
  opp = signal<any>(null);
  ngOnInit() {
    const id = this.route.snapshot.paramMap.get('id');
    this.api.getData<any>(`/marketplace/opportunities/${id}`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.opp.set(d) });
  }
}

// ─── WATCHLIST ────────────────────────────────────────────────────────────────
@Component({ selector:'rfx-watchlist', standalone:true, imports:SHARED, template:`
<div>
  <h1 class="pt">Watchlist</h1>
  <p class="ps">Deadline reminders fire at 7d, 3d, and 24h for all saved opportunities.</p>
  <div class="wl-list">
    @for (item of items(); track item.rfxId) {
      <div class="wl-row">
        <div style="flex:1">
          <a [routerLink]="['/marketplace', item.rfxId]" class="wl-title">{{ item.title }}</a>
          <div class="wl-meta">
            <span class="badge bt-{{ item.rfxType.toLowerCase() }}">{{ item.rfxType }}</span>
            <span class="dl">{{ item.deadline | date:'MMM d, yyyy' }}</span>
          </div>
        </div>
        <button class="btn bg btn-sm" (click)="remove(item.rfxId)">Remove</button>
        <a [routerLink]="['/marketplace', item.rfxId]" class="btn bp btn-sm">View →</a>
      </div>
    }
    @if (items().length === 0) {
      <div class="empty">No saved opportunities. <a routerLink="/marketplace">Browse Bid Board →</a></div>
    }
  </div>
</div>`, styles:[`
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;margin-bottom:4px;}
  .ps{font-size:.875rem;color:#718096;margin-bottom:16px;}
  .wl-list{display:flex;flex-direction:column;gap:2px;}
  .wl-row{display:flex;align-items:center;gap:12px;background:#fff;
    border:1px solid #E2E8F0;border-radius:8px;padding:14px 18px;margin-bottom:6px;}
  .wl-title{font-size:.875rem;font-weight:600;color:#2066B2;text-decoration:none;display:block;margin-bottom:6px;}
  .wl-meta{display:flex;align-items:center;gap:8px;}
  .dl{font-size:.786rem;color:#718096;}
  .badge{font-size:.714rem;font-weight:700;padding:2px 7px;border-radius:3px;text-transform:uppercase;}
  .bt-rfp{background:#E8F0FA;color:#1D5FA6;} .bt-rfq{background:rgba(167,40,140,.1);color:#A7288C;}
  .empty{padding:32px;text-align:center;color:#718096;background:#fff;border-radius:12px;border:1px solid #E2E8F0;}
  .empty a{color:#2066B2;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
`]})
export class WatchlistComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  items = signal<any[]>([]);
  ngOnInit() {
    this.api.getData<any>('/marketplace/watchlist')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.items.set(d ?? []) });
  }
  remove(rfxId: string) {
    this.api.delete(`/marketplace/opportunities/${rfxId}/watchlist`).subscribe({
      next: () => this.items.update(list => list.filter(i => i.rfxId !== rfxId))
    });
  }
}

// ─── BID EDITOR ──────────────────────────────────────────────────────────────
@Component({ selector:'rfx-bid-editor', standalone:true, imports:SHARED, template:`
<div>
  @if (bid()) {
    <div class="bss-bar">
      <div>
        <div class="bss-lbl">Bid Strength Score</div>
        <div class="bss-score" [style.color]="scoreColor()">
          {{ bid()!.bidStrengthScore | number:'1.0-0' }}
        </div>
      </div>
      <div style="flex:1">
        <div class="bss-track">
          <div class="bss-fill" [style.width]="bid()!.bidStrengthScore + '%'"
               [style.background]="scoreColor()"></div>
        </div>
        <div class="bss-sub">Saving automatically every 2 seconds</div>
      </div>
      <div>
        <div class="bss-lbl">Win Probability</div>
        <div class="bss-wp">{{ bid()!.winProbabilityMin }}–{{ bid()!.winProbabilityMax }}%</div>
      </div>
      <button class="btn bmag" (click)="submit()" [disabled]="saving()">
        {{ saving() ? 'Submitting…' : 'Submit Bid' }}
      </button>
    </div>
    <div class="sections">
      @for (section of sections(); track section.name) {
        <div class="section-card">
          <div class="sc-hdr">
            <span class="sc-name">{{ section.name }}
              <span class="sc-wt">({{ section.weight }}%)</span>
            </span>
          </div>
          <textarea class="fi ta" rows="6" [(ngModel)]="responses[section.name]"
                    (ngModelChange)="scheduleAutosave()"
                    [placeholder]="'Respond to: ' + section.name"></textarea>
        </div>
      }
    </div>
  }
</div>`, styles:[`
  .bss-bar{position:sticky;top:64px;z-index:99;background:#fff;border:1px solid #E2E8F0;
    border-radius:12px;padding:14px 18px;margin-bottom:16px;display:flex;
    align-items:center;gap:20px;box-shadow:0 1px 3px rgba(32,102,178,.08);}
  .bss-lbl{font-size:.714rem;font-weight:600;color:#718096;text-transform:uppercase;
    letter-spacing:.06em;margin-bottom:3px;}
  .bss-score{font-size:2.5rem;font-weight:700;line-height:1;}
  .bss-track{height:12px;background:#EDF2F7;border-radius:6px;overflow:hidden;}
  .bss-fill{height:100%;border-radius:6px;transition:width .3s;}
  .bss-sub{font-size:.714rem;color:#A0AEC0;margin-top:3px;}
  .bss-wp{font-size:1.1rem;font-weight:700;color:#2066B2;}
  .sections{display:flex;flex-direction:column;gap:14px;}
  .section-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:18px;}
  .sc-hdr{display:flex;justify-content:space-between;align-items:center;margin-bottom:10px;}
  .sc-name{font-size:.875rem;font-weight:600;color:#1A202C;}
  .sc-wt{font-size:.786rem;color:#718096;font-weight:400;}
  .fi{border:1.5px solid #E2E8F0;border-radius:6px;font-family:inherit;font-size:.857rem;
    padding:10px 12px;width:100%;}
  .ta{resize:vertical;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn:disabled{background:#E2E8F0;color:#A0AEC0;cursor:not-allowed;}
  .bmag{background:#A7288C;color:#fff;}
`]})
export class BidEditorComponent implements OnInit, OnDestroy {
  private api   = inject(ApiService);
  private route = inject(ActivatedRoute);
  private dr    = inject(DestroyRef);
  bid      = signal<any>(null);
  sections  = signal<{ name: string; weight: number }[]>([]);
  saving   = signal(false);
  responses: Record<string, string> = {};
  private autosaveTimer: ReturnType<typeof setTimeout> | undefined;
  ngOnInit() {
    const id = this.route.snapshot.paramMap.get('id');
    this.api.getData<any>(`/bids/${id}`)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({
        next: d => {
          this.bid.set(d);
          this.responses = d.responseSections ?? {};
          // Load eval criteria from the RFX to build response sections
          if (d.rfxId) {
            this.api.getData<any>(`/marketplace/opportunities/${d.rfxId}`)
              .pipe(takeUntilDestroyed(this.dr))
              .subscribe({
                next: rfx => {
                  if (rfx?.evalCriteria?.length) {
                    this.sections.set(rfx.evalCriteria.map((c: any) => ({
                      name: c.name, weight: c.weight
                    })));
                  } else {
                    // Default sections if no criteria available
                    this.sections.set([
                      { name: 'Technical Approach', weight: 40 },
                      { name: 'Price & Value',       weight: 30 },
                      { name: 'Past Performance',    weight: 20 },
                      { name: 'Team Qualifications', weight: 10 },
                    ]);
                  }
                }
              });
          }
        }
      });
  }
  scheduleAutosave() {
    clearTimeout(this.autosaveTimer);
    this.autosaveTimer = setTimeout(() => this.autosave(), 2000);
  }

  ngOnDestroy() {
    clearTimeout(this.autosaveTimer);
  }
  autosave() {
    const id = this.bid()?.id;
    if (!id) return;
    this.api.put(`/bids/${id}`, { responseSections: this.responses })
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.bid.set((d as any).data) });
  }
  submit() {
    this.saving.set(true);
    const id = this.bid()?.id;
    if (!id) return;
    this.api.post(`/bids/${id}/submit`, {})
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: () => this.saving.set(false), error: () => this.saving.set(false) });
  }
  scoreColor() {
    const s = this.bid()?.bidStrengthScore ?? 0;
    return s >= 70 ? '#1A6B3A' : s >= 45 ? '#2066B2' : '#B85C00';
  }
}

// ─── MY BIDS ─────────────────────────────────────────────────────────────────
@Component({ selector:'rfx-my-bids', standalone:true, imports:SHARED, template:`
<div>
  <div class="ph"><h1 class="pt">My Bids</h1>
    <a routerLink="/marketplace" class="btn bp">Browse Bid Board</a>
  </div>
  <div class="bid-table">
    @for (bid of bids(); track bid.id) {
      <div class="bid-row">
        <div style="flex:1">
          <div class="bid-title">{{ bid.rfxTitle }}</div>
          <div class="bid-meta">
            <span class="status-chip s-{{ bid.status.toLowerCase() }}">{{ bid.status }}</span>
            <span class="mono">{{ bid.rfxReferenceNumber }}</span>
          </div>
        </div>
        <div class="score-ring"
             [style.borderColor]="scoreColor(bid.bidStrengthScore)"
             [style.color]="scoreColor(bid.bidStrengthScore)">
          {{ bid.bidStrengthScore | number:'1.0-0' }}
        </div>
        <div>
          @if (bid.status === 'DRAFT' || bid.status === 'STARTED') {
            <a [routerLink]="['/bids', bid.id]" class="btn bp btn-sm">Continue →</a>
          } @else if (bid.status === 'SUBMITTED') {
            <a [routerLink]="['/bids', bid.id]" class="btn bs btn-sm">View Submission</a>
          } @else if (bid.status === 'DECLINED' && bid.aiDebrief) {
            <a [routerLink]="['/bids', bid.id]" class="btn bg btn-sm">View Debrief</a>
          }
        </div>
      </div>
    }
    @if (bids().length === 0) {
      <div class="empty">No bids yet. <a routerLink="/marketplace">Find opportunities →</a></div>
    }
  </div>
</div>`, styles:[`
  .ph{display:flex;justify-content:space-between;align-items:center;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .bid-table{display:flex;flex-direction:column;gap:2px;}
  .bid-row{display:flex;align-items:center;gap:16px;background:#fff;border:1px solid #E2E8F0;
    border-radius:8px;padding:14px 18px;margin-bottom:6px;}
  .bid-title{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:5px;}
  .bid-meta{display:flex;align-items:center;gap:10px;}
  .mono{font-size:.786rem;color:#A0AEC0;font-family:monospace;}
  .status-chip{font-size:.75rem;font-weight:600;padding:2px 8px;border-radius:3px;}
  .s-submitted{background:#EAF6ED;color:#1A6B3A;}
  .s-draft,.s-started{background:#EDF2F7;color:#4A5568;}
  .s-awarded{background:#EAF6ED;color:#1A6B3A;}
  .s-declined{background:#FDF0EE;color:#8B1A1A;}
  .score-ring{width:44px;height:44px;border-radius:50%;border:3px solid;
    display:flex;align-items:center;justify-content:center;font-size:.875rem;font-weight:700;
    flex-shrink:0;}
  .empty{padding:32px;text-align:center;color:#718096;background:#fff;
    border:1px solid #E2E8F0;border-radius:12px;}
  .empty a{color:#2066B2;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bs{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
  .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
`]})
export class MyBidsComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  bids = signal<any[]>([]);
  ngOnInit() {
    this.api.getData<any>('/bids')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.bids.set(d ?? []) });
  }
  scoreColor(s: number) { return s >= 70 ? '#1A6B3A' : s >= 45 ? '#2066B2' : '#B85C00'; }
}

// ─── SUPPLIER PROFILE ────────────────────────────────────────────────────────
@Component({ selector:'rfx-supplier-profile', standalone:true, imports:SHARED, template:`
<div>
  <div class="ph"><h1 class="pt">Supplier Passport</h1>
    <button class="btn bp" (click)="save()">Save Changes</button>
  </div>
  <div class="profile-layout">
    <div class="comp-sidebar">
      <div class="comp-pct">{{ profile()?.profileCompletenessPct ?? 0 }}%</div>
      <div class="comp-lbl">Profile Completeness</div>
    </div>
    <div>
      @if (profile()) {
        <div class="cc"><h3>Company Information</h3>
          <div class="fg"><label class="fl">Company Name</label>
            <input class="fi" [(ngModel)]="edits.companyName"></div>
          <div class="fg"><label class="fl">Description (150+ chars)</label>
            <textarea class="fi ta" rows="3" [(ngModel)]="edits.description"></textarea></div>
          <div class="fg"><label class="fl">Website</label>
            <input class="fi" [(ngModel)]="edits.website"></div>
        </div>
        <div class="cc" style="margin-top:14px"><h3>Document Vault</h3>
          @for (doc of profile()!.documents; track doc.id) {
            <div class="doc-row">
              <div>
                <div class="doc-name">{{ doc.displayName }}</div>
                <span class="scan-badge" [class]="'scan-' + doc.scanStatus.toLowerCase()">
                  {{ doc.scanStatus }}
                </span>
              </div>
            </div>
          }
          <button class="btn bs btn-sm" style="margin-top:10px">+ Upload Document</button>
        </div>
      }
    </div>
  </div>
</div>`, styles:[`
  .ph{display:flex;justify-content:space-between;align-items:center;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .profile-layout{display:grid;grid-template-columns:220px 1fr;gap:20px;}
  .comp-sidebar{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:20px;
    text-align:center;height:fit-content;}
  .comp-pct{font-size:2.5rem;font-weight:700;color:#2066B2;}
  .comp-lbl{font-size:.857rem;color:#718096;margin-top:4px;}
  .cc{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:20px;}
  .cc h3{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:14px;}
  .fg{display:flex;flex-direction:column;gap:5px;margin-bottom:12px;}
  .fl{font-size:.714rem;font-weight:600;color:#718096;text-transform:uppercase;letter-spacing:.06em;}
  .fi{border:1.5px solid #CBD5E0;border-radius:6px;font-family:inherit;font-size:.875rem;
    padding:0 12px;height:40px;}
  .ta{height:auto;padding:10px 12px;resize:vertical;}
  .doc-row{padding:8px 0;border-bottom:1px solid #F7F9FC;}
  .doc-name{font-size:.875rem;font-weight:500;color:#1A202C;}
  .scan-badge{font-size:.714rem;font-weight:600;padding:2px 6px;border-radius:3px;}
  .scan-clean{background:#EAF6ED;color:#1A6B3A;}
  .scan-pending{background:#FEF6EC;color:#B85C00;}
  .scan-infected{background:#FDF0EE;color:#8B1A1A;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bs{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
`]})
export class SupplierProfileComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  profile = signal<any>(null);
  edits: {
    companyName?: string;
    description?: string;
    website?: string;
    yearFounded?: number;
    companySize?: string;
    annualRevenueRange?: string;
    naicsCodes?: string[];
    regions?: string[];
  } = {};
  ngOnInit() {
    this.api.getData<any>('/supplier/profile')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => { this.profile.set(d); this.edits = { ...d }; } });
  }
  save() {
    this.api.put('/supplier/profile', this.edits)
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.profile.set((d as any).data) });
  }
}

// ─── SUPPLIER DIRECTORY ───────────────────────────────────────────────────────
@Component({ selector:'rfx-supplier-directory', standalone:true, imports:SHARED, template:`
<div>
  <div class="ph"><h1 class="pt">Supplier Directory</h1>
    <button class="btn bp">Invite New Supplier</button>
  </div>
  <div class="sup-list">
    @for (sup of suppliers(); track sup.id) {
      <div class="sup-row">
        <div style="flex:1">
          <div class="sup-name">{{ sup.companyName }}
            @if (sup.verifiedBadgeStatus === 'ACTIVE') {
              <span class="ver-badge">✓ Verified</span>
            }
            @if (sup.isPreferred) { <span class="pref-badge">⭐ Preferred</span> }
            @if (sup.nmsdc)       { <span class="mbe-badge">MBE</span> }
          </div>
          <div class="sup-meta">
            @for (n of sup.naicsCodes.slice(0,2); track n) { <span class="chip">{{ n }}</span> }
            @for (r of sup.regions.slice(0,2); track r) { <span class="rchip">{{ r }}</span> }
          </div>
          <div class="sup-stats">
            <span>Bids: <strong>{{ sup.totalBids }}</strong></span>
            <span>Awards: <strong>{{ sup.totalAwards }}</strong></span>
            <span>Win Rate: <strong>{{ sup.winRate | number:'1.1-1' }}%</strong></span>
          </div>
        </div>
        <div class="sup-actions">
          <button class="btn bp btn-sm">Invite to RFX</button>
          <button class="btn bg btn-sm" (click)="togglePreferred(sup)">
            {{ sup.isPreferred ? 'Remove Preferred' : '⭐ Mark Preferred' }}
          </button>
        </div>
      </div>
    }
  </div>
</div>`, styles:[`
  .ph{display:flex;justify-content:space-between;align-items:center;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .sup-list{display:flex;flex-direction:column;gap:6px;}
  .sup-row{display:flex;align-items:flex-start;gap:16px;background:#fff;
    border:1px solid #E2E8F0;border-radius:8px;padding:14px 18px;}
  .sup-name{font-size:.929rem;font-weight:700;color:#1A202C;margin-bottom:6px;display:flex;align-items:center;gap:6px;flex-wrap:wrap;}
  .ver-badge{background:#EAF6ED;color:#1A6B3A;font-size:.714rem;font-weight:700;padding:2px 7px;border-radius:3px;}
  .pref-badge{background:rgba(0,192,255,.1);color:#2066B2;font-size:.714rem;font-weight:600;padding:2px 7px;border-radius:3px;}
  .mbe-badge{background:rgba(167,40,140,.1);color:#A7288C;font-size:.714rem;font-weight:600;padding:2px 7px;border-radius:3px;}
  .sup-meta{display:flex;align-items:center;gap:6px;flex-wrap:wrap;margin-bottom:6px;}
  .chip{font-size:.75rem;background:#EDF2F7;color:#718096;padding:1px 6px;border-radius:3px;}
  .rchip{font-size:.75rem;background:rgba(167,40,140,.08);color:#A7288C;padding:1px 6px;border-radius:3px;}
  .sup-stats{display:flex;gap:16px;font-size:.857rem;color:#718096;}
  .sup-stats strong{color:#1A202C;}
  .sup-actions{display:flex;align-items:center;gap:8px;flex-shrink:0;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
`]})
export class SupplierDirectoryComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  suppliers = signal<any[]>([]);
  ngOnInit() {
    this.api.getData<any>('/suppliers')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.suppliers.set(d ?? []) });
  }
  togglePreferred(sup: any) {
    this.api.post(`/suppliers/${sup.id}/preferred`, { isPreferred: !sup.isPreferred })
      .subscribe({ next: () => sup.isPreferred = !sup.isPreferred });
  }
}

// ─── ANALYTICS DASHBOARD ─────────────────────────────────────────────────────
@Component({ selector:'rfx-analytics-dashboard', standalone:true, imports:SHARED, template:`
<div>
  <div class="ph"><h1 class="pt">{{ auth.isBuyer() ? 'Procurement' : 'Performance' }} Analytics</h1>
    <select class="period-sel" [(ngModel)]="period" (ngModelChange)="load()">
      <option value="1m">Last Month</option>
      <option value="3m">Last 3 Months</option>
      <option value="12m">Last 12 Months</option>
      <option value="ytd">Year to Date</option>
    </select>
  </div>
  @if (summary()) {
    <div class="ns-card">
      <div class="ns-lbl">★ {{ auth.isBuyer() ? 'B-02 — Competitive Bid Rate' : 'S-02 — Win Rate' }}</div>
      <div class="ns-val">{{ summary()!.northStar | number:'1.1-1' }}%</div>
    </div>
    <div class="measures-grid">
      @for (m of summary()!.measures.slice(0,12); track m.key) {
        <div class="m-card">
          <div class="m-id">{{ m.key }}</div>
          <div class="m-lbl">{{ m.label }}</div>
          <div class="m-val">{{ m.value | number:'1.1-1' }}</div>
        </div>
      }
    </div>
  }
</div>`, styles:[`
  .ph{display:flex;justify-content:space-between;align-items:center;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .period-sel{height:36px;padding:0 12px;border:1.5px solid #E2E8F0;border-radius:6px;
    font-family:inherit;font-size:.875rem;background:#fff;}
  .ns-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:28px;
    margin-bottom:20px;}
  .ns-lbl{font-size:.786rem;font-weight:600;color:#718096;text-transform:uppercase;
    letter-spacing:.04em;margin-bottom:10px;}
  .ns-val{font-size:4rem;font-weight:700;color:#2066B2;line-height:1;}
  .measures-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:12px;}
  .m-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:16px;}
  .m-id{font-size:.686rem;font-weight:700;color:#2066B2;margin-bottom:4px;}
  .m-lbl{font-size:.786rem;color:#718096;margin-bottom:8px;line-height:1.4;}
  .m-val{font-size:1.5rem;font-weight:700;color:#1A202C;}
`]})
export class AnalyticsDashboardComponent implements OnInit {
  private api = inject(ApiService);
  auth        = inject(AuthService);
  private dr  = inject(DestroyRef);
  summary = signal<any>(null);
  period  = '12m';
  ngOnInit() { this.load(); }
  load() {
    const endpoint = this.auth.isBuyer() ? '/analytics/buyer/summary' : '/analytics/supplier/summary';
    this.api.getData<any>(endpoint, { period: this.period })
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.summary.set(d) });
  }
}

// ─── NOTIFICATIONS ────────────────────────────────────────────────────────────
@Component({ selector:'rfx-notifications', standalone:true, imports:SHARED, template:`
<div>
  <div class="ph"><h1 class="pt">Notifications</h1>
    <div style="display:flex;gap:8px">
      <button class="btn bg btn-sm" (click)="markAll()">Mark All Read</button>
      <a routerLink="/notifications/preferences" class="btn bg btn-sm">Preferences</a>
    </div>
  </div>
  <div class="notif-list">
    @for (n of notifications(); track n.id) {
      <div class="notif-row" [class.unread]="!n.isRead" (click)="markRead(n)">
        <div class="notif-body">
          <div class="notif-title">{{ n.title }}</div>
          <div class="notif-msg">{{ n.message }}</div>
          <div class="notif-time">{{ n.createdAt | date:'MMM d, h:mm a' }}</div>
        </div>
        @if (!n.isRead) { <div class="unread-dot"></div> }
      </div>
    }
  </div>
</div>`, styles:[`
  .ph{display:flex;justify-content:space-between;align-items:center;margin-bottom:20px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;}
  .notif-list{display:flex;flex-direction:column;gap:4px;}
  .notif-row{display:flex;align-items:flex-start;gap:12px;background:#fff;
    border:1px solid #E2E8F0;border-radius:8px;padding:14px 16px;cursor:pointer;}
  .notif-row.unread{background:#E8F0FA;border-color:rgba(32,102,178,.15);}
  .notif-body{flex:1;}
  .notif-title{font-size:.875rem;font-weight:600;color:#1A202C;margin-bottom:3px;}
  .notif-msg{font-size:.857rem;color:#718096;margin-bottom:4px;}
  .notif-time{font-size:.786rem;color:#A0AEC0;}
  .unread-dot{width:8px;height:8px;border-radius:50%;background:#2066B2;flex-shrink:0;margin-top:4px;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;text-decoration:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
`]})
export class NotificationsComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  notifications = signal<any[]>([]);
  ngOnInit() {
    this.api.getData<any>('/notifications')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.notifications.set(d ?? []) });
  }
  markRead(n: any) {
    if (n.isRead) return;
    this.api.put(`/notifications/${n.id}/read`, {}).subscribe({ next: () => n.isRead = true });
  }
  markAll() { this.api.put('/notifications/read-all', {}).subscribe({ next: () => this.ngOnInit() }); }
}

// ─── NOTIFICATION PREFERENCES ────────────────────────────────────────────────
@Component({ selector:'rfx-notification-preferences', standalone:true, imports:SHARED, template:`
<div>
  <a routerLink="/notifications" class="back">← Notifications</a>
  <h1 class="pt">Notification Preferences</h1>
  <div class="pref-table">
    <div class="pref-hdr"><span>Type</span><span>In-App</span><span>Email</span></div>
    @for (p of prefs(); track p.notificationType) {
      <div class="pref-row">
        <span class="pref-name">{{ formatType(p.notificationType) }}</span>
        <div class="tog-wrap">
          <div class="tog" [class.on]="p.inApp" (click)="p.inApp = !p.inApp">
            <div class="knob"></div>
          </div>
        </div>
        <div class="tog-wrap">
          <div class="tog" [class.on]="p.email" (click)="p.email = !p.email">
            <div class="knob"></div>
          </div>
        </div>
      </div>
    }
  </div>
  <button class="btn bp" style="margin-top:16px" (click)="save()">Save Preferences</button>
</div>`, styles:[`
  .back{font-size:.857rem;color:#2066B2;text-decoration:none;display:block;margin-bottom:12px;}
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;margin-bottom:20px;}
  .pref-table{border:1px solid #E2E8F0;border-radius:12px;overflow:hidden;background:#fff;}
  .pref-hdr{display:grid;grid-template-columns:1fr 100px 100px;padding:10px 16px;
    background:#F7F9FC;font-size:.714rem;font-weight:700;color:#718096;
    text-transform:uppercase;border-bottom:1px solid #E2E8F0;}
  .pref-row{display:grid;grid-template-columns:1fr 100px 100px;padding:14px 16px;
    border-bottom:1px solid #EDF2F7;align-items:center;}
  .pref-row:last-child{border:none;}
  .pref-name{font-size:.875rem;font-weight:600;color:#1A202C;}
  .tog-wrap{display:flex;align-items:center;justify-content:center;}
  .tog{width:36px;height:20px;background:#CBD5E0;border-radius:10px;cursor:pointer;
    display:flex;align-items:center;padding:2px;transition:.15s;}
  .tog.on{background:#2066B2;}
  .knob{width:16px;height:16px;background:#fff;border-radius:50%;transition:.15s;}
  .tog.on .knob{margin-left:auto;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .bp{background:#2066B2;color:#fff;}
`]})
export class NotificationPreferencesComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  prefs = signal<any[]>([]);
  ngOnInit() {
    this.api.getData<any>('/notifications/preferences')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.prefs.set(d ?? []) });
  }
  save() { this.api.put('/notifications/preferences', { preferences: this.prefs() }).subscribe(); }
  formatType(t: string) {
    return t.replace(/_/g, ' ').toLowerCase().replace(/\b\w/g, c => c.toUpperCase());
  }
}

// ─── SUBSCRIPTION ─────────────────────────────────────────────────────────────
@Component({ selector:'rfx-subscription', standalone:true, imports:SHARED, template:`
<div>
  <h1 class="pt">Subscription</h1>
  @if (status()) {
    <div class="current-plan">
      <div>
        <div class="plan-name">{{ tierLabel(status()!.tier) }}</div>
        <p class="plan-sub">{{ status()!.billingCycle }} billing · Renews {{ status()!.renewalDate | date:'MMM d, yyyy' }}</p>
      </div>
      <button class="btn bg btn-sm">Cancel</button>
    </div>
  }
  <div class="plan-grid">
    @for (plan of plans; track plan.id) {
      <div class="plan-card" [class.popular]="plan.popular" [class.current]="status()?.tier === plan.id">
        @if (plan.popular) { <div class="pop-tag">Most Popular</div> }
        <div class="plan-name-big">{{ plan.name }}</div>
        <div class="plan-price">{{ plan.price }}<span class="plan-period">/mo</span></div>
        <div class="plan-features">
          @for (f of plan.features; track f) { <div class="pf">✓ {{ f }}</div> }
        </div>
        @if (plan.id !== 'free_account') {
          <button class="btn btn-sm" [class.bp]="plan.popular" [class.bs]="!plan.popular"
                  style="width:100%;margin-top:14px">
            {{ status()?.tier === plan.id ? 'Current Plan' : 'Select Plan' }}
          </button>
        }
      </div>
    }
  </div>
  <div class="stripe-note">
    Payment integration available in Sprint 3. Backend POST /api/v1/subscription/create is ready.
  </div>
</div>`, styles:[`
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;margin-bottom:20px;}
  .current-plan{background:#E8F0FA;border:1px solid rgba(32,102,178,.2);border-radius:12px;
    padding:16px;display:flex;align-items:center;justify-content:space-between;margin-bottom:20px;}
  .plan-name{font-size:.929rem;font-weight:700;color:#2066B2;}
  .plan-sub{font-size:.786rem;color:#718096;margin-top:2px;}
  .plan-grid{display:grid;grid-template-columns:repeat(3,1fr);gap:14px;margin-bottom:20px;}
  .plan-card{background:#fff;border:2px solid #E2E8F0;border-radius:12px;padding:22px;position:relative;}
  .plan-card.popular{border-color:#A7288C;}
  .plan-card.current{border-color:#2066B2;box-shadow:0 0 0 3px rgba(32,102,178,.1);}
  .pop-tag{position:absolute;top:-1px;right:18px;background:#A7288C;color:#fff;
    font-size:.686rem;font-weight:700;padding:2px 8px;border-radius:0 0 6px 6px;}
  .plan-name-big{font-size:.929rem;font-weight:700;color:#1A202C;margin-bottom:6px;}
  .plan-price{font-size:2rem;font-weight:700;color:#2066B2;line-height:1;}
  .plan-period{font-size:.857rem;color:#718096;}
  .plan-features{margin-top:12px;display:flex;flex-direction:column;gap:5px;}
  .pf{font-size:.8rem;color:#4A5568;}
  .stripe-note{background:#EDF2F7;border-radius:8px;padding:14px;font-size:.875rem;color:#718096;}
  .btn{display:inline-flex;align-items:center;justify-content:center;height:40px;padding:0 16px;
    border-radius:6px;font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bs{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
  .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
`]})
export class SubscriptionComponent implements OnInit {
  private api = inject(ApiService);
  private dr  = inject(DestroyRef);
  status = signal<any>(null);
  plans = [
    { id:'free_account', name:'Free Account', price:'$0', popular:false,
      features:['Bid Board (titles only)','Match level alerts','Unlimited watchlist'] },
    { id:'regional', name:'Regional', price:'$149', popular:true,
      features:['Full details in your region','Submit bid responses','Live Bid Strength coaching','Up to 5 team members'] },
    { id:'national', name:'National', price:'$399', popular:false,
      features:['All regions nationwide','Unlimited team members','Priority alerts'] }
  ];
  ngOnInit() {
    this.api.getData<any>('/supplier/subscription')
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({ next: d => this.status.set(d) });
  }
  tierLabel(t: string) {
    return ({ free_account:'Free Account', regional:'Regional', national:'National' })[t] ?? t;
  }
}

// ─── SETTINGS ─────────────────────────────────────────────────────────────────
@Component({ selector:'rfx-settings', standalone:true, imports:SHARED, template:`
<div>
  <h1 class="pt">Settings</h1>
  <div class="settings-layout">
    <div class="settings-nav">
      <button class="sn-item" [class.active]="tab()==='profile'" (click)="tab.set('profile')">Profile</button>
      <button class="sn-item" [class.active]="tab()==='password'" (click)="tab.set('password')">Password</button>
      <button class="sn-item" [class.active]="tab()==='privacy'" (click)="tab.set('privacy')">Privacy</button>
    </div>
    <div class="settings-panel">
      @if (tab() === 'profile') {
        <h2>Profile</h2>
        <div class="fg"><label class="fl">Full Name</label>
          <input class="fi" [(ngModel)]="profileForm.fullName"></div>
        <div class="fg"><label class="fl">Work Email</label>
          <input class="fi" [(ngModel)]="profileForm.email"></div>
        <div class="fg"><label class="fl">Phone</label>
          <input class="fi" [(ngModel)]="profileForm.phone"></div>
        <button class="btn bp btn-sm">Save Changes</button>
      }
      @if (tab() === 'password') {
        <h2>Change Password</h2>
        <div class="fg"><label class="fl">Current Password</label>
          <input class="fi" type="password"></div>
        <div class="fg"><label class="fl">New Password</label>
          <input class="fi" type="password"></div>
        <div class="fg"><label class="fl">Confirm New Password</label>
          <input class="fi" type="password"></div>
        <button class="btn bp btn-sm">Update Password</button>
      }
      @if (tab() === 'privacy') {
        <h2>Privacy & Data</h2>
        <div class="data-action">
          <div><strong>Export My Data</strong>
            <p>Download all your data. Delivered within 24 hours.</p></div>
          <button class="btn bg btn-sm">Request Export</button>
        </div>
        <div class="data-action danger" style="margin-top:10px">
          <div><strong style="color:#8B1A1A">Delete Account</strong>
            <p>Permanently remove your account. Cannot be undone.</p></div>
          <button class="btn danger-btn btn-sm">Delete</button>
        </div>
      }
    </div>
  </div>
</div>`, styles:[`
  .pt{font-size:1.4rem;font-weight:700;color:#2066B2;margin-bottom:20px;}
  .settings-layout{display:grid;grid-template-columns:160px 1fr;gap:20px;}
  .settings-nav{display:flex;flex-direction:column;gap:2px;}
  .sn-item{display:flex;align-items:center;padding:9px 12px;border:none;background:none;
    border-radius:6px;cursor:pointer;font-size:.875rem;color:#4A5568;text-align:left;}
  .sn-item.active{background:#E8F0FA;color:#2066B2;font-weight:600;}
  .settings-panel{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:24px;}
  .settings-panel h2{font-size:1.1rem;font-weight:700;color:#1A202C;margin-bottom:20px;}
  .fg{display:flex;flex-direction:column;gap:5px;margin-bottom:14px;}
  .fl{font-size:.714rem;font-weight:600;color:#718096;text-transform:uppercase;letter-spacing:.06em;}
  .fi{height:40px;padding:0 12px;border:1.5px solid #CBD5E0;border-radius:6px;
    font-family:inherit;font-size:.929rem;color:#1A202C;}
  .data-action{display:flex;align-items:center;justify-content:space-between;gap:14px;
    padding:14px 16px;border:1px solid #E2E8F0;border-radius:8px;}
  .data-action strong{display:block;font-size:.875rem;color:#1A202C;}
  .data-action p{font-size:.786rem;color:#718096;margin-top:2px;}
  .data-action.danger{border-color:#FDF0EE;}
  .btn{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:6px;
    font-size:.875rem;font-weight:600;cursor:pointer;border:none;}
  .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
  .bp{background:#2066B2;color:#fff;} .bg{background:transparent;color:#2D3748;border:1.5px solid #CBD5E0;}
  .danger-btn{background:transparent;color:#8B1A1A;border:1.5px solid #8B1A1A;}
`]})
export class SettingsComponent {
  tab         = signal('profile');
  profileForm = { fullName: '', email: '', phone: '' };
}
