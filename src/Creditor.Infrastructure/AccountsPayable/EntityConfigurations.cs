using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Creditor.Infrastructure.AccountsPayable;

public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers");
        builder.HasKey(supplier => supplier.Id);
        builder.HasAlternateKey(supplier => new { supplier.Id, supplier.BusinessId });
        builder.Property(supplier => supplier.Name).HasMaxLength(160).IsRequired();
        builder.Property(supplier => supplier.Email).HasMaxLength(254);
        builder.Property(supplier => supplier.TaxId).HasMaxLength(32);
        builder.Property(supplier => supplier.Phone).HasMaxLength(30);
        builder.HasOne<Business>().WithMany().HasForeignKey(supplier => supplier.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(supplier => new { supplier.BusinessId, supplier.Name });
    }
}

public sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.ToTable("purchases", table =>
        {
            table.HasCheckConstraint("ck_purchases_amount", "CAST(\"Amount\" AS NUMERIC) > 0 AND CAST(\"Amount\" AS NUMERIC) <= 9999999.99");
            table.HasCheckConstraint("ck_purchases_currency", "\"Currency\" IN ('PEN', 'USD')");
            table.HasCheckConstraint("ck_purchases_date_bounds", "\"PurchasedOn\" >= '2000-01-01' AND \"DueOn\" <= '2100-12-31'");
            table.HasCheckConstraint("ck_purchases_dates", "\"DueOn\" >= \"PurchasedOn\"");
        });
        builder.HasKey(purchase => purchase.Id);
        builder.HasAlternateKey(purchase => new { purchase.Id, purchase.BusinessId });
        builder.Property(purchase => purchase.Reference).HasMaxLength(80).IsRequired();
        builder.Property(purchase => purchase.NormalizedReference).HasMaxLength(80).IsRequired();
        builder.Property(purchase => purchase.Description).HasMaxLength(200).IsRequired();
        builder.Property(purchase => purchase.Currency).HasMaxLength(3).IsRequired();
        builder.Property(purchase => purchase.Amount).HasPrecision(14, 2);
        builder.Property(purchase => purchase.Version).IsConcurrencyToken();
        builder.Navigation(purchase => purchase.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(purchase => purchase.PaidAmount);
        builder.Ignore(purchase => purchase.Balance);
        builder.HasOne<Supplier>().WithMany()
            .HasForeignKey(purchase => new { purchase.SupplierId, purchase.BusinessId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Business>().WithMany().HasForeignKey(purchase => purchase.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(purchase => new { purchase.SupplierId, purchase.NormalizedReference }).IsUnique()
            .HasDatabaseName("ux_purchases_supplier_reference");
        builder.HasIndex(purchase => new { purchase.BusinessId, purchase.DueOn });
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", table =>
        {
            table.HasCheckConstraint("ck_payments_amount", "CAST(\"Amount\" AS NUMERIC) > 0 AND CAST(\"Amount\" AS NUMERIC) <= 9999999.99");
            table.HasCheckConstraint("ck_payments_currency", "\"Currency\" IN ('PEN', 'USD')");
        });
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Amount).HasPrecision(14, 2);
        builder.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
        builder.Property(payment => payment.Note).HasMaxLength(200);
        builder.HasOne<Purchase>().WithMany(purchase => purchase.Payments)
            .HasForeignKey(payment => new { payment.PurchaseId, payment.BusinessId })
            .HasPrincipalKey(purchase => new { purchase.Id, purchase.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(payment => new { payment.BusinessId, payment.PurchaseId, payment.PaidOn });
    }
}
