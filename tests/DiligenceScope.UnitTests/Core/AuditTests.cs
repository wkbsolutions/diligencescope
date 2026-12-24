using System.Reflection;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Core.Engagements;

namespace DiligenceScope.UnitTests.Core;

public class AuditActionsTests
{
    private static IEnumerable<string> AllConstants() =>
        typeof(AuditActions).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f is { IsLiteral: true } && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);

    [Fact]
    public void EveryActionIsUniqueAndListedInExactlyOneSet()
    {
        var constants = AllConstants().ToList();

        Assert.Equal(constants.Count, constants.Distinct(StringComparer.Ordinal).Count());
        Assert.Empty(AuditActions.Account.Intersect(AuditActions.Organization));
        Assert.Equal(
            constants.Order(StringComparer.Ordinal),
            AuditActions.Account.Concat(AuditActions.Organization).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryActionFitsTheColumnAndUsesTheNamingPattern()
    {
        Assert.All(AllConstants(), a =>
        {
            Assert.InRange(a.Length, 1, AuditActions.MaxLength);
            Assert.Matches("^[a-z_]+(\\.[a-z_]+)+$", a);
        });
        Assert.All(AuditActions.Account, a => Assert.StartsWith("account.", a, StringComparison.Ordinal));
        Assert.All(AuditActions.Organization, a => Assert.DoesNotContain("account.", a, StringComparison.Ordinal));
    }

    [Fact]
    public void DeletingAnEngagementHasItsOwnAction() =>
        Assert.Equal("engagement.deleted", AuditActions.SoftDeleteActionFor(typeof(Engagement)));

    [Fact]
    public void AnEntityWithNoDeleteActionCantBeAudited() =>
        Assert.Throws<InvalidOperationException>(() => AuditActions.SoftDeleteActionFor(typeof(string)));
}

public class AuditEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid EntityId = Guid.CreateVersion7();

    [Fact]
    public void KeepsItsValuesAndLeavesOrgIdForThePersistenceLayer()
    {
        var e = new AuditEvent(UserId, AuditActions.EngagementDeleted, "Engagement", EntityId, Now, "2001:db8::1");

        Assert.Equal(
            (UserId, AuditActions.EngagementDeleted, "Engagement", EntityId, Now, "2001:db8::1", Guid.Empty),
            (e.UserId, e.Action, e.EntityType, e.EntityId, e.TimestampUtc, e.IpAddress, e.OrgId));
        Assert.Equal(7, e.Id.Version);
    }

    [Fact]
    public void AllowsNoIpAddress() =>
        Assert.Null(new AuditEvent(UserId, AuditActions.EngagementDeleted, "Engagement", EntityId, Now, null).IpAddress);

    [Theory]
    [InlineData("userId")]
    [InlineData("action")]
    [InlineData("accountAction")]
    [InlineData("entityType")]
    [InlineData("entityId")]
    [InlineData("timestampUtc")]
    [InlineData("ipAddress")]
    public void RefusesABadValue(string bad)
    {
        var ex = Assert.Throws<ArgumentException>(() => new AuditEvent(
            bad == "userId" ? Guid.Empty : UserId,
            bad switch
            {
                "action" => "something happened",
                "accountAction" => AuditActions.SignInSucceeded,
                _ => AuditActions.EngagementDeleted,
            },
            bad == "entityType" ? " " : "Engagement",
            bad == "entityId" ? Guid.Empty : EntityId,
            bad == "timestampUtc" ? Now.ToOffset(TimeSpan.FromHours(2)) : Now,
            bad == "ipAddress" ? "a***@example.com" : "198.51.100.7"));

        Assert.Equal(bad == "accountAction" ? "action" : bad, ex.ParamName);
    }

    [Theory]
    [InlineData("2001:0db8:0000:0000:0000:0000:0000:0001", "2001:db8::1")]
    [InlineData("1111:2222:3333:4444:5555:6666:7777:8888%4294967295", "1111:2222:3333:4444:5555:6666:7777:8888%4294967295")]
    [InlineData("198.51.100.7", "198.51.100.7")]
    public void StoresTheIpAddressInCanonicalFormWithinTheColumn(string given, string stored)
    {
        var e = new AuditEvent(UserId, AuditActions.EngagementDeleted, "Engagement", EntityId, Now, given);

        Assert.Equal(stored, e.IpAddress);
        Assert.InRange(e.IpAddress!.Length, 1, AuditEvent.IpAddressMaxLength);
    }
}

public class AccountSecurityEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.CreateVersion7();

    [Fact]
    public void KeepsItsValues()
    {
        var e = new AccountSecurityEvent(UserId, AuditActions.SignInFailed, Now, "198.51.100.7");

        Assert.Equal((UserId, AuditActions.SignInFailed, Now, "198.51.100.7"), (e.UserId, e.Action, e.TimestampUtc, e.IpAddress));
        Assert.Equal(7, e.Id.Version);
    }

    [Fact]
    public void RefusesAnEmptyUser() =>
        Assert.Equal("userId", Assert.Throws<ArgumentException>(
            () => new AccountSecurityEvent(Guid.Empty, AuditActions.SignInFailed, Now, null)).ParamName);

    [Theory]
    [InlineData("free text")]
    [InlineData(AuditActions.EngagementDeleted)]
    [InlineData("ACCOUNT.SIGN_IN.FAILED")]
    public void RefusesAnythingButAFixedAccountAction(string action) =>
        Assert.Equal("action", Assert.Throws<ArgumentException>(
            () => new AccountSecurityEvent(UserId, action, Now, null)).ParamName);

    [Fact]
    public void RefusesANonUtcTime() =>
        Assert.Equal("timestampUtc", Assert.Throws<ArgumentException>(
            () => new AccountSecurityEvent(UserId, AuditActions.SignInFailed, Now.ToOffset(TimeSpan.FromHours(-5)), null)).ParamName);

    [Fact]
    public void RefusesTextThatIsntAnIpAddress() =>
        Assert.Equal("ipAddress", Assert.Throws<ArgumentException>(
            () => new AccountSecurityEvent(UserId, AuditActions.SignInFailed, Now, "Correct-Horse-9-Battery")).ParamName);

    [Theory]
    [InlineData(typeof(AuditEvent))]
    [InlineData(typeof(AccountSecurityEvent))]
    public void HasNoSettersAndNoMethodsThatChangeIt(Type type)
    {
        Assert.True(typeof(IAppendOnly).IsAssignableFrom(type));
        Assert.All(type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            p => Assert.Null(p.SetMethod));
        Assert.DoesNotContain(
            type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly),
            m => !m.IsSpecialName);
    }
}
