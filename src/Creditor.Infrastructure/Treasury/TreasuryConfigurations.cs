using Creditor.Domain.Identity;
using Creditor.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Creditor.Infrastructure.Treasury;

public sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> builder)
    {
        builder.ToTable("treasury_parties", table => table.HasCheckConstraint("ck_treasury_party_type", "\"Type\" IN ('person', 'company')"));
        builder.HasKey(party => party.Id); builder.Property(party => party.Id).ValueGeneratedNever();
        builder.HasAlternateKey(party => new { party.Id, party.BusinessId });
        builder.Property(party => party.Name).HasMaxLength(160).IsRequired();
        builder.Property(party => party.Type).HasMaxLength(10).IsRequired();
        builder.HasOne<Business>().WithMany().HasForeignKey(party => party.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(party => new { party.BusinessId, party.Name });
    }
}
public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("treasury_projects", table =>
        {
            table.HasCheckConstraint("ck_treasury_project_budget", "\"BudgetCents\" IS NULL OR (\"BudgetCents\" > 0 AND \"BudgetCents\" <= 999999999)");
            table.HasCheckConstraint("ck_treasury_project_currency", "\"Currency\" IN ('PEN', 'USD')");
        });
        builder.HasKey(project => project.Id); builder.Property(project => project.Id).ValueGeneratedNever();
        builder.HasAlternateKey(project => new { project.Id, project.BusinessId });
        builder.Property(project => project.Name).HasMaxLength(160).IsRequired();
        builder.Property(project => project.Currency).HasMaxLength(3).IsRequired();
        builder.HasOne<Party>().WithMany().HasForeignKey(project => new { project.OwnerId, project.BusinessId })
            .HasPrincipalKey(party => new { party.Id, party.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Party>().WithMany().HasForeignKey(project => new { project.ResponsibleId, project.BusinessId })
            .HasPrincipalKey(party => new { party.Id, party.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(project => new { project.BusinessId, project.Name });
    }
}
public sealed class CashAccountConfiguration : IEntityTypeConfiguration<CashAccount>
{
    public void Configure(EntityTypeBuilder<CashAccount> builder)
    {
        builder.ToTable("treasury_accounts", table =>
        {
            table.HasCheckConstraint("ck_treasury_account_kind", "\"Kind\" IN ('bank', 'cash')");
            table.HasCheckConstraint("ck_treasury_account_currency", "\"Currency\" IN ('PEN', 'USD')");
        });
        builder.HasKey(account => account.Id); builder.Property(account => account.Id).ValueGeneratedNever();
        builder.HasAlternateKey(account => new { account.Id, account.BusinessId });
        builder.Property(account => account.Name).HasMaxLength(160).IsRequired();
        builder.Property(account => account.Currency).HasMaxLength(3).IsRequired();
        builder.Property(account => account.Kind).HasMaxLength(10).IsRequired();
        builder.Property(account => account.Ending).HasMaxLength(4).IsRequired();
        builder.Property(account => account.Version).IsConcurrencyToken();
        builder.Ignore(account => account.BalanceCents); builder.Ignore(account => account.UnassignedBalanceCents);
        builder.HasOne<Party>().WithMany().HasForeignKey(account => new { account.HolderId, account.BusinessId })
            .HasPrincipalKey(party => new { party.Id, party.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(account => new { account.BusinessId, account.Name });
    }
}
public sealed class CashMovementConfiguration : IEntityTypeConfiguration<CashMovement>
{
    public void Configure(EntityTypeBuilder<CashMovement> builder)
    {
        builder.ToTable("treasury_movements", table =>
        {
            table.HasCheckConstraint("ck_treasury_movement_amount", "\"SignedCents\" <> 0 AND \"SignedCents\" BETWEEN -999999999 AND 999999999");
            table.HasCheckConstraint("ck_treasury_movement_date", "\"BookedOn\" BETWEEN '2000-01-01' AND '2100-12-31'");
            table.HasCheckConstraint("ck_treasury_movement_kind", "\"Kind\" IN ('income','expense','thirdParty','reimbursement','loan','opening','unclassified','collection')");
        });
        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Id).ValueGeneratedNever();
        builder.HasAlternateKey(movement => new { movement.Id, movement.BusinessId, movement.AccountId });
        builder.Property(movement => movement.Kind).HasMaxLength(20).IsRequired();
        builder.Property(movement => movement.Reference).HasMaxLength(80).IsRequired();
        builder.Property(movement => movement.NormalizedReference).HasMaxLength(80).IsRequired();
        builder.Property(movement => movement.Description).HasMaxLength(200).IsRequired();
        builder.Ignore(movement => movement.UnassignedCents);
        builder.HasOne<CashAccount>().WithMany(account => account.Movements)
            .HasForeignKey(movement => new { movement.AccountId, movement.BusinessId })
            .HasPrincipalKey(account => new { account.Id, account.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Party>().WithMany().HasForeignKey(movement => new { movement.CounterpartyId, movement.BusinessId })
            .HasPrincipalKey(party => new { party.Id, party.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(movement => new { movement.AccountId, movement.NormalizedReference }).IsUnique().HasDatabaseName("ux_treasury_movement_reference");
        builder.HasIndex(movement => new { movement.BusinessId, movement.AccountId, movement.BookedOn });
    }
}
public sealed class FundAllocationConfiguration : IEntityTypeConfiguration<FundAllocation>
{
    public void Configure(EntityTypeBuilder<FundAllocation> builder)
    {
        builder.ToTable("treasury_allocations", table => table.HasCheckConstraint("ck_treasury_allocation_amount", "\"Cents\" > 0 AND \"Cents\" <= 999999999"));
        builder.HasKey(allocation => allocation.Id);
        builder.Property(allocation => allocation.Id).ValueGeneratedNever();
        builder.HasOne<CashMovement>().WithMany(movement => movement.Allocations)
            .HasForeignKey(allocation => new { allocation.MovementId, allocation.BusinessId, allocation.AccountId })
            .HasPrincipalKey(movement => new { movement.Id, movement.BusinessId, movement.AccountId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Party>().WithMany().HasForeignKey(allocation => new { allocation.OwnerId, allocation.BusinessId })
            .HasPrincipalKey(party => new { party.Id, party.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Party>().WithMany().HasForeignKey(allocation => new { allocation.ResponsibleId, allocation.BusinessId })
            .HasPrincipalKey(party => new { party.Id, party.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Project>().WithMany().HasForeignKey(allocation => new { allocation.ProjectId, allocation.BusinessId })
            .HasPrincipalKey(project => new { project.Id, project.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(allocation => new { allocation.BusinessId, allocation.OwnerId, allocation.AccountId });
        builder.HasIndex(allocation => new { allocation.BusinessId, allocation.ProjectId });
    }
}
public sealed class CashOperationConfiguration : IEntityTypeConfiguration<CashOperation>
{
    public void Configure(EntityTypeBuilder<CashOperation> builder)
    {
        builder.ToTable("treasury_operations", table => table.HasCheckConstraint("ck_treasury_operation_kind", "\"Kind\" IN ('movement','allocate')"));
        builder.HasKey(operation => operation.Id);
        builder.Property(operation => operation.Id).ValueGeneratedNever();
        builder.Property(operation => operation.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(operation => operation.Kind).HasMaxLength(20).IsRequired();
        builder.HasOne<CashAccount>().WithMany(account => account.Operations)
            .HasForeignKey(operation => new { operation.AccountId, operation.BusinessId })
            .HasPrincipalKey(account => new { account.Id, account.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashMovement>().WithMany().HasForeignKey(operation => new { operation.MovementId, operation.BusinessId, operation.AccountId })
            .HasPrincipalKey(movement => new { movement.Id, movement.BusinessId, movement.AccountId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(operation => new { operation.BusinessId, operation.RequestId }).IsUnique().HasDatabaseName("ux_treasury_operation_request");
    }
}
