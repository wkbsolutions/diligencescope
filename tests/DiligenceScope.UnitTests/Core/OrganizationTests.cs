using DiligenceScope.Core.Organizations;

namespace DiligenceScope.UnitTests.Core;

public class OrganizationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TrimsTheName()
    {
        var organization = new Organization("  Acme Advisory  ", Now);

        Assert.Equal("Acme Advisory", organization.Name);
    }

    [Theory]
    [InlineData(Organization.NameMinLength)]
    [InlineData(Organization.NameMaxLength)]
    public void AcceptsNamesAtTheLengthLimits(int length)
    {
        var organization = new Organization(new string('a', length), Now);

        Assert.Equal(length, organization.Name.Length);
    }

    [Theory]
    [InlineData(Organization.NameMinLength - 1)]
    [InlineData(Organization.NameMaxLength + 1)]
    public void RejectsNamesOutsideTheLengthLimits(int length)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Organization(new string('a', length), Now));

        Assert.Equal("name", ex.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData(" a ")]
    public void RejectsBlankOrTooShortNamesAfterTrimming(string? name)
    {
        Assert.Throws<ArgumentException>(() => new Organization(name!, Now));
    }

    [Fact]
    public void RejectsANonUtcTimestamp()
    {
        var ex = Assert.Throws<ArgumentException>(() => new Organization("Acme", Now.ToOffset(TimeSpan.FromHours(1))));

        Assert.Equal("createdAtUtc", ex.ParamName);
    }

    [Fact]
    public void KeepsTheCreationTime()
    {
        Assert.Equal(Now, new Organization("Acme", Now).CreatedAtUtc);
    }

    [Fact]
    public void GetsANewVersion7Id()
    {
        var first = new Organization("Acme", Now);
        var second = new Organization("Acme", Now);

        Assert.Equal(7, first.Id.Version);
        Assert.NotEqual(first.Id, second.Id);
    }
}
