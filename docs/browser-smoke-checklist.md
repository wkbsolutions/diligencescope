# Browser smoke checklist

Manual checks for behavior that unit, integration and E2E tests don't cover yet. Run before each release.
When an item can be automated (Playwright test or static source check), automate it and remove it here.

Already automated, so not listed: sign-in redirect, navbar, light/dark toggle and its persistence, inline form checks,
no CSP or console errors on the pages the E2E tests visit (`tests/DiligenceScope.E2ETests`).

| # | Check | Steps | Expected | Why it's manual |
| --- | --- | --- | --- | --- |
| 1 | Tests fail without Docker | Quit Docker Desktop; run `dotnet test --filter "FullyQualifiedName!~E2ETests"` | Every integration test fails with "Integration and E2E tests need Docker…"; none skipped | Stopping Docker also stops the local database; Testcontainers falls back to Docker Desktop if only `DOCKER_HOST` is broken (decisions doc, step 5) |
| 2 | Real authenticator app | Sign in, Account → Two-factor → set up; scan the QR code with a phone app (Microsoft or Google Authenticator, 1Password); enter its code; sign out and in again | The app shows "DiligenceScope (your email)"; its codes are accepted | Needs a phone; tests compute codes from the key, not from the image |
| 3 | QR code in dark mode | Switch to the dark theme, open the setup page, scan again | Scans as well as in light mode (white background behind the code) | Camera behavior |
| 4 | Development emails | Register with `dotnet run` in Development; open the `.eml` in `%LOCALAPPDATA%/DiligenceScope/dev-email` | Opens in a mail client; the confirmation link works | Depends on the local mail client |
| 5 | Narrow screen and tablet | Browser width ~400 px and ~800 px; sign in; open the menu | Menu button shows its icon and opens; user menu, alerts and forms fit without sideways scrolling | Layout judgement (CLAUDE.md §7b: usable on a tablet) |
| 6 | Keyboard only | Tab through sign-in, register, the user menu and the 2FA pages | Visible focus on every control; menu opens with Enter; "Skip to content" appears on first Tab | Visual focus check |
| 7 | Screen reader | NVDA or Narrator on register: submit empty, then with mismatched passwords | Each field's error is read when the field is focused; alerts are announced | Needs a screen reader |
| 8 | Checkbox and close icons | Tick "Remember me"; dismiss an alert with ✕ | The tick and the ✕ are visible, in both themes (depends on `img-src data:`, H17 A) | Visual; the E2E test only checks no CSP error |
| 9 | Production start-up guards | `ASPNETCORE_ENVIRONMENT=Production dotnet run --project src/DiligenceScope.Web` with no `DataProtection__KeysPath` | Refuses to start with a message naming `DataProtection:KeysPath` (N18) | Runs before the host is built; an integration test would need its own process |
