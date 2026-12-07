using System.Net;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// Decision H6: every signed-in request checks the membership in the cookie's organization, so a removed member loses
/// access at their next request (N20: signed out); H11 B: also on pages that don't need sign-in.
/// </summary>
public sealed class TenantResolutionTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    [Theory]
    [InlineData("/")]                  // a page that needs sign-in
    [InlineData("/Account/Lockout")]   // an anonymous page (H11 B)
    public async Task ARemovedMemberIsSignedOutAtTheNextRequest(string path)
    {
        using var browser = fixture.App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(fixture.App, browser);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/")).Status);

        await using (var db = await fixture.AsUserAsync(email))
        {
            db.Memberships.Remove(await db.Memberships.SingleAsync(TestContext.Current.CancellationToken));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var page = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, page.Status);
        Assert.StartsWith("/Account/Login", page.RedirectPath, StringComparison.Ordinal);
        Assert.Empty(page.Html); // refused before the page ran

        // The cookie was removed, not just this request refused.
        Assert.StartsWith("/Account/Login", (await browser.GetAsync("/")).RedirectPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACookieWithoutAnOrganizationIsRefused()
    {
        // A user whose cookie was issued before they had any membership gets no org_id claim (ADR 0002 section 2).
        using var browser = fixture.App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(fixture.App, browser);
        await using (var db = await fixture.AsUserAsync(email))
        {
            db.Memberships.Remove(await db.Memberships.SingleAsync(TestContext.Current.CancellationToken));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // The next request already signs the old cookie out (N20); then sign in again with the right password.
        Assert.StartsWith("/Account/Login", (await browser.GetAsync("/")).RedirectPath, StringComparison.Ordinal);
        var signIn = await Accounts.SignInAsync(browser, email);
        Assert.Equal("/", signIn.RedirectPath); // the password is right ...

        Assert.StartsWith("/Account/Login", (await browser.GetAsync("/")).RedirectPath, StringComparison.Ordinal); // ... but no tenant
    }
}
