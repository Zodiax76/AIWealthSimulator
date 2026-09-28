# ADR-008: Plain ADO.NET for all data access

## Status
Accepted. Supersedes [ADR-001](ADR-001-dapper-and-stored-procedures.md).

## Date
2026-09-26

## Context
The college brief (R1.2, R13.6–R13.10) requires ADO.NET for every database call: `SqlConnection`, `SqlCommand`,
`SqlDataReader`, `SqlDataAdapter` where it fits and `SqlTransaction` for all-or-nothing work, with no Entity Framework.
The student must also be able to explain every line in the viva. Version 0.x used Dapper (ADR-001), which hides the
reader loop and parameter building behind extension methods. The brief also asked for a new database,
`AIWealthSimulatorDB`, so the data layer was being rewritten anyway.

## Decision
- Remove Dapper. Every repository in `Data/` uses `Microsoft.Data.SqlClient` directly, through one small helper class
  (`Db.cs`: `IDb.OpenAsync`, `SqlHelpers.AddParam` / `AddDecimal` with explicit `SqlDbType` and size, and typed reader
  helpers).
- Seven repository interfaces (users, clients, onboarding, admin, investments, reports, AI log) in `Repositories.cs`.
  Services depend only on the interfaces.
- `await using` on every connection, command, reader and transaction.
- `SqlTransaction` for every multi-step change:
  - a section edit together with its audit rows (`WorkflowSql.ApplyEditAsync`);
  - a status change together with its history row (`ApplyStatusChangeAsync`, guarded by `WHERE Status = @From`);
  - a buy or redeem (`InvestmentRepository.ExecuteTradeAsync`, holding row locked with `UPDLOCK, HOLDLOCK`).
- Where each ADO.NET class fits:
  - `SqlDataReader.NextResultAsync` loads a whole client profile in one round trip (nine result sets).
  - `SqlDataAdapter` fills a `DataTable` for the transaction CSV export.
  - `SqlBulkCopy` loads the synthetic NAV top-up.
- Stored procedures for paged search (`usp_SearchClients`, with `OFFSET/FETCH` and a whitelisted sort), the dashboard
  counts, the client portfolio and the four admin reports. Everything else is inline parameterised SQL.
- SQL errors are translated into `DuplicateValueException` or `BusinessRuleException` in the repository, so services never
  see a `SqlException`.
- `DemoDataStore` implements the same seven interfaces in memory. `WorkflowContractTests` runs every scenario against
  both stores, and `SqlSeedTests` checks that the SQL seed and the demo data are the same world.

## Alternatives considered
- **Keep Dapper.** Less code, but it doesn't meet R1.2 as written, and the student would have to explain a library
  instead of ADO.NET itself. Rejected.
- **Entity Framework Core.** Explicitly excluded by the brief. Rejected.
- **Stored procedures for every statement.** The brief doesn't ask for it, and it would double the number of files
  to review for simple `SELECT`s and `UPDATE`s. Rejected.

## Consequences
- The repositories are longer (mapping columns by hand), but every query, parameter and transaction is visible and
  explainable.
- Two implementations of the interfaces must stay in step. The shared contract tests catch any difference in behaviour.
- The SQL tests need SQL Server. They use a throwaway database, `AIWealthSimulatorDB_Tests`, and are skipped when no server
  answers.
