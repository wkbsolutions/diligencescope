using System.Net;
using DiligenceScope.IntegrationTests.Support;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// Rate limits on account POSTs (N16, N43) and emailed links (N39). Each test builds an app with its own settings on
/// the class's database.
/// </summary>
public sealed class RateLimitAndLinkTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task SignInPostsOverTheLimitGet429AndTheThreeStepsShareOneCount()
    {
        await using var app = new AppFactory(fixture.Database, new Dictionary<string, string?>
        {
            ["RateLimits:Account:SignIn:PermitLimit"] = "3",
        });
        using var browser = app.NewBrowser();
        var token = (await browser.GetAsync("/Account/Login")).AntiforgeryToken;
        var form = new Dictionary<string, string> { ["Input.Email"] = "x@example.test", ["Input.Password"] = "Wrong-Password-1x" };

        Assert.Equal(HttpStatusCode.OK, (await browser.PostWithTokenAsync("/Account/Login", form, token)).Status);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/Account/LoginWith2fa", form, token)).Status);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/account/login/", form, token)).Status);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/Account/Login", form, token)).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/ACCOUNT/LOGINWITHRECOVERYCODE", form, token)).Status);

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/Account/Login")).Status); // GETs aren't limited
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/Account/Register", form, token)).Status); // other policy
    }

    [Fact]
    public async Task RegisterHasItsOwnLimit()
    {
        await using var app = new AppFactory(fixture.Database, new Dictionary<string, string?>
        {
            ["RateLimits:Account:Register:PermitLimit"] = "1",
        });
        using var browser = app.NewBrowser();
        var token = (await browser.GetAsync("/Account/Register")).AntiforgeryToken;
        var form = new Dictionary<string, string>();

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/Account/Register", form, token)).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await browser.PostWithTokenAsync("/Account/Register", form, token)).Status);
    }

    [Fact]
    public async Task EmailedLinksUseThePublicUrlWhateverTheHostHeaderSays()
    {
        await using var app = new AppFactory(fixture.Database, new Dictionary<string, string?>
        {
            ["App:PublicBaseUrl"] = "https://app.example.test/",
        });
        using var browser = app.NewBrowser();
        browser.Client.DefaultRequestHeaders.Host = "evil.example";
        var email = Accounts.NewEmail();

        await Accounts.RegisterAsync(browser, email);

        var link = app.Emails.LinkTo(email, "/Account/ConfirmEmail");
        Assert.Equal("app.example.test", link.Host);
        Assert.Equal(Uri.UriSchemeHttps, link.Scheme);
        Assert.DoesNotContain(app.Emails.To(email), m => m.Body.Contains("evil.example", StringComparison.Ordinal));
    }
}
