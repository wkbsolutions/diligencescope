using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace DiligenceScope.E2ETests.Support;

/// <summary>
/// The real app on a real Kestrel port (decision N12) against a test database, and one headless Chromium. Each test
/// opens its own browser context, so cookies and local storage never leak between tests.
/// </summary>
public sealed class E2EFixture(PostgresContainer postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private IPlaywright _playwright = null!;

    public AppFactory App { get; private set; } = null!;

    public IBrowser Browser { get; private set; } = null!;

    public string BaseUrl { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(postgres);
        App = new AppFactory(_database);
        // HTTPS, like the real app: the auth and antiforgery cookies are Secure-only (decision N42).
        var certificate = SelfSignedLocalhostCertificate();
        App.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
        App.StartServer();
        BaseUrl = App.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        _playwright = await Playwright.CreateAsync();
        try
        {
            Browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
        }
        catch (PlaywrightException ex)
        {
            throw new InvalidOperationException(
                "Chromium for Playwright isn't installed. Run: pwsh tests/DiligenceScope.E2ETests/bin/Debug/net10.0/playwright.ps1 install chromium",
                ex);
        }
    }

    /// <summary>A fresh browser context (its own cookies and storage) that records console errors.</summary>
    public async Task<(IPage Page, List<string> ConsoleErrors)> NewPageAsync()
    {
        // The test server's certificate is self-signed and made for this run, so the test browser accepts it.
        var context = await Browser.NewContextAsync(new() { BaseURL = BaseUrl, IgnoreHTTPSErrors = true });
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
            {
                errors.Add(message.Text);
            }
        };
        page.PageError += (_, error) => errors.Add(error);
        return (page, errors);
    }

    // Made in memory for this test run only, valid for one day; no machine certificate store or dev certificate needed.
    private static X509Certificate2 SelfSignedLocalhostCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));

        // Re-load from PFX so the private key is usable by Kestrel on every OS.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), password: null);
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();
        await App.DisposeAsync();
        await _database.DisposeAsync();
    }
}
