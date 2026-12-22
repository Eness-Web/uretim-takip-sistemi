using Mes.Domain.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mes.Infrastructure.Persistence.Configurations;

// Ana veriler (hat, makine, ürün...) silinmez, pasife alınır; bu yüzden kayıtlara giden
// foreign key'lerde Restrict kullanıyoruz: geçmiş üretim kaydı olan bir ürün yanlışlıkla silinemez.

internal class ProductionLineConfiguration : IEntityTypeConfiguration<ProductionLine>
{
    public void Configure(EntityTypeBuilder<ProductionLine> b)
    {
        b.ToTable("ProductionLines"); // "Lines" MySQL'de ayrılmış kelime; elle sorguda sorun çıkarmasın
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Color).HasMaxLength(7).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal class MachineConfiguration : IEntityTypeConfiguration<Machine>
{
    public void Configure(EntityTypeBuilder<Machine> b)
    {
        b.ToTable("Machines");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.HasOne(x => x.Line).WithMany(l => l.Machines).HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products");
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> b)
    {
        b.ToTable("Shifts");
        b.Property(x => x.Name).HasMaxLength(50).IsRequired();
    }
}

internal class DowntimeReasonConfiguration : IEntityTypeConfiguration<DowntimeReason>
{
    public void Configure(EntityTypeBuilder<DowntimeReason> b)
    {
        b.ToTable("DowntimeReasons");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
    }
}

internal class PersonnelConfiguration : IEntityTypeConfiguration<Personnel>
{
    public void Configure(EntityTypeBuilder<Personnel> b)
    {
        b.ToTable("Personnel");
        b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.FullName).IsUnique();
    }
}

internal class ProductionRecordConfiguration : IEntityTypeConfiguration<ProductionRecord>
{
    public void Configure(EntityTypeBuilder<ProductionRecord> b)
    {
        b.ToTable("ProductionRecords");
        b.Property(x => x.OperatorName).HasMaxLength(256).IsRequired();
        b.HasOne<Personnel>().WithMany().HasForeignKey(x => x.PersonnelId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
        b.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Machine).WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);

        // Panolar hep "hat + gün" ya da "makine + gün" ile sorgular.
        b.HasIndex(x => new { x.LineId, x.ProductionDate });
        b.HasIndex(x => new { x.MachineId, x.ProductionDate });
    }
}

internal class MachineCapacityConfiguration : IEntityTypeConfiguration<MachineCapacity>
{
    public void Configure(EntityTypeBuilder<MachineCapacity> b)
    {
        b.ToTable("MachineCapacities");
        b.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
        b.HasIndex(x => new { x.MachineId, x.ProductId }).IsUnique();
        b.HasOne(x => x.Machine).WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class MachineStartConfiguration : IEntityTypeConfiguration<MachineStart>
{
    public void Configure(EntityTypeBuilder<MachineStart> b)
    {
        b.ToTable("MachineStarts");
        b.Property(x => x.OperatorName).HasMaxLength(256).IsRequired();
        b.HasOne<Personnel>().WithMany().HasForeignKey(x => x.PersonnelId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne(x => x.Machine).WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.MachineId, x.ProductionDate, x.ShiftId });
    }
}

internal class TankConfiguration : IEntityTypeConfiguration<Tank>
{
    public void Configure(EntityTypeBuilder<Tank> b)
    {
        b.ToTable("Tanks");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Gas).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PressureBar).HasPrecision(6, 2);
        b.Property(x => x.UpdatedByName).HasMaxLength(256);
        b.Ignore(x => x.FillRatio);
    }
}

internal class ProductionPlanItemConfiguration : IEntityTypeConfiguration<ProductionPlanItem>
{
    public void Configure(EntityTypeBuilder<ProductionPlanItem> b)
    {
        b.ToTable("ProductionPlanItems");
        b.Property(x => x.ProductName).HasMaxLength(100).IsRequired();
        b.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LineId, x.WeekNumber });
    }
}

internal class DowntimeRecordConfiguration : IEntityTypeConfiguration<DowntimeRecord>
{
    public void Configure(EntityTypeBuilder<DowntimeRecord> b)
    {
        b.ToTable("DowntimeRecords");
        b.Property(x => x.OperatorName).HasMaxLength(256).IsRequired();
        b.HasOne<Personnel>().WithMany().HasForeignKey(x => x.PersonnelId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.Cause).HasMaxLength(500);
        b.Property(x => x.Resolution).HasMaxLength(500);
        b.Property(x => x.EndedByName).HasMaxLength(100);
        b.HasOne(x => x.Machine).WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Reason).WithMany().HasForeignKey(x => x.ReasonId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.MachineId, x.ProductionDate });
        b.HasIndex(x => x.EndedAtUtc); // açık duruşları hızlı bulmak için
    }
}

internal class MonthlyTargetConfiguration : IEntityTypeConfiguration<MonthlyTarget>
{
    public void Configure(EntityTypeBuilder<MonthlyTarget> b)
    {
        b.ToTable("MonthlyTargets");
        b.HasIndex(x => new { x.LineId, x.Year, x.Month }).IsUnique();
        b.HasOne<ProductionLine>().WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class ReportRecipientConfiguration : IEntityTypeConfiguration<ReportRecipient>
{
    public void Configure(EntityTypeBuilder<ReportRecipient> b)
    {
        b.ToTable("ReportRecipients");
        b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        b.Property(x => x.Email).HasMaxLength(256).IsRequired();
        b.Property(x => x.Title).HasMaxLength(100);
        b.HasIndex(x => x.Email).IsUnique();
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class ReportRecipientLineConfiguration : IEntityTypeConfiguration<ReportRecipientLine>
{
    public void Configure(EntityTypeBuilder<ReportRecipientLine> b)
    {
        b.ToTable("ReportRecipientLines");
        b.HasKey(x => new { x.RecipientId, x.LineId });
        b.HasOne<ProductionLine>().WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class ReportDispatchConfiguration : IEntityTypeConfiguration<ReportDispatch>
{
    public void Configure(EntityTypeBuilder<ReportDispatch> b)
    {
        b.ToTable("ReportDispatches");
        b.Property(x => x.PeriodType).HasConversion<string>().HasMaxLength(20);

        // Otomatik gönderim aynı dönemi iki kez göndermesin: veritabanı garantisi (bkz. AutoKey).
        b.Property(x => x.AutoKey).HasMaxLength(40);
        b.HasIndex(x => x.AutoKey).IsUnique();
    }
}
