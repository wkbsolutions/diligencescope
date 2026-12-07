using DiligenceScope.Core.Engagements;

namespace DiligenceScope.UnitTests.Core;

public class EngagementTests
{
    [Fact]
    public void StartsNotDeletedAndWithoutAnOrgId()
    {
        var engagement = new Engagement("Contoso");

        Assert.Equal("Contoso", engagement.ClientName);
        Assert.False(engagement.IsDeleted);
        Assert.Null(engagement.DeletedAtUtc);
        Assert.Null(engagement.DeletedByUserId);
        Assert.Equal(Guid.Empty, engagement.OrgId);
        Assert.Equal(7, engagement.Id.Version);
    }

    [Theory]
    [InlineData(Engagement.ClientNameMinLength)]
    [InlineData(Engagement.ClientNameMaxLength)]
    public void AcceptsClientNamesAtTheLengthLimits(int length)
    {
        Assert.Equal(length, new Engagement(new string('c', length)).ClientName.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsABlankClientName(string clientName)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Engagement(clientName));

        Assert.Equal("clientName", ex.ParamName);
    }

    [Fact]
    public void RejectsAClientNameOverTheMaximum()
    {
        Assert.Throws<ArgumentException>(() => new Engagement(new string('c', Engagement.ClientNameMaxLength + 1)));
    }

    [Fact]
    public void TrimsTheClientName()
    {
        Assert.Equal("Contoso", new Engagement("  Contoso ").ClientName);
    }
}
