using DiligenceScope.Core.Engagements;
using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiligenceScope.Infrastructure.Persistence.Configurations;

internal sealed class EngagementConfiguration : IEntityTypeConfiguration<Engagement>
{
    public void Configure(EntityTypeBuilder<Engagement> builder)
    {
        builder.ToTable("Engagements");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.OrgId).IsRequired();
        builder.Property(e => e.ClientName).HasMaxLength(Engagement.ClientNameMaxLength).IsRequired();
        builder.Property(e => e.IsDeleted).IsRequired();
        builder.Property(e => e.DeletedAtUtc);
        builder.Property(e => e.DeletedByUserId);

        builder.HasIndex(e => e.OrgId);

        builder.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrgId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.DeletedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
