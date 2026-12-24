using DiligenceScope.Core.Auditing;
using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiligenceScope.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.OrgId).IsRequired();
        builder.Property(e => e.UserId).IsRequired();
        builder.Property(e => e.Action).HasMaxLength(AuditActions.MaxLength).IsRequired();
        builder.Property(e => e.EntityType).HasMaxLength(AuditEvent.EntityTypeMaxLength).IsRequired();
        builder.Property(e => e.EntityId).IsRequired();
        builder.Property(e => e.TimestampUtc).IsRequired();
        builder.Property(e => e.IpAddress).HasMaxLength(AuditEvent.IpAddressMaxLength);

        // An organization's events, newest first (the future audit viewer and the tenant filter).
        builder.HasIndex(e => new { e.OrgId, e.TimestampUtc });

        // EntityId has no foreign key: it points at different tables depending on EntityType.
        builder.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrgId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
