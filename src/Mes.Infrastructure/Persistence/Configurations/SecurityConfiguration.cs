using Mes.Domain.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mes.Infrastructure.Persistence.Configurations;

// IPv6 metin hâli en fazla 45 karakter.
internal class LoginAttemptConfiguration : IEntityTypeConfiguration<LoginAttempt>
{
    public void Configure(EntityTypeBuilder<LoginAttempt> b)
    {
        b.ToTable("LoginAttempts");
        b.Property(x => x.Email).HasMaxLength(256).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(45).IsRequired();
        b.Property(x => x.FailureReason).HasConversion<string>().HasMaxLength(30);
        b.HasIndex(x => new { x.IpAddress, x.AttemptedAtUtc }); // IP eşiği sorgusu
        b.HasIndex(x => x.AttemptedAtUtc);                      // son girişler listesi
    }
}

internal class BlockedIpAddressConfiguration : IEntityTypeConfiguration<BlockedIpAddress>
{
    public void Configure(EntityTypeBuilder<BlockedIpAddress> b)
    {
        b.ToTable("BlockedIpAddresses");
        b.Property(x => x.IpAddress).HasMaxLength(45).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(200).IsRequired();
        b.Property(x => x.BlockedBy).HasMaxLength(256).IsRequired();
        b.Property(x => x.UnblockedBy).HasMaxLength(256);
        b.Ignore(x => x.IsPermanent);
        b.HasIndex(x => new { x.IpAddress, x.UnblockedAtUtc });
    }
}

internal class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> b)
    {
        b.ToTable("UserSessions");
        b.Property(x => x.Id).ValueGeneratedNever(); // Id'yi kod üretir (tahmin edilemez Guid)
        b.Property(x => x.IpAddress).HasMaxLength(45).IsRequired();
        b.Property(x => x.UserAgent).HasMaxLength(256);
        b.Property(x => x.EndReason).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.EndedBy).HasMaxLength(256);
        b.HasOne<Identity.AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.UserId, x.EndedAtUtc });
        b.HasIndex(x => x.EndedAtUtc); // aktif oturumlar listesi
    }
}

internal class SecurityEventConfiguration : IEntityTypeConfiguration<SecurityEvent>
{
    public void Configure(EntityTypeBuilder<SecurityEvent> b)
    {
        b.ToTable("SecurityEvents");
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(40);
        b.Property(x => x.IpAddress).HasMaxLength(45);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Details).HasMaxLength(500);
        b.HasIndex(x => x.OccurredAtUtc);
    }
}
