#!/usr/bin/env bash
# grant-db-access.sh - run in Azure Cloud Shell as the SQL Entra admin after the FIRST infra deploy.
# 1. opens the SQL firewall to this Cloud Shell session's public IP (temporarily)
# 2. runs grant-db-access.sql with your Entra sign-in (go-sqlcmd, ActiveDirectoryDefault)
# 3. removes the temporary firewall rule
# If sqlcmd here is the old ODBC version, use the portal instead: SQL database > Query editor,
# sign in with Entra ID, paste grant-db-access.sql, Run.
# Usage: bash scripts/grant-db-access.sh <code>     e.g. bash scripts/grant-db-access.sh tst
set -euo pipefail
cd "$(dirname "$0")"
CODE="${1:-tst}"
RG="rg-cust-${CODE}-notes-prod"
SERVER="sql-cust-${CODE}-notes-prod"
IP=$(curl -fsS https://api.ipify.org)
sed "s/cust-tst-notes/cust-${CODE}-notes/g" grant-db-access.sql > /tmp/grant.sql

echo "Adding temporary firewall rule for $IP"
az sql server firewall-rule create -g "$RG" -s "$SERVER" -n TempCloudShell --start-ip-address "$IP" --end-ip-address "$IP" -o none
trap 'az sql server firewall-rule delete -g "$RG" -s "$SERVER" -n TempCloudShell -o none && echo "Removed temporary firewall rule"' EXIT

echo "Running grant script (the database may take ~1 minute to resume if paused)"
sqlcmd -S "tcp:${SERVER}.database.windows.net,1433" -d notes \
       --authentication-method ActiveDirectoryDefault -l 90 -i /tmp/grant.sql
