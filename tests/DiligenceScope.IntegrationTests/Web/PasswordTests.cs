using System.Net;
using DiligenceScope.IntegrationTests.Support;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>Forgot / reset password (N48), change password, and signing out (N47).</summary>
public sealed class PasswordTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private AppFactory App => fixture.App;

    [Fact]
    public async Task ForgotPasswordSendsALinkOnlyToConfirmedAccountsButLooksTheSame()
    {
        using var browser = App.NewBrowser();
        var confirmed = await Accounts.SignedInOwnerAsync(App, browser);
        var unconfirmed = Accounts.NewEmail();
        using (var signedOut = App.NewBrowser())
        {
            await Accounts.RegisterAsync(signedOut, unconfirmed); // a signed-in browser can't register (H10 D)
        }

        var unknown = Accounts.NewEmail();

        foreach (var email in new[] { confirmed, unconfirmed, unknown })
        {
            var page = await ForgotAsync(browser, email);
            Assert.Equal("/Account/ForgotPasswordConfirmation", page.RedirectPath);
        }

        Assert.Single(App.Emails.To(confirmed), m => m.Subject == "Reset your DiligenceScope password");
        Assert.DoesNotContain(App.Emails.To(unconfirmed), m => m.Subject == "Reset your DiligenceScope password");
        Assert.Empty(App.Emails.To(unknown));
    }

    [Fact]
    public async Task AResetLinkWorksOnceAndOnlyForItsOwnAccount()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);
        await ForgotAsync(browser, email);
        var code = System.Web.HttpUtility.ParseQueryString(App.Emails.LinkTo(email, "/Account/ResetPassword").Query)["code"]!;

        // An unknown email and a bad code get the same message as each other (N48).
        var unknown = await ResetAsync(browser, Accounts.NewEmail(), code, "New-Strong-Pass-42x");
        var badCode = await ResetAsync(browser, email, "AAAA", "New-Strong-Pass-42x");
        Assert.All([unknown, badCode], p => Assert.Contains("This reset link isn't valid for that email address", p.Text, StringComparison.Ordinal));

        var weak = await ResetAsync(browser, email, code, "alllowercase12");
        Assert.Contains("Passwords must have at least one", weak.Text, StringComparison.Ordinal);

        Assert.Equal("/Account/ResetPasswordConfirmation", (await ResetAsync(browser, email, code, "New-Strong-Pass-42x")).RedirectPath);
        Assert.Contains("This reset link isn't valid", (await ResetAsync(browser, email, code, "Another-Pass-43x!")).Text, StringComparison.Ordinal);

        Assert.Equal("/", (await Accounts.SignInAsync(browser, email, "New-Strong-Pass-42x")).RedirectPath);
    }

    [Fact]
    public async Task SigningOutNeedsAPost()
    {
        using var browser = App.NewBrowser();
        await Accounts.SignedInOwnerAsync(App, browser);

        var get = await browser.GetAsync("/Account/Logout");
        Assert.Equal(HttpStatusCode.OK, get.Status);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status); // still signed in

        var noToken = await browser.PostWithTokenAsync("/Account/Logout", new Dictionary<string, string>(), token: null);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.Status); // antiforgery
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status);

        Assert.Equal("/Account/Login", (await Accounts.SignOutAsync(browser)).RedirectPath);
        Assert.StartsWith("/Account/Login", (await browser.GetAsync("/")).RedirectPath, StringComparison.Ordinal);
    }

    private static Task<Browser.Page> ForgotAsync(Browser browser, string email) =>
        browser.PostFormAsync("/Account/ForgotPassword", new Dictionary<string, string> { ["Input.Email"] = email });

    private static Task<Browser.Page> ResetAsync(Browser browser, string email, string code, string password) =>
        browser.PostFormAsync(
            "/Account/ResetPassword",
            new Dictionary<string, string>
            {
                ["Input.Code"] = code,
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.ConfirmPassword"] = password,
            },
            $"/Account/ResetPassword?code={Uri.EscapeDataString(code)}");
}
