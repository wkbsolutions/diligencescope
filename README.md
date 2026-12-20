# DiligenceScope

A multi-tenant workspace for technology due diligence: engagements, findings, AI-assisted document review and
client-ready reports. Built by [WKB Solutions](https://wkbsolutions.com) as a showcase of secure, production-grade
.NET development.

**Status:** in development. The foundation is in place: accounts with two-factor sign-in, organizations as tenants,
tenant isolation enforced in the data layer, soft delete, security headers and rate limiting. Engagements, findings,
documents and reports come next.

## What it demonstrates

- **Tenant isolation in the data layer.** Every tenant-owned row carries its organization; EF Core query filters
  scope every read, and `SaveChanges` checks tracked writes against the current tenant. See
  [ADR 0002](docs/decisions/0002-tenant-isolation.md) for the design, what it defends against and what it doesn't.
- **Security proven by tests that try to break it.** Cross-tenant integration tests against a real Postgres,
  plus mutation testing (Stryker.NET) with a break threshold on the security-critical code.
- **Quality gates in CI.** Build with warnings as errors, formatting, unit, integration and browser tests, a scan
  for risky patterns in new code, CodeQL, secret scanning and Dependabot.
- **AI that waits for people.** AI-generated content is labelled, cites its sources and needs human review before
  it reaches a report (as those features land).

The code is written with AI assistance and reviewed by a human, with review depth set by risk.

## Stack

.NET 10, ASP.NET Core Razor Pages, htmx, Bootstrap 5.3, EF Core 10 on PostgreSQL, ASP.NET Core Identity with TOTP
two-factor sign-in. Tests: xUnit, Testcontainers, Playwright for .NET, Stryker.NET.

```
src/
  DiligenceScope.Web/             Razor Pages, auth, authorization, security middleware
  DiligenceScope.Core/            Domain entities, rules and interfaces (no EF Core or ASP.NET Core references)
  DiligenceScope.Infrastructure/  DbContext, migrations, tenant filters, email
tests/
  DiligenceScope.UnitTests/
  DiligenceScope.IntegrationTests/  WebApplicationFactory + Testcontainers Postgres
  DiligenceScope.E2ETests/          Playwright, for behavior only a browser shows
docs/
  decisions/                     Architecture decision records
  browser-smoke-checklist.md     Manual checks not yet automated
```

## Running it locally

Prerequisites: the .NET 10 SDK and Docker (Docker Desktop on Windows).

```bash
# 1. Local database: copy .env.example to .env and set POSTGRES_PASSWORD, then
docker compose up -d

# 2. Connection string, kept out of the repo in user-secrets (same password as .env)
dotnet user-secrets set "ConnectionStrings:DiligenceScope" "Host=localhost;Port=5432;Database=diligencescope;Username=diligencescope;Password=<password>" --project src/DiligenceScope.Web

# 3. Create the schema and run
dotnet tool restore
dotnet ef database update -p src/DiligenceScope.Infrastructure -s src/DiligenceScope.Web
dotnet run --project src/DiligenceScope.Web
```

In Development, emails (account confirmation, password reset) are written as `.eml` files to
`%LOCALAPPDATA%/DiligenceScope/dev-email` instead of being sent.

## Tests

Integration and browser tests need Docker running; without it they fail rather than skip.

```bash
dotnet test --filter "FullyQualifiedName!~E2ETests"   # unit + integration
pwsh tests/DiligenceScope.E2ETests/bin/Debug/net10.0/playwright.ps1 install   # once, after a build
dotnet test tests/DiligenceScope.E2ETests             # browser tests
dotnet format --verify-no-changes
cd stryker; dotnet stryker --config-file security.json; cd ..   # mutation testing (or core.json); run from
                                                                # stryker/, as CI does
```

## Licence

MIT, copyright WKB Solutions LLC. See [LICENSE](LICENSE).
