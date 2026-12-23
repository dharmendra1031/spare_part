# Retail database setup and verification
The configured SQL Server database in `ConnectionStrings:DefaultConnection` is the only authority. Do not hard-code or switch the database in SQL scripts. The current deployment is configured by the operator.
 
1. Stop the application and all writers. Confirm the server/database in SSMS with `SELECT @@SERVERNAME, DB_NAME();`.
2. Run the current **read-only** checks: `Database/22_MigrationHistoryCheck.sql` and (after the 111th migration) `Database/46_RetailDatabaseAudit.sql`. Review failed checks before applying anything.
3. Use the application migration command, not historical bootstrap SQL. For existing databases, explicit retirement is required and the application takes and verifies its COPY_ONLY CHECKSUM backup before cleanup:
   ```powershell
   dotnet run -c Release --project .\Garage_spare_parts.csproj -- --upgrade-database --retire-legacy
   ```
   Published application: `.\Garage_spare_parts.exe --upgrade-database --retire-legacy`.
4. Re-run the read-only checks: expected 113 migrations, 43 business tables and no five retired sequence objects. Check postings using a disposable test database before production deployment.
 
Do not run the old 01/02/03/09/24/31/32 scripts against current application data, edit migration history, or reset document sequences. They remain historical references; current migration history is authoritative.
