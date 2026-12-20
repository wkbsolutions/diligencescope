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
        TimeProvider.System);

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
