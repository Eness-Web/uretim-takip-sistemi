using Mes.Domain.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mes.Infrastructure.Persistence.Configurations;

internal class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.Property(a => a.UserName).HasMaxLength(256).IsRequired();
        b.Property(a => a.EntityType).HasMaxLength(100).IsRequired();
        b.Property(a => a.EntityId).HasMaxLength(100).IsRequired();
        b.Property(a => a.Details).HasColumnType("json");

        // Enum'u sayı (0,1,2) yerine metin ("Deactivated") olarak sakla:
        // veritabanına bakınca okunur, enum'a araya değer eklemek eski kayıtları bozmaz.
        b.Property(a => a.Action).HasConversion<string>().HasMaxLength(50);

        // Log ekranı en çok "tarihe göre" ve "şu kayda ne oldu" diye sorgulanacak.
        b.HasIndex(a => a.OccurredAtUtc);
        b.HasIndex(a => new { a.EntityType, a.EntityId });

        // UserId'ye bilerek foreign key koymuyoruz: log, kullanıcı tablosundan bağımsız
        // ve asla değişmeyen bir geçmiş kaydıdır.
    }
}
