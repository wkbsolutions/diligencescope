using System.Linq.Expressions;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Core.Common;
using DiligenceScope.Core.Engagements;
using DiligenceScope.Core.Organizations;
using DiligenceScope.Core.Tenancy;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Logging;

namespace DiligenceScope.Infrastructure.Persistence;

/// <summary>
/// The application's database context. All tenant isolation for data access lives here (ADR 0002):
/// query filters scope every read to the current tenant, and <see cref="EnforceTenancy"/> checks every write.
/// Audit rows are append-only (<see cref="EnforceAppendOnly"/>), and every soft delete saves its
/// <see cref="AuditEvent"/> in the same <c>SaveChanges</c>.
/// Scoped per request and never pooled, because it holds the request's tenant context.
/// </summary>
public sealed class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ITenantContext tenant,
    TimeProvider timeProvider,
    IRequestInfo requestInfo)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Engagement> Engagements => Set<Engagement>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<AccountSecurityEvent> AccountSecurityEvents => Set<AccountSecurityEvent>();

    // Read by the query filters each time a query runs: EF Core turns them into parameters, so one cached model
    // serves every tenant. Null means "no tenant", which matches no rows (fail closed).
    private Guid? CurrentOrgId => tenant.OrgId;

    private Guid? CurrentUserId => tenant.UserId;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceAppendOnly();
        EnforceTenancy();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnforceAppendOnly();
        EnforceTenancy();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// EF Core logs a concurrency failure only at Debug. With <c>OrgId</c> as a concurrency token, that failure means a
    /// forged or vanished tenant-owned row, so it is raised to Error with its exception (ADR 0002 section 4). Set here,
    /// not in the DI registration, so every context gets it, whatever built its options.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.ConfigureWarnings(w => w.Log((CoreEventId.OptimisticConcurrencyException, LogLevel.Error)));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Filters by convention: every tenant-owned or soft-deletable entity gets its filter by implementing the
        // interface, so a new entity can't miss it. A unit test checks the model.
        foreach (var clrType in builder.Model.GetEntityTypes().Select(t => t.ClrType).ToList())
        {
            if (typeof(ITenantOwned).IsAssignableFrom(clrType))
            {
                builder.Entity(clrType).HasQueryFilter(QueryFilterNames.Tenant, TenantFilterFor(clrType));

                // Puts "AND OrgId = <original>" in every UPDATE and DELETE. EnforceTenancy can't catch an attached
                // entity with another tenant's Id and this tenant's OrgId, because nothing was loaded to compare it
                // with; the database can. No row matches, and EF Core throws DbUpdateConcurrencyException.
                builder.Entity(clrType).Property(nameof(ITenantOwned.OrgId)).IsConcurrencyToken();
            }

            if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
            {
                builder.Entity(clrType).HasQueryFilter(QueryFilterNames.SoftDelete, SoftDeleteFilterFor(clrType));
            }
        }

        // Memberships: those of the current tenant, plus the signed-in user's own memberships in any organization
        // (needed to resolve the tenant and, later, to switch organizations). Replaces the convention filter.
        builder.Entity<Membership>().HasQueryFilter(
            QueryFilterNames.Tenant,
            m => m.OrgId == CurrentOrgId || m.UserId == CurrentUserId);

        // Organizations: the current tenant, plus any organization the signed-in user is a member of.
        builder.Entity<Organization>().HasQueryFilter(
            QueryFilterNames.Tenant,
            o => o.Id == CurrentOrgId || Memberships.Any(m => m.OrgId == o.Id && m.UserId == CurrentUserId));

        // Account events belong to a person, not a tenant: only the signed-in user's own are visible. With no user
        // (the sign-in pages), none are.
        builder.Entity<AccountSecurityEvent>().HasQueryFilter(
            QueryFilterNames.User,
            e => e.UserId == CurrentUserId);
    }

    private LambdaExpression TenantFilterFor(Type clrType)
    {
        Expression<Func<ITenantOwned, bool>> filter = e => e.OrgId == CurrentOrgId;
        return RetypeParameter(filter, clrType);
    }

    private static LambdaExpression SoftDeleteFilterFor(Type clrType)
    {
        Expression<Func<ISoftDeletable, bool>> filter = e => !e.IsDeleted;
        return RetypeParameter(filter, clrType);
    }

    // Turns "e => body" written against an interface into the same lambda over the concrete entity type.
    private static LambdaExpression RetypeParameter(LambdaExpression filter, Type clrType)
    {
        var parameter = Expression.Parameter(clrType, "e");
        var body = ReplacingExpressionVisitor.Replace(
            filter.Parameters[0],
            Expression.Convert(parameter, filter.Parameters[0].Type),
            filter.Body);
        return Expression.Lambda(body, parameter);
    }

    /// <summary>
    /// Refuses to save a change to, or a delete of, an audit row. Runs before <see cref="EnforceTenancy"/>, which
    /// would otherwise let a same-tenant delete through. EF Core's bulk update and delete methods bypass
    /// <c>SaveChanges</c>; the red-flag scan flags them for review.
    /// </summary>
    private void EnforceAppendOnly()
    {
        var changed = ChangeTracker.Entries<IAppendOnly>()
            .FirstOrDefault(e => e.State is EntityState.Modified or EntityState.Deleted);

        if (changed is not null)
        {
            throw new InvalidOperationException(
                $"{changed.Metadata.ClrType.Name} rows are append-only: they can't be {changed.State.ToString().ToLowerInvariant()}.");
        }
    }

    /// <summary>
    /// Checks every pending write against the tenant context before anything reaches the database
    /// (ADR 0002, section 4). Throws <see cref="TenantIsolationException"/> on any violation.
    /// </summary>
    private void EnforceTenancy()
    {
        var tenantEntries = ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => e.Entity is ITenantOwned or Organization)
            .ToList();

        if (tenantEntries.Count == 0)
        {
            return;
        }

        var orgId = tenant.OrgId
            ?? throw new TenantIsolationException("Tenant-owned data can't be written when no tenant is set.");

        if (tenant.IsBootstrapping
            && !tenantEntries.Exists(e => e.State == EntityState.Added && e.Entity is Organization o && o.Id == orgId))
        {
            throw new TenantIsolationException(
                "While bootstrapping, a save must add the Organization being created.");
        }

        foreach (var entry in tenantEntries)
        {
            if (entry.Entity is Organization organization)
            {
                CheckOrganization(entry, organization, orgId);
            }
            else
            {
                CheckTenantOwned(entry, orgId);
            }
        }

        foreach (var entry in tenantEntries.Where(e => e.State == EntityState.Deleted && e.Entity is ISoftDeletable))
        {
            ConvertToSoftDelete(entry, orgId);
        }
    }

    private void CheckOrganization(EntityEntry entry, Organization organization, Guid orgId)
    {
        var allowed = entry.State switch
        {
            EntityState.Added => tenant.IsBootstrapping && organization.Id == orgId,
            EntityState.Modified => organization.Id == orgId,
            _ => false, // Deleted: organizations are never deleted in v1.
        };

        if (!allowed)
        {
            throw Violation(entry, "an Organization can only be added while bootstrapping, changed by its own tenant, and never deleted");
        }
    }

    private static void CheckTenantOwned(EntityEntry entry, Guid orgId)
    {
        var property = entry.Property(nameof(ITenantOwned.OrgId));
        var current = (Guid)property.CurrentValue!;

        if (entry.State == EntityState.Added)
        {
            if (current == Guid.Empty)
            {
                property.CurrentValue = orgId;
            }
            else if (current != orgId)
            {
                throw Violation(entry, "its OrgId doesn't match the tenant");
            }

            return;
        }

        // Modified or Deleted: the row must have been loaded for this tenant, and OrgId can't be changed.
        var original = (Guid)property.OriginalValue!;
        if (original != orgId || current != orgId)
        {
            throw Violation(entry, "its OrgId doesn't match the tenant, or was changed");
        }
    }

    /// <summary>
    /// Turns the delete into an update and adds its <see cref="AuditEvent"/> to the same save, so both are written in
    /// one transaction or neither is. If the row turns out not to be this tenant's (the OrgId concurrency check in
    /// the UPDATE matches nothing), the whole save rolls back, the audit row with it.
    /// </summary>
    private void ConvertToSoftDelete(EntityEntry entry, Guid orgId)
    {
        var userId = tenant.UserId
            ?? throw Violation(entry, "a soft delete needs the signed-in user");
        var now = timeProvider.GetUtcNow();

        entry.State = EntityState.Modified;
        entry.Property(nameof(ISoftDeletable.IsDeleted)).CurrentValue = true;
        entry.Property(nameof(ISoftDeletable.DeletedAtUtc)).CurrentValue = now;
        entry.Property(nameof(ISoftDeletable.DeletedByUserId)).CurrentValue = userId;

        var entityType = entry.Metadata.ClrType;
        var key = entry.Metadata.FindPrimaryKey()!.Properties.Single();
        var entityId = (Guid)entry.Property(key.Name).CurrentValue!;
        var audit = new AuditEvent(
            userId,
            AuditActions.SoftDeleteActionFor(entityType),
            entityType.Name,
            entityId,
            now,
            requestInfo.IpAddress);

        // Added after the tenancy checks ran, so its OrgId is set here, from the tenant, as the checks would.
        Entry(audit).Property(nameof(AuditEvent.OrgId)).CurrentValue = orgId;
        Entry(audit).State = EntityState.Added;
    }

    private static TenantIsolationException Violation(EntityEntry entry, string reason) =>
        new($"Tenant isolation violation: {entry.Metadata.ClrType.Name} ({entry.State}): {reason}.");
}
