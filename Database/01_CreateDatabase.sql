-- HISTORICAL ONLY; NOT CURRENT RETAIL SCHEMA. DO NOT RUN ON THE APPLICATION DATABASE.
-- See DATABASE_SETUP.md and Database/46_RetailDatabaseAudit.sql.
USE [master];
GO
IF DB_ID(N'Garage_spare_parts') IS NULL
    CREATE DATABASE [Garage_spare_parts];
GO
