using System.Net;
using DiligenceScope.Core.Organizations;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// A user in more than one organization: sign-in picks their oldest membership (ADR 0002 section 2), and a member
/// removed from an organization that still has other members loses access to it (decision H6).
/// </summary>
public sealed class OrganizationClaimTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private AppFactory App => fixture.App;

    [Fact]
    public async Task SignInPicksTheOldestMembership()
    {
        var email = await RegisterConfirmedAsync("Own Org One");
        var otherOwner = await RegisterConfirmedAsync("Older Org One");
        var created = (await OwnMembershipAsync(email)).CreatedAtUtc;
        await AddMembershipAsync(otherOwner, email, created.AddDays(-1)); // joined "earlier" than their own

        using var browser = App.NewBrowser();
        await Accounts.SignInAsync(browser, email);

        Assert.Contains("Older Org One", (await browser.GetAsync("/")).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithEqualTimesSignInPicksTheFirstMembershipCreated()
    {
        var email = await RegisterConfirmedAsync("Own Org Two");
        var otherOwner = await RegisterConfirmedAsync("Later Org Two");
        var created = (await OwnMembershipAsync(email)).CreatedAtUtc;
        await AddMembershipAsync(otherOwner, email, created); // same time, created later (larger id)

        using var browser = App.NewBrowser();
        await Accounts.SignInAsync(browser, email);

        Assert.Contains("Own Org Two", (await browser.GetAsync("/")).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMemberRemovedFromAnOrganizationWithOtherMembersLosesAccessAtOnce()
    {
        var member = await RegisterConfirmedAsync("Member's Own Org");
        var owner = await RegisterConfirmedAsync("Shared Org");
        var created = (await OwnMembershipAsync(member)).CreatedAtUtc;
        await AddMembershipAsync(owner, member, created.AddDays(-1)); // so the member signs in to Shared Org

        using var browser = App.NewBrowser();
        await Accounts.SignInAsync(browser, member);
        Assert.Contains("Shared Org", (await browser.GetAsync("/")).Text, StringComparison.Ordinal);

        // The owner removes them; the owner's own membership stays, so Shared Org still has members.
        await using (var db = await fixture.AsUserAsync(owner))
        {
            var memberId = (await fixture.FindUserAsync(member))!.Id;
            db.Memberships.Remove(await db.Memberships.SingleAsync(m => m.UserId == memberId, Ct));
            await db.SaveChangesAsync(Ct);
        }

        var page = await browser.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, page.Status);
        Assert.StartsWith("/Account/Login", page.RedirectPath, StringComparison.Ordinal);
        Assert.Empty(page.Html); // the page itself never ran
    }

    private async Task<string> RegisterConfirmedAsync(string organizationName)
    {
        using var browser = App.NewBrowser();
        var email = Accounts.NewEmail();
        await Accounts.RegisterAsync(browser, email, organizationName);
        await Accounts.ConfirmAsync(App, browser, email);
        return email;
    }

    private async Task<Membership> OwnMembershipAsync(string email)
    {
        await using var db = await fixture.AsUserAsync(email);
        return await db.Memberships.AsNoTracking().SingleAsync(Ct);
    }

    /// <summary>The owner of <paramref name="ownerEmail"/>'s organization adds <paramref name="memberEmail"/> as an Advisor.</summary>
    private async Task AddMembershipAsync(string ownerEmail, string memberEmail, DateTimeOffset createdAtUtc)
    {
        var memberId = (await fixture.FindUserAsync(memberEmail))!.Id;
        await using var db = await fixture.AsUserAsync(ownerEmail);
        db.Memberships.Add(new Membership(memberId, MembershipRole.Advisor, createdAtUtc));
        await db.SaveChangesAsync(Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
