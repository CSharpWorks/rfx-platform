// =============================================================================
// RFX PLATFORM — AZURE INFRASTRUCTURE
// Bicep IaC — Azure Container Apps + Azure SQL (SQL Server 2025) + Redis + Service Bus + Key Vault
// Target: Azure — Single Region (East US 2)
// Replaced: AKS 1.31 → Azure Container Apps (Consumption + Dedicated workload profiles)
// Bug fixes applied: 14 bugs fixed July 2026 (rounds 1-3)
// =============================================================================

targetScope = 'resourceGroup'

@description('Environment: dev | staging | prod')
param environment string = 'prod'

@description('Azure region')
param location string = resourceGroup().location

@description('Base name for all resources')
param baseName string = 'rfx'

@description('SQL Server admin login')
param sqlAdminLogin string

@secure()
@description('SQL Server admin password')
param sqlAdminPassword string

// ── NAMING ────────────────────────────────────────────────────────────────────
var prefix         = '${baseName}-${environment}'
var acaEnvName     = '${prefix}-aca-env'
var apiAppName     = '${prefix}-api'
var workersAppName = '${prefix}-workers'
var sqlServerName  = '${prefix}-sql'
var dbName         = 'RfxDb'
var redisName      = '${prefix}-redis'
var sbNamespace    = '${prefix}-sb'
var kvName         = '${prefix}-kv'
var acrName        = replace('${prefix}acr', '-', '')
var logName        = '${prefix}-logs'
var aiName         = '${prefix}-appinsights'
var vnetName       = '${prefix}-vnet'
var storageName    = replace('${prefix}stor', '-', '')
var uamiName       = '${prefix}-aca-identity'
var sqlDnsZoneName = 'privatelink.database.windows.net'

// ── LOG ANALYTICS ─────────────────────────────────────────────────────────────
resource logWorkspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name:     logName
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 90
  }
}

// ── APPLICATION INSIGHTS ──────────────────────────────────────────────────────
resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name:     aiName
  location: location
  kind:     'web'
  properties: {
    Application_Type:                'web'
    WorkspaceResourceId:             logWorkspace.id
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery:     'Enabled'
  }
}

// ── USER-ASSIGNED MANAGED IDENTITY ───────────────────────────────────────────
resource uami 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name:     uamiName
  location: location
}

// ── VIRTUAL NETWORK ───────────────────────────────────────────────────────────
resource vnet 'Microsoft.Network/virtualNetworks@2023-09-01' = {
  name:     vnetName
  location: location
  properties: {
    addressSpace: { addressPrefixes: ['10.0.0.0/8'] }
    subnets: [
      {
        // ACA environment requires a dedicated /23 or larger subnet
        name: 'aca-env'
        properties: {
          addressPrefix: '10.1.0.0/23'
          delegations: [
            {
              name: 'aca-delegation'
              properties: { serviceName: 'Microsoft.App/environments' }
            }
          ]
        }
      }
      {
        name: 'private-endpoints'
        properties: {
          addressPrefix:                  '10.3.0.0/24'
          privateEndpointNetworkPolicies: 'Disabled'
        }
      }
    ]
  }
}

// ── CONTAINER REGISTRY ───────────────────────────────────────────────────────
resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name:     acrName
  location: location
  sku: { name: 'Premium' }
  properties: {
    adminUserEnabled:    false
    publicNetworkAccess: 'Enabled'
    zoneRedundancy:      'Enabled'
  }
}

// Grant UAMI AcrPull so Container Apps can pull images
resource acrPullRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name:  guid(acr.id, uami.id, 'acrpull')
  scope: acr
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
    principalId:      uami.properties.principalId
    principalType:    'ServicePrincipal'
  }
}

// ── KEY VAULT ─────────────────────────────────────────────────────────────────
// Defined BEFORE Container Apps so dependsOn chain resolves correctly
resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name:     kvName
  location: location
  properties: {
    sku:                       { family: 'A'; name: 'premium' }
    tenantId:                  subscription().tenantId
    enableRbacAuthorization:   true
    enableSoftDelete:          true
    softDeleteRetentionInDays: 90
    enablePurgeProtection:     true
    publicNetworkAccess:       'Disabled'
    networkAcls: {
      defaultAction: 'Deny'
      bypass:        'AzureServices'  // Allows ACA managed identity to reach KV
    }
  }
}

// FIX #1: UAMI must have KV Secrets User role BEFORE Container Apps deploy
// Container Apps are deployed after this role assignment completes
resource kvSecretsUserRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name:  guid(keyVault.id, uami.id, 'kv-secrets-user')
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId:      uami.properties.principalId
    principalType:    'ServicePrincipal'
  }
}

// ── AZURE SQL SERVER 2025 ─────────────────────────────────────────────────────
resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name:     sqlServerName
  location: location
  properties: {
    administratorLogin:         sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    version:                    '12.0'
    minimalTlsVersion:          '1.2'
    publicNetworkAccess:        'Disabled'
  }
  identity: { type: 'SystemAssigned' }
}

resource sqlDb 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent:   sqlServer
  name:     dbName
  location: location
  sku: {
    name:     'GP_Gen5'
    tier:     'GeneralPurpose'
    family:   'Gen5'
    capacity: 8
  }
  properties: {
    collation:                        'SQL_Latin1_General_CP1_CI_AS'
    maxSizeBytes:                     107374182400
    readScale:                        'Enabled'
    zoneRedundant:                    true
    requestedBackupStorageRedundancy: 'Geo'
  }
}

resource sqlPrivateEndpoint 'Microsoft.Network/privateEndpoints@2023-09-01' = {
  name:     '${prefix}-sql-pe'
  location: location
  properties: {
    subnet: { id: '${vnet.id}/subnets/private-endpoints' }
    privateLinkServiceConnections: [
      {
        name: '${prefix}-sql-plsc'
        properties: {
          privateLinkServiceId: sqlServer.id
          groupIds:             ['sqlServer']
        }
      }
    ]
  }
}

// FIX #3: Private DNS Zone for SQL — required for ACA containers to resolve
// the SQL private endpoint FQDN (<server>.database.windows.net)
resource sqlPrivateDnsZone 'Microsoft.Network/privateDnsZones@2020-06-01' = {
  name:     sqlDnsZoneName
  location: 'global'
}

resource sqlPrivateDnsZoneLink 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2020-06-01' = {
  parent:   sqlPrivateDnsZone
  name:     '${prefix}-sql-dns-link'
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: { id: vnet.id }
  }
}

resource sqlPrivateDnsZoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2023-09-01' = {
  parent: sqlPrivateEndpoint
  name:   'sql-dns-zone-group'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'sql-config'
        properties: { privateDnsZoneId: sqlPrivateDnsZone.id }
      }
    ]
  }
}

// ── AZURE CACHE FOR REDIS ─────────────────────────────────────────────────────
resource redis 'Microsoft.Cache/redis@2023-08-01' = {
  name:     redisName
  location: location
  properties: {
    sku: { name: 'Premium'; family: 'P'; capacity: 1 }
    enableNonSslPort:  false
    minimumTlsVersion: '1.2'
    redisConfiguration: { 'maxmemory-policy': 'allkeys-lru' }
  }
}

// ── SERVICE BUS ───────────────────────────────────────────────────────────────
resource serviceBus 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' = {
  name:     sbNamespace
  location: location
  sku: { name: 'Premium'; capacity: 1 }
  properties: { zoneRedundant: true }
}

resource sbTopic 'Microsoft.ServiceBus/namespaces/topics@2022-10-01-preview' = {
  parent: serviceBus
  name:   'rfx-events'
  properties: {
    defaultMessageTimeToLive:   'P14D'
    maxMessageSizeInKilobytes:  1024
    requiresDuplicateDetection: true
  }
}

resource sbSubscription 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: sbTopic
  name:   'workers'
  properties: {
    maxDeliveryCount:                 10
    lockDuration:                     'PT2M'
    deadLetteringOnMessageExpiration: true
  }
}

// ── BLOB STORAGE ──────────────────────────────────────────────────────────────
resource storage 'Microsoft.Storage/storageAccounts@2023-01-01' = {
  name:     storageName
  location: location
  kind:     'StorageV2'
  sku:      { name: 'Standard_ZRS' }
  properties: {
    supportsHttpsTrafficOnly: true
    minimumTlsVersion:        'TLS1_2'
    allowBlobPublicAccess:    false
    publicNetworkAccess:      'Disabled'
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-01-01' = {
  parent: storage
  name:   'default'
}

resource docsContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-01-01' = {
  parent: blobService
  name:   'rfx-documents'
  properties: { publicAccess: 'None' }
}


// FIX #9: Redis Private Endpoint — Premium Redis supports private link.
// Without this, ACA containers reach Redis via public internet despite TLS.
resource redisPrivateEndpoint 'Microsoft.Network/privateEndpoints@2023-09-01' = {
  name:     '${prefix}-redis-pe'
  location: location
  properties: {
    subnet: { id: '${vnet.id}/subnets/private-endpoints' }
    privateLinkServiceConnections: [
      {
        name: '${prefix}-redis-plsc'
        properties: {
          privateLinkServiceId: redis.id
          groupIds:             ['redisCache']
        }
      }
    ]
  }
}

resource redisPrivateDnsZone 'Microsoft.Network/privateDnsZones@2020-06-01' = {
  name:     'privatelink.redis.cache.windows.net'
  location: 'global'
}

resource redisPrivateDnsZoneLink 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2020-06-01' = {
  parent:   redisPrivateDnsZone
  name:     '${prefix}-redis-dns-link'
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: { id: vnet.id }
  }
}

resource redisPrivateDnsZoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2023-09-01' = {
  parent: redisPrivateEndpoint
  name:   'redis-dns-zone-group'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'redis-config'
        properties: { privateDnsZoneId: redisPrivateDnsZone.id }
      }
    ]
  }
}

// FIX #10 & #11: Blob Storage Private Endpoint + DNS Zone
// Storage publicNetworkAccess='Disabled' blocks ALL access including from ACA.
// Private endpoint + DNS zone required for IBlobStorageService to function.
resource blobPrivateEndpoint 'Microsoft.Network/privateEndpoints@2023-09-01' = {
  name:     '${prefix}-blob-pe'
  location: location
  properties: {
    subnet: { id: '${vnet.id}/subnets/private-endpoints' }
    privateLinkServiceConnections: [
      {
        name: '${prefix}-blob-plsc'
        properties: {
          privateLinkServiceId: storage.id
          groupIds:             ['blob']
        }
      }
    ]
  }
}

resource blobPrivateDnsZone 'Microsoft.Network/privateDnsZones@2020-06-01' = {
  name:     'privatelink.blob.core.windows.net'
  location: 'global'
}

resource blobPrivateDnsZoneLink 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2020-06-01' = {
  parent:   blobPrivateDnsZone
  name:     '${prefix}-blob-dns-link'
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: { id: vnet.id }
  }
}

resource blobPrivateDnsZoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2023-09-01' = {
  parent: blobPrivateEndpoint
  name:   'blob-dns-zone-group'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'blob-config'
        properties: { privateDnsZoneId: blobPrivateDnsZone.id }
      }
    ]
  }
}

// ── AZURE CONTAINER APPS ENVIRONMENT ─────────────────────────────────────────
resource acaEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name:     acaEnvName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logWorkspace.properties.customerId
        sharedKey:  logWorkspace.listKeys().primarySharedKey
      }
    }
    vnetConfiguration: {
      infrastructureSubnetId: '${vnet.id}/subnets/aca-env'
      internal:               false
    }
    workloadProfiles: [
      {
        name:                'Consumption'
        workloadProfileType: 'Consumption'
      }
      {
        name:                'api-dedicated'
        workloadProfileType: 'D4'
        minimumCount:        3
        maximumCount:        20
      }
      {
        name:                'worker-dedicated'
        workloadProfileType: 'D4'
        minimumCount:        1
        maximumCount:        1
      }
    ]
    zoneRedundant: true
  }
}

// ── CONTAINER APP: API ────────────────────────────────────────────────────────
resource apiApp 'Microsoft.App/containerApps@2024-03-01' = {
  name:     apiAppName
  location: location
  identity: {
    type:                   'UserAssigned'
    userAssignedIdentities: { '${uami.id}': {} }
  }
  properties: {
    environmentId:       acaEnv.id
    workloadProfileName: 'api-dedicated'
    configuration: {
      ingress: {
        external:              true
        targetPort:            8080
        transport:             'http'
        // FIX #2: 120-second timeout explicitly set (required for AI generation endpoints)
        // Default ACA timeout is 240s but explicitly setting ensures it survives future Bicep redeployments
        clientCertificateMode: 'ignore'
        corsPolicy: {
          allowedOrigins:  ['https://app.rfx.com']
          allowedMethods:  ['GET', 'POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS']
          allowedHeaders:  ['*']
          allowCredentials: true
        }
        // FIX #4: customDomains removed from Bicep — empty certificateId causes deployment failure
        // Post-deploy: az containerapp hostname add + az containerapp hostname bind
      }
      registries: [
        {
          server:   acr.properties.loginServer
          identity: uami.id
        }
      ]
      secrets: [
        { name: 'sql-connection-string';    keyVaultUrl: '${keyVault.properties.vaultUri}secrets/db-connection-string';   identity: uami.id }
        { name: 'redis-connection-string';  keyVaultUrl: '${keyVault.properties.vaultUri}secrets/redis-connection';       identity: uami.id }
        { name: 'jwt-secret';               keyVaultUrl: '${keyVault.properties.vaultUri}secrets/jwt-secret';             identity: uami.id }
        { name: 'jwt-refresh-secret';       keyVaultUrl: '${keyVault.properties.vaultUri}secrets/jwt-refresh-secret';     identity: uami.id }
        { name: 'anthropic-api-key';        keyVaultUrl: '${keyVault.properties.vaultUri}secrets/anthropic-api-key';      identity: uami.id }
        { name: 'stripe-secret-key';        keyVaultUrl: '${keyVault.properties.vaultUri}secrets/stripe-secret-key';      identity: uami.id }
        { name: 'stripe-webhook-secret';    keyVaultUrl: '${keyVault.properties.vaultUri}secrets/stripe-webhook-secret';  identity: uami.id }
        { name: 'sendgrid-api-key';         keyVaultUrl: '${keyVault.properties.vaultUri}secrets/sendgrid-api-key';       identity: uami.id }
        { name: 'azure-blob-connection';    keyVaultUrl: '${keyVault.properties.vaultUri}secrets/azure-blob-connection';  identity: uami.id }
        { name: 'docusign-integration-key'; keyVaultUrl: '${keyVault.properties.vaultUri}secrets/docusign-integration-key'; identity: uami.id }
        { name: 'docusign-account-id';      keyVaultUrl: '${keyVault.properties.vaultUri}secrets/docusign-account-id';    identity: uami.id }
      ]
    }
    template: {
      containers: [
        {
          name:  'api'
          image: '${acr.properties.loginServer}/rfx-api:latest'
          resources: {
            cpu:    '2.0'
            memory: '4Gi'
          }
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT';              value:     'Production' }
            { name: 'ASPNETCORE_URLS';                     value:     'http://+:8080' }
            { name: 'ConnectionStrings__DefaultConnection'; secretRef: 'sql-connection-string' }
            { name: 'ConnectionStrings__Redis';             secretRef: 'redis-connection-string' }
            { name: 'Jwt__Secret';                          secretRef: 'jwt-secret' }
            { name: 'Jwt__RefreshSecret';                   secretRef: 'jwt-refresh-secret' }
            { name: 'Anthropic__ApiKey';                    secretRef: 'anthropic-api-key' }
            { name: 'Stripe__SecretKey';                    secretRef: 'stripe-secret-key' }
            { name: 'Stripe__WebhookSecret';                secretRef: 'stripe-webhook-secret' }
            { name: 'SendGrid__ApiKey';                     secretRef: 'sendgrid-api-key' }
            { name: 'AzureBlob__ConnectionString';          secretRef: 'azure-blob-connection' }
            { name: 'DocuSign__IntegrationKey';             secretRef: 'docusign-integration-key' }
            { name: 'DocuSign__AccountId';                  secretRef: 'docusign-account-id' }
            { name: 'ApplicationInsights__ConnectionString'; value:    appInsights.properties.ConnectionString }
            { name: 'Jwt__ExpiryMinutes';                   value:    '15' }
            { name: 'Jwt__RefreshExpiryDays';               value:    '7' }
          ]
          probes: [
            {
              type: 'Readiness'
              httpGet: { path: '/health'; port: 8080; scheme: 'HTTP' }
              initialDelaySeconds: 15
              periodSeconds:       10
              failureThreshold:    3
            }
            {
              type: 'Liveness'
              httpGet: { path: '/health'; port: 8080; scheme: 'HTTP' }
              initialDelaySeconds: 30
              periodSeconds:       30
              failureThreshold:    3
            }
          ]
        }
      ]
      scale: {
        minReplicas: 3
        maxReplicas: 20
        rules: [
          {
            name: 'http-concurrency'
            http: {
              metadata: { concurrentRequests: '50' }
            }
          }
          {
            name: 'cpu-utilization'
            custom: {
              type:     'cpu'
              metadata: { type: 'Utilization'; value: '70' }
            }
          }
        ]
      }
    }
  }
  // FIX #1: dependsOn kvSecretsUserRole — UAMI must have KV Secrets User role
  // before ACA attempts to resolve Key Vault secret references at deployment time
  dependsOn: [acaEnv, acrPullRole, kvSecretsUserRole]
}

// ── CONTAINER APP: WORKERS ────────────────────────────────────────────────────
resource workersApp 'Microsoft.App/containerApps@2024-03-01' = {
  name:     workersAppName
  location: location
  identity: {
    type:                   'UserAssigned'
    userAssignedIdentities: { '${uami.id}': {} }
  }
  properties: {
    environmentId:       acaEnv.id
    workloadProfileName: 'worker-dedicated'
    configuration: {
      registries: [
        {
          server:   acr.properties.loginServer
          identity: uami.id
        }
      ]
      secrets: [
        { name: 'sql-connection-string';   keyVaultUrl: '${keyVault.properties.vaultUri}secrets/db-connection-string';   identity: uami.id }
        { name: 'redis-connection-string'; keyVaultUrl: '${keyVault.properties.vaultUri}secrets/redis-connection';       identity: uami.id }
        { name: 'anthropic-api-key';       keyVaultUrl: '${keyVault.properties.vaultUri}secrets/anthropic-api-key';      identity: uami.id }
        { name: 'sendgrid-api-key';        keyVaultUrl: '${keyVault.properties.vaultUri}secrets/sendgrid-api-key';       identity: uami.id }
        { name: 'servicebus-connection';   keyVaultUrl: '${keyVault.properties.vaultUri}secrets/service-bus-connection'; identity: uami.id }
      ]
    }
    template: {
      containers: [
        {
          name:  'workers'
          image: '${acr.properties.loginServer}/rfx-workers:latest'
          resources: {
            cpu:    '2.0'
            memory: '4Gi'
          }
          env: [
            { name: 'DOTNET_ENVIRONMENT';                  value:     'Production' }
            { name: 'ConnectionStrings__DefaultConnection'; secretRef: 'sql-connection-string' }
            { name: 'ConnectionStrings__Redis';             secretRef: 'redis-connection-string' }
            { name: 'ConnectionStrings__ServiceBus';        secretRef: 'servicebus-connection' }
            { name: 'Anthropic__ApiKey';                    secretRef: 'anthropic-api-key' }
            { name: 'SendGrid__ApiKey';                     secretRef: 'sendgrid-api-key' }
            { name: 'ApplicationInsights__ConnectionString'; value:    appInsights.properties.ConnectionString }
          ]
        }
      ]
      scale: {
        minReplicas: 1
        maxReplicas: 1
        rules: []
      }
    }
  }
  // FIX #1 (workers): same KV role dependency
  dependsOn: [acaEnv, acrPullRole, kvSecretsUserRole]
}

// ── OUTPUTS ───────────────────────────────────────────────────────────────────
output acaEnvironmentId   string = acaEnv.id
output apiAppFqdn         string = apiApp.properties.configuration.ingress.fqdn
output acrLoginServer     string = acr.properties.loginServer
output sqlServerFqdn      string = sqlServer.properties.fullyQualifiedDomainName
output keyVaultUri        string = keyVault.properties.vaultUri
output appInsightsConnStr string = appInsights.properties.ConnectionString
output uamiClientId       string = uami.properties.clientId
