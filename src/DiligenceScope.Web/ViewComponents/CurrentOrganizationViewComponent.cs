using DiligenceScope.Core.Tenancy;
using DiligenceScope.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.Web.ViewComponents;

/// <summary>
/// The active organization's name in the navbar. One primary-key lookup per page, through the tenant filter; shows
/// nothing when there is no tenant. The organization switcher comes with multi-organization support.
/// </summary>
public sealed class CurrentOrganizationViewComponent(AppDbContext db, ITenantContext tenant) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var name = tenant.OrgId is { } orgId
            ? await db.Organizations
                .AsNoTracking()
                .Where(o => o.Id == orgId)
                .Select(o => o.Name)
                .FirstOrDefaultAsync(HttpContext.RequestAborted)
            : null;
        return View(model: name);
    }
}
