# Database backup

`AIWealthSimulatorDB.bak` is a SQL Server backup of the demo database (synthetic data only), taken on 30 Sep 2026 (version 1.2: the 12 funds and the 15 synthetic stocks).

To restore it in SSMS: right-click **Databases → Restore Database… → Device**, choose this file, and restore as `AIWealthSimulatorDB`.
The backup was made on **SQL Server 2025** (version 17), so it restores only on SQL Server 2025 or newer. On SQL Server
2019 or 2022, run the scripts in `SQL Scripts` (01 → 05) instead: they build the same database from scratch. Full steps are
in [docs/college/SETUP-SSMS.md](../docs/college/SETUP-SSMS.md).

> A database made by an older version (no `InstrumentType` column) is reported by set-up, which offers to rebuild it
> from the scripts. With `sqlcmd`, add `-I` as well as `-C`.
