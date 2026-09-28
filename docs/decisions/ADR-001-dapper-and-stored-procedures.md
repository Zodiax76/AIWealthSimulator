# ADR-001: Dapper with stored procedures for data access

## Status
Superseded by [ADR-008](ADR-008-plain-ado-net.md) on 2026-09-26: the college brief requires plain ADO.NET.

## Date
2026-09-25

## Context
The Phase 0 design specifies `Data/DbConnectionFactory.cs`, one repository per area, and a `SQL Scripts/` folder with `04_StoredProcedures.sql`. The schema is small but has multi-row invariants: registration creates three rows, and a transaction must update holdings and the ledger together. The project is also coursework, where hand-written, reviewable SQL is a plus.

## Decision
Use Dapper over `Microsoft.Data.SqlClient`. Repositories sit behind interfaces. Stored procedures handle multi-step writes (`usp_RegisterClient`, `usp_RecordTransaction`) and read-heavy queries (search, portfolio, reports). Simple single-table reads and writes use inline parameterised SQL. The schema is owned by the SQL scripts, not by code migrations.

## Alternatives considered
- **Entity Framework Core with migrations.** Less SQL to write and typed LINQ. But it doesn't match the specified `DbConnectionFactory` / `SQL Scripts` structure, hides the SQL, and tends to spread change tracking into services. Rejected.
- **Stored procedures for everything.** Most control, but the simple MERGE and SELECT statements would add many procedures with no benefit. Rejected.

## Consequences
- The SQL is explicit, and the invariants are enforced in one transaction in the database (`HOLDLOCK` / `UPDLOCK`).
- Schema changes need a script update and a matching model change. There are no automatic migrations.
- The repositories are thin, so services are tested against the in-memory fake. The SQL itself needs a real database to verify (see TESTING.md).
