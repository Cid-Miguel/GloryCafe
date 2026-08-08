using GloryCafe.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GloryCafe.Infrastructure.Persistence.Configurations;

public class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_keys");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Key)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(r => r.Endpoint)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(r => r.RequestHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(r => r.CreatedAt)
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // The uniqueness of (endpoint, key) is what makes the reservation
        // race-safe: two concurrent requests with the same key can both
        // miss the lookup, but only one INSERT survives this index.
        builder.HasIndex(r => new { r.Endpoint, r.Key })
            .IsUnique();

        // Lets an eventual cleanup job prune old rows cheaply.
        builder.HasIndex(r => r.CreatedAt);
    }
}
