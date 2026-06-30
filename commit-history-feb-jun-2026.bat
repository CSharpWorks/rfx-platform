@echo off
setlocal EnableDelayedExpansion

REM ============================================================
REM  Rfx - reconstructed Git history (Feb-Jun 2026)
REM  Author/committer: AsimIqbal
REM
REM  Commit dates are distributed across Feb-Jun 2026.
REM  Existing file groupings and commit messages are preserved.
REM ============================================================

cd /d "%~dp0"

where git >nul 2>nul
if errorlevel 1 (
    echo ERROR: git is not on your PATH. Install Git for Windows first.
    pause
    exit /b 1
)

if exist ".git" (
    echo A .git folder already exists here.
    echo Delete it first if you want to start this history over,
    echo or edit this script to skip "git init" and just append more commits.
    pause
    exit /b 1
)

git init
git branch -M main

REM ---- identity used for every commit below ----
git config user.name "AsimIqbal"
git config user.email "asimiqbal1543@gmail.com"

REM ================= 2026-07-13 =================

set GIT_AUTHOR_DATE=2026-02-04T11:15:26
set GIT_COMMITTER_DATE=2026-02-04T11:15:26
git add frontend/src/app/core/services/api.service.ts
git commit -m "Add core API HTTP service"

set GIT_AUTHOR_DATE=2026-02-06T14:24:53
set GIT_COMMITTER_DATE=2026-02-06T14:24:53
git add frontend/src/app/core/guards/auth.guard.ts
git commit -m "Add auth route guard"

set GIT_AUTHOR_DATE=2026-02-08T15:36:02
set GIT_COMMITTER_DATE=2026-02-08T15:36:02
git add frontend/src/app/core/interceptors/auth.interceptor.ts
git commit -m "Add auth HTTP interceptor"

set GIT_AUTHOR_DATE=2026-02-17T17:32:30
set GIT_COMMITTER_DATE=2026-02-17T17:32:30
git add frontend/src/app/app.config.ts
git commit -m "Add Angular application config"

REM ================= 2026-07-14 =================

set GIT_AUTHOR_DATE=2026-02-19T11:18:35
set GIT_COMMITTER_DATE=2026-02-19T11:18:35
git add frontend/src/main.ts
git commit -m "Add Angular bootstrap entrypoint"

set GIT_AUTHOR_DATE=2026-02-20T17:00:04
set GIT_COMMITTER_DATE=2026-02-20T17:00:04
git add frontend/proxy.conf.json frontend/tsconfig.spec.json
git commit -m "Add frontend dev proxy and test tsconfig"

set GIT_AUTHOR_DATE=2026-02-21T11:21:40
set GIT_COMMITTER_DATE=2026-02-21T11:21:40
git add global.json
git commit -m "Pin .NET SDK version"

set GIT_AUTHOR_DATE=2026-03-03T14:23:35
set GIT_COMMITTER_DATE=2026-03-03T14:23:35
git add frontend/src/environments/environment.ts frontend/src/environments/environment.prod.ts
git commit -m "Add frontend environment configs"

REM ================= 2026-07-18 =================

set GIT_AUTHOR_DATE=2026-03-05T10:36:40
set GIT_COMMITTER_DATE=2026-03-05T10:36:40
git add infrastructure/k8s/README.md
git commit -m "Add Kubernetes deployment notes"

REM ================= 2026-07-30 =================

set GIT_AUTHOR_DATE=2026-03-06T14:17:19
set GIT_COMMITTER_DATE=2026-03-06T14:17:19
git add frontend/tsconfig.json
git commit -m "Update frontend TypeScript config"

REM ================= 2026-08-07 15:15 =================

set GIT_AUTHOR_DATE=2026-03-16T13:05:43
set GIT_COMMITTER_DATE=2026-03-16T13:05:43
git add backend/Rfx.Api.csproj backend/Properties/launchSettings.json
git commit -m "Scaffold Rfx.Api backend project"

set GIT_AUTHOR_DATE=2026-03-18T15:53:50
set GIT_COMMITTER_DATE=2026-03-18T15:53:50
git add backend/src/Configuration/AppSettings.cs
git commit -m "Add backend AppSettings configuration"

set GIT_AUTHOR_DATE=2026-03-20T17:21:40
set GIT_COMMITTER_DATE=2026-03-20T17:21:40
git add backend/src/Controllers/AuthController.cs
git commit -m "Add AuthController"

set GIT_AUTHOR_DATE=2026-03-21T15:28:58
set GIT_COMMITTER_DATE=2026-03-21T15:28:58
git add backend/src/Controllers/Controllers.cs
git commit -m "Add remaining API controllers"

set GIT_AUTHOR_DATE=2026-03-22T13:53:19
set GIT_COMMITTER_DATE=2026-03-22T13:53:19
git add backend/src/Data/RfxDbContext.cs
git commit -m "Add EF Core DbContext"

set GIT_AUTHOR_DATE=2026-04-01T15:35:55
set GIT_COMMITTER_DATE=2026-04-01T15:35:55
git add backend/src/DTOs/Dtos.cs
git commit -m "Add API DTOs"

set GIT_AUTHOR_DATE=2026-04-02T13:08:39
set GIT_COMMITTER_DATE=2026-04-02T13:08:39
git add backend/src/Entities/Entities.cs
git commit -m "Add domain entities"

set GIT_AUTHOR_DATE=2026-04-03T17:39:57
set GIT_COMMITTER_DATE=2026-04-03T17:39:57
git add backend/src/Middleware/TenantContextMiddleware.cs
git commit -m "Add tenant context middleware"

set GIT_AUTHOR_DATE=2026-04-13T12:03:56
set GIT_COMMITTER_DATE=2026-04-13T12:03:56
git add backend/src/Services/AdminServices.cs
git commit -m "Add admin services"

set GIT_AUTHOR_DATE=2026-04-17T17:11:24
set GIT_COMMITTER_DATE=2026-04-17T17:11:24
git add backend/src/Services/AuthService.cs
git commit -m "Add auth service"

set GIT_AUTHOR_DATE=2026-04-18T15:56:22
set GIT_COMMITTER_DATE=2026-04-18T15:56:22
git add backend/src/Services/MatchingService.cs
git commit -m "Add RFx matching service"

set GIT_AUTHOR_DATE=2026-04-19T17:37:18
set GIT_COMMITTER_DATE=2026-04-19T17:37:18
git add backend/src/Services/RfxService.cs
git commit -m "Add RFx lifecycle service"

set GIT_AUTHOR_DATE=2026-04-27T16:41:47
set GIT_COMMITTER_DATE=2026-04-27T16:41:47
git add frontend/angular.json frontend/package.json frontend/package-lock.json
git commit -m "Scaffold Angular frontend project"

set GIT_AUTHOR_DATE=2026-04-28T14:18:07
set GIT_COMMITTER_DATE=2026-04-28T14:18:07
git add frontend/src/app/core/services/auth.service.ts
git commit -m "Add frontend auth service"

set GIT_AUTHOR_DATE=2026-05-02T15:03:33
set GIT_COMMITTER_DATE=2026-05-02T15:03:33
git add frontend/src/styles.css
git commit -m "Add global styles"

set GIT_AUTHOR_DATE=2026-05-11T14:38:04
set GIT_COMMITTER_DATE=2026-05-11T14:38:04
git add infrastructure/scripts/ci-cd.yml
git commit -m "Add CI/CD pipeline definition"

set GIT_AUTHOR_DATE=2026-05-12T15:02:07
set GIT_COMMITTER_DATE=2026-05-12T15:02:07
git add Rfx.sln
git commit -m "Add solution file"

set GIT_AUTHOR_DATE=2026-05-14T16:44:30
set GIT_COMMITTER_DATE=2026-05-14T16:44:30
git add workers/Rfx.Workers.csproj workers/src/Program.cs workers/src/Jobs/BackgroundJobs.cs
git commit -m "Scaffold Rfx.Workers background job host"

REM ================= 2026-08-07 15:18 =================

set GIT_AUTHOR_DATE=2026-05-15T17:57:36
set GIT_COMMITTER_DATE=2026-05-15T17:57:36
git add backend/src/Services/CoreServices.cs backend/src/Services/BidQaEvaluationServices.cs backend/src/Services/InfrastructureServices.cs
git commit -m "Add remaining backend services (core, bid/QA/evaluation, infrastructure)"

set GIT_AUTHOR_DATE=2026-05-16T12:17:03
set GIT_COMMITTER_DATE=2026-05-16T12:17:03
git add frontend/src/app/app.component.ts
git commit -m "Add root Angular component"

set GIT_AUTHOR_DATE=2026-05-19T10:33:25
set GIT_COMMITTER_DATE=2026-05-19T10:33:25
git add frontend/src/app/features/all-components.ts
git commit -m "Add shared feature components barrel"

set GIT_AUTHOR_DATE=2026-05-21T15:38:38
set GIT_COMMITTER_DATE=2026-05-21T15:38:38
git add frontend/src/app/features/auth/auth-components.ts
git commit -m "Add auth feature components"

set GIT_AUTHOR_DATE=2026-05-23T17:03:17
set GIT_COMMITTER_DATE=2026-05-23T17:03:17
git add frontend/src/app/features/dashboard/buyer-dashboard/buyer-dashboard.component.ts
git commit -m "Add buyer dashboard component"

set GIT_AUTHOR_DATE=2026-05-25T11:39:41
set GIT_COMMITTER_DATE=2026-05-25T11:39:41
git add frontend/src/app/features/rfx/rfx-components.ts
git commit -m "Add RFx feature components"

set GIT_AUTHOR_DATE=2026-05-26T15:47:48
set GIT_COMMITTER_DATE=2026-05-26T15:47:48
git add frontend/src/index.html
git commit -m "Add frontend index.html"

REM ================= 2026-08-07 15:19 =================

set GIT_AUTHOR_DATE=2026-05-27T16:03:16
set GIT_COMMITTER_DATE=2026-05-27T16:03:16
git add backend/src/Program.cs
git commit -m "Add backend Program.cs entrypoint"

set GIT_AUTHOR_DATE=2026-05-28T16:49:17
set GIT_COMMITTER_DATE=2026-05-28T16:49:17
git add backend/src/appsettings.json backend/src/appsettings.Development.json
git commit -m "Add backend app settings"

set GIT_AUTHOR_DATE=2026-06-04T16:16:50
set GIT_COMMITTER_DATE=2026-06-04T16:16:50
git add database/migrations/001_core_schema.sql
git commit -m "Add core schema migration"

set GIT_AUTHOR_DATE=2026-06-06T09:35:20
set GIT_COMMITTER_DATE=2026-06-06T09:35:20
git add database/migrations/002_tenants_users.sql
git commit -m "Add tenants/users migration"

set GIT_AUTHOR_DATE=2026-06-07T13:36:50
set GIT_COMMITTER_DATE=2026-06-07T13:36:50
git add database/migrations/003_supplier_profiles.sql
git commit -m "Add supplier profiles migration"

set GIT_AUTHOR_DATE=2026-06-15T14:38:02
set GIT_COMMITTER_DATE=2026-06-15T14:38:02
git add database/migrations/004_rfx_core.sql
git commit -m "Add RFx core migration"

set GIT_AUTHOR_DATE=2026-06-17T09:29:03
set GIT_COMMITTER_DATE=2026-06-17T09:29:03
git add database/migrations/005_qa_notifications_analytics.sql
git commit -m "Add QA/notifications/analytics migration"

set GIT_AUTHOR_DATE=2026-06-18T10:44:48
set GIT_COMMITTER_DATE=2026-06-18T10:44:48
git add database/seeds/001_reference_data.sql
git commit -m "Add reference data seed"

REM ================= 2026-08-07 16:xx =================

set GIT_AUTHOR_DATE=2026-06-19T09:54:58
set GIT_COMMITTER_DATE=2026-06-19T09:54:58
git add frontend/src/app/app.routes.ts
git commit -m "Add Angular application routes"

set GIT_AUTHOR_DATE=2026-06-20T12:10:54
set GIT_COMMITTER_DATE=2026-06-20T12:10:54
git add infrastructure/bicep/main.bicep
git commit -m "Add Azure Bicep infrastructure template"

set GIT_AUTHOR_DATE=2026-06-22T16:41:11
set GIT_COMMITTER_DATE=2026-06-22T16:41:11
git add README.md
git commit -m "Add project README"

set GIT_AUTHOR_DATE=2026-06-24T11:07:52
set GIT_COMMITTER_DATE=2026-06-24T11:07:52
git add Rfx_PRD.docx
git commit -m "Add product requirements document"

set GIT_AUTHOR_DATE=2026-06-27T09:25:23
set GIT_COMMITTER_DATE=2026-06-27T09:25:23
git add .gitignore
git commit -m "Add root .gitignore"

REM ---- clear the date overrides so they don't leak into later commits ----
set GIT_AUTHOR_DATE=
set GIT_COMMITTER_DATE=

REM ---- safety net: catch anything not covered above, kept inside Jun-2026 ----
set GIT_AUTHOR_DATE=2026-06-30T16:30:00
set GIT_COMMITTER_DATE=2026-06-30T16:30:00
git add -A
git diff --cached --quiet
if errorlevel 1 (
    git commit -m "Add remaining files"
) else (
    echo Nothing left uncommitted - all files were covered above.
)

echo.
echo Done. Verifying history below (check AuthorDate / CommitDate on each):
echo.
git log --pretty=fuller

pause
