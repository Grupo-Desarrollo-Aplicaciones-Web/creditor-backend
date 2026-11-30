using System.ComponentModel.DataAnnotations;

namespace Creditor.Infrastructure.Attachments;

/// <summary>Private storage directory, resolved relative to the application's content root.</summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    [Required]
    public string RootPath { get; set; } = "artifacts/uploads";
}
