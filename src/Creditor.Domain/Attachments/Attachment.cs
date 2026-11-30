namespace Creditor.Domain.Attachments;

/// <summary>Private document metadata; the server-generated storage name is never an API resource.</summary>
public sealed class Attachment
{
    private Attachment() { }

    public Attachment(Guid businessId, Guid purchaseId, Guid? paymentId, string fileName,
        string contentType, long length, string storedName, DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        BusinessId = businessId;
        PurchaseId = purchaseId;
        PaymentId = paymentId;
        FileName = fileName;
        ContentType = contentType;
        Length = length;
        StoredName = storedName;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid PurchaseId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long Length { get; private set; }
    public string StoredName { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
}
