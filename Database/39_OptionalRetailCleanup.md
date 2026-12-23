# Retire unused retail modules

Migration 20261223130000_RetireOptionalRetail drops five empty tables: SalesDrafts, SalesDeliveries, NotificationChannels, NotificationConsents and NotificationQueue. The app no longer provides draft recovery, separate sales delivery confirmation or external notifications. Warranty eligibility continues from the original retail invoice date. Existing sales, payments, items, stock, warranty claims and document series are retained.

For existing installations, stop the application and verify the target database and a recoverable backup. Run the reviewed explicit upgrade from the published folder:

    .\Garage_spare_parts.exe --upgrade-database --retire-legacy

The same verified backup/explicit opt-in mechanism as the prior cleanup is used. The migration checks the 50-table baseline, the empty optional feature tables and known SQL definitions, and ends with 45 business tables. Do not manually drop objects or bypass a guard; restore the verified database backup together with the preceding application release for rollback.

Use Database/37_OptionalRetailPreflight.sql before upgrade if further inspection is needed.
