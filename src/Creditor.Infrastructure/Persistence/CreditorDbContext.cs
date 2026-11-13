using Creditor.Domain.Identity;
using Creditor.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Creditor.Infrastructure.Persistence;

/// <summary>Relational unit of work for identity and business aggregates.</summary>
public sealed partial class CreditorDbContext(DbContextOptions<CreditorDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Business> Businesses => Set<Business>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<Business>(entity =>
        {
            entity.ToTable("businesses");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
        });
        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(254);
            entity.HasIndex(x => x.NormalizedEmail).IsUnique();
            entity.HasOne(x => x.Business).WithMany().HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.ApplyConfigurationsFromAssembly(typeof(CreditorDbContext).Assembly);
        if (Database.IsMySql())
        {
            // References are uppercased by the domain; binary comparison preserves accents
            // consistently with PostgreSQL while still deduplicating case and whitespace.
            builder.Entity<Creditor.Domain.AccountsPayable.Purchase>()
                .Property(item => item.NormalizedReference).UseCollation("utf8mb4_bin");
            builder.Entity<Creditor.Domain.Treasury.CashMovement>()
                .Property(item => item.NormalizedReference).UseCollation("utf8mb4_bin");
            // MySQL does not support filtered indexes. A generated nullable key limits receipts
            // without preventing a separate voucher for every payment.
            var attachment = builder.Entity<Creditor.Domain.Attachments.Attachment>();
            attachment.HasIndex(item => new { item.BusinessId, item.PurchaseId })
                .IsUnique(false).HasFilter(null).HasDatabaseName("ix_attachments_purchase");
            attachment.HasIndex(item => item.PaymentId).HasFilter(null);
            attachment.Property<Guid?>("ReceiptPurchaseId")
                .HasComputedColumnSql("CASE WHEN `PaymentId` IS NULL THEN `PurchaseId` ELSE NULL END", stored: true);
            attachment.HasIndex("BusinessId", "ReceiptPurchaseId")
                .IsUnique().HasDatabaseName("ux_attachments_purchase_receipt");
            foreach (var entity in builder.Model.GetEntityTypes())
            {
                foreach (var check in entity.GetCheckConstraints().ToArray())
                {
                    var name = check.ModelName;
                    var sql = check.Sql.Replace('"', '`').Replace("CAST(`Amount` AS NUMERIC)", "`Amount`");
                    entity.RemoveCheckConstraint(name);
                    entity.AddCheckConstraint(name, sql);
                }
                foreach (var property in entity.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset))
                        property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTime>(
                            value => value.UtcDateTime, value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))));
                    else if (property.ClrType == typeof(DateTimeOffset?))
                        property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset?, DateTime?>(
                            value => value.HasValue ? value.Value.UtcDateTime : null,
                            value => value.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)) : null));
                }
            }
        }
        if (Database.IsSqlite())
        {
            foreach (var property in builder.Model.GetEntityTypes().SelectMany(x => x.GetProperties()))
            {
                if (property.ClrType == typeof(DateTimeOffset))
                    property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, long>(
                        value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero)));
            }
        }
    }
}
