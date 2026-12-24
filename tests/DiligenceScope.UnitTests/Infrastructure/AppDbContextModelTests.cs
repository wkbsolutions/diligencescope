using DiligenceScope.Core.Auditing;
using DiligenceScope.Core.Common;
using DiligenceScope.Core.Engagements;
using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.UnitTests.Infrastructure;

/// <summary>
/// Checks the EF Core model without a database: building the model needs the provider, not a connection.
/// </summary>
public class AppDbContextModelTests
{
    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=model-only.invalid").Options,
        new TenantContext(),
        TimeProvider.System,
        new NoRequest());

    private sealed class NoRequest : IRequestInfo
    {
        public string? IpAddress => null;
    }

    [Fact]
    public void EveryTenantOwnedEntityHasTheTenantFilter()
    {
        using var db = CreateContext();
        var tenantOwned = db.Model.GetEntityTypes()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType))
            .ToList();

        Assert.Contains(tenantOwned, t => t.ClrType == typeof(Engagement));
        Assert.Contains(tenantOwned, t => t.ClrType == typeof(Membership));
        Assert.All(tenantOwned, t => Assert.NotNull(t.FindDeclaredQueryFilter(QueryFilterNames.Tenant)));
    }

    [Fact]
    public void EveryTenantOwnedEntityChecksOrgIdWhenWriting()
    {
        using var db = CreateContext();
        var tenantOwned = db.Model.GetEntityTypes()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType))
            .ToList();

        Assert.NotEmpty(tenantOwned);
        Assert.All(tenantOwned, t => Assert.True(t.FindProperty(nameof(ITenantOwned.OrgId))!.IsConcurrencyToken));
    }

    [Fact]
    public void EverySoftDeletableEntityHasTheSoftDeleteFilter()
    {
        using var db = CreateContext();
        var softDeletable = db.Model.GetEntityTypes()
            .Where(t => typeof(ISoftDeletable).IsAssignableFrom(t.ClrType))
            .ToList();

        Assert.Contains(softDeletable, t => t.ClrType == typeof(Engagement));
        Assert.All(softDeletable, t => Assert.NotNull(t.FindDeclaredQueryFilter(QueryFilterNames.SoftDelete)));
    }

    [Fact]
    public void EveryAppTableIsFilteredByTenantOrByUser()
    {
        // Identity's own tables are the only unfiltered ones: every entity of ours must say who may read it.
        using var db = CreateContext();
        var ours = db.Model.GetEntityTypes()
            .Where(t => t.ClrType.Namespace!.StartsWith("DiligenceScope.Core", StringComparison.Ordinal))
            .ToList();

        Assert.Contains(ours, t => t.ClrType == typeof(AuditEvent));
        Assert.Contains(ours, t => t.ClrType == typeof(AccountSecurityEvent));
        Assert.All(ours, t => Assert.True(
            t.FindDeclaredQueryFilter(QueryFilterNames.Tenant) is not null
                || t.FindDeclaredQueryFilter(QueryFilterNames.User) is not null,
            $"{t.ClrType.Name} has no tenant or user filter."));
    }

    [Fact]
    public void AuditEventsAreTenantOwnedAndAccountEventsAreFilteredByUser()
    {
        using var db = CreateContext();

        Assert.NotNull(db.Model.FindEntityType(typeof(AuditEvent))!.FindDeclaredQueryFilter(QueryFilterNames.Tenant));
        var account = db.Model.FindEntityType(typeof(AccountSecurityEvent))!;
        Assert.NotNull(account.FindDeclaredQueryFilter(QueryFilterNames.User));
        Assert.Null(account.FindDeclaredQueryFilter(QueryFilterNames.Tenant));
    }

    [Fact]
    public void EverySoftDeletableEntityHasADeleteAuditAction()
    {
        using var db = CreateContext();
        var softDeletable = db.Model.GetEntityTypes()
            .Where(t => typeof(ISoftDeletable).IsAssignableFrom(t.ClrType))
            .ToList();

        Assert.NotEmpty(softDeletable);
        Assert.All(softDeletable, t => Assert.Contains(AuditActions.SoftDeleteActionFor(t.ClrType), AuditActions.Organization));
    }

    [Fact]
    public void OrganizationHasTheTenantFilter()
    {
        using var db = CreateContext();

        Assert.NotNull(db.Model.FindEntityType(typeof(Organization))!.FindDeclaredQueryFilter(QueryFilterNames.Tenant));
    }

    [Fact]
    public void MigrationsMatchTheModel()
    {
        using var db = CreateContext();

        Assert.False(
            db.Database.HasPendingModelChanges(),
            "The model has changes with no migration. Run: dotnet ef migrations add <Name> -p src/DiligenceScope.Infrastructure -s src/DiligenceScope.Web -o Persistence/Migrations");
    }
}
