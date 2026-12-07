using System.Text.RegularExpressions;
using DiligenceScope.E2ETests.Support;
using Microsoft.Playwright;

namespace DiligenceScope.E2ETests;

/// <summary>
/// What only a real browser shows (CLAUDE.md section 7c): the sign-in redirect as a user sees it, the navbar and
/// light/dark theme, the form checks in site.js (H15 B), and no Content Security Policy errors on the way.
/// </summary>
public sealed class ShellTests(E2EFixture fixture) : IClassFixture<E2EFixture>
{
    private const string Password = "Correct-Horse-9-Battery";

    [Fact]
    public async Task AnAnonymousVisitorIsSentToSignIn()
    {
        var (page, errors) = await fixture.NewPageAsync();

        await page.GotoAsync("/");

        Assert.Matches(new Regex("/Account/Login\\?ReturnUrl=%2F$"), page.Url);
        Assert.Equal("Sign in", await page.Locator("h1").InnerTextAsync());
        NoConsoleErrors(errors);
    }

    [Fact]
    public async Task ASignedInUserSeesTheNavbarAndTheThemeStaysAfterReload()
    {
        var (page, errors) = await fixture.NewPageAsync();
        var email = await RegisterConfirmAndSignInAsync(page, "Contoso Advisory");

        var nav = page.GetByRole(AriaRole.Navigation, new() { Name = "Main" });
        Assert.Contains("Contoso Advisory", await nav.InnerTextAsync(), StringComparison.Ordinal);
        Assert.Contains(email, await nav.InnerTextAsync(), StringComparison.Ordinal);

        var html = page.Locator("html");
        var before = await html.GetAttributeAsync("data-bs-theme");
        var after = before == "dark" ? "light" : "dark";

        await page.Locator("#user-menu-button").ClickAsync();
        await page.Locator("#theme-toggle").ClickAsync();
        Assert.Equal(after, await html.GetAttributeAsync("data-bs-theme"));

        await page.ReloadAsync();
        Assert.Equal(after, await html.GetAttributeAsync("data-bs-theme"));
        await page.Locator("#user-menu-button").ClickAsync();
        Assert.Equal(after == "dark" ? "Light theme" : "Dark theme", await page.Locator("#theme-toggle [data-theme-label]").InnerTextAsync());
        NoConsoleErrors(errors);
    }

    [Fact]
    public async Task FormChecksShowInlineBeforeAnythingIsSent()
    {
        var (page, errors) = await fixture.NewPageAsync();
        var posts = 0;
        page.Request += (_, request) =>
        {
            if (request.Method == "POST")
            {
                posts++;
            }
        };
        await page.GotoAsync("/Account/Register");

        // An empty form: every required field is marked, nothing is posted.
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        Assert.Equal(0, posts);
        Assert.Equal(4, await page.Locator("input.is-invalid").CountAsync());
        Assert.NotEmpty(await page.Locator("#Input_Email ~ .invalid-feedback").InnerTextAsync());
        Assert.Equal("true", await page.Locator("#Input_Email").GetAttributeAsync("aria-invalid"));

        // Passwords that don't match: our message, still nothing posted.
        await page.FillAsync("#Input_OrganizationName", "Fabrikam Advisory");
        await page.FillAsync("#Input_Email", $"e2e-{Guid.NewGuid():N}@example.test");
        await page.FillAsync("#Input_Password", Password);
        await page.FillAsync("#Input_ConfirmPassword", Password + "x");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        Assert.Equal(0, posts);
        Assert.Equal("The passwords don't match.", await page.Locator("#Input_ConfirmPassword ~ .invalid-feedback").InnerTextAsync());

        // Fixing it clears the message as you type; then the form is sent.
        await page.FillAsync("#Input_ConfirmPassword", Password);
        Assert.Equal(0, await page.Locator("input.is-invalid").CountAsync());
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        await page.WaitForURLAsync("**/Account/RegisterConfirmation");
        Assert.Equal(1, posts);
        NoConsoleErrors(errors);
    }

    // Console errors include CSP violations ("Refused to ..."), so this also checks the CSP on every page visited.
    private static void NoConsoleErrors(List<string> errors) =>
        Assert.True(errors.Count == 0, "Browser console errors:" + Environment.NewLine + string.Join(Environment.NewLine, errors));

    private async Task<string> RegisterConfirmAndSignInAsync(IPage page, string organizationName)
    {
        var email = $"e2e-{Guid.NewGuid():N}@example.test";
        await page.GotoAsync("/Account/Register");
        await page.FillAsync("#Input_OrganizationName", organizationName);
        await page.FillAsync("#Input_Email", email);
        await page.FillAsync("#Input_Password", Password);
        await page.FillAsync("#Input_ConfirmPassword", Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        await page.WaitForURLAsync("**/Account/RegisterConfirmation");

        var link = fixture.App.Emails.LinkTo(email, "/Account/ConfirmEmail");
        await page.GotoAsync(link.PathAndQuery);
        await page.GetByRole(AriaRole.Link, new() { Name = "Sign in" }).ClickAsync();

        await page.FillAsync("#Input_Email", email);
        await page.FillAsync("#Input_Password", Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await page.WaitForURLAsync(fixture.BaseUrl + "/");
        return email;
    }
}
