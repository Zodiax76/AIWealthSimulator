# Database

SQL Server. The scripts are in `SQL Scripts/` and run in number order. `02_CreateTables.sql` **drops and recreates every table**, so use it on development machines only.

## Schema

```mermaid
erDiagram
    Users ||--o| Clients : "has"
    Clients ||--o| ClientPersonalDetails : ""
    Clients ||--o| ClientKYC : ""
    Clients ||--o{ BankDetails : ""
    Clients ||--o{ Nominees : ""
    Clients ||--|| Onboarding : ""
    Clients ||--o{ PortfolioHoldings : ""
    Clients ||--o{ Transactions : ""
    Clients ||--o{ Goals : ""
    MutualFunds ||--o{ PortfolioHoldings : ""
    MutualFunds ||--o{ Transactions : ""
    Users ||--o{ ClientKYC : "verifies"
```

| Table | Key columns and rules |
|---|---|
| `Users` | Unique `Email`, `PasswordHash` (ASP.NET V3), `Role` ∈ Client/Admin, `IsActive`, `LastLoginAt` |
| `Clients` | One per client user. `ClientCode` is `AIW` + 6 digits. `RiskProfile` ∈ the five profiles, `RiskScore` 5–20 |
| `ClientPersonalDetails` | One row per client. `Pincode` must match `[1-9]#####`. Gender is checked |
| `ClientKYC` | `PAN` is unique and must match `AAAAA9999A`. `AadhaarLast4` only. `KycStatus` ∈ Pending/Submitted/Verified/Rejected. Records who verified it and when |
| `BankDetails` | `AccountNumberLast4` only. `IFSC` must match `AAAA0XXXXXX`. One `IsPrimary` row (older rows are kept with `IsPrimary = 0`) |
| `Nominees` | `SharePercent` > 0 and ≤ 100 |
| `Onboarding` | One per client. `CurrentStep` 1–6. `Status` ∈ InProgress/Submitted/Approved/Rejected. Submitted and completed timestamps, review remarks |
| `MutualFunds` | Unique `SchemeCode`. `AssetClass` ∈ Equity/Debt/Hybrid/Gold/Liquid. `RiskLevel` is the SEBI riskometer. NAV > 0, `MinInvestment` |
| `PortfolioHoldings` | Unique (ClientId, FundId). `Units` ≥ 0. `InvestedAmount` is the average-cost basis |
| `Transactions` | Purchase/Redemption/SIP. Amount > 0. Units and NAV at execution. Indexed by (ClientId, TransactionDate DESC) |
| `Goals` | Target in today's rupees, target year, inflation 0–20%, SIP ≥ 0, step-up 0–50%, earmark 0–100% |

Every CHECK constraint on user input has a matching validation attribute (regex, range or `[OneOf]` against the dropdown lists), so a bad value is caught on the form before it reaches the database. Status values come from the constants in `Models/Constants.cs`.

## Stored procedures (`04_StoredProcedures.sql`)

| Procedure | Purpose |
|---|---|
| `usp_RegisterClient` | Creates the user, client (and its code) and onboarding row in one transaction. Raises `50001` for a duplicate email |
| `usp_SearchClients` | Admin search across name, email, client code, mobile and exact PAN, with KYC and onboarding filters and paging. `TotalCount` is on every row |
| `usp_GetClientPortfolio` | Holdings joined to funds at the latest NAV |
| `usp_RecordTransaction` | Converts an amount to units at NAV and updates holdings with `MERGE ... HOLDLOCK`. A redemption checks units held under `UPDLOCK` and reduces the cost basis proportionally. Within one paisa's worth of units of the full holding, it redeems exactly the units held, so "redeem all" never fails and never leaves unsellable dust. Writes the ledger. Raises `50010`–`50013` for business-rule errors |
| `usp_Report_AumByAssetClass` | AUM, invested amount and investors per asset class |
| `usp_Report_OnboardingFunnel` | Clients reaching each of seven stages |
| `usp_Report_TopFunds` | Top N funds by AUM |

Errors numbered 50000 and above carry messages meant for users. The repositories turn them into `BusinessRuleException`, and turn unique-key violations (2627/2601) into `DuplicateValueException`.

## Demo data (`03_SeedDemoData.sql`)

- 10 fictional "Demo Mutual Fund" schemes across all five asset classes, with NAVs as of 25 Sep 2026.
- 1 admin and 3 clients at different stages (approved with a portfolio, submitted, in progress). See the README for logins.
- Priya's portfolio (about ₹5.1 L across 5 funds), purchase history and two goals: *Retire at 55* and *Daughter's engineering degree*.

The password hashes in the seed were generated with `PasswordHasher<User>`. They verify as they are, and the app upgrades each to the current iteration count on its first successful sign-in.
