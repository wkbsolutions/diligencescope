# Browser smoke checklist

Manual checks for behavior that unit, integration and E2E tests don't cover yet. Run before each release.
When an item can be automated (Playwright test or static source check), automate it and remove it here.

| # | Check | Steps | Expected | Why it's manual |
| --- | --- | --- | --- | --- |
| 1 | (example) Light/dark toggle persists | Toggle theme, reload, open a new tab | Theme kept in both | Covered by E2E once added — remove then |
