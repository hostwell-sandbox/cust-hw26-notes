-- grant-db-access.sql
-- Run ONCE as the SQL Entra admin (you), in database "notes".
-- Creates a contained database user for the app's managed identity and gives it
-- read/write plus permission to create its own table (db_ddladmin) on first start.
-- Replace the identity name if your code is not "tst".
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'id-app-cust-tst-notes-prod')
    CREATE USER [id-app-cust-tst-notes-prod] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [id-app-cust-tst-notes-prod];
ALTER ROLE db_datawriter ADD MEMBER [id-app-cust-tst-notes-prod];
ALTER ROLE db_ddladmin   ADD MEMBER [id-app-cust-tst-notes-prod];
-- Check:
SELECT dp.name, dp.type_desc, r.name AS role_name
FROM sys.database_role_members m
JOIN sys.database_principals dp ON dp.principal_id = m.member_principal_id
JOIN sys.database_principals r  ON r.principal_id  = m.role_principal_id
WHERE dp.name = N'id-app-cust-tst-notes-prod';
