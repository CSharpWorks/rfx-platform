# Kubernetes Manifests — REMOVED

This platform migrated from AKS to **Azure Container Apps** (July 2026).

Kubernetes manifests are no longer used. Container app configuration is defined
in `/infrastructure/bicep/main.bicep` under:
- `Microsoft.App/managedEnvironments` — ACA Environment
- `Microsoft.App/containerApps` — API and Workers apps

Deployment is via `az containerapp update` in the CI/CD pipeline
(`/infrastructure/scripts/ci-cd.yml`).
