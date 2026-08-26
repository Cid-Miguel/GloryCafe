using GloryCafe.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GloryCafe.Infrastructure.Persistence.Configurations;

public class ShopSettingsConfiguration : IEntityTypeConfiguration<ShopSettings>
{
    /// <summary>
    /// The id of the only row this table is meant to hold. Named here so
    /// the reader, the writer and the migration all agree on it.
    /// </summary>
    public const int SingletonId = 1;

    public void Configure(EntityTypeBuilder<ShopSettings> builder)
    {
        builder.ToTable("shop_settings");

        builder.HasKey(s => s.Id);

        // Not generated: this table holds exactly one row, and letting the
        // database hand out identities would make a second one possible by
        // accident. The check constraint below makes it impossible.
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.OrdersPaused)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(s => s.PausedReason)
            .HasMaxLength(200);

        builder.Property(s => s.CreatedAt)
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.ToTable(t => t.HasCheckConstraint(
            "CK_shop_settings_singleton",
            $"\"Id\" = {SingletonId}"));
    }
}
