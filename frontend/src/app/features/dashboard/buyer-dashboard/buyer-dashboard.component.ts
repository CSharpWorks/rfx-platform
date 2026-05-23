import { Component, inject, signal, computed, OnInit, DestroyRef } from '@angular/core';
import { CommonModule }       from '@angular/common';
import { RouterModule }       from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ApiService }         from '../../../core/services/api.service';
import { AuthService }        from '../../../core/services/auth.service';

interface KpiCard { label: string; value: string; delta?: string; up?: boolean; alert?: boolean; }
interface RfxRow  { id: string; ref: string; title: string; type: string; status: string;
                    bids: number; invited: number; daysLeft: number | null; urgent: boolean; }

@Component({
  selector:   'rfx-buyer-dashboard',
  standalone: true,
  imports:    [CommonModule, RouterModule],
  template: `
<div>
  <div class="page-header">
    <div>
      <h1 class="page-title">Welcome back, {{ firstName() }}</h1>
      <p class="page-sub">
        {{ auth.isBuyer() ? auth.user()?.tenantName : auth.user()?.companyName }}
        · {{ auth.isBuyer() ? 'Procurement Dashboard' : 'Supplier Dashboard' }} · {{ today }}
      </p>
    </div>
    @if (auth.isBuyer()) {
      <a routerLink="/rfx/new" class="btn btn-primary">
        <span class="mi">add</span> Create RFX
      </a>
    } @else {
      <a routerLink="/marketplace" class="btn btn-primary">
        <span class="mi">storefront</span> Browse Bid Board
      </a>
    }
  </div>

  <!-- KPI CARDS -->
  <div class="kpi-grid">
    @for (kpi of kpis(); track kpi.label) {
      <div class="kpi-card" [class.alert]="kpi.alert">
        <div class="kpi-label">{{ kpi.label }}</div>
        <div class="kpi-value">{{ kpi.value }}</div>
        @if (kpi.delta) {
          <div class="kpi-delta" [class.up]="kpi.up" [class.down]="!kpi.up">
            {{ kpi.delta }}
          </div>
        }
      </div>
    }
  </div>

  <!-- INSIGHT ALERTS -->
  @for (insight of insights(); track insight.title) {
    <div class="insight" [class]="'insight-' + insight.severity.toLowerCase()">
      <span class="mi">{{ insightIcon(insight.severity) }}</span>
      <div style="flex:1">
        <strong>{{ insight.title }}</strong>
        <span style="margin-left:8px">{{ insight.description }}</span>
      </div>
      @if (insight.actionUrl) {
        <a [routerLink]="insight.actionUrl" class="btn btn-sm btn-warning">View →</a>
      }
    </div>
  }

  <!-- ACTIVE RFX TABLE — buyer-only; RFX events belong to a tenant, suppliers use
       Bid Board / My Bids in the sidebar instead -->
  @if (auth.isBuyer()) {
    <div class="table-card">
      <div class="table-header">
        <span class="table-title">Active RFX Events</span>
        <a routerLink="/rfx" class="btn btn-sm btn-secondary">View All →</a>
      </div>
      @if (loading()) {
        <div class="loading-row">Loading…</div>
      } @else {
        <table class="data-table">
          <thead>
            <tr>
              <th>RFX Event</th>
              <th>Type</th>
              <th>Status</th>
              <th class="num">Bids</th>
              <th>Deadline</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            @for (row of rfxRows(); track row.id) {
              <tr [class.urgent-row]="row.urgent">
                <td>
                  <div class="rfx-title">{{ row.title }}</div>
                  <div class="rfx-ref">{{ row.ref }}</div>
                </td>
                <td><span class="badge badge-type badge-{{ row.type.toLowerCase() }}">{{ row.type }}</span></td>
                <td><span class="status-dot" [class]="statusClass(row.status)">{{ row.status }}</span></td>
                <td class="num" [class.low-bids]="row.bids < 3">{{ row.bids }}</td>
                <td [class.urgent-text]="row.urgent">
                  {{ row.daysLeft !== null ? row.daysLeft + ' days' : 'Closed' }}
                </td>
                <td>
                  <a [routerLink]="'/rfx/' + row.id" class="btn btn-sm btn-secondary">View →</a>
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
    </div>
  }
</div>`,
  styles: [`
    .page-header{display:flex;align-items:flex-start;justify-content:space-between;margin-bottom:24px;}
    .page-title{font-size:1.571rem;font-weight:700;color:#2066B2;margin-bottom:4px;}
    .page-sub{font-size:.875rem;color:#718096;}
    .kpi-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin-bottom:20px;}
    .kpi-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:18px;
      box-shadow:0 1px 3px rgba(32,102,178,.08);}
    .kpi-card.alert{border-color:#B85C00;background:#FEF6EC;}
    .kpi-label{font-size:.714rem;font-weight:600;color:#718096;text-transform:uppercase;
      letter-spacing:.04em;margin-bottom:8px;}
    .kpi-value{font-size:1.857rem;font-weight:700;color:#1A202C;line-height:1;margin-bottom:6px;}
    .kpi-delta{font-size:.786rem;font-weight:500;}
    .kpi-delta.up{color:#1A6B3A;} .kpi-delta.down{color:#8B1A1A;}
    .insight{display:flex;align-items:center;gap:12px;padding:12px 16px;border-radius:8px;
      margin-bottom:10px;}
    .insight-action{background:#E8F0FA;border-left:4px solid #2066B2;}
    .insight-warning{background:#FEF6EC;border-left:4px solid #B85C00;}
    .insight-compliance{background:#FDF0EE;border-left:4px solid #8B1A1A;}
    .mi{font-family:'Material Icons',sans-serif;font-size:20px;flex-shrink:0;}
    .table-card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;overflow:hidden;
      box-shadow:0 1px 3px rgba(32,102,178,.08);}
    .table-header{display:flex;align-items:center;justify-content:space-between;
      padding:16px 20px;border-bottom:1px solid #E2E8F0;}
    .table-title{font-size:1rem;font-weight:700;color:#1A202C;}
    .data-table{width:100%;border-collapse:collapse;}
    .data-table th{padding:10px 16px;text-align:left;font-size:.786rem;font-weight:600;
      color:#718096;text-transform:uppercase;letter-spacing:.04em;background:#F7F9FC;
      border-bottom:1px solid #E2E8F0;}
    .data-table td{padding:14px 16px;border-bottom:1px solid #EDF2F7;font-size:.875rem;}
    .data-table tr:last-child td{border:none;}
    .data-table tr.urgent-row{background:#FEF6EC;}
    .rfx-title{font-weight:600;color:#1A202C;}
    .rfx-ref{font-size:.786rem;color:#A0AEC0;font-family:monospace;}
    .badge{font-size:.714rem;font-weight:700;padding:2px 8px;border-radius:4px;
      text-transform:uppercase;letter-spacing:.04em;}
    .badge-rfp{background:#E8F0FA;color:#1D5FA6;}
    .badge-rfq{background:rgba(167,40,140,.1);color:#A7288C;}
    .badge-rfi{background:#EDF2F7;color:#4A5568;}
    .status-dot{font-size:.857rem;font-weight:600;}
    .num{text-align:right;}
    .low-bids{color:#8B1A1A;font-weight:700;}
    .urgent-text{color:#B85C00;font-weight:600;}
    .loading-row{padding:32px;text-align:center;color:#718096;}
    .btn{display:inline-flex;align-items:center;gap:6px;height:40px;padding:0 16px;
      border-radius:6px;font-size:.875rem;font-weight:600;cursor:pointer;border:none;
      text-decoration:none;}
    .btn-primary{background:#2066B2;color:#fff;}
    .btn-secondary{background:#fff;color:#2066B2;border:1.5px solid #2066B2;}
    .btn-sm{height:32px;padding:0 12px;font-size:.8rem;}
    .btn-warning{background:#B85C00;color:#fff;height:32px;padding:0 10px;font-size:.8rem;}
  `]
})
export class BuyerDashboardComponent implements OnInit {
  private api  = inject(ApiService);
  auth         = inject(AuthService);
  private dr   = inject(DestroyRef);

  loading  = signal(true);
  kpis     = signal<KpiCard[]>([]);
  insights = signal<any[]>([]);
  rfxRows  = signal<RfxRow[]>([]);

  today = new Date().toLocaleDateString('en-US', { month: 'long', year: 'numeric' });

  firstName = computed(() => {
    const name = this.auth.user()?.fullName ?? '';
    return name.split(' ')[0] || 'there';
  });

  ngOnInit() {
    this.loadDashboard();
  }

  loadDashboard() {
    // The RFX list and buyer analytics are BuyerOnly on the backend — calling them
    // unconditionally for supplier/free_account users returns 403 Forbidden. This
    // route is shared by both roles, so branch on which summary to fetch.
    const isBuyer = this.auth.isBuyer();
    const summaryPath = isBuyer ? '/analytics/buyer/summary' : '/analytics/supplier/summary';

    this.api.getData<any>(summaryPath, { period: '1m' })
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({
        next: data => {
          this.kpis.set([
            { label: 'Competitive Bid Rate ★', value: `${data?.northStar ?? 0}%`,
              alert: (data?.northStar ?? 0) < 40, delta: 'North Star Metric' },
            { label: 'Active RFX Events',  value: '—' },
            { label: 'Avg Cycle Time',     value: '—d', up: true },
            { label: 'Bids This Month',    value: '—', up: true },
          ]);
          this.insights.set(data?.insights ?? []);
        },
        error: () => {}
      });

    if (!isBuyer) {
      this.loading.set(false);
      return;
    }

    this.api.getData<any>('/rfx', { status: 'PUBLISHED,EVALUATION,QA_OPEN' })
      .pipe(takeUntilDestroyed(this.dr))
      .subscribe({
        next: data => {
          this.rfxRows.set((data?.items ?? []).slice(0, 5).map((r: any) => ({
            id:       r.id,
            ref:      r.referenceNumber,
            title:    r.title,
            type:     r.rfxType,
            status:   r.status,
            bids:     r.bidCount,
            invited:  r.invitedCount,
            daysLeft: r.submissionDeadline
              ? Math.max(0, Math.ceil((new Date(r.submissionDeadline).getTime() - Date.now())
                  / 86400000))
              : null,
            urgent: r.submissionDeadline
              ? (new Date(r.submissionDeadline).getTime() - Date.now()) < 3 * 86400000
              : false
          })));
          this.loading.set(false);
        },
        error: () => this.loading.set(false)
      });
  }

  statusClass(status: string) {
    return ({
      PUBLISHED: 'status-published', EVALUATION: 'status-eval',
      QA_OPEN: 'status-qa', AWARDED: 'status-awarded', CANCELLED: 'status-cancelled'
    })[status] ?? '';
  }

  insightIcon(severity: string) {
    return ({ ACTION: 'bar_chart', WARNING: 'warning_amber', COMPLIANCE: 'flag' })[severity] ?? 'info';
  }
}
