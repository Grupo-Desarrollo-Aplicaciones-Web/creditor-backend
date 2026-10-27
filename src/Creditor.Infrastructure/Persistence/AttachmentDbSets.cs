using Creditor.Domain.Attachments;
using Microsoft.EntityFrameworkCore;

namespace Creditor.Infrastructure.Persistence;

public sealed partial class CreditorDbContext
{
    public DbSet<Attachment> Attachments => Set<Attachment>();
}
