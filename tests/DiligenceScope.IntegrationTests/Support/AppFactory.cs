using DiligenceScope.Core.Email;
using DiligenceScope.Infrastructure;
using DiligenceScope.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>
/// The real app in the Testing environment, against a test database, with captured emails and a clock the test
/// controls. Everything Program.cs reads before Build() (Data Protection keys path) has a Testing-safe default; the
/// connection string, rate limits and public URL are read after Build(), so configuration overrides reach them.
/// </summary>
public sealed class AppFactory(
    TestDatabase database,
    IDictionary<string, string?>? settings = null,
    Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    /// <summary>The client IP the test server reports for every request (it reports none of its own).</summary>
    public const string ClientIp = TestRequestInfo.ClientIp;

    public CapturingEmailSender Emails { get; } = new();

    public TestClock Clock { get; } = new();

    public TestDatabase Database => database;

    /// <summary>Every service registration, as the container was built from it.</summary>
    public IReadOnlyList<ServiceDescriptor> RegisteredServices { get; private set; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(AppEnvironments.Testing);

        // Serve wwwroot the way Development does: the build keeps the compressed copies of CSS and JS (sent when a
        // browser asks for br/gzip) outside wwwroot until publish. Without this a real browser gets empty files.
        builder.UseStaticWebAssets();

        builder.ConfigureAppConfiguration((_, config) =>
        {
            var values = new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{DependencyInjection.ConnectionStringName}"] = database.ConnectionString,

                // High enough that ordinary tests never meet them; the rate-limit test sets its own.
                ["RateLimits:Account:SignIn:PermitLimit"] = "10000",
                ["RateLimits:Account:Register:PermitLimit"] = "10000",
                ["RateLimits:Account:AccountEmail:PermitLimit"] = "10000",
                ["RateLimits:Account:ResetPassword:PermitLimit"] = "10000",
            };
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            {
                values[key] = value;
            }

            config.AddInMemoryCollection(values);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter, ClientIpStartupFilter>();
            configureServices?.Invoke(services);

            // Test overrides run after Program.cs, so this is the app's full set of registrations.
            RegisteredServices = [.. services];
        });
    }

    // The in-memory test server leaves the remote address empty; a real server (Kestrel, in the browser tests) sets
    // its own, which is kept.
    private sealed class ClientIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress ??= System.Net.IPAddress.Parse(ClientIp);
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    /// <summary>A new "browser": its own cookies, HTTPS (the cookies are Secure), no auto-redirects.</summary>
    public Browser NewBrowser() => new(CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true,
    }));
}
