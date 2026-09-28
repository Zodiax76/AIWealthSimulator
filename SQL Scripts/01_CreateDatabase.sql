/*
    01_CreateDatabase.sql
    Creates the AIWealthSimulatorDB database.

    Run order in SQL Server Management Studio (connect to .\SQLEXPRESS with Windows Authentication):
        01_CreateDatabase.sql  ->  02_CreateTables.sql  ->  03_SeedDemoData.sql  ->  04_StoredProcedures.sql
    05_SampleQueries.sql is optional: ready-made queries to explore the data.

    Scripts 02 to 04 can be re-run on a development PC. 02 deletes every table and all its data.
    Written for SQL Server 2019 or later (Express, Developer or LocalDB).
*/
IF DB_ID(N'AIWealthSimulatorDB') IS NULL
BEGIN
    CREATE DATABASE AIWealthSimulatorDB;
END
GO

-- Readers see the last committed version of a row instead of waiting for writers,
-- so a report never blocks an admin who is saving a review.
ALTER DATABASE AIWealthSimulatorDB SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
GO
