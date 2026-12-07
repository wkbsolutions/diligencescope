using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>
/// For the pages that sign someone in or create an account (Login, LoginWith2fa, LoginWithRecoveryCode, Register).
/// A signed-in user is sent to the home page with an alert, for GET and POST alike, before any handler runs, so no
/// request ever signs in a second user and the tenant context's user is set once per request (decision H10 D,
/// ADR 0002 section 1).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SignedOutOnlyAttribute : Attribute, IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            await next();
            return;
        }

        if (context.HandlerInstance is PageModel page)
        {
            page.TempData.SetAlert(
                AlertKind.Info,
                $"You're signed in as {user.Identity.Name}. Sign out to use a different account.");
        }

        context.Result = new RedirectToPageResult("/Index"); // REVIEWED: the filter's response (PageHandlerExecutingContext.Result), not a blocking Task.Result
    }
}
