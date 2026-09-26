# ADR-005: Cookie authentication with PasswordHasher, without ASP.NET Identity

## Status
Accepted

## Date
2026-09-25

## Context
The design has its own `Users` table, a `UserRepository` and an `AuthenticationService`. Two roles are needed (Client, Admin). Features like external logins and 2FA are out of scope for the simulator.

## Decision
Use cookie authentication directly, with ASP.NET Core's `PasswordHasher<User>` for PBKDF2 hashes. `AuthenticationService` checks credentials and builds a claims principal (user id, name, email, role, client id). Roles are enforced with `[Authorize(Roles = ...)]`. Sign-in and registration are rate limited.

## Alternatives considered
- **Full ASP.NET Core Identity.** Many features, but it needs its own schema (or custom stores over Dapper) and its default UI, which is more than two roles require. Rejected.
- **JWT bearer tokens.** Suited to APIs and SPAs, but this is a server-rendered MVC app where cookies and antiforgery fit better. Rejected.

## Consequences
- The auth code is small and fully unit-tested, and the hashes use the Identity V3 format, so moving to Identity later is possible.
- There's no password reset, lockout or 2FA. Add these before anything beyond the simulator uses this.
