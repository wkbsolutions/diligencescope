# Day 1 prompt — foundation

Paste this into Claude Code from the repo root. Start in **plan mode**.

---

Read CLAUDE.md fully. We're building Day 1 of DiligenceScope: the foundation. Do not write code yet —
first give me a plan covering files, packages, data model, security decisions and tests, and wait for my approval.
Include in the plan a draft of `docs/design-decisions/1-foundation.md` (template and rules: CLAUDE.md section 8c).
List every human call with options, trade-offs and your recommendation, and stop until I've decided them. Save the
doc with my decisions recorded as soon as I approve the plan, and keep it current as you work.

Scope for today:

1. **Solution scaffold** per the layout in CLAUDE.md (Web, Core, Infrastructure, UnitTests, IntegrationTests).
   Keep the existing `Directory.Build.props`, `global.json`, `scripts/` and `.github/` files.
2. **Central Package Management**: add `Directory.Packages.props` with current stable versions.
   Add `SonarAnalyzer.CSharp` as a global analyzer (`GlobalPackageReference`). Generate lock files (the human commits them).
3. Add a `.editorconfig` with sensible C# conventions. Only relax analyzer rules that are clearly noise,
   each with a comment saying why. List every relaxed rule in your summary.
4. **Postgres + EF Core 10**: `AppDbContext`, Npgsql, first migration. Add a `docker-compose.yml` for local Postgres.
5. **Identity**: confirmed accounts, lockout, TOTP MFA pages. Use a dev email sender that writes to the log
   (no real email yet). Fallback authorization policy = authenticated user.
6. **Tenancy**: `Organization`, `Membership`, `ITenantContext`, global query filters, and `SaveChanges`
   enforcement exactly as described in CLAUDE.md section 5. A new user who registers creates an
   Organization and becomes its Owner.
7. **UI shell (Bootstrap)** per CLAUDE.md section 7b: update the template's Bootstrap to the latest 5.3.x,
   add Bootstrap Icons, build `_Layout` with the top navbar, user menu, light/dark toggle, toast container
   and modal container. Restyle the Identity pages (login, register, MFA) to match. Add the shared
   validation-to-Bootstrap helper and the status/severity badge partial.
8. **Tests** (follow CLAUDE.md section 7c):
   - Testcontainers Postgres fixture shared across integration tests; each fixture creates its own database,
     and when `REQUIRE_DOCKER=1` a missing Docker engine **fails** the run instead of skipping
   - Host built with `ValidateOnBuild` and `ValidateScopes`; an integration test that resolves every page model
     and registered service through the real container
   - Soft delete for the sample `Engagement`: `IsDeleted`/`DeletedAtUtc`/`DeletedByUserId`, a query filter
     combined with the tenant filter, and a test that a deleted engagement disappears from lists and direct lookups
   - Cross-tenant isolation test using a sample tenant-owned entity (e.g. `Engagement` with only Id, OrgId, ClientName)
   - Test that `SaveChanges` throws when an entity's OrgId doesn't match the tenant context
   - Test that an anonymous request to a protected page redirects to login
8a. **E2E project**: `tests/DiligenceScope.E2ETests` with Playwright for .NET, running the app on a real Kestrel
   port against a Testcontainers database. Two smoke tests: an anonymous visit to a protected page lands on the
   login page, and a signed-in user sees the navbar and can switch light/dark mode. Add
   `docs/browser-smoke-checklist.md` entries for anything you couldn't automate.
9. **Mutation testing** per CLAUDE.md section 7a: create the local tool manifest, install `dotnet-stryker`,
   and create `stryker/core.json` and `stryker/security.json` with the thresholds and exclusions listed there.
   Check that the CLI options used in `.github/workflows/mutation.yml` match the installed Stryker version, and
   fix the workflow if they don't. Run the security config against today's tenancy code and report the score
   and any surviving mutants.
10. Make sure `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes` and
   `scripts/red-flags.sh` all pass locally.
11. Write ADR 0001 (record architecture decisions) and ADR 0002 (tenant isolation approach).

Before you plan: CLAUDE.md section 5 forbids reading or copying any client code. Write everything fresh.

Out of scope today: engagements UI, documents, AI, jobs, invitations, deployment.

When done, summarize: what changed, what you tested, risks, and the specific files/lines I must
review line by line (expect: tenant context, query filters, SaveChanges enforcement, auth setup).
