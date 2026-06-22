# Rfx — Enterprise Procurement Intelligence Platform

Rfx is a multi-tenant B2B procurement platform that connects enterprise buyers with
pre-vetted suppliers. Buyers create and run RFx events (RFP/RFQ/RFI) through a
structured lifecycle — draft, publish, Q&A, bid collection, evaluation, and award —
while suppliers discover relevant opportunities through an automated NAICS/region
matching engine, submit bids, and track performance on a subscription-based
marketplace.

---

## Contents

- [Technology Stack](#technology-stack)
- [Repository Structure](#repository-structure)
- [Core Domain Concepts](#core-domain-concepts)
- [Local Development Setup](#local-development-setup)
- [Configuration](#configuration)
- [Database](#database)
- [Match Scoring Algorithm](#match-scoring-algorithm)
- [Bid Strength Score](#bid-strength-score)
- [Subscription Tiers](#subscription-tiers)
- [API Conventions](#api-conventions)
- [Deployment](#deployment)

---

## Technology Stack

| Layer | Technology |
|---|---|
| Backend API | ASP.NET Core (.NET 10), C# |
| ORM | Entity Framework Core 10 |
| Background Jobs | .NET `BackgroundService` worker host |
| Frontend | Angular (standalone components, signals) |
| Database | SQL Server / Azure SQL |
| Cache | Redis (`StackExchange.Redis`) |
| Messaging | Azure Service Bus |
| File Storage | Azure Blob Storage |
| AI Drafting & Evaluation | Anthropic Claude (via `Anthropic.SDK`) |
| Payments | Stripe |
| E-Signature | DocuSign |
| Email | SendGrid |
| Auth | JWT bearer tokens + refresh cookie, BCrypt password hashing |
| Logging | Serilog (console + Application Insights) |
| IaC | Azure Bicep |
| CI/CD | GitHub Actions |

---

## Repository Structure

```
.
├── Rfx.sln                        # Visual Studio solution
├── global.json                    # .NET SDK version pin
│
├── backend/                       # ASP.NET Core API
│   ├── Rfx.Api.csproj
│   └── src/
│       ├── Program.cs             # DI bootstrap, middleware pipeline, Swagger
│       ├── Configuration/
│       │   └── AppSettings.cs     # Typed app configuration
│       ├── Controllers/
│       │   ├── AuthController.cs  # Auth, RFx, Bid, Marketplace endpoints
│       │   └── Controllers.cs     # Reference data, Supplier, Analytics,
│       │                          #   Notifications, Admin, AI endpoints
│       ├── Data/
│       │   └── RfxDbContext.cs    # EF Core DbContext + row-level security wiring
│       ├── DTOs/
│       │   └── Dtos.cs            # Request/response models
│       ├── Entities/
│       │   └── Entities.cs        # Domain entities (EF Core)
│       ├── Middleware/
│       │   └── TenantContextMiddleware.cs  # Sets SQL SESSION_CONTEXT per request
│       ├── Services/
│       │   ├── AuthService.cs               # JWT + refresh tokens, BCrypt, lockout
│       │   ├── RfxService.cs                 # RFx lifecycle state machine
│       │   ├── MatchingService.cs            # NAICS/region match scoring
│       │   ├── BidQaEvaluationServices.cs     # Bid, Q&A, evaluation, award
│       │   ├── AdminServices.cs               # Tenant/user administration
│       │   ├── CoreServices.cs                # Supplier, marketplace, notifications, analytics
│       │   └── InfrastructureServices.cs      # AI, email, DocuSign, blob storage, Stripe, webhooks
│       ├── appsettings.json
│       └── appsettings.Development.json
│
├── workers/                       # Background job host (.NET BackgroundService)
│   ├── Rfx.Workers.csproj         # References Rfx.Api for shared DbContext/services
│   └── src/
│       ├── Program.cs
│       └── Jobs/
│           └── BackgroundJobs.cs  # ProactiveAlert, DeadlineReminder, AnalyticsRollup,
│                                  #   StaleMatchRefresh, ServiceBus consumer, Maintenance
│
├── frontend/                      # Angular SPA
│   ├── angular.json
│   ├── proxy.conf.json            # Dev proxy: /api → localhost:7001
│   ├── package.json
│   └── src/
│       ├── main.ts
│       ├── index.html
│       ├── styles.css
│       ├── environments/
│       └── app/
│           ├── app.component.ts
│           ├── app.config.ts
│           ├── app.routes.ts
│           ├── core/
│           │   ├── guards/          # authGuard, buyerGuard, supplierGuard, tenantAdminGuard
│           │   ├── interceptors/    # auth interceptor
│           │   └── services/        # AuthService (signals), ApiService
│           └── features/
│               ├── auth/            # Login, Register, Onboarding, Shell
│               ├── dashboard/       # Buyer KPI dashboard
│               ├── rfx/             # RFx list, wizard, detail
│               └── all-components.ts # Bid board, bids, supplier directory,
│                                     #   watchlist, subscription, analytics,
│                                     #   notifications, settings
│
├── database/
│   ├── migrations/                 # 001–005, run in order
│   └── seeds/                      # Reference data (NAICS codes, service regions)
│
└── infrastructure/
    ├── bicep/main.bicep            # Azure Container Apps, SQL, Redis, Service Bus, Key Vault
    └── scripts/ci-cd.yml           # GitHub Actions pipeline (reference)
```

---

## Core Domain Concepts

- **Tenant** — a buyer organization. Branding, SSO configuration, and onboarding
  progress are tracked per tenant.
- **RFx Event** — a buyer's request (RFP/RFQ/RFI). Moves through a status lifecycle:
  `DRAFT → PUBLISHED → QA_OPEN/QA_CLOSED → (evaluation) → AWARDED`, with `CANCELLED`
  reachable from any pre-award state. Every transition is recorded in
  `RfxStatusHistory`.
- **Supplier Profile** — a supplier's company record: NAICS codes, service regions,
  compliance documents, subscription tier, and verification badge status.
- **Match** — computed whenever an RFx is published; scores each eligible supplier
  against the RFx on NAICS and region overlap plus company size fit, and triggers
  alerts above a threshold (see [Match Scoring Algorithm](#match-scoring-algorithm)).
- **Bid** — a supplier's response to an RFx. Tracks a computed **Bid Strength Score**
  and, once evaluated, a win-probability range and AI-generated debrief.
- **Evaluation** — buyer-side scoring of bids against weighted criteria, feeding the
  award decision.
- **Subscription** — supplier billing tier (Stripe-backed) that controls how much of
  the marketplace and bid detail a supplier can access.

---

## Local Development Setup

### Prerequisites

- .NET 10.0 SDK
- Node.js 22 LTS
- A SQL Server instance (local install, LocalDB, or Azure SQL) reachable from your
  machine
- Redis (optional locally — falls back gracefully if `Redis` connection string is
  unset in most flows; required for match-alert dedup and rate limiting in workers)

### 1. Database

Run the migrations in order against your SQL Server instance:

```bash
sqlcmd -S localhost -U sa -P "<your-password>" -i database/migrations/001_core_schema.sql
sqlcmd -S localhost -U sa -P "<your-password>" -i database/migrations/002_tenants_users.sql
sqlcmd -S localhost -U sa -P "<your-password>" -i database/migrations/003_supplier_profiles.sql
sqlcmd -S localhost -U sa -P "<your-password>" -i database/migrations/004_rfx_core.sql
sqlcmd -S localhost -U sa -P "<your-password>" -i database/migrations/005_qa_notifications_analytics.sql
sqlcmd -S localhost -U sa -P "<your-password>" -i database/seeds/001_reference_data.sql
```

Update `backend/src/appsettings.Development.json` → `ConnectionStrings:DefaultConnection`
if your server/database name differs from the default (`localhost` / `RfxDb`).

### 2. Backend API

```bash
cd backend
dotnet restore
dotnet run
```

The API listens on `https://localhost:7001` by default. Swagger UI is available at
`https://localhost:7001/swagger` in the Development environment.

### 3. Workers (optional for local UI development)

```bash
cd workers
dotnet restore
dotnet run
```

### 4. Frontend

```bash
cd frontend
npm ci
npm start
```

The Angular dev server runs on `http://localhost:4200` and proxies `/api` requests to
the backend per `proxy.conf.json`.

**Services when running:**

| Service | URL |
|---|---|
| Angular frontend | http://localhost:4200 |
| ASP.NET Core API | https://localhost:7001 |
| Swagger UI | https://localhost:7001/swagger |
| Health check | https://localhost:7001/health |

### Building for production

```bash
# Backend
cd backend && dotnet publish -c Release

# Workers
cd workers && dotnet publish -c Release

# Frontend
cd frontend && npm run build
```

---

## Configuration

All configuration is bound to strongly-typed sections in
`backend/src/Configuration/AppSettings.cs` and read from
`appsettings.json` / `appsettings.Development.json` plus environment variables /
secrets in production. Key settings:

| Key | Purpose |
|---|---|
| `ConnectionStrings:DefaultConnection` | SQL Server / Azure SQL connection string |
| `ConnectionStrings:Redis` | Redis connection string |
| `Jwt:Secret` / `Jwt:Issuer` / `Jwt:Audience` | JWT signing configuration |
| `App:BaseUrl` / `App:FrontendUrl` | Used to build absolute links in emails/notifications |
| `App:AnthropicModel` | Claude model used for AI drafting/evaluation |
| `App:StripeWebhookSecret` | Verifies incoming Stripe webhook signatures |
| `ServiceBus:TopicName` / `ServiceBus:SubscriptionName` | Worker message topic |

Secrets (JWT secret, `ANTHROPIC_API_KEY`, `SENDGRID_API_KEY`, `STRIPE_SECRET_KEY`,
Azure Storage account, App Insights connection string) are expected to come from
environment variables or a secret store in any environment beyond local development —
see `backend/src/Program.cs` and `AppSettings.cs` for the full list.

---

## Database

**SQL Server / Azure SQL — 5 schemas:**

| Schema | Purpose |
|---|---|
| `core` | Tenants, users, notifications, webhooks, AI prompt versions |
| `supplier` | Profiles, NAICS, regions, documents, subscriptions, matches, watchlist |
| `rfx` | RFx events, bids, evaluations, Q&A, invitations, status history |
| `analytics` | Monthly rollups for buyer and supplier measures |
| `audit` | Immutable audit log for write operations |

**Row-level security:** tenant isolation is enforced at the database layer via
`SESSION_CONTEXT`, set by a stored procedure that `TenantContextMiddleware` invokes on
every authenticated request — so even a compromised application layer cannot read
another tenant's rows.

Migrations run in order `001` → `005` and are idempotent (safe to re-run).

---

## Match Scoring Algorithm

Computed for every eligible supplier when an RFx is published:

| Signal | Points |
|---|---|
| NAICS exact match | +20 per code (max 60) |
| NAICS adjacent (same 4-digit subsector) | +15 per code (max 30) |
| Region exact match | +30 |
| Region adjacent | +15 |
| Company size vs. contract value fit | +10 |

Total capped at 100.

| Score | Level | Alert (paid tier) | Alert (free tier) |
|---|---|---|---|
| ≥ 70 | HIGH | Sent | Sent |
| 40–69 | MEDIUM | Sent | Not sent |
| < 40 | LOW | Not sent | Not sent |

Alerts are capped at 3 per supplier per day, deduplicated via Redis.

---

## Bid Strength Score

| Component | Weight | Description |
|---|---|---|
| Completeness | 30 | % of response sections with ≥ 50 words |
| Compliance | 25 | Required documents uploaded and scan-clean |
| Quality | 20 | Word count and structure signals |
| Differentiation | 15 | Quantified case studies, measurable outcomes |
| Timeliness | 10 | Days remaining before deadline |

Recomputed on autosave.

---

## Subscription Tiers

| Tier | Price | Access |
|---|---|---|
| Free | $0/mo | Opportunity titles, match level, alerts ≥ 60% |
| Regional | $149/mo or $1,499/yr | Full bid details in subscribed regions |
| National | $399/mo or $3,999/yr | All regions, unlimited team members |
| Additional Region | $79/mo | Add a region to a Regional plan |

Billing is handled through Stripe; webhook events update `SubscriptionPayment` and
`SupplierProfile.SubscriptionTier`.

---

## API Conventions

All endpoints return a consistent envelope:

```json
{
  "success": true,
  "data": { },
  "error": null
}
```

Authentication is via JWT bearer token (`Authorization: Bearer <token>`), 15-minute
expiry, refreshed via `POST /api/v1/auth/refresh` using an HTTP-only refresh cookie.

Full endpoint documentation is available through Swagger UI at `/swagger` when running
in Development mode.

---

## Deployment

Production infrastructure (Azure Container Apps, Azure SQL, Redis, Service Bus, Key
Vault) is defined as code in `infrastructure/bicep/main.bicep`, with the release
pipeline described in `infrastructure/scripts/ci-cd.yml`. Building and pushing
container images is out of scope for local development — coordinate with whoever
owns the deployment pipeline before standing up a new environment.

```bash
az deployment group create \
  --resource-group <your-resource-group> \
  --template-file infrastructure/bicep/main.bicep \
  --parameters environment=prod sqlAdminLogin=<admin-login> \
               sqlAdminPassword=$SQL_ADMIN_PASSWORD
```
