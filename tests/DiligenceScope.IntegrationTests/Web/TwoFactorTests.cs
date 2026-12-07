using System.Globalization;
using System.Net;
using DiligenceScope.IntegrationTests.Support;
using QRCoder;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>TOTP two-factor sign-in, "Remember this browser" (H13 B), recovery codes, lockout (N15), the QR code (H8b).</summary>
public sealed class TwoFactorTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private AppFactory App => fixture.App;

    [Fact]
    public async Task AfterSetupSignInNeedsTheAuthenticatorCode()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (key, codes) = await Accounts.EnableTwoFactorAsync(browser);
        Assert.Equal(10, codes.Count);
        await Accounts.SignOutAsync(browser);

        var signIn = await Accounts.SignInAsync(browser, email);
        Assert.Equal("/Account/LoginWith2fa?rememberMe=False", signIn.RedirectPath);
        Assert.Equal(HttpStatusCode.Redirect, (await browser.GetAsync("/")).Status); // not signed in yet

        var wrong = await Accounts.TwoFactorStepAsync(browser, "000000");
        Assert.Contains("That code isn't valid.", wrong.Text, StringComparison.Ordinal);

        var right = await Accounts.TwoFactorStepAsync(browser, Totp.Code(key, DateTimeOffset.UtcNow));
        Assert.Equal("/", right.RedirectPath);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status);
    }

    [Fact]
    public async Task RecoveryCodesAreShownOnceAndEachWorksOnce()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (_, codes) = await Accounts.EnableTwoFactorAsync(browser);
        Assert.Equal("/Account/Manage/TwoFactor", (await browser.GetAsync("/Account/Manage/ShowRecoveryCodes")).RedirectPath);
        await Accounts.SignOutAsync(browser);

        await Accounts.SignInAsync(browser, email);
        var first = await RecoveryAsync(browser, codes[0]);
        Assert.Equal("/", first.RedirectPath);
        await Accounts.SignOutAsync(browser);

        await Accounts.SignInAsync(browser, email);
        var again = await RecoveryAsync(browser, codes[0]);
        Assert.Contains("That recovery code isn't valid.", again.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FiveWrongPasswordsLockTheAccount()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);

        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Accounts.SignInAsync(browser, email, "Wrong-Password-1x")).Status);
        }

        Assert.Equal("/Account/Lockout", (await Accounts.SignInAsync(browser, email, "Wrong-Password-1x")).RedirectPath);
        Assert.Equal("/Account/Lockout", (await Accounts.SignInAsync(browser, email)).RedirectPath); // even the right one
    }

    [Fact]
    public async Task FiveWrongAuthenticatorCodesLockTheAccount()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (key, _) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);
        await Accounts.SignInAsync(browser, email);

        Browser.Page last = null!;
        for (var i = 0; i < 5; i++)
        {
            last = await Accounts.TwoFactorStepAsync(browser, "000000");
        }

        Assert.Equal("/Account/Lockout", last.RedirectPath);
        var right = await Accounts.TwoFactorStepAsync(browser, Totp.Code(key, DateTimeOffset.UtcNow));
        Assert.NotEqual("/", right.RedirectPath);
    }

    [Fact]
    public async Task FiveWrongRecoveryCodesLockTheAccount()
    {
        // Decision H16 B: recovery codes share the 5-attempt lockout with passwords and authenticator codes.
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (_, codes) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);
        await Accounts.SignInAsync(browser, email);

        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await RecoveryAsync(browser, $"wrong-{i:D5}")).Status); // not locked yet
        }

        Assert.Equal("/Account/Lockout", (await RecoveryAsync(browser, "wrong-00005")).RedirectPath);
        Assert.Equal("/Account/Lockout", (await RecoveryAsync(browser, codes[0])).RedirectPath); // even a valid code
    }

    [Fact]
    public async Task AnAccountLockedByWrongAuthenticatorCodesCantUseARecoveryCode()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (_, codes) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);
        await Accounts.SignInAsync(browser, email);

        for (var i = 0; i < 5; i++)
        {
            await Accounts.TwoFactorStepAsync(browser, "000000");
        }

        Assert.Equal("/Account/Lockout", (await RecoveryAsync(browser, codes[0])).RedirectPath);
    }

    [Fact]
    public async Task RememberThisBrowserSkipsTheCodeUntilForgotten()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (key, _) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);

        await Accounts.SignInAsync(browser, email);
        await Accounts.TwoFactorStepAsync(browser, Totp.Code(key, DateTimeOffset.UtcNow), rememberBrowser: true);
        await Accounts.SignOutAsync(browser);
        Assert.Equal("/", (await Accounts.SignInAsync(browser, email)).RedirectPath); // code skipped

        var forget = await browser.PostFormAsync(
            "/Account/Manage/TwoFactor?handler=ForgetBrowser", new Dictionary<string, string>(), "/Account/Manage/TwoFactor");
        Assert.Equal(HttpStatusCode.Redirect, forget.Status);
        await Accounts.SignOutAsync(browser);
        Assert.StartsWith("/Account/LoginWith2fa", (await Accounts.SignInAsync(browser, email)).RedirectPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheQrCodeNeedsSignInAndShowsOnlyTheCallersOwnKey()
    {
        using var anonymous = App.NewBrowser();
        Assert.StartsWith(
            "/Account/Login",
            (await anonymous.GetAsync("/Account/Manage/EnableAuthenticator?handler=QrCode")).RedirectPath,
            StringComparison.Ordinal);

        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var setup = await browser.GetAsync("/Account/Manage/EnableAuthenticator");
        var key = System.Text.RegularExpressions.Regex.Match(setup.Html, "<kbd class=\"code-text\">([^<]+)</kbd>")
            .Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

        using var response = await browser.Client.GetAsync("/Account/Manage/EnableAuthenticator?handler=QrCode", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore, "The QR code must not be cached.");

        // The PNG is exactly the QR code for this user's own key.
        var expectedUri = string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/DiligenceScope:{Uri.EscapeDataString(email)}?secret={key}&issuer=DiligenceScope&digits=6");
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(expectedUri, QRCodeGenerator.ECCLevel.Q);
        using var expected = new PngByteQRCode(data);
        Assert.Equal(expected.GetGraphic(5), await response.Content.ReadAsByteArrayAsync(Ct));
    }

    private static Task<Browser.Page> RecoveryAsync(Browser browser, string code) =>
        browser.PostFormAsync("/Account/LoginWithRecoveryCode", new Dictionary<string, string> { ["Input.RecoveryCode"] = code });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
