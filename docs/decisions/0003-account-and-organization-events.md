# ADR 0003 — Audit trail: account events and organization events

- **Status:** Accepted 2026-12-24

## Context

Sensitive actions need an append-only audit trail that people can review later: sign-in success and failure,
lockout, two-factor and recovery-code changes, password changes, and, inside an organization, every soft delete.
The rules:

- the audit row is written **in the same transaction** as the change it records, so a change is never saved
  without its row;
- if the audit write fails, the request fails (fail loud, not open);
- audit rows are never updated or deleted;
- audit rows never hold passwords, tokens, codes or other secrets.

Three facts about the app shape the design:

1. **Users are global; organizations are tenants** (ADR 0002). A sign-in or a password change belongs to a person,
   not to an organization: a user who belongs to two organizations signs in once.
2. **At sign-in there is no tenant.** The sign-in pages are anonymous, so `ITenantContext.OrgId` is empty, and
   `SaveChanges` refuses every tenant-owned write when no tenant is set.
3. **ASP.NET Core Identity saves its own changes** (failed-attempt counter, password hash, two-factor flag) and
   issues the sign-in cookie itself, before the page learns the result.

## Options considered

1. **Two tables: organization events and account events.** Each has its own isolation rule.
2. **One table with a nullable `OrgId`.** Account events have no organization; a narrow writer is allowed to save
   rows with no tenant.
3. **One table, account events copied to every organization the user belongs to.**

Option 2 opens a way to write tenant-table rows without a tenant and makes "which organization can see this row?"
unclear. Option 3 multiplies rows and shows one organization the sign-in pattern a user has in another.

## Decision

Option 1.

### Organization events (`AuditEvents`)

- Tenant-owned (`OrgId`), so the ADR 0002 query filter, `OrgId` stamping and concurrency check apply unchanged.
- Columns: `OrgId`, `UserId`, `Action`, `EntityType`, `EntityId`, `TimestampUtc`, `IpAddress`. Index on
  (`OrgId`, `TimestampUtc`).
- **Soft deletes are audited inside `AppDbContext`.** When `SaveChanges` turns a delete of an `ISoftDeletable`
  entity into an update, it adds the `AuditEvent` to the same save. One `SaveChanges` is one transaction, so the
  delete and its row are written together or not at all, and no page can forget to write the row. Each
  soft-deletable type has a fixed delete action; a type with no action can't be deleted (a unit test checks the
  model).
- A forged delete (another organization's row attached with this organization's `OrgId`) matches nothing in the
  `UPDATE`, so EF Core throws and the whole save rolls back. No row claiming that this organization deleted
  another's data is ever kept.

### Account events (`AccountSecurityEvents`)

- Owned by the user, not a tenant. Columns: `UserId`, `Action`, `TimestampUtc`, `IpAddress`. Index on (`UserId`,
  `TimestampUtc`). A query filter shows only the signed-in user's own rows, and none when nobody is signed in.
- Events: sign-in succeeded, two-factor step required, failed, not allowed (unconfirmed email), locked out;
  authenticator-code and recovery-code sign-in succeeded or failed; two-factor enabled, disabled, reset; recovery
  codes generated; password changed and reset; email confirmed. A failed sign-in for an email with no account is
  **not** stored, because there is no account to attach it to. Guessing at addresses is a monitoring problem, for
  the logs and their alerts.
- **Same transaction as Identity's change.** `IAccountAuditor.RunAsync` opens a transaction on the request's
  `AppDbContext`, runs the Identity call and records the events, then commits. Identity's user store saves through
  the same scoped context, so the account change and its events commit or roll back together, including the
  failed-attempt counter at sign-in.
- **Sign-in failure.** If a sign-in step's event can't be saved, the user is signed out again, the request's user
  is reset to anonymous, and the request fails with the error page. No session exists without its record.

### Both tables

- **Fixed actions, no free text.** Actions are constants in `AuditActions`; the entities refuse any other value.
  IP addresses are parsed and stored in canonical form. No column can hold a password, code, token or email
  address, and an integration test checks the column list.
- **Append-only in code.** The entities have no setters and no methods. `SaveChanges` throws if an audit row is
  modified or deleted. EF Core's bulk update and delete methods bypass `SaveChanges`, so the CI red-flag scan
  flags any use of them for review. There are no database triggers. In deployed environments the database user the
  app connects as gets no `UPDATE` or `DELETE` on these tables, and migrations run as a separate user.
- **Client IP** comes from `IRequestInfo`, implemented in the web project from the connection's remote address
  (the value the rate limiter uses). Behind a reverse proxy, forwarded headers must be configured with the
  deployment, or every row records the proxy.

### Retention

- Organization events: kept for the life of the organization.
- Account events: kept for 12 months (they hold IP addresses, which are personal data). The purge runs as a
  background job when background jobs exist. Until then nothing is purged.

## Consequences

- Two isolation rules to keep in mind: by organization, or by user. The model test requires every app table to
  have one or the other.
- A new soft-deletable entity needs an entry in `AuditActions`, or its delete throws.
- Each account page wraps its Identity call in `IAccountAuditor.RunAsync`. A page that changes an account without
  it writes no event. Review and the integration tests are what catch that.
- The retention purge, when it comes, needs its own reviewed path past the append-only rule (a separate database
  user), not a hole in `SaveChanges`.
