# Database backup

`AIWealthSimulatorDB.bak` is a SQL Server backup of the demo database (synthetic data only), taken on 28 Sep 2026.

To restore it in SSMS: right-click **Databases → Restore Database… → Device**, choose this file, and restore as `AIWealthSimulatorDB`.
The backup was made on **SQL Server 2025** (version 17), so it restores only on SQL Server 2025 or newer. On SQL Server
2019 or 2022, run the scripts in `SQL Scripts` (01 → 05) instead: they build the same database from scratch. Full steps are
in [docs/college/SETUP-SSMS.md](../docs/college/SETUP-SSMS.md).
