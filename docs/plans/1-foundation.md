# Plan — #1 Day 1: foundation

> **Approved** (human, 2026-12-06: "the plan and decisions are approved"). All human calls in
> `docs/design-decisions/1-foundation.md` were decided on 2026-11-30.

Issue: #1 · Decisions doc: `docs/design-decisions/1-foundation.md` · Branch: `feature/1-day-1-foundation`

## Context

Issue #1 asks for the secure, tested foundation before any feature work: scaffold, CPM + lock files, Postgres/EF
Core 10, Identity with confirmation/lockout/TOTP, tenant isolation exactly per CLAUDE.md §5, the Bootstrap shell,
and the full test stack (unit, integration with Testcontainers, Playwright E2E, Stryker). Out of scope: engagements
UI, documents, AI, jobs, invitations, deployment. Everything is written fresh (no outside code read).

Environment facts found while planning (they drive H1):
- .NET SDK 10.0.404 installed; `global.json` (10.0.100, latestFeature) is satisfied.
- **No Docker engine, no WSL, no `pwsh`** on the dev machine. Integration tests, E2E, `docker-compose`, migrations
  against a DB and the Stryker security run all need a container engine.
- NuGet now has .NET/EF Core **11.0.0**. CLAUDE.md fixes .NET 10 / EF Core 10, so the plan pins the latest
  **10.0.x**: Microsoft.* 10.0.15, Npgsql EF 10.0.4. dotnet-stryker latest = 5.2.0.

## Files and projects

```
DiligenceScope.slnx                       (.NET 10 default solution format)
Directory.Packages.props                  CPM, GlobalPackageReference SonarAnalyzer.CSharp
.editorconfig                             C# conventions + commented analyzer relaxations
.config/dotnet-tools.json                 dotnet-stryker 5.2.0, dotnet-ef 10.0.15
docker-compose.yml, .env.example          local Postgres (password from git-ignored .env)
stryker/core.json, stryker/security.json
src/DiligenceScope.Core/
  Common/ITenantOwned.cs, ISoftDeletable.cs
  Organizations/Organization.cs, Membership.cs, MembershipRole.cs
  Engagements/Engagement.cs                (Id, OrgId, ClientName + soft-delete fields only)
  Findings/FindingSeverity.cs, FindingStatus.cs   (enums only — needed by the badge partial)
  Tenancy/ITenantContext.cs
src/DiligenceScope.Infrastructure/
  Identity/ApplicationUser.cs              IdentityUser<Guid>, Id = Guid.CreateVersion7()
  Persistence/AppDbContext.cs              filters + SaveChanges enforcement + soft-delete conversion
  Persistence/Configurations/*.cs, Migrations/  (Initial)
  Tenancy/TenantContext.cs, TenantResolutionMiddleware.cs, OrganizationOnboarding.cs
  Email/<dev email sender per H4>
  DependencyInjection.cs
src/DiligenceScope.Web/
  Program.cs (ValidateOnBuild/ValidateScopes in Development+Testing, fallback policy, anonymous-page allowlist,
              plus the H9 items: rate limiting, security headers/CSP, Data Protection key folder, HSTS in prod)
  Pages/Shared/_Layout.cshtml, _UserMenu, _ToastContainer, _ModalContainer, _StatusBadge, _SeverityBadge
  Pages/Account/* (per H3), Pages/Index (authenticated home), Pages/Error
  TagHelpers/ValidationClassTagHelper.cs   (is-invalid / invalid-feedback, one shared helper)
  Pages/Account/SignedOutOnlyAttribute.cs  (page filter: signed-in users can't use Login/2FA/recovery/Register — H10 D)
  Ui/BadgeStyles.cs                         (single severity/status → Bootstrap class map)
  wwwroot/lib/bootstrap (latest 5.3.x), bootstrap-icons, htmx (H8c); no jQuery (H15 B)
  wwwroot/js/theme.js, site.js; wwwroot/css/site.css (--bs-* vars only)
tests/DiligenceScope.UnitTests/           Core + BadgeStyles + validation tag helper
tests/DiligenceScope.IntegrationTests/    PostgresFixture, AppFactory, tenancy/auth/DI tests
tests/DiligenceScope.E2ETests/            Playwright, Kestrel via WebApplicationFactory.UseKestrel (.NET 10)
docs/decisions/0001-record-architecture-decisions.md, 0002-tenant-isolation.md
docs/design-decisions/1-foundation.md, docs/plans/1-foundation.md, docs/browser-smoke-checklist.md (entries)
```

Existing `Directory.Build.props`, `global.json`, `scripts/`, `.github/` are kept; only `mutation.yml` changes if the
Stryker 5.2 CLI differs (checked after install with `dotnet stryker --help`, especially the `--since:<ref>` syntax).

## Packages (all pinned in Directory.Packages.props; approval = H8)

- Runtime: Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4, Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.15,
  Microsoft.EntityFrameworkCore.Design 10.0.15 (PrivateAssets), QR code library per H8b.
- Global analyzer: SonarAnalyzer.CSharp 10.37.0.15768.
- Tests: xunit.v3 + xunit.runner.visualstudio (VSTest mode, because ci.yml uses `--filter/--logger trx/--collect`),
  Microsoft.NET.Test.Sdk 18.12.0, coverlet.collector, Microsoft.AspNetCore.Mvc.Testing 10.0.15,
  Testcontainers.PostgreSql 4.17.0, Microsoft.Playwright 1.65.1. Assertion library per H8a.
- Front-end (vendored, not NuGet): Bootstrap 5.3.x latest, Bootstrap Icons latest 1.x, htmx 2.x (timing per H8c).
- Container image per H8d, the same tag in compose and Testcontainers.

## Data model (migration `Initial`)

| Table | Columns | Pattern |
|---|---|---|
| Identity tables | Guid keys | — |
| Organizations | Id, Name, CreatedAtUtc | the tenant itself; filter per H6 |
| Memberships | Id, OrgId, UserId (FK AspNetUsers), Role, CreatedAtUtc; unique (OrgId, UserId) | tenant-owned, hard delete (1a) |
| Engagements | Id, OrgId, ClientName, IsDeleted, DeletedAtUtc, DeletedByUserId; index (OrgId) | tenant-owned, soft delete (1a) |

IDs `Guid.CreateVersion7()`, timestamps `DateTimeOffset` UTC. Largest-tenant sizing: Day 1 queries are by PK or
by indexed (OrgId)/(UserId); tenant resolution = 1 indexed query per request (H6); no loops over rows.

## Tenancy design (H5–H7 decided; full design and threat table in ADR 0002)

- `ITenantContext` (scoped): `UserId` (from the auth cookie claim) and `OrgId`. No tenant ⇒ `OrgId` null ⇒ every
  tenant filter matches **nothing** (fail closed).
- `AppDbContext` takes `ITenantContext`; named EF Core 10 filters `"Tenant"` (`e.OrgId == CurrentOrgId`) and
  `"SoftDelete"` (`!e.IsDeleted`), applied by convention to every `ITenantOwned` / `ISoftDeletable` type. A model
  test asserts every `ITenantOwned` entity has the Tenant filter, so a new entity can't miss it.
- `SaveChanges(Async)`: Added `ITenantOwned` with empty OrgId ⇒ set from context; any Added/Modified/Deleted
  tenant-owned entity whose OrgId ≠ context OrgId (or no tenant) ⇒ `InvalidOperationException`; OrgId is also
  marked immutable after insert. `Deleted` on an `ISoftDeletable` becomes an update setting IsDeleted/DeletedAtUtc/
  DeletedByUserId, so `Remove()` can never hard-delete those tables.
- No `DbContext` pooling (the context holds per-request tenant state). No `IgnoreQueryFilters()` anywhere.

## Identity and security

`RequireConfirmedAccount`, unique email, lockout 5 attempts / 15 min (also for new users), password length ≥ 12
with default complexity, TOTP via the default authenticator token provider, recovery codes. Fallback policy =
authenticated user; anonymous pages listed once in `Program.cs` (each line `// REVIEWED:` for red-flags).
Per H9: rate limiting (N16), security headers + CSP and HSTS (N17), Data Protection key folder (N18).
Tenant isolation design in full: `docs/decisions/0002-tenant-isolation.md` (Accepted).

## UI shell

`_Layout`: `navbar` with brand, org name (switcher placeholder — single org today), user menu (account/MFA,
theme toggle, sign out as a POST form with antiforgery), `container-xxl`, toast container (`aria-live`), modal
container (`#modal-container`, htmx target later). `theme.js` loaded in `<head>` sets `data-bs-theme` from
`localStorage` / `prefers-color-scheme` before paint. Account pages use a centered card layout. No inline style or
script.

## Tests (each acceptance criterion → at least one test)

Integration (shared `PostgresFixture` per test assembly → one container; each test class fixture creates its own
database; no Docker engine ⇒ fail with a clear message, locally and in CI — H2 decided):
- DI: host built with ValidateOnBuild/ValidateScopes; resolve every `PageModel` type in Web (via `ActivatorUtilities`
  in a scope) and every registered service whose type is from a DiligenceScope assembly.
- Migrations apply on an empty DB; model check: every `ITenantOwned` has the Tenant filter.
- Cross-tenant: an Org B context cannot list, `Find`/`FirstOrDefault` by guessed Id, update, or delete Org A's Engagement.
- SaveChanges throws for a mismatched OrgId (add, modify, delete) and for tenant-owned writes with no tenant.
- Soft delete: `Remove()` ⇒ row hidden from lists and by-Id lookups, still present (checked through a separate
  connection with a parameterized plain-SQL `SELECT`, test-only).
- HTTP: anonymous GET `/` ⇒ 302 to `/Account/Login?ReturnUrl=...`; register ⇒ Org + Owner membership created,
  sign-in blocked until confirmed; confirm (token captured by a test email sender) ⇒ sign-in works; 5 bad
  passwords ⇒ locked out; enable TOTP with a code computed in the test ⇒ next sign-in requires the 2FA step.
- Tenant resolution: a removed membership loses access on the next request (H6).
- Bootstrap (H7): `Begin` throws when a tenant is already set; a bootstrap save without an Added Organization with
  `Id == CurrentOrgId` throws; Organization can't be deleted or modified outside the current org (N21).
- Anonymous pages: the set of anonymous endpoints equals the N8 list exactly.
- H10 D: a signed-in user's GET and POST to Login, LoginWith2fa, LoginWithRecoveryCode and Register redirect to `/`
  and change nothing (no new sign-in, user or organization).
- H11 B: a signed-in request to an anonymous page still gets the membership check (a removed member is signed out
  there too).
- Security headers and CSP present on a page response (N17); rate limiter returns 429 over the limit (N16).
- Added in step 4 (2026-12-07):
  - H12 B: registering with an existing email (any case) shows the confirmation page, creates no user or
    organization, and sends the "someone tried to register" email.
  - Sign-in gives the same message for a wrong password, an unknown email and an unconfirmed account (N41).
  - H13 B: "Remember this browser" skips the code on the next sign-in; "Forget this browser" and resetting the
    authenticator both bring it back.
  - H14 C: a "Remember me" sign-in is rejected after 7 days even when it was used daily; a sign-in without it
    expires after 8 idle hours; another browser is signed out after a password change. These use a fake `TimeProvider`.
  - Recovery codes: one signs in, the same one fails a second time. Also check whether failed recovery codes count
    towards lockout (not yet confirmed), and record the answer.
  - Reset password: an unknown email and a bad token get the same message (N48); a link works once.
  - The QR handler needs sign-in, returns `image/png` with `no-store`, and encodes only the caller's own key (H8b).
  - Sign-out is POST only (N47).
  - Email links use `App:PublicBaseUrl` when set, and a forged `Host` header doesn't change them (N39).

Unit: BadgeStyles map (every enum value), validation tag helper, Core entity invariants.

E2E: anonymous protected page ⇒ login page; a signed-in user (seeded, confirmed) sees the navbar and toggles
light/dark (asserts `data-bs-theme` and that it persists after reload). Added for H15 B (2026-12-07): on Register,
an empty submit shows inline messages without a request to the server, and mismatched passwords show "The passwords
don't match." before submitting, then clear when fixed; no CSP violations in the console on any page.

Mutation: `stryker/security.json` → Infrastructure, mutate `Tenancy/**` + `Persistence/AppDbContext*.cs`, tested by
IntegrationTests, thresholds 90/80/75; `stryker/core.json` → Core, UnitTests, 80/65/60. Excludes migrations,
generated code, `Program.cs`, logging. Run the security config and report the score and any surviving mutants.

## Order of work

1. ✅ Record the human's decisions in the decisions doc; mark this plan approved (done 2026-12-06).
2. ✅ Scaffold, CPM, `.editorconfig`, tool manifest; build green (no Docker needed).
3. ✅ Core + Infrastructure (entities, AppDbContext, tenancy, migration), unit tests.
4. ✅ Web: Identity pages, layout, UI helpers, security middleware. H12–H14 decided 2026-12-07 (duplicate-email
   registration, "remember this browser" for 2FA, sign-in lifetime).
5. ✅ Integration + E2E tests, Stryker (2026-12-07; H16 B and H17 A applied).
   Needed a container engine (H1) and PowerShell 7; if they aren't available
   when this step starts, work stops and the human is told.
6. ✅ ADRs, smoke checklist, full verification, stage files, summary (2026-12-07; H18 decided and applied). PR description draft:
   `docs/plans/1-foundation-pr.md`.

## Verification (end of day)

```
dotnet tool restore
dotnet restore --locked-mode
dotnet build
dotnet format --verify-no-changes
dotnet test --filter "FullyQualifiedName!~E2ETests"
dotnet test tests/DiligenceScope.E2ETests
bash scripts/red-flags.sh main
dotnet stryker --config-file stryker/security.json
docker compose up -d; dotnet ef database update -p src/DiligenceScope.Infrastructure -s src/DiligenceScope.Web
```

Then run the app, register, confirm the account through the dev email output, enable MFA with an authenticator
app, and sign in again. Stage (not commit) everything including lock files; summary with the coverage statement
(CLAUDE.md §8.8) and the line-by-line review list (TenantContext, middleware, AppDbContext filters/SaveChanges,
Program.cs auth setup, onboarding).
