using Mes.Domain.Authorization;
using Mes.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mes.Infrastructure.Persistence.Configurations;

internal class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> b)
    {
        b.ToTable("Permissions");
        b.Property(p => p.Key).HasMaxLength(100).IsRequired();
        b.Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Property(p => p.Description).HasMaxLength(250);
        b.Property(p => p.Group).HasMaxLength(50).IsRequired();

        // Aynı anahtar iki kez eklenemesin: veritabanı seviyesinde garanti.
        b.HasIndex(p => p.Key).IsUnique();
    }
}

internal class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> b)
    {
        b.ToTable("RolePermissions");

        // Birleşik anahtar: aynı rol-yetki çifti bir kez olabilir.
        b.HasKey(rp => new { rp.RoleId, rp.PermissionId });

        b.HasOne(rp => rp.Permission)
            .WithMany(p => p.RolePermissions)
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        // Domain'deki RolePermission, AppRole'ü tanımıyor (Identity'ye bağımlı olmasın diye).
        // İlişkiyi burada, Infrastructure'da kuruyoruz: navigation yok ama foreign key var.
        b.HasOne<AppRole>()
            .WithMany()
            .HasForeignKey(rp => rp.RoleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal class UserAccessGrantConfiguration : IEntityTypeConfiguration<UserAccessGrant>
{
    public void Configure(EntityTypeBuilder<UserAccessGrant> b)
    {
        b.ToTable("UserAccessGrants");
        b.Ignore(g => g.IsPlantWide);
        b.HasIndex(g => g.UserId);

        // Kullanıcı silinmez (pasife alınır); hat/makine de silinmez. Restrict: yanlışlıkla toplu silinme olmasın.
        b.HasOne<AppUser>().WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Production.ProductionLine>().WithMany().HasForeignKey(g => g.LineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Production.Machine>().WithMany().HasForeignKey(g => g.MachineId).OnDelete(DeleteBehavior.Restrict);
    }
}
