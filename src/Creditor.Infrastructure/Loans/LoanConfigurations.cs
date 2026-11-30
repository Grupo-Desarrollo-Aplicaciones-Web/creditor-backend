using Creditor.Domain.Identity;
using Creditor.Domain.Loans;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Creditor.Infrastructure.Loans;

public sealed class LoanConfiguration : IEntityTypeConfiguration<Loan>
{
    public void Configure(EntityTypeBuilder<Loan> builder)
    {
        builder.ToTable("loans", table =>
        {
            table.HasCheckConstraint("ck_loans_principal", "\"PrincipalCents\" BETWEEN 1 AND 999999999");
            table.HasCheckConstraint("ck_loans_currency", "\"Currency\" IN ('PEN','USD')");
            table.HasCheckConstraint("ck_loans_rate", "\"AnnualRateBasisPoints\" BETWEEN 0 AND 10000");
        });
        builder.HasKey(loan => loan.Id);
        builder.Property(loan => loan.Id).ValueGeneratedNever();
        builder.HasAlternateKey(loan => new { loan.Id, loan.BusinessId });
        builder.HasIndex(loan => new { loan.BusinessId, loan.CreatedAt });
        builder.Property(loan => loan.Name).HasMaxLength(120).IsRequired();
        builder.Property(loan => loan.Currency).HasMaxLength(3).IsRequired();
        builder.HasOne<Business>().WithMany().HasForeignKey(loan => loan.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(loan => loan.Installments).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class LoanInstallmentConfiguration : IEntityTypeConfiguration<LoanInstallment>
{
    public void Configure(EntityTypeBuilder<LoanInstallment> builder)
    {
        builder.ToTable("loan_installments", table =>
        {
            table.HasCheckConstraint("ck_loan_installments_number", "\"Number\" BETWEEN 1 AND 60");
            table.HasCheckConstraint("ck_loan_installments_amount", "\"AmountCents\" BETWEEN 1 AND 999999999");
        });
        builder.HasKey(item => new { item.LoanId, item.Number });
        builder.HasOne<Loan>().WithMany(loan => loan.Installments)
            .HasForeignKey(item => new { item.LoanId, item.BusinessId })
            .HasPrincipalKey(loan => new { loan.Id, loan.BusinessId }).OnDelete(DeleteBehavior.Cascade);
    }
}
