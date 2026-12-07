using Microsoft.AspNetCore.Identity;

namespace DiligenceScope.Infrastructure.Identity;

/// <summary>
/// A signed-in person. Users are global, not tenant-owned: one person can belong to several Organizations through
/// memberships (ADR 0002). Lives here, not in Core, because Core has no Identity references (decision N4).
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.CreateVersion7();
    }
}
