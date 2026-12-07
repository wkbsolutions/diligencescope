using DiligenceScope.Infrastructure.Tenancy;

namespace DiligenceScope.UnitTests.Infrastructure;

public class TenantContextTests
{
    private static readonly Guid UserA = Guid.CreateVersion7();
    private static readonly Guid UserB = Guid.CreateVersion7();
    private static readonly Guid OrgA = Guid.CreateVersion7();
    private static readonly Guid OrgB = Guid.CreateVersion7();

    [Fact]
    public void StartsWithNoTenant()
    {
        var context = new TenantContext();

        Assert.Null(context.UserId);
        Assert.Null(context.OrgId);
        Assert.False(context.IsBootstrapping);
    }

    [Fact]
    public void SetsTheUserAndOrganization()
    {
        var context = new TenantContext();

        context.SetUser(UserA);
        context.SetOrganization(OrgA);

        Assert.Equal(UserA, context.UserId);
        Assert.Equal(OrgA, context.OrgId);
        Assert.False(context.IsBootstrapping);
    }

    [Fact]
    public void RejectsEmptyIds()
    {
        var context = new TenantContext();

        Assert.Throws<ArgumentException>(() => context.SetUser(Guid.Empty));
        context.SetUser(UserA);
        Assert.Throws<ArgumentException>(() => context.SetOrganization(Guid.Empty));
        Assert.Null(context.OrgId);
    }

    [Fact]
    public void SetsTheUserOnlyOnceEvenBeforeAnOrganizationIsSet()
    {
        var context = new TenantContext();
        context.SetUser(UserA);

        context.SetUser(UserA); // same user again is fine (a cookie refresh does this)
        Assert.Throws<TenantIsolationException>(() => context.SetUser(UserB));

        Assert.Equal(UserA, context.UserId);
        Assert.Null(context.OrgId);
    }

    [Fact]
    public void FixesTheUserOnceAnOrganizationIsSet()
    {
        var context = new TenantContext();
        context.SetUser(UserA);
        context.SetOrganization(OrgA);

        context.SetUser(UserA); // same user again is fine
        Assert.Throws<TenantIsolationException>(() => context.SetUser(UserB));

        Assert.Equal(UserA, context.UserId);
    }

    [Fact]
    public void NeedsAUserBeforeAnOrganization()
    {
        var context = new TenantContext();

        Assert.Throws<TenantIsolationException>(() => context.SetOrganization(OrgA));
        Assert.Null(context.OrgId);
    }

    [Fact]
    public void KeepsTheOrganizationForTheWholeRequest()
    {
        var context = new TenantContext();
        context.SetUser(UserA);
        context.SetOrganization(OrgA);

        context.SetOrganization(OrgA); // same organization again is fine
        Assert.Throws<TenantIsolationException>(() => context.SetOrganization(OrgB));

        Assert.Equal(OrgA, context.OrgId);
    }

    [Fact]
    public void BootstrapSetsTheNewOrganizationWithoutAUser()
    {
        var context = new TenantContext();

        ((ITenantBootstrap)context).Begin(OrgA);

        Assert.Equal(OrgA, context.OrgId);
        Assert.True(context.IsBootstrapping);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void BootstrapCannotReplaceAnExistingTenant()
    {
        var context = new TenantContext();
        context.SetUser(UserA);
        context.SetOrganization(OrgA);

        Assert.Throws<TenantIsolationException>(() => ((ITenantBootstrap)context).Begin(OrgB));

        Assert.Equal(OrgA, context.OrgId);
        Assert.False(context.IsBootstrapping);
    }

    [Fact]
    public void BootstrapRunsOnlyOncePerRequest()
    {
        var context = new TenantContext();
        ((ITenantBootstrap)context).Begin(OrgA);

        Assert.Throws<TenantIsolationException>(() => ((ITenantBootstrap)context).Begin(OrgB));
        Assert.Throws<TenantIsolationException>(() => ((ITenantBootstrap)context).Begin(OrgA));

        Assert.Equal(OrgA, context.OrgId);
    }

    [Fact]
    public void BootstrapRejectsAnEmptyId()
    {
        var context = new TenantContext();

        Assert.Throws<ArgumentException>(() => ((ITenantBootstrap)context).Begin(Guid.Empty));
        Assert.False(context.IsBootstrapping);
    }
}
