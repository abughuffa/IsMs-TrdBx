using CleanArchitecture.Blazor.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CleanArchitecture.Blazor.Infrastructure.Persistence.Configurations;

#nullable disable

public class WialonAccessPresetConfiguration : IEntityTypeConfiguration<WialonAccessPreset>
{
    public void Configure(EntityTypeBuilder<WialonAccessPreset> builder)
    {
        builder.ToTable("WialonAccessPresets");
        builder.Ignore(e => e.DomainEvents);
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Name).IsRequired().HasMaxLength(100);
        builder.Property(e => e.ItemKind).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(500);

        builder.HasIndex(e => new { e.ItemKind, e.Name }).IsUnique();
    }
}

public class WialonAccessRuleConfiguration : IEntityTypeConfiguration<WialonAccessRule>
{
    public void Configure(EntityTypeBuilder<WialonAccessRule> builder)
    {
        builder.ToTable("WialonAccessRules");
        builder.Ignore(e => e.DomainEvents);
        builder.HasKey(e => e.Id);

        builder.Property(e => e.BillingPlan).IsRequired();
        builder.Property(e => e.Holder).IsRequired();
        builder.Property(e => e.Target).IsRequired();

        builder.HasOne(e => e.Preset)
            .WithMany()
            .HasForeignKey(e => e.PresetId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(e => new { e.BillingPlan, e.Holder, e.Target }).IsUnique();
    }
}
