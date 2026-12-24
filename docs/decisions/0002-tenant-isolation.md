# ADR 0002 — Tenant isolation: shared tables, EF Core query filters and SaveChanges enforcement

- **Status:** Accepted 2026-12-06 (proposed 2026-11-30)

## Context

DiligenceScope is multi-tenant: each advisory firm is an **Organization**, and one firm must never see, change or
delete another firm's data. This is the most important security property of the product, and the showcase is
judged on whether it holds.

The security rules for tenant data are fixed:

- every tenant-owned entity has a non-nullable `OrgId`;
- `OrgId` comes **only** from `ITenantContext`, never from a form, route or query string;
- EF Core global query filters scope every tenant-owned entity to the current `OrgId`;
- `SaveChanges` sets `OrgId` on new entities and **throws** if an entity's `OrgId` differs from the context;
- `IgnoreQueryFilters()` is forbidden outside code marked for platform-admin use;
- every tenant-owned entity gets a cross-tenant integration test.

This ADR records **how** those rules are implemented, which other approaches were considered, what the design
defends against, and what it doesn't.

Constraints that shaped it:

- One PostgreSQL database. Expected scale for v1: tens of organizations, thousands of rows per
  tenant, so per-tenant databases or schemas buy nothing.
- EF Core 10 with no repository layer: application code uses `AppDbContext` directly, so the protection has
  to live **inside** the `DbContext`, where every query and write passes, not in a wrapper that code can skip.
- A user can belong to more than one Organization (invitations come later). v1 starts with one membership per user, but
  the design must not assume that.
- Users (`AspNetUsers`) are global, not tenant-owned: the same person can be in several firms.

## Options considered

| Option | How it works | Why not (for now) |
|---|---|---|
| Database per tenant | One Postgres database per Organization; connection string chosen per request | Strongest isolation, but migrations, backups and connection pools multiply per tenant; far too heavy for v1's scale and one-week timeline |
| Schema per tenant | One schema per Organization in one database | Same operational cost as above with weaker isolation; EF Core's model caching per schema is awkward |
| Postgres Row-Level Security (RLS) | Policies on each table compare `org_id` to a session setting (`SET app.org_id`) | Strong — enforced by the database even for raw SQL. But the session setting must be set and reset on every pooled connection, migrations and tests need a policy-exempt role, and errors show up as "no rows" far from the cause. Good **defense in depth later**, not the only layer |
| **Shared tables + EF Core query filters + SaveChanges enforcement** (chosen) | Every tenant-owned row carries `OrgId`; the `DbContext` filters every read and checks every write | Protection depends on all data access going through EF Core — mitigated by the red-flag scan and the residual-risk items below |

## Decision

### 1. The tenant context

`ITenantContext` (Core) is a **scoped** service — one instance per HTTP request — with:

- `Guid? UserId` — the signed-in user;
- `Guid? OrgId` — the active Organization, set **only after** a database check that the user is a member.

The concrete `TenantContext` (Infrastructure) allows each value to be set **once per scope**; setting it again to a
different value throws. If no tenant is set, `OrgId` is `null`, and everything below **fails closed**.

How the values get set:

| Moment | Who sets it | What is set |
|---|---|---|
| Normal request | `TenantResolutionMiddleware`, after `UseAuthentication` | `UserId` from the cookie's user-id claim; `OrgId` from the `org_id` claim **after** a membership check |
| Sign-in (and security-stamp refresh) | the claims-principal factory, after Identity has verified the credentials | `UserId` of the user being signed in, so it can read that user's memberships to pick the `org_id` claim |
| Registration | `OrganizationOnboarding`, through `ITenantBootstrap.Begin(orgId)` | `OrgId` of the Organization being created in the same unit of work |

*Added 2026-12-06 (no change to the rules above):* signed-in users can't use the pages that sign
someone in or create an account (Login, LoginWith2fa, LoginWithRecoveryCode, Register); a shared server-side page
filter redirects them. So a request never signs in a second user, and the once-per-request rule never has to give.

### 2. Request flow

```
Browser ──cookie──▶ UseAuthentication
                      │ ClaimsPrincipal: user id, org_id (cookie is encrypted and signed by Data Protection)
                      ▼
                    TenantResolutionMiddleware
                      │ anonymous            → no tenant (OrgId null), continue
                      │ authenticated        → tenant.UserId = user id
                      │                        SELECT EXISTS membership WHERE user_id = @u AND org_id = @o   (1 indexed query)
                      │   membership exists  → tenant.OrgId = org_id
                      │   membership missing → sign out, redirect to /Account/Login   (fail closed)
                      ▼
                    UseAuthorization (fallback policy: authenticated user)
                      ▼
                    Page handler → AppDbContext (filters use tenant.OrgId / tenant.UserId)
```

The `org_id` claim is chosen at sign-in by the claims-principal factory: the user's oldest membership (v1 users
have exactly one). The cookie can't be forged without the Data Protection keys, but the claim alone is still not
trusted: the per-request membership check means a member who is removed loses access on their **next request**,
not when the cookie expires.

### 3. Query filters

`AppDbContext` receives `ITenantContext` through its constructor and exposes `CurrentOrgId` / `CurrentUserId`
properties. EF Core reads those properties **per query execution** (they are parameters, not values baked into
the cached model), so one compiled model serves every tenant safely.

Filters use EF Core 10 **named query filters**, so tenant and soft-delete filters are separate and can be
reasoned about independently:

| Entity | Filter `"Tenant"` | Filter `"SoftDelete"` |
|---|---|---|
| every `ITenantOwned` (Engagement today, Document/Finding/Report later) | `e.OrgId == CurrentOrgId` | — |
| every `ISoftDeletable` (Engagement today) | — | `!e.IsDeleted` |
| `Membership` | `m.OrgId == CurrentOrgId \|\| m.UserId == CurrentUserId` | — |
| `Organization` | `o.Id == CurrentOrgId \|\| Memberships.Any(m => m.OrgId == o.Id && m.UserId == CurrentUserId)` | — |

Notes:

- Filters are applied **by convention**: `OnModelCreating` loops over the model and adds the Tenant filter to every
  entity type implementing `ITenantOwned`, and the SoftDelete filter to every `ISoftDeletable`. A new entity gets
  its filters by implementing the interface; nobody has to remember to add them.
- A **model test** asserts that every `ITenantOwned` entity type has a filter named `"Tenant"`, so a change that
  breaks the convention fails the build.
- With no tenant, `CurrentOrgId` is `null` and `OrgId == null` is false for a non-nullable column: **every tenant
  filter returns no rows**.
- Membership's extra clause (`UserId == CurrentUserId`) lets a user see **their own** memberships across
  organizations — needed to resolve the tenant and, later, for the org switcher — without seeing anyone else's.
  Organization's clause follows from it.
- Filters also apply to `Find`/`FindAsync` (which queries when the entity isn't tracked), `Include`d navigations,
  and the `WHERE` clause of `ExecuteUpdate`/`ExecuteDelete`.

### 4. SaveChanges enforcement

`SaveChanges` and `SaveChangesAsync` both run one check, `EnforceTenancy()`, over the change tracker **before**
anything is written. The rules:

| Entity | State | Rule |
|---|---|---|
| any `ITenantOwned` | any write, **no tenant** | throw |
| `ITenantOwned` | Added | `OrgId` empty → set to `CurrentOrgId`; `OrgId` set and ≠ `CurrentOrgId` → throw |
| `ITenantOwned` | Modified / Deleted | **original** `OrgId` (as loaded) ≠ `CurrentOrgId` → throw; `OrgId` property modified → throw |
| `ISoftDeletable` | Deleted | converted to Modified with `IsDeleted = true`, `DeletedAtUtc = now`, `DeletedByUserId = CurrentUserId` (throw if no user) |
| `Organization` | Added | allowed only while bootstrapping (§5 below) and only if `Id == CurrentOrgId` |
| `Organization` | Modified | `Id == CurrentOrgId`, else throw |
| `Organization` | Deleted | always throw (no org deletion in v1) |

The exception is an `InvalidOperationException` with a message naming the entity type and state but **not** the
IDs or data. It is not caught anywhere in application code: a tenancy violation is a bug, and the request fails
with a 500.

Checking the **original** `OrgId` (not just the current one) catches a changed `OrgId` on a loaded entity, and an
attached entity that still carries another tenant's `OrgId`. The filters already prevent loading another tenant's
row in the first place.

The database checks `OrgId` too. `OrgId` is a **concurrency token** on every `ITenantOwned` entity, set by the same
convention as the Tenant filter, so EF Core adds `AND "OrgId" = <original>` to every `UPDATE` and `DELETE` that
`SaveChanges` generates. That covers the one case the check above can't see: an attached entity built from user
input, e.g. `db.Update(new Engagement { Id = guessedId, OrgId = myOrg, ... })`. Nothing was loaded, so EF Core takes
the supplied `OrgId` as the original value and `EnforceTenancy` passes; the database then finds no matching row and
EF Core throws `DbUpdateConcurrencyException`. Like the other tenancy errors it is not caught: the request fails.
No code may catch it and retry by reloading the entity, since a reload could pick up another tenant's `OrgId`.
EF Core logs a concurrency failure only at Debug by default, so `AppDbContext.OnConfiguring` raises its
`OptimisticConcurrencyException` event to Error: every forged write is logged at Error, with the exception's type
and message in the log message (EF Core doesn't attach the exception object, so there is no stack trace).

*Corrected 2026-12-17:* this section used to say the forged case above was caught before the concurrency token
existed. *Updated 2026-12-18:* the concurrency token now closes it.

### 5. Bootstrapping during registration

Registration creates a user, an Organization and an Owner Membership **in one database transaction** — but at
that moment there is no tenant, so a Membership insert would fail enforcement. The fix is a narrow, explicit door:

1. `OrganizationOnboarding` opens a transaction on the scoped `AppDbContext`.
2. It creates the user through `UserManager` (same scoped context, so the same transaction).
3. It adds the new `Organization` and calls `ITenantBootstrap.Begin(org.Id)`. `Begin` throws if a tenant is already
   set in this scope.
4. It adds the Owner `Membership` (its `OrgId` is filled from the context) and calls `SaveChanges`. Enforcement runs
   as normal, with one extra rule while bootstrapping: the save **must** contain an Added `Organization` whose
   `Id == CurrentOrgId`, otherwise it throws. This stops `Begin` being used to write into an existing Organization.
5. The transaction commits; the request ends with a redirect to "check your email". The account can't sign in until
   it's confirmed.

`ITenantBootstrap` is a separate interface from `ITenantContext`, injected only into `OrganizationOnboarding`, so
using it anywhere else stands out in review. SaveChanges enforcement itself has **no exemptions**.

### 6. Things deliberately not done

- **No `DbContext` pooling**: the context holds per-request tenant state; pooling would risk one request's
  tenant leaking into another's.
- **No `IgnoreQueryFilters()`** anywhere. It's flagged by `scripts/red-flags.sh`.
- **`OrgId` is never a page-model or input-model property** that model binding can fill.

## What this defends against

| # | Threat | Control | Proven by |
|---|---|---|---|
| T1 | Org B user lists Org A's data | Tenant filter | integration test (cross-tenant list) |
| T2 | Org B user opens Org A's record by guessing its ID | Tenant filter applies to by-ID lookups and `Find` | integration test (guessed ID returns nothing) |
| T3 | Org B user edits or deletes Org A's record (forged ID in a form) | Filter hides the row, so the handler gets nothing to change; attaching another tenant's entity fails the original-`OrgId` check; forging its `OrgId` too fails the `OrgId` concurrency token | integration tests (update, delete, attach, forged `OrgId`) + model test |
| T4 | A form or query string supplies `OrgId` | `OrgId` is never bound; set from the context; a mismatch throws | integration test (mismatched OrgId throws) |
| T5 | A removed member keeps using an old cookie | Per-request membership check | integration test (removed membership loses access next request) |
| T6 | A tampered `org_id` claim | Cookie encrypted and signed by Data Protection; membership check anyway | covered by T5's check |
| T7 | A developer adds a tenant-owned entity and forgets the filter | Filter-by-convention + model test | model test |
| T8 | Code writes with no tenant (e.g. a future background job) | No tenant ⇒ reads return nothing and writes throw | integration test (write with no tenant throws) |
| T9 | Accidental hard delete of a soft-deletable record | `Deleted` converted to soft delete | integration test (row still in DB after `Remove`) |
| T10 | `IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw` used to get around the filters | `scripts/red-flags.sh` fails the PR unless the line is `// REVIEWED:` | CI |
| T11 | The bootstrap door is used to write into an existing Organization | `Begin` only on an empty scope; the save must add that Organization | integration tests |
| T12 | Weak tests pass while the enforcement is broken | Stryker `security.json` mutates the tenancy code, break threshold 75% | mutation run |

*Added 2026-12-07 (no change to the decision):* the "Proven by" column maps to these tests.

| # | Tests (`tests/DiligenceScope.IntegrationTests` unless noted) |
|---|---|
| T1, T2 | `TenantIsolationTests.OrgBCannotListOrgAsEngagements`, `OrgBCannotReadOrgAsEngagementByItsId` |
| T3 | `TenantIsolationTests.OrgBCannotEditOrgAsEngagement`, `OrgBCannotDeleteOrgAsEngagement`, `OrgBCannotEditOrgAsEngagementByForgingItsOrgId`, `OrgBCannotDeleteOrgAsEngagementByForgingItsOrgId`, `OrgBCannotRemoveOrgAsMembershipByForgingItsOrgId`; `UnitTests/Infrastructure/AppDbContextModelTests.EveryTenantOwnedEntityChecksOrgIdWhenWriting` |
| T4 | `TenantIsolationTests.AddingAnEntityWithAnotherOrgIdThrows`, `OrgACannotMoveAnEngagementToOrgB`, `TheSynchronousSaveIsCheckedToo`; `NewEntitiesGetTheTenantsOrgId` |
| T5, T6 | `TenantResolutionTests.ARemovedMemberIsSignedOutAtTheNextRequest` (also on an anonymous page), `ACookieWithoutAnOrganizationIsRefused`; `OrganizationClaimTests.AMemberRemovedFromAnOrganizationWithOtherMembersLosesAccessAtOnce` |
| T7 | `UnitTests/Infrastructure/AppDbContextModelTests` (every tenant-owned entity has the filter; migrations match the model) |
| T8 | `TenantIsolationTests.WithNoTenantNothingIsVisibleOrWritable` |
| T9 | `SoftDeleteTests.RemoveHidesTheRowButKeepsIt` (checked with plain SQL outside EF Core) |
| T11 | `OrganizationWriteTests` (bootstrap must add its organization; organizations added only while bootstrapping, changed only by their own tenant, never deleted) |
| T12 | Stryker `security.json`: **92.24%** on 2026-12-07 (break 75, high 90); survivors are exception-message texts and one equivalent mutant |
| — | Users in two organizations: `TenantIsolationTests.AMemberOfTwoOrganizationsSeesBothButOnlyTheCurrentOnesMembers`, `OrganizationClaimTests.SignInPicksTheOldestMembership` |

Every planted bug in this design's code (filter not applied, membership check always passing, user or organization
allowed to change mid-request) was caught by the tests above.

## Residual risks (not covered by this design)

- **`ExecuteUpdate` / `ExecuteDelete` skip `SaveChanges`.** The filters still scope their `WHERE` clause, but they can
  set `OrgId` to another value or hard-delete a soft-deletable row. Proposed fix: add them to the red-flag pattern.
- **Raw SQL and a second `DbContext`** bypass everything here; only review and the red-flag scan stop them.
  Postgres Row-Level Security would close this gap and is the natural next layer if the product grows.
- **Background jobs** (later) have no HTTP request, so no tenant. They will fail closed by design, but the job worker
  needs its own way to set the tenant from the job's stored `OrgId` — a decision for the jobs issue.
- **Org switching** (later): the claims factory always picks the oldest membership, so a security-stamp refresh
  would reset a user's chosen org. The org-switcher issue must store the chosen org and re-check membership.
- The per-request membership query adds one indexed lookup per authenticated request (≈ sub-millisecond on the
  `(UserId, OrgId)` unique index). Acceptable at v1 scale; cacheable later if it ever shows up in profiles.

## Consequences

- All tenant isolation lives in three reviewable places: `TenantContext`, `TenantResolutionMiddleware` and
  `AppDbContext` (filters + `EnforceTenancy`). These are the files to review line by line, and the scope of
  `stryker/security.json`.
- Application code never mentions `OrgId` when reading, and normally not when writing either. That's simpler, but it
  means a bug in these three places affects everything — hence the mutation-testing threshold.
- Every new tenant-owned entity needs only: implement `ITenantOwned` (and `ISoftDeletable` if it's soft-deleted),
  plus its own cross-tenant integration test.
