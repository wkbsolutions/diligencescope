using System.Net;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DiligenceScope.IntegrationTests.Web;

/// <summary>Container validation, the anonymous-page list, the default redirect and the security headers.</summary>
public sealed class StartupTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    // A copy of the N8 list, kept here on purpose: adding an anonymous page means changing this test too.
    private static readonly string[] ExpectedAnonymousPages =
    [
        "/Account/ConfirmEmail",
        "/Account/ForgotPassword",
        "/Account/ForgotPasswordConfirmation",
        "/Account/Lockout",
        "/Account/Login",
        "/Account/LoginWith2fa",
        "/Account/LoginWithRecoveryCode",
        "/Account/Register",
        "/Account/RegisterConfirmation",
        "/Account/ResendEmailConfirmation",
        "/Account/ResetPassword",
        "/Account/ResetPasswordConfirmation",
        "/Error",
    ];

    [Fact]
    public void EveryPageModelAndAppServiceResolves()
    {
        // Building the host already ran ValidateOnBuild and ValidateScopes (Testing environment, CLAUDE.md 7).
        var services = fixture.App.Services;
        using var scope = services.CreateScope();

        var pageModels = typeof(DiligenceScope.Web.AppEnvironments).Assembly.GetTypes()
            .Where(t => typeof(PageModel).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();
        Assert.NotEmpty(pageModels);
        foreach (var type in pageModels)
        {
            Assert.NotNull(ActivatorUtilities.CreateInstance(scope.ServiceProvider, type));
        }

        // Every registration whose service or implementation is ours, including factory registrations, which
        // ValidateOnBuild can't see into (decision N30).
        var collection = services.GetRequiredService<IServiceProviderIsService>();
        var ours = fixture.App.RegisteredServices
            .Where(d => !d.ServiceType.IsGenericTypeDefinition)
            .Where(d => IsOurs(d.ServiceType) || IsOurs(d.ImplementationType))
            .Select(d => d.ServiceType)
            .Distinct()
            .ToList();
        Assert.NotEmpty(ours);
        foreach (var serviceType in ours)
        {
            Assert.True(collection.IsService(serviceType), serviceType.FullName);
            Assert.NotNull(scope.ServiceProvider.GetRequiredService(serviceType));
        }
    }

    [Fact]
    public void OnlyTheListedPagesAreAnonymous()
    {
        var pages = fixture.App.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(e => (Endpoint: e, Page: e.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.RazorPages.PageActionDescriptor>()))
            .Where(x => x.Page is not null)
            .ToList();
        Assert.NotEmpty(pages);

        var anonymous = pages
            .Where(x => x.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null) // REVIEWED: reads which pages are anonymous, to compare with the N8 list; makes none
            .Select(x => x.Page!.ViewEnginePath)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedAnonymousPages, anonymous);
    }

    [Fact]
    public async Task AnAnonymousRequestForAProtectedPageGoesToSignIn()
    {
        using var browser = fixture.App.NewBrowser();
        var page = await browser.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, page.Status);
        Assert.Equal("/Account/Login?ReturnUrl=%2F", page.RedirectPath);
    }

    [Fact]
    public async Task EveryOtherPageSendsAnonymousUsersToSignIn()
    {
        // The fallback policy, not each page's own code, is what protects them (CLAUDE.md section 5).
        var protectedPages = fixture.App.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.RazorPages.PageActionDescriptor>()?.ViewEnginePath)
            .OfType<string>()
            .Distinct()
            .Except(ExpectedAnonymousPages)
            .ToList();
        Assert.Contains("/Account/Manage/Index", protectedPages); // a page with no code of its own

        using var browser = fixture.App.NewBrowser();
        foreach (var page in protectedPages)
        {
            var path = page == "/Index" ? "/" : page;
            var response = await browser.GetAsync(path);
            Assert.True(response.Status == HttpStatusCode.Redirect, $"{path}: {response.Status}");
            Assert.StartsWith("/Account/Login?ReturnUrl=", response.RedirectPath, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("/Account/Login")]  // a page
    [InlineData("/")]               // a redirect
    [InlineData("/no-such-page")]   // a 404
    [InlineData("/css/site.css")]   // a static file
    public async Task EveryResponseHasTheSecurityHeaders(string path)
    {
        using var browser = fixture.App.NewBrowser();
        var page = await browser.GetAsync(path);

        // Written out here, not read from the app's SecurityHeaders class, so the test can disagree with it (N17).
        var expected = new Dictionary<string, string>
        {
            ["Content-Security-Policy"] =
                "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
                "connect-src 'self'; form-action 'self'; base-uri 'self'; object-src 'none'; frame-ancestors 'none'",
            ["X-Content-Type-Options"] = "nosniff",
            ["Referrer-Policy"] = "strict-origin-when-cross-origin",
            ["X-Frame-Options"] = "DENY",
            ["Cross-Origin-Opener-Policy"] = "same-origin",
            ["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()",
        };

        foreach (var (name, value) in expected)
        {
            Assert.True(page.Headers.Headers.TryGetValues(name, out var values), $"{name} missing on {path}");
            Assert.Equal(value, Assert.Single(values));
        }

        // HSTS is Production only (N17); the test host runs in Testing.
        Assert.False(page.Headers.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task StaticFilesLoadForAnonymousUsers()
    {
        using var browser = fixture.App.NewBrowser();
        var login = await browser.GetAsync("/Account/Login");
        var assets = System.Text.RegularExpressions.Regex.Matches(login.Html, "(?:href|src)=\"(/[^\"]+\\.(?:css|js))\"")
            .Select(m => m.Groups[1].Value)
            .ToList();
        Assert.NotEmpty(assets);

        // Plain and compressed, as browsers ask for them; each must have content and the right type.
        foreach (var encoding in new[] { "identity", "br, gzip" })
        {
            foreach (var asset in assets)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, asset);
                request.Headers.TryAddWithoutValidation("Accept-Encoding", encoding);
                using var response = await browser.Client.SendAsync(request, TestContext.Current.CancellationToken);
                var body = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.True(body.Length > 0, $"{asset} ({encoding}) is empty");
                Assert.Equal(
                    asset.EndsWith(".css", StringComparison.Ordinal) ? "text/css" : "text/javascript",
                    response.Content.Headers.ContentType?.MediaType);
            }
        }
    }

    private static bool IsOurs(Type? type) =>
        type?.Namespace?.StartsWith("DiligenceScope.", StringComparison.Ordinal) == true;
}
