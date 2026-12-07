using System.Diagnostics.CodeAnalysis;
using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>
/// Registers a new user together with a new Organization and their Owner membership, in one transaction (decisions
/// H5 and H7, ADR 0002 section 5). The only user of <see cref="ITenantBootstrap"/>.
/// </summary>
public sealed class OrganizationOnboarding
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ITenantBootstrap _bootstrap;
    private readonly TimeProvider _timeProvider;

    // Internal because ITenantBootstrap is internal; registered with a factory in DependencyInjection.
    internal OrganizationOnboarding(
        AppDbContext db,
        UserManager<ApplicationUser> users,
        ITenantBootstrap bootstrap,
        TimeProvider timeProvider)
    {
        _db = db;
        _users = users;
        _bootstrap = bootstrap;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Creates the user, the Organization and the Owner membership. If Identity rejects the user (e.g. weak password
    /// or duplicate email), nothing is saved and the Identity errors are returned.
    /// </summary>
    public async Task<OnboardingResult> RegisterOwnerAsync(
        string email,
        string password,
        string organizationName,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var organization = new Organization(organizationName, now);
        var user = new ApplicationUser { UserName = email, Email = email };

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return new OnboardingResult(created, null);
        }

        _db.Organizations.Add(organization);
        _bootstrap.Begin(organization.Id);
        _db.Memberships.Add(new Membership(user.Id, MembershipRole.Owner, now));
        await _db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new OnboardingResult(created, user);
    }
}

/// <summary>Outcome of <see cref="OrganizationOnboarding.RegisterOwnerAsync"/>.</summary>
/// <param name="IdentityResult">Identity's result for creating the user.</param>
/// <param name="User">The new user, or null if creation failed.</param>
public sealed record OnboardingResult(IdentityResult IdentityResult, ApplicationUser? User)
{
    // The user is returned only when Identity created it, so "has a user" and "succeeded" are the same thing.
    [MemberNotNullWhen(true, nameof(User))]
    public bool Succeeded => User is not null;
}
