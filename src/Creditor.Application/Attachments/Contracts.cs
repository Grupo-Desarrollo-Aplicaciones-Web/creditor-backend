namespace Creditor.Application.Attachments;

/// <summary>The caller owns the content stream and disposes it after the upload completes.</summary>
public sealed record AttachmentUpload(Stream Content, string FileName, string ContentType, long Length);

public sealed record AttachmentResource(Guid Id, Guid PurchaseId, Guid? PaymentId, string FileName,
    string ContentType, long Length, DateTimeOffset CreatedAt, string DownloadUrl);

public sealed record AttachmentDownload(byte[] Content, string ContentType, string FileName);

/// <summary>Stores and downloads documents after validating ownership and file contents.</summary>
public interface IAttachmentService
{
    Task<AttachmentResource> StoreReceiptAsync(Guid purchaseId, AttachmentUpload upload, CancellationToken ct);
    Task<AttachmentResource> StoreVoucherAsync(Guid purchaseId, Guid paymentId, AttachmentUpload upload, CancellationToken ct);
    Task<AttachmentDownload> GetReceiptAsync(Guid purchaseId, CancellationToken ct);
    Task<AttachmentDownload> GetVoucherAsync(Guid purchaseId, Guid paymentId, CancellationToken ct);
}
