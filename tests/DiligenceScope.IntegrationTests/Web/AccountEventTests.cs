using System.Net;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Tenancy;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>
/// Each account event, written through the real pages: the user, the action, the time from the app's clock and the
/// client IP. A failed sign-in for an email with no account writes nothing.
/// </summary>
public sealed class AccountEventTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private const string NewPassword = "New-Strong-Pass-42x";

    private AppFactory App => fixture.App;

    [Fact]
    public async Task ConfirmingTheEmailAndSigningInEachWriteAnEventWithTheUserTimeAndIp()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);

        var events = await EventsAsync(email);
        Assert.Equal([AuditActions.EmailConfirmed, AuditActions.SignInSucceeded], events.Select(e => e.Action));
        var userId = (await fixture.FindUserAsync(email))!.Id;
        Assert.All(events, e =>
        {
            Assert.Equal(userId, e.UserId);
            Assert.Equal(AppFactory.ClientIp, e.IpAddress);
            Assert.Equal(App.Clock.GetUtcNow(), e.TimestampUtc, TimeSpan.FromMilliseconds(1));
        });
    }

    [Fact]
    public async Task AWrongPasswordWritesAFailedSignIn()
    {
        var email = await SignedOutOwnerAsync();

        Assert.Equal(HttpStatusCode.OK, (await Accounts.SignInAsync(App.NewBrowser(), email, "Wrong-Password-1x")).Status);

        Assert.Equal(AuditActions.SignInFailed, (await EventsAsync(email))[^1].Action);
    }

    [Fact]
    public async Task AnUnknownEmailWritesNothingToTheDatabase()
    {
        // Another test class can't write here (each has its own database), and tests in a class run one at a time.
        var before = await CountAllAccountEventsAsync();

        var page = await Accounts.SignInAsync(App.NewBrowser(), Accounts.NewEmail());

        Assert.Contains("Invalid sign-in attempt.", page.Text, StringComparison.Ordinal);
        Assert.Equal(before, await CountAllAccountEventsAsync());
    }

    [Fact]
    public async Task AnUnconfirmedAccountWritesNotAllowed()
    {
        var email = Accounts.NewEmail();
        using (var browser = App.NewBrowser())
        {
            await Accounts.RegisterAsync(browser, email);
        }

        Assert.Contains("Invalid sign-in attempt.", (await Accounts.SignInAsync(App.NewBrowser(), email)).Text, StringComparison.Ordinal);

        Assert.Equal([AuditActions.SignInNotAllowed], (await EventsAsync(email)).Select(e => e.Action));
    }

    [Fact]
    public async Task TheAttemptThatLocksTheAccountAndEveryLaterOneWriteLockedOut()
    {
        var email = await SignedOutOwnerAsync();
        using var browser = App.NewBrowser();

        for (var i = 0; i < 5; i++)
        {
            await Accounts.SignInAsync(browser, email, "Wrong-Password-1x");
        }

        await Accounts.SignInAsync(browser, email); // the right password, while locked

        Assert.Equal(
            [.. Enumerable.Repeat(AuditActions.SignInFailed, 4), AuditActions.SignInLockedOut, AuditActions.SignInLockedOut],
            (await EventsAsync(email)).Skip(2).Select(e => e.Action)); // after email.confirmed and the first sign-in
    }

    [Fact]
    public async Task TwoFactorSetupAndSignInWriteTheirEvents()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (key, _) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);

        await Accounts.SignInAsync(browser, email);
        await Accounts.TwoFactorStepAsync(browser, "000000");
        Assert.Equal("/", (await Accounts.TwoFactorStepAsync(browser, Totp.Code(key, DateTimeOffset.UtcNow))).RedirectPath);

        AssertRequests(
            (await EventsAsync(email)).Skip(2),
            [AuditActions.TwoFactorEnabled, AuditActions.RecoveryCodesGenerated],
            [AuditActions.SignInTwoFactorRequired],
            [AuditActions.TwoFactorSignInFailed],
            [AuditActions.TwoFactorSignInSucceeded]);
    }

    [Fact]
    public async Task WrongAuthenticatorCodesThatLockTheAccountWriteLockedOut()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);
        await Accounts.SignInAsync(browser, email);

        for (var i = 0; i < 5; i++)
        {
            await Accounts.TwoFactorStepAsync(browser, "000000");
        }

        Assert.Equal(
            [.. Enumerable.Repeat(AuditActions.TwoFactorSignInFailed, 4), AuditActions.SignInLockedOut],
            (await EventsAsync(email)).Skip(5).Select(e => e.Action)); // after setup and the password step
    }

    [Fact]
    public async Task RecoveryCodesWriteUsedFailedAndLockedOut()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (_, codes) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);

        await Accounts.SignInAsync(browser, email);
        Assert.Equal("/", (await RecoveryAsync(browser, codes[0])).RedirectPath);
        await Accounts.SignOutAsync(browser);

        await Accounts.SignInAsync(browser, email);
        for (var i = 1; i <= 5; i++)
        {
            await RecoveryAsync(browser, $"wrong-{i:D5}");
        }

        await RecoveryAsync(browser, codes[1]); // a valid code, while locked

        Assert.Equal(
            [
                AuditActions.SignInTwoFactorRequired,
                AuditActions.RecoveryCodeSignInSucceeded,
                AuditActions.SignInTwoFactorRequired,
                .. Enumerable.Repeat(AuditActions.RecoveryCodeSignInFailed, 4),
                AuditActions.SignInLockedOut,
                AuditActions.SignInLockedOut,
            ],
            (await EventsAsync(email)).Skip(4).Select(e => e.Action));
    }

    [Fact]
    public async Task TurningTwoFactorOffResettingTheKeyAndNewRecoveryCodesWriteTheirEvents()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.EnableTwoFactorAsync(browser);

        Assert.Equal("/Account/Manage/ShowRecoveryCodes", (await PostAsync(browser, "/Account/Manage/GenerateRecoveryCodes")).RedirectPath);
        Assert.Equal("/Account/Manage/TwoFactor", (await PostAsync(browser, "/Account/Manage/Disable2fa")).RedirectPath);
        // On again with the same key: codes are left, so no new ones.
        var setup = await browser.GetAsync("/Account/Manage/EnableAuthenticator");
        var key = System.Text.RegularExpressions.Regex.Match(setup.Html, "<kbd class=\"code-text\">([^<]+)</kbd>").Groups[1].Value;
        var on = await browser.PostWithTokenAsync(
            "/Account/Manage/EnableAuthenticator",
            new Dictionary<string, string> { ["Input.Code"] = Totp.Code(key, DateTimeOffset.UtcNow) },
            setup.AntiforgeryToken);
        Assert.Equal("/Account/Manage/TwoFactor", on.RedirectPath);
        Assert.Equal("/Account/Manage/EnableAuthenticator", (await PostAsync(browser, "/Account/Manage/ResetAuthenticator")).RedirectPath);

        AssertRequests(
            (await EventsAsync(email)).Skip(2),
            [AuditActions.TwoFactorEnabled, AuditActions.RecoveryCodesGenerated],
            [AuditActions.RecoveryCodesGenerated],
            [AuditActions.TwoFactorDisabled],
            [AuditActions.TwoFactorEnabled],
            [AuditActions.TwoFactorReset]);
    }

    [Fact]
    public async Task ChangingAndResettingThePasswordWriteTheirEventsButAFailedChangeDoesnt()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);

        Assert.Equal(HttpStatusCode.OK, (await ChangePasswordAsync(browser, "Wrong-Password-1x", NewPassword)).Status);
        Assert.Equal("/Account/Manage/ChangePassword", (await ChangePasswordAsync(browser, Accounts.Password, NewPassword)).RedirectPath);
        await Accounts.SignOutAsync(browser);

        await browser.PostFormAsync("/Account/ForgotPassword", new Dictionary<string, string> { ["Input.Email"] = email });
        var code = System.Web.HttpUtility.ParseQueryString(App.Emails.LinkTo(email, "/Account/ResetPassword").Query)["code"]!;
        var reset = await browser.PostFormAsync(
            "/Account/ResetPassword",
            new Dictionary<string, string>
            {
                ["Input.Code"] = code,
                ["Input.Email"] = email,
                ["Input.Password"] = Accounts.Password,
                ["Input.ConfirmPassword"] = Accounts.Password,
            },
            $"/Account/ResetPassword?code={Uri.EscapeDataString(code)}");
        Assert.Equal("/Account/ResetPasswordConfirmation", reset.RedirectPath);

        Assert.Equal(
            [AuditActions.PasswordChanged, AuditActions.PasswordReset],
            (await EventsAsync(email)).Skip(2).Select(e => e.Action));
    }

    [Fact]
    public async Task TheTableHasNoColumnForTextAndNoRowHoldsASecret()
    {
        // The schema itself leaves nowhere to put a password, code, token or email address.
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        var (key, codes) = await Accounts.EnableTwoFactorAsync(browser);
        await Accounts.SignOutAsync(browser);
        await Accounts.SignInAsync(browser, email);
        await RecoveryAsync(browser, codes[0]);

        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        Assert.Equal(
            ["Action", "Id", "IpAddress", "TimestampUtc", "UserId"],
            await ColumnsAsync(connection, "AccountSecurityEvents"));
        Assert.Equal(
            ["Action", "EntityId", "EntityType", "Id", "IpAddress", "OrgId", "TimestampUtc", "UserId"],
            await ColumnsAsync(connection, "AuditEvents"));

        var secrets = new[] { Accounts.Password, email, key.Replace(" ", string.Empty, StringComparison.Ordinal), codes[0] };
        var stored = await EventsAsync(email);
        Assert.NotEmpty(stored);
        Assert.All(stored, e => Assert.All(secrets, s =>
        {
            Assert.DoesNotContain(s, e.Action, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(s, e.IpAddress ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }));
    }

    private async Task<string> SignedOutOwnerAsync()
    {
        using var browser = App.NewBrowser();
        var email = await Accounts.SignedInOwnerAsync(App, browser);
        await Accounts.SignOutAsync(browser);
        return email;
    }

    /// <summary>
    /// The user's own account events, oldest first, read as that user (through the user filter). The test clock is
    /// fixed, so the order comes from the version-7 Ids, which sort by the millisecond they were made in.
    /// </summary>
    private async Task<List<AccountSecurityEvent>> EventsAsync(string email)
    {
        var user = await fixture.FindUserAsync(email) ?? throw new InvalidOperationException($"No user {email}.");
        var tenant = new TenantContext();
        tenant.SetUser(user.Id);
        await using var db = fixture.Database.NewContext(tenant);
        return await db.AccountSecurityEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync(Ct);
    }

    /// <summary>
    /// Checks the events request by request, in order. Events written in one request can share a millisecond, so their
    /// order within the request isn't checked.
    /// </summary>
    private static void AssertRequests(IEnumerable<AccountSecurityEvent> events, params string[][] requests)
    {
        var actual = events.Select(e => e.Action).ToList();
        Assert.Equal(requests.Sum(r => r.Length), actual.Count);
        var start = 0;
        foreach (var request in requests)
        {
            Assert.Equal(
                request.Order(StringComparer.Ordinal),
                actual.Skip(start).Take(request.Length).Order(StringComparer.Ordinal));
            start += request.Length;
        }
    }

    private async Task<long> CountAllAccountEventsAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM \"AccountSecurityEvents\"", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<List<string>> ColumnsAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand(
            "SELECT column_name FROM information_schema.columns WHERE table_name = @table ORDER BY column_name",
            connection);
        command.Parameters.AddWithValue("table", table);
        var columns = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    private static Task<Browser.Page> PostAsync(Browser browser, string path) =>
        browser.PostFormAsync(path, new Dictionary<string, string>());

    private static Task<Browser.Page> RecoveryAsync(Browser browser, string code) =>
        browser.PostFormAsync("/Account/LoginWithRecoveryCode", new Dictionary<string, string> { ["Input.RecoveryCode"] = code });

    private static Task<Browser.Page> ChangePasswordAsync(Browser browser, string oldPassword, string newPassword) =>
        browser.PostFormAsync(
            "/Account/Manage/ChangePassword",
            new Dictionary<string, string>
            {
                ["Input.OldPassword"] = oldPassword,
                ["Input.NewPassword"] = newPassword,
                ["Input.ConfirmPassword"] = newPassword,
            });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
