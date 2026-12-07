using System.Net;
using DiligenceScope.IntegrationTests.Support;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// Decision H10 D: a signed-in user can't use the pages that sign someone in or create an account; GET and POST both
/// go home with an alert, and nothing changes.
/// </summary>
public sealed class SignedOutOnlyTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    public static TheoryData<string> Pages =>
        ["/Account/Login", "/Account/LoginWith2fa", "/Account/LoginWithRecoveryCode", "/Account/Register"];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task ASignedInGetGoesHomeWithAnAlert(string path)
    {
        using var browser = fixture.App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(fixture.App, browser);

        var page = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, page.Status);
        Assert.Equal("/", page.RedirectPath);

        var home = await browser.GetAsync("/");
        Assert.Contains($"You're signed in as {email}. Sign out to use a different account.", home.Text, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task ASignedInPostGoesHomeAndChangesNothing(string path)
    {
        using var browser = fixture.App.NewBrowser();
        using var other = fixture.App.NewBrowser();
        var otherEmail = await Accounts.SignedInOwnerAsync(fixture.App, other); // an account to try to switch to
        var email = await Accounts.SignedInOwnerAsync(fixture.App, browser);
        var token = (await browser.GetAsync("/Account/Manage/ChangePassword")).AntiforgeryToken;
        var users = await fixture.CountUsersAsync();

        var page = await browser.PostWithTokenAsync(path, new Dictionary<string, string>
        {
            ["Input.Email"] = otherEmail,
            ["Input.Password"] = Accounts.Password,
            ["Input.ConfirmPassword"] = Accounts.Password,
            ["Input.OrganizationName"] = "Should not exist",
            ["Input.TwoFactorCode"] = "123456",
            ["Input.RecoveryCode"] = "abcde-fghij",
        }, token);

        Assert.Equal(HttpStatusCode.Redirect, page.Status);
        Assert.Equal("/", page.RedirectPath);
        Assert.Equal(users, await fixture.CountUsersAsync());
        var home = await browser.GetAsync("/");
        Assert.Contains($"signed in as {email}.", home.Text, StringComparison.Ordinal); // still the same user
    }
}
