using Microsoft.AspNetCore.Mvc;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>Only local return URLs are followed after sign-in, so a link can't send users to another site.</summary>
internal static class ReturnUrls
{
    public static string Safe(IUrlHelper url, string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && url.IsLocalUrl(returnUrl) ? returnUrl : url.Content("~/");
}
