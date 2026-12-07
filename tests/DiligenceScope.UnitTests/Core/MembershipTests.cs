using DiligenceScope.Core.Organizations;

namespace DiligenceScope.UnitTests.Core;

public class MembershipTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void KeepsUserRoleAndTimeButLeavesOrgIdForThePersistenceLayer()
    {
        var userId = Guid.CreateVersion7();

        var membership = new Membership(userId, MembershipRole.Advisor, Now);

        Assert.Equal(userId, membership.UserId);
        Assert.Equal(MembershipRole.Advisor, membership.Role);
        Assert.Equal(Now, membership.CreatedAtUtc);
        Assert.Equal(Guid.Empty, membership.OrgId);
        Assert.Equal(7, membership.Id.Version);
    }

    [Fact]
    public void RejectsAnEmptyUserId()
    {
        var ex = Assert.Throws<ArgumentException>(() => new Membership(Guid.Empty, MembershipRole.Owner, Now));

        Assert.Equal("userId", ex.ParamName);
    }

    [Fact]
    public void RejectsAnUndefinedRole()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => new Membership(Guid.CreateVersion7(), (MembershipRole)99, Now));

        Assert.Equal("role", ex.ParamName);
    }

    [Fact]
    public void RejectsANonUtcTimestamp()
    {
        var ex = Assert.Throws<ArgumentException>(
            () => new Membership(Guid.CreateVersion7(), MembershipRole.Owner, Now.ToOffset(TimeSpan.FromHours(-5))));

        Assert.Equal("createdAtUtc", ex.ParamName);
    }
}
