# Reviewed retail schema cleanup

The 107th migration retires 30 empty workshop/old printer-profile tables; the historical chain remains intact. Retail master records, stock, sales and purchase records, branch/terminal mappings, payment records, and numbering counters are retained. Shared nullable compatibility columns stay temporarily and are protected by checks rather than deleted.

Existing deployment: stop all application instances for this database, verify the server and database connection in appsettings, confirm no legacy records using Database/34_LegacyCleanupPreflight.sql, and retain a recoverable backup. Run the published app explicitly:

    .\Garage_spare_parts.exe --upgrade-database --retire-legacy

The application verifies a SQL COPY_ONLY backup before applying the cleanup. Normal startup and an ordinary database upgrade do not authorize retirement of an existing database. Fresh databases created from the full chain have no legacy data and are eligible for the same guarded cleanup.

Do not use direct DROP statements or edit EF migration history. The cleanup rejects any nonempty legacy table, linked retail record, unexpected schema, or altered shared SQL definition. If a guard rejects, do not circumvent it; review the cause. Reversal requires restoring the verified backup with the matching previous application release.

After the upgrade, verify the migration history, 50 business tables and normal POS, purchase, transfer, damage, returns, warranty, expense and reporting before reopening the site.
