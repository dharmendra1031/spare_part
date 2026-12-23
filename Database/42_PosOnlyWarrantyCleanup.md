# POS-only warranty

Migration 20261223140000_RetireStandaloneWarranty removes the separate empty PartWarrantyTerms and PartWarrantyClaims tables and obsolete Product.WarrantyDays. POS battery serial numbers, installation dates, editable warranty months, per-unit ExtraBatteryUnits and invoice printing are unchanged. Entering a serial fills a blank installation date and 12-month warranty; the user can edit them. Separate claim handling is deliberately retired.

Existing installations require application stop, correct database, recoverable backup and the reviewed explicit upgrade:

    .\Garage_spare_parts.exe --upgrade-database --retire-legacy

The existing backup and explicit approval gate protects the 45→43-table migration. Existing warranty history, nonzero master warranty days, unexpected foreign keys or changed shared SQL definitions block removal. Never manually drop tables or bypass a guard. Restoration requires verified backup plus corresponding release.
