using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace DiligenceScope.Web.Ui;

public enum AlertKind
{
    Success,
    Info,
    Warning,
    Danger,
}

/// <summary>
/// A page-level message carried to the next page through TempData and shown by the <c>_PageAlert</c> partial
/// (CLAUDE.md section 7b: alerts for page-level messages).
/// </summary>
public static class PageAlerts
{
    private const string MessageKey = "PageAlert.Message";
    private const string KindKey = "PageAlert.Kind";

    public static void SetAlert(this ITempDataDictionary tempData, AlertKind kind, string message)
    {
        tempData[MessageKey] = message;
        tempData[KindKey] = kind.ToString();
    }

    public static (AlertKind Kind, string Message)? TakeAlert(this ITempDataDictionary tempData)
    {
        if (tempData[MessageKey] is not string message)
        {
            return null;
        }

        var kind = Enum.TryParse<AlertKind>(tempData[KindKey] as string, out var parsed) ? parsed : AlertKind.Info;
        return (kind, message);
    }

    public static string CssClass(AlertKind kind) => kind switch
    {
        AlertKind.Success => "alert-success",
        AlertKind.Warning => "alert-warning",
        AlertKind.Danger => "alert-danger",
        _ => "alert-info",
    };

    public static string Icon(AlertKind kind) => kind switch
    {
        AlertKind.Success => "bi-check-circle",
        AlertKind.Warning => "bi-exclamation-triangle",
        AlertKind.Danger => "bi-x-octagon",
        _ => "bi-info-circle",
    };
}
