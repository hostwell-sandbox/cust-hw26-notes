// App 2 "notes" - Web Pro tier: P0v3 plan + web app + STAGING SLOT + Azure SQL (free offer)
// + a user-assigned managed identity the app uses to sign in to SQL (no passwords anywhere).
targetScope = 'resourceGroup'

param code string
param app string = 'notes'

@allowed([
  'prod'
])
param env string = 'prod'

param location string = resourceGroup().location

@description('Web Pro = P0v3. S1 is the fallback if P0v3 is refused (both support slots).')
@allowed([
  'S1'
  'P0v3'
])
param planSku string = 'P0v3'

@description('GitHub "production" identity: Website Contributor on the production site (deploy + swap).')
param productionPrincipalId string

@description('GitHub "staging" identity: Website Contributor on the staging slot only + Reader on the site.')
param stagingPrincipalId string

@description('Your Entra sign-in (UPN) - becomes the SQL Entra admin.')
param sqlAdminLogin string

@description('Your Entra object ID.')
param sqlAdminObjectId string

param alertEmail string
param budgetAmount int = 40

var base = 'cust-${code}-${app}-${env}'
var tags = {
  customer: code
  app: app
  env: env
  tier: 'web-pro'
  managedBy: 'bicep'
  repo: 'cust-${code}-${app}'
}

// The identity the APP runs as when talking to SQL. Shared by both slots so the
// database user exists once and survives swaps.
resource appIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-app-${base}'
  location: location
  tags: tags
}

module mon 'br/kit:monitoring:v0.1.0' = {
  name: 'monitoring'
  params: {
    name: base
    location: location
    dailyQuotaGb: 1
    tags: tags
  }
}

module sql 'br/kit:sql-free:v0.1.0' = {
  name: 'sql'
  params: {
    serverName: 'sql-${base}'
    databaseName: 'notes'
    location: location
    entraAdminLogin: sqlAdminLogin
    entraAdminObjectId: sqlAdminObjectId
    entraAdminType: 'User'
    allowAzureServices: true
    maxVCores: 2
    freeLimitExhaustionBehavior: 'AutoPause'
    tags: tags
  }
}

module plan 'br/kit:appservice-plan:v0.1.0' = {
  name: 'plan'
  params: {
    name: 'asp-${base}'
    location: location
    skuName: planSku
    tags: tags
  }
}

var sqlConnection = 'Server=tcp:${sql.outputs.serverFqdn},1433;Database=${sql.outputs.databaseName};Authentication=Active Directory Managed Identity;User Id=${appIdentity.properties.clientId};Encrypt=True;TrustServerCertificate=False;Connect Timeout=60;'

module web 'br/kit:webapp:v0.1.0' = {
  name: 'webapp'
  params: {
    name: 'app-${base}'
    location: location
    planId: plan.outputs.id
    linuxFxVersion: 'DOTNETCORE|10.0'
    appCommandLine: 'dotnet Notes.Api.dll'
    healthCheckPath: '/health'
    alwaysOn: true
    createStagingSlot: true
    userAssignedIdentityId: appIdentity.id
    appInsightsConnectionString: mon.outputs.appInsightsConnectionString
    workspaceId: mon.outputs.workspaceId
    appSettings: {
      SQL_CONNECTION: sqlConnection // no secret inside: identity-based sign-in
      ASPNETCORE_FORWARDEDHEADERS_ENABLED: 'true'
    }
    tags: tags
  }
}

module prodRole 'br/kit:site-role:v0.1.0' = {
  name: 'role-production'
  params: {
    siteName: web.outputs.name
    principalId: productionPrincipalId
  }
}

module stagingRole 'br/kit:site-role:v0.1.0' = {
  name: 'role-staging-slot'
  params: {
    siteName: web.outputs.name
    slotName: 'staging'
    principalId: stagingPrincipalId
  }
}

module stagingReader 'br/kit:site-role:v0.1.0' = {
  name: 'role-staging-reader'
  params: {
    siteName: web.outputs.name
    principalId: stagingPrincipalId
    roleDefinitionGuid: 'acdd72a7-3385-48ef-bd42-f606fba81ae7' // Reader
  }
}

module ag 'br/kit:action-group:v0.1.0' = {
  name: 'action-group'
  params: {
    name: base
    shortName: 'notes-${code}'
    emails: [
      alertEmail
    ]
    tags: tags
  }
}

module alert5xx 'br/kit:metric-alert:v0.1.0' = {
  name: 'alert-5xx'
  params: {
    name: 'alert-5xx-${base}'
    targetResourceId: web.outputs.id
    metricNamespace: 'Microsoft.Web/sites'
    metricName: 'Http5xx'
    threshold: 5
    aggregation: 'Total'
    actionGroupId: ag.outputs.id
    tags: tags
  }
}

module alertHealth 'br/kit:metric-alert:v0.1.0' = {
  name: 'alert-health'
  params: {
    name: 'alert-health-${base}'
    targetResourceId: web.outputs.id
    metricNamespace: 'Microsoft.Web/sites'
    metricName: 'HealthCheckStatus'
    operator: 'LessThan'
    threshold: 100
    aggregation: 'Average'
    severity: 1
    actionGroupId: ag.outputs.id
    tags: tags
  }
}

module budget 'br/kit:rg-budget:v0.1.0' = {
  name: 'budget'
  params: {
    name: base
    amount: budgetAmount
    startDate: '2026-12-01'
    emails: [
      alertEmail
    ]
  }
}

output webAppName string = web.outputs.name
output url string = 'https://${web.outputs.defaultHostName}'
output stagingUrl string = 'https://${web.outputs.stagingHostName}'
output sqlServer string = sql.outputs.serverFqdn
output appIdentityName string = appIdentity.name
