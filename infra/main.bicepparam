using 'main.bicep'

param code = readEnvironmentVariable('CODE', 'tst')
param planSku = readEnvironmentVariable('PLAN_SKU', 'P0v3')
param productionPrincipalId = readEnvironmentVariable('PRODUCTION_PRINCIPAL_ID', '00000000-0000-0000-0000-000000000000')
param stagingPrincipalId = readEnvironmentVariable('STAGING_PRINCIPAL_ID', '00000000-0000-0000-0000-000000000000')
param sqlAdminLogin = readEnvironmentVariable('SQL_ADMIN_LOGIN', 'admin@example.com')
param sqlAdminObjectId = readEnvironmentVariable('SQL_ADMIN_OBJECT_ID', '00000000-0000-0000-0000-000000000000')
param alertEmail = readEnvironmentVariable('ALERT_EMAIL', 'nobody@example.com')
