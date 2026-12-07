using DiligenceScope.Core.Findings;

namespace DiligenceScope.Web.Ui;

/// <summary>
/// The one map from severity and status to Bootstrap badge classes (CLAUDE.md section 7b). Bootstrap 5.3's
/// <c>text-bg-*</c> classes set a readable text color with each background (decision N40).
/// </summary>
public static class BadgeStyles
{
    public static string For(FindingSeverity severity) => severity switch
    {
        FindingSeverity.Critical => "text-bg-danger",
        FindingSeverity.High => "text-bg-warning",
        FindingSeverity.Medium => "text-bg-info",
        FindingSeverity.Low => "text-bg-secondary",
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "Unknown severity."),
    };

    public static string For(FindingStatus status) => status switch
    {
        FindingStatus.Draft => "text-bg-secondary",
        FindingStatus.Accepted => "text-bg-primary",
        FindingStatus.Resolved => "text-bg-success",
        FindingStatus.Dismissed => "text-bg-light",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown status."),
    };
}
