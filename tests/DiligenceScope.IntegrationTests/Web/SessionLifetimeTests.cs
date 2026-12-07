using System.Net;
using DiligenceScope.IntegrationTests.Support;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// How long a sign-in lasts (decision H14 C) and how security-stamp changes reach other browsers. These tests move
/// the app's clock forward, so they have an app of their own.
/// </summary>
public sealed class SessionLifetimeTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private const string AuthCookie = ".AspNetCore.Identity.Application";

    private AppFactory App => fixture.App;

    [Fact]
    public async Task WithoutRememberMeTheCookieEndsWithTheBrowser()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);

        var signIn = await Accounts.SignInAsync(browser, email);

        var cookie = AuthCookieHeader(signIn);
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WithoutRememberMeTheSignInEndsAfterEightIdleHours()
    {
        using var browser = App.NewBrowser();
        await Accounts.SignedInOwnerAsync(App, browser);

        App.Clock.Advance(TimeSpan.FromHours(7.9));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status); // used: the 8 hours start again

        App.Clock.Advance(TimeSpan.FromHours(7.9));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status);

        App.Clock.Advance(TimeSpan.FromHours(8.1));
        Assert.StartsWith("/Account/Login", (await browser.GetAsync("/")).RedirectPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RememberMeLastsSevenDaysFromSignInEvenWhenUsedDaily()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);

        var signIn = await Accounts.SignInAsync(browser, email, rememberMe: true);
        Assert.Contains("expires=", AuthCookieHeader(signIn), StringComparison.OrdinalIgnoreCase);

        for (var day = 1; day <= 6; day++)
        {
            App.Clock.Advance(TimeSpan.FromDays(1));
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status);
        }

        App.Clock.Advance(TimeSpan.FromDays(1));
        Assert.StartsWith("/Account/Login", (await browser.GetAsync("/")).RedirectPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APasswordChangeSignsOutOtherBrowsersWithinFiveMinutes()
    {
        using var first = App.NewBrowser();
        using var second = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, first);
        Assert.Equal("/", (await Accounts.SignInAsync(second, email)).RedirectPath);

        var changed = await first.PostFormAsync("/Account/Manage/ChangePassword", new Dictionary<string, string>
        {
            ["Input.OldPassword"] = Accounts.Password,
            ["Input.NewPassword"] = "Brand-New-Pass-77x",
            ["Input.ConfirmPassword"] = "Brand-New-Pass-77x",
        });
        Assert.Equal("/Account/Manage/ChangePassword", changed.RedirectPath);

        App.Clock.Advance(TimeSpan.FromMinutes(6));

        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/")).Status); // the browser that changed it stays in
        Assert.StartsWith("/Account/Login", (await second.GetAsync("/")).RedirectPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResettingTheAuthenticatorEndsRememberedBrowsersWithinFiveMinutes()
    {
        using var remembered = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, remembered);
        var (key, _) = await Accounts.EnableTwoFactorAsync(remembered);
        await Accounts.SignOutAsync(remembered);
        await Accounts.SignInAsync(remembered, email);
        await Accounts.TwoFactorStepAsync(remembered, Totp.Code(key, DateTimeOffset.UtcNow), rememberBrowser: true);
        await Accounts.SignOutAsync(remembered);

        // From another browser: sign in with a code, reset the authenticator.
        using var other = App.NewBrowser();
        await Accounts.SignInAsync(other, email);
        Assert.Equal("/", (await Accounts.TwoFactorStepAsync(other, Totp.Code(key, DateTimeOffset.UtcNow))).RedirectPath);
        var reset = await other.PostFormAsync("/Account/Manage/ResetAuthenticator", new Dictionary<string, string>());
        Assert.Equal("/Account/Manage/EnableAuthenticator", reset.RedirectPath);

        // Set up the new key. The recovery codes survive a reset, so this goes back to the two-factor page.
        var setup = await other.GetAsync("/Account/Manage/EnableAuthenticator");
        var newKey = System.Text.RegularExpressions.Regex.Match(setup.Html, "<kbd class=\"code-text\">([^<]+)</kbd>").Groups[1].Value;
        Assert.NotEqual(key, newKey);
        var verified = await other.PostWithTokenAsync(
            "/Account/Manage/EnableAuthenticator",
            new Dictionary<string, string> { ["Input.Code"] = Totp.Code(newKey, DateTimeOffset.UtcNow) },
            setup.AntiforgeryToken);
        Assert.Equal("/Account/Manage/TwoFactor", verified.RedirectPath);

        App.Clock.Advance(TimeSpan.FromMinutes(6));

        Assert.StartsWith("/Account/LoginWith2fa", (await Accounts.SignInAsync(remembered, email)).RedirectPath, StringComparison.Ordinal);
    }

    private static string AuthCookieHeader(Browser.Page page) =>
        Assert.Single(
            page.Headers.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith(AuthCookie + "=", StringComparison.Ordinal) && !c.StartsWith(AuthCookie + "=;", StringComparison.Ordinal));
}
