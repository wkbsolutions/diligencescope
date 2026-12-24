using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiligenceScope.Infrastructure.Persistence.Configurations;

internal sealed class AccountSecurityEventConfiguration : IEntityTypeConfiguration<AccountSecurityEvent>
{
    public void Configure(EntityTypeBuilder<AccountSecurityEvent> builder)
    {
        builder.ToTable("AccountSecurityEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.UserId).IsRequired();
        builder.Property(e => e.Action).HasMaxLength(AuditActions.MaxLength).IsRequired();
        builder.Property(e => e.TimestampUtc).IsRequired();
        builder.Property(e => e.IpAddress).HasMaxLength(AccountSecurityEvent.IpAddressMaxLength);

        // A user's events, newest first (the user filter). The 12-month purge adds its own index on time when it
        // comes.
        builder.HasIndex(e => new { e.UserId, e.TimestampUtc });

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
