using DiligenceScope.Infrastructure;
using DiligenceScope.Infrastructure.Tenancy;
using DiligenceScope.Web;
using DiligenceScope.Web.Auth;
using DiligenceScope.Web.Security;

var builder = WebApplication.CreateBuilder(args);

// Validate every registration at startup in Development and tests (CLAUDE.md section 7).
builder.Host.UseDefaultServiceProvider((context, options) =>
{
    var validate = context.HostingEnvironment.IsDevelopmentOrTesting();
    options.ValidateOnBuild = validate;
    options.ValidateScopes = validate;
});

builder.Services.AddInfrastructure();
builder.Services.AddEmail(builder.Environment);
builder.Services.AddHttpContextAccessor();
builder.Services.AddAppIdentity();
builder.Services.AddAppDataProtection(builder.Configuration, builder.Environment);
builder.Services.AddAccountRateLimiting(builder.Configuration);
builder.Services.AddAppHsts();
builder.Services.AddRazorPages(options => AnonymousPages.Configure(options.Conventions))
    // No jQuery validation (decision H15 B): don't write its data-val-* attributes. The shared validation tag helper
    // writes the browser's own checks instead.
    .AddViewOptions(options => options.HtmlHelperOptions.ClientValidationEnabled = false);

var app = builder.Build();

app.UseSecurityHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

if (app.Environment.IsProduction())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseTenantResolution();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous(); // REVIEWED: CSS, JS and fonts for the sign-in pages; wwwroot holds no data
app.MapRazorPages().WithStaticAssets();

await app.RunAsync();
