/*
    01_CreateDatabase.sql
    Creates the AIWealthSimulator database on SQL Server (2019+ / Azure SQL Edge / LocalDB).
    Run order: 01 -> 02 -> 03 -> 04. Scripts 02-04 are safe to re-run on a dev machine.
*/
IF DB_ID(N'AIWealthSimulator') IS NULL
BEGIN
    CREATE DATABASE AIWealthSimulator;
END
GO

ALTER DATABASE AIWealthSimulator SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
GO
