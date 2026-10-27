using Creditor.Domain.AccountsPayable;
using Creditor.Domain.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Creditor.Infrastructure.Attachments;

public sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("attachments", table =>
        {
            table.HasCheckConstraint("ck_attachments_length", "\"Length\" > 0 AND \"Length\" <= 2097152");
            table.HasCheckConstraint("ck_attachments_type", "\"ContentType\" IN ('application/pdf', 'image/png', 'image/jpeg')");
        });
        builder.HasKey(attachment => attachment.Id);
        builder.Property(attachment => attachment.FileName).HasMaxLength(160).IsRequired();
        builder.Property(attachment => attachment.ContentType).HasMaxLength(40).IsRequired();
        builder.Property(attachment => attachment.StoredName).HasMaxLength(37).IsRequired();
        builder.HasOne<Purchase>().WithMany()
            .HasForeignKey(attachment => new { attachment.PurchaseId, attachment.BusinessId })
            .HasPrincipalKey(purchase => new { purchase.Id, purchase.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        // HasPrincipalKey also creates the alternate key on Payment, so the database rejects
        // a voucher associated with a different purchase or business without changing its entity.
        builder.HasOne<Payment>().WithMany()
            .HasForeignKey(attachment => new { attachment.PaymentId, attachment.PurchaseId, attachment.BusinessId })
            .HasPrincipalKey(payment => new { payment.Id, payment.PurchaseId, payment.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(attachment => new { attachment.BusinessId, attachment.PurchaseId })
            .IsUnique().HasFilter("\"PaymentId\" IS NULL").HasDatabaseName("ux_attachments_purchase_receipt");
        builder.HasIndex(attachment => attachment.PaymentId)
            .IsUnique().HasFilter("\"PaymentId\" IS NOT NULL").HasDatabaseName("ux_attachments_payment_voucher");
        builder.HasIndex(attachment => attachment.StoredName).IsUnique();
    }
}
