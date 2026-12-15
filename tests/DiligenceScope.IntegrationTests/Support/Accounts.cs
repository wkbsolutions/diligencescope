using System.Net;
using System.Text.RegularExpressions;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>Account flows through the real pages, as a user would do them.</summary>
public static partial class Accounts
{
    public const string Password = "Correct-Horse-9-Battery";

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.test";

    public static Task<Browser.Page> RegisterAsync(
        Browser browser, string email, string organizationName = "Acme Advisory", string password = Password) =>
        browser.PostFormAsync("/Account/Register", new Dictionary<string, string>
        {
            ["Input.OrganizationName"] = organizationName,
            ["Input.Email"] = email,
            ["Input.Password"] = password,
            ["Input.ConfirmPassword"] = password,
        });

    public static async Task ConfirmAsync(AppFactory app, Browser browser, string email)
    {
        var link = app.Emails.LinkTo(email, "/Account/ConfirmEmail");
        var page = await browser.GetAsync(link.PathAndQuery);
        Assert.Contains("your email address is confirmed", page.Text, StringComparison.Ordinal);
    }

    public static Task<Browser.Page> SignInAsync(
        Browser browser, string email, string password = Password, bool rememberMe = false) =>
        browser.PostFormAsync("/Account/Login", new Dictionary<string, string>
        {
            ["Input.Email"] = email,
            ["Input.Password"] = password,
            ["Input.RememberMe"] = rememberMe ? "true" : "false",
        });

    /// <summary>Registers, confirms and signs in a new Owner; returns their email.</summary>
    public static async Task<string> SignedInOwnerAsync(AppFactory app, Browser browser, string organizationName = "Acme Advisory")
    {
        var email = NewEmail();
        await RegisterAsync(browser, email, organizationName);
        await ConfirmAsync(app, browser, email);
        var signIn = await SignInAsync(browser, email);
        Assert.Equal(HttpStatusCode.Redirect, signIn.Status);
        Assert.Equal("/", signIn.RedirectPath);
        return email;
    }

    /// <summary>Turns on two-factor for the signed-in user; returns the authenticator key and the recovery codes.</summary>
    public static async Task<(string Key, IReadOnlyList<string> RecoveryCodes)> EnableTwoFactorAsync(Browser browser)
    {
        var setup = await browser.GetAsync("/Account/Manage/EnableAuthenticator");
        var key = KeyPattern().Match(setup.Html).Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(key));

        var verified = await browser.PostWithTokenAsync(
            "/Account/Manage/EnableAuthenticator",
            new Dictionary<string, string> { ["Input.Code"] = Totp.Code(key, DateTimeOffset.UtcNow) },
            setup.AntiforgeryToken);
        Assert.Equal("/Account/Manage/ShowRecoveryCodes", verified.RedirectPath);

        var codesPage = await browser.GetAsync("/Account/Manage/ShowRecoveryCodes");
        var codes = CodePattern().Matches(codesPage.Html).Select(m => m.Groups[1].Value).ToList();
        return (key, codes);
    }

    public static Task<Browser.Page> TwoFactorStepAsync(Browser browser, string code, bool rememberBrowser = false, bool rememberMe = false) =>
        browser.PostFormAsync(
            $"/Account/LoginWith2fa?rememberMe={rememberMe}",
            new Dictionary<string, string>
            {
                ["Input.TwoFactorCode"] = code,
                ["Input.RememberBrowser"] = rememberBrowser ? "true" : "false",
            });

    public static Task<Browser.Page> SignOutAsync(Browser browser) =>
        browser.PostFormAsync("/Account/Logout", new Dictionary<string, string>());

    [GeneratedRegex("<kbd class=\"code-text\">([^<]+)</kbd>")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("<li class=\"col\"><kbd class=\"code-text\">([^<]+)</kbd></li>")]
    private static partial Regex CodePattern();
}
