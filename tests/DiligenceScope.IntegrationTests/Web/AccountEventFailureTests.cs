using System.Net;
using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// When an account event can't be saved, the request fails, the change it records is rolled back, and a sign-in
/// leaves no session behind. The database itself rejects the insert (see <see cref="FailingInsert"/>).
/// </summary>
public sealed class AccountEventFailureTests(AccountEventFailureTests.Fixture fixture)
    : IClassFixture<AccountEventFailureTests.Fixture>, IAsyncLifetime
{
    private AppFactory App => fixture.App;

    public ValueTask InitializeAsync() => Disarm();

    // A failed assertion between arming and disarming mustn't leave the next test's setup failing.
    public ValueTask DisposeAsync() => Disarm();

    private ValueTask Disarm()
    {
        fixture.Failing.Armed = false;
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ASignInWhoseEventCantBeSavedFailsAndLeavesTheUserSignedOut()
    {
        var email = await SignedOutOwnerAsync();
        using var browser = App.NewBrowser();
        var before = await CountEventsAsync();

        fixture.Failing.Armed = true;
        var signIn = await Accounts.SignInAsync(browser, email);
        fixture.Failing.Armed = false;

        // The error page, not an empty 400: the request is anonymous again before the error page runs.
        Assert.Equal(HttpStatusCode.InternalServerError, signIn.Status);
        Assert.Contains("Something went wrong", signIn.Text, StringComparison.Ordinal);
        Assert.Contains(fixture.Logs.Entries, e =>
            e.Level == Microsoft.Extensions.Logging.LogLevel.Error && e.Exception is DbUpdateException);
        Assert.True(fixture.Failing.Hits > 0, "The insert was never made to fail.");
        Assert.False(
            signIn.Headers.Headers.TryGetValues("Set-Cookie", out var cookies)
                && cookies.Any(c => c.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal)
                    && !c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase)),
            "A sign-in cookie was issued.");
        Assert.Equal("/Account/Login?ReturnUrl=%2F", (await browser.GetAsync("/")).RedirectPath);
        Assert.Equal(before, await CountEventsAsync());
    }

    [Fact]
    public async Task AFailedSignInWhoseEventCantBeSavedDoesntCountTowardsLockout()
    {
        // The failed-attempt counter is saved by Identity inside the same transaction, so it rolls back too.
        var email = await SignedOutOwnerAsync();
        using var browser = App.NewBrowser();

        fixture.Failing.Armed = true;
        Assert.Equal(HttpStatusCode.InternalServerError, (await Accounts.SignInAsync(browser, email, "Wrong-Password-1x")).Status);
        fixture.Failing.Armed = false;

        Assert.Equal(0, (await fixture.FindUserAsync(email))!.AccessFailedCount);
    }

    [Fact]
    public async Task APasswordChangeWhoseEventCantBeSavedIsRolledBack()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);

        fixture.Failing.Armed = true;
        var change = await browser.PostFormAsync(
            "/Account/Manage/ChangePassword",
            new Dictionary<string, string>
            {
                ["Input.OldPassword"] = Accounts.Password,
                ["Input.NewPassword"] = "New-Strong-Pass-42x",
                ["Input.ConfirmPassword"] = "New-Strong-Pass-42x",
            });
        fixture.Failing.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, change.Status);
        using var other = App.NewBrowser();
        Assert.Equal("/", (await Accounts.SignInAsync(other, email)).RedirectPath); // the old password still works
    }

    [Fact]
    public async Task TurningOnTwoFactorWhoseEventCantBeSavedIsRolledBack()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);

        var setup = await browser.GetAsync("/Account/Manage/EnableAuthenticator");
        var key = System.Text.RegularExpressions.Regex.Match(setup.Html, "<kbd class=\"code-text\">([^<]+)</kbd>").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(key));

        fixture.Failing.Armed = true;
        var verified = await browser.PostWithTokenAsync(
            "/Account/Manage/EnableAuthenticator",
            new Dictionary<string, string> { ["Input.Code"] = Totp.Code(key, DateTimeOffset.UtcNow) },
            setup.AntiforgeryToken);
        fixture.Failing.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, verified.Status);

        var user = (await fixture.FindUserAsync(email))!;
        Assert.False(user.TwoFactorEnabled);
        await using var db = fixture.Database.NewContext(new Infrastructure.Tenancy.TenantContext());
        Assert.False(await db.UserTokens.AnyAsync(t => t.UserId == user.Id && t.Name == "RecoveryCodes", Ct));
    }

    [Fact]
    public async Task AnEmailConfirmationWhoseEventCantBeSavedIsRolledBack()
    {
        var email = Accounts.NewEmail();
        using var browser = App.NewBrowser();
        await Accounts.RegisterAsync(browser, email);
        var link = App.Emails.LinkTo(email, "/Account/ConfirmEmail");

        fixture.Failing.Armed = true;
        var confirm = await browser.GetAsync(link.PathAndQuery);
        fixture.Failing.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, confirm.Status);
        Assert.False((await fixture.FindUserAsync(email))!.EmailConfirmed);
    }

    private async Task<string> SignedOutOwnerAsync()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);
        return email;
    }

    private async Task<long> CountEventsAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM \"AccountSecurityEvents\"", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The app on a database of its own, with account-event inserts that fail while armed.</summary>
    public sealed class Fixture(PostgresContainer postgres) : IAsyncLifetime
    {
        public FailingInsert Failing { get; } = new("AccountSecurityEvents") { Armed = false };

        public CapturingLoggerProvider Logs { get; } = new();

        public AppFactory App { get; private set; } = null!;

        public TestDatabase Database { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            Database = await TestDatabase.CreateAsync(postgres);
            App = new AppFactory(
                Database,
                configureServices: services =>
                {
                    services.ConfigureDbContext<AppDbContext>(o => o.AddInterceptors(Failing));
                    services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(Logs);
                });
        }

        public async ValueTask DisposeAsync()
        {
            await App.DisposeAsync();
            await Database.DisposeAsync();
        }

        public async Task<Infrastructure.Identity.ApplicationUser?> FindUserAsync(string email)
        {
            await using var db = Database.NewContext(new Infrastructure.Tenancy.TenantContext());
            var normalized = email.ToUpperInvariant();
            return await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.NormalizedEmail == normalized);
        }
    }
}
