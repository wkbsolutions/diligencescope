using DiligenceScope.Core.Findings;
using DiligenceScope.Web.Ui;

namespace DiligenceScope.UnitTests.Web;

// The colour map from CLAUDE.md section 7b, with Bootstrap 5.3 text-bg-* classes (decision N40).
public class BadgeStylesTests
{
    [Theory]
    [InlineData(FindingSeverity.Critical, "text-bg-danger")]
    [InlineData(FindingSeverity.High, "text-bg-warning")]
    [InlineData(FindingSeverity.Medium, "text-bg-info")]
    [InlineData(FindingSeverity.Low, "text-bg-secondary")]
    public void MapsEachSeverity(FindingSeverity severity, string expected) =>
        Assert.Equal(expected, BadgeStyles.For(severity));

    [Theory]
    [InlineData(FindingStatus.Draft, "text-bg-secondary")]
    [InlineData(FindingStatus.Accepted, "text-bg-primary")]
    [InlineData(FindingStatus.Resolved, "text-bg-success")]
    [InlineData(FindingStatus.Dismissed, "text-bg-light")]
    public void MapsEachStatus(FindingStatus status, string expected) =>
        Assert.Equal(expected, BadgeStyles.For(status));

    [Fact]
    public void EveryEnumValueHasAStyle()
    {
        // A new severity or status without a style fails here, not on a page.
        foreach (var severity in Enum.GetValues<FindingSeverity>())
        {
            Assert.StartsWith("text-bg-", BadgeStyles.For(severity), StringComparison.Ordinal);
        }

        foreach (var status in Enum.GetValues<FindingStatus>())
        {
            Assert.StartsWith("text-bg-", BadgeStyles.For(status), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RejectsUnknownValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BadgeStyles.For((FindingSeverity)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => BadgeStyles.For((FindingStatus)99));
    }
}
