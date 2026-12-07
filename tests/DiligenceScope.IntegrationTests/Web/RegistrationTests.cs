using System.Net;
using DiligenceScope.Core.Organizations;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>Register, confirm, sign in (decisions H5, H12 B, N41).</summary>
public sealed class RegistrationTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private AppFactory App => fixture.App;

    [Fact]
    public async Task RegisteringCreatesTheUserTheirOrganizationAndOwnerMembership()
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();

        var page = await Accounts.RegisterAsync(browser, email, "  Northwind Advisory  ");

        Assert.Equal("/Account/RegisterConfirmation", page.RedirectPath);
        await using var db = await fixture.AsUserAsync(email);
        var membership = await db.Memberships.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(MembershipRole.Owner, membership.Role);
        Assert.Equal("Northwind Advisory", (await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == membership.OrgId, Ct)).Name);
        Assert.Single(App.Emails.To(email), m => m.Subject == "Confirm your DiligenceScope account");
    }

    [Fact]
    public async Task SignInIsRefusedUntilTheEmailIsConfirmed()
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();
        await Accounts.RegisterAsync(browser, email);

        var before = await Accounts.SignInAsync(browser, email);
        Assert.Equal(HttpStatusCode.OK, before.Status);
        Assert.Contains("Invalid sign-in attempt.", before.Text, StringComparison.Ordinal);

        await Accounts.ConfirmAsync(App, browser, email);
        var after = await Accounts.SignInAsync(browser, email);
        Assert.Equal("/", after.RedirectPath);

        var home = await browser.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.Status);
        Assert.Contains("Acme Advisory", home.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSignInPageGivesTheSameMessageForEveryFailure()
    {
        using var browser = App.NewBrowser();
        var unconfirmed = Accounts.NewEmail();
        await Accounts.RegisterAsync(browser, unconfirmed);
        var confirmed = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);

        var pages = new[]
        {
            await Accounts.SignInAsync(browser, unconfirmed),                        // not confirmed
            await Accounts.SignInAsync(browser, Accounts.NewEmail()),                // no such account
            await Accounts.SignInAsync(browser, confirmed, "Wrong-Password-1x"),     // wrong password
        };

        Assert.All(pages, p =>
        {
            Assert.Equal(HttpStatusCode.OK, p.Status);
            Assert.Contains("Invalid sign-in attempt.", p.Text, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegisteringAnExistingEmailRevealsNothingAndCreatesNothing(bool differentCase)
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();
        await Accounts.RegisterAsync(browser, email);
        var users = await fixture.CountUsersAsync();
        var again = differentCase ? email.ToUpperInvariant() : email;

        var page = await Accounts.RegisterAsync(browser, again, "Another Org", "Another-Strong-7-Pass");

        Assert.Equal("/Account/RegisterConfirmation", page.RedirectPath); // the same page as a new registration
        Assert.Equal(users, await fixture.CountUsersAsync());
        await using var db = await fixture.AsUserAsync(email);
        Assert.Single(await db.Memberships.AsNoTracking().ToListAsync(Ct));
        Assert.Single(App.Emails.To(email), m => m.Subject.StartsWith("Someone tried to create", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AWeakPasswordIsReportedAndNothingIsCreated()
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();

        var page = await Accounts.RegisterAsync(browser, email, password: "alllowercase12");

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains("Passwords must have at least one", page.Text, StringComparison.Ordinal);
        Assert.Null(await fixture.FindUserAsync(email));
    }

    [Fact]
    public async Task ABlankOrganizationNameIsRejected()
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();

        var page = await Accounts.RegisterAsync(browser, email, "   x   ");

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains("Enter between 2 and 200 characters.", page.Text, StringComparison.Ordinal);
        Assert.Null(await fixture.FindUserAsync(email));
    }

    [Fact]
    public async Task ABrokenConfirmationLinkConfirmsNothing()
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();
        await Accounts.RegisterAsync(browser, email);
        var user = await fixture.FindUserAsync(email);

        var page = await browser.GetAsync($"/Account/ConfirmEmail?userId={user!.Id}&code=not-a-token");

        Assert.Contains("isn't valid or has expired", page.Text, StringComparison.Ordinal);
        Assert.False((await fixture.FindUserAsync(email))!.EmailConfirmed);
    }

    [Fact]
    public async Task SignInAfterRegistrationFollowsOnlyLocalReturnUrls()
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();
        await Accounts.RegisterAsync(browser, email);
        await Accounts.ConfirmAsync(App, browser, email);

        var page = await browser.PostFormAsync(
            "/Account/Login?returnUrl=https%3A%2F%2Fevil.example%2F",
            new Dictionary<string, string> { ["Input.Email"] = email, ["Input.Password"] = Accounts.Password },
            "/Account/Login");

        Assert.Equal("/", page.RedirectPath);
        Assert.DoesNotContain("evil.example", page.Location!, StringComparison.Ordinal);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
