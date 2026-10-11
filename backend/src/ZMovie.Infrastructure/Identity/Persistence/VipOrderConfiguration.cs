using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ZMovie.Domain.Identity;

namespace ZMovie.Infrastructure.Identity.Persistence;

public sealed class VipOrderConfiguration : IEntityTypeConfiguration<VipOrder>
{
    public void Configure(EntityTypeBuilder<VipOrder> builder)
    {
        builder.ToTable("vip_orders", "public");

        builder.HasKey(x => x.Id).HasName("pk_vip_orders");
        builder.Property(x => x.Id)
            .HasColumnName("code")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.UserId)
            .HasConversion(id => id.Value, value => new UserId(value))
            .HasColumnName("user_id")
            .IsRequired();

        builder.Property(x => x.PlanCode)
            .HasColumnName("plan_code")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.AmountVnd)
            .HasColumnName("amount_vnd")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();
    }
}
