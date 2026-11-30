using System.Globalization;
using Creditor.Application.Attachments;
using Creditor.Application.Common;
using Creditor.Domain.Attachments;
using Creditor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Creditor.Infrastructure.Attachments;

/// <summary>Stores small private documents outside the web root and guards every access by business.</summary>
public sealed class AttachmentService(CreditorDbContext db, ICurrentUser currentUser, IClock clock,
    IOptions<StorageOptions> options, IHostEnvironment environment, ILogger<AttachmentService> logger)
    : IAttachmentService
{
    public const int MaximumLength = 2 * 1024 * 1024;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    public Task<AttachmentResource> StoreReceiptAsync(Guid purchaseId, AttachmentUpload upload, CancellationToken ct)
        => StoreAsync(purchaseId, null, upload, ct);

    public Task<AttachmentResource> StoreVoucherAsync(Guid purchaseId, Guid paymentId, AttachmentUpload upload, CancellationToken ct)
        => StoreAsync(purchaseId, paymentId, upload, ct);

    public Task<AttachmentDownload> GetReceiptAsync(Guid purchaseId, CancellationToken ct)
        => DownloadAsync(purchaseId, null, ct);

    public Task<AttachmentDownload> GetVoucherAsync(Guid purchaseId, Guid paymentId, CancellationToken ct)
        => DownloadAsync(purchaseId, paymentId, ct);

    private async Task<AttachmentResource> StoreAsync(Guid purchaseId, Guid? paymentId, AttachmentUpload upload, CancellationToken ct)
    {
        await EnsureOwnershipAsync(purchaseId, paymentId, ct);
        if (await Scoped(purchaseId, paymentId).AnyAsync(ct)) throw new ApiException("attachment_already_exists", 409);
        if (upload.Length > MaximumLength) throw new ApiException("attachment_too_large", 413);
        var bytes = await ReadLimitedAsync(upload.Content, ct);
        var contentType = (upload.ContentType ?? string.Empty).Trim().ToLowerInvariant();
        var extension = ValidateContent(bytes, contentType);
        var fileName = SafeFileName(upload.FileName, extension);
        var storedName = Guid.NewGuid().ToString("N") + ".blob";
        var root = StorageRoot();
        var finalPath = Path.Combine(root, storedName);
        var temporaryPath = finalPath + ".tmp";
        var saved = false;
        var moved = false;
        try
        {
            Directory.CreateDirectory(root);
            await using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                             FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await file.WriteAsync(bytes, ct);
                await file.FlushAsync(ct);
            }
            File.Move(temporaryPath, finalPath, overwrite: false);
            moved = true;
            var attachment = new Attachment(currentUser.BusinessId, purchaseId, paymentId, fileName,
                contentType, bytes.Length, storedName, clock.UtcNow);
            db.Attachments.Add(attachment);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException exception) when (IsDuplicateAttachment(exception))
            { throw new ApiException("attachment_already_exists", 409); }
            catch (DbUpdateException exception) when (MySqlErrors.IsContention(exception.InnerException) || exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 })
            { throw new ApiException("concurrent_update", 409); }
            saved = true;
            return ToResource(attachment);
        }
        catch (IOException) { throw new ApiException("attachment_storage_unavailable", 503); }
        catch (UnauthorizedAccessException) { throw new ApiException("attachment_storage_unavailable", 503); }
        finally
        {
            if (!saved)
            {
                DeleteUnreferenced(temporaryPath);
                if (moved) DeleteUnreferenced(finalPath);
            }
        }
    }

    private async Task<AttachmentDownload> DownloadAsync(Guid purchaseId, Guid? paymentId, CancellationToken ct)
    {
        await EnsureOwnershipAsync(purchaseId, paymentId, ct);
        var attachment = await Scoped(purchaseId, paymentId).SingleOrDefaultAsync(ct)
            ?? throw new ApiException("resource_not_found", 404);
        // Guard even persisted values before resolving a disk path; clients never choose the blob name.
        if (attachment.StoredName.Length != 37 || !attachment.StoredName.EndsWith(".blob", StringComparison.Ordinal)
            || !Guid.TryParseExact(attachment.StoredName[..32], "N", out _)
            || attachment.Length is <= 0 or > MaximumLength)
            throw new ApiException("attachment_storage_unavailable", 503);
        var path = Path.Combine(StorageRoot(), attachment.StoredName);
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length != attachment.Length) throw new ApiException("attachment_storage_unavailable", 503);
            var content = await ReadLimitedAsync(file, ct);
            return new(content, attachment.ContentType, attachment.FileName);
        }
        catch (IOException) { throw new ApiException("attachment_storage_unavailable", 503); }
        catch (UnauthorizedAccessException) { throw new ApiException("attachment_storage_unavailable", 503); }
    }

    private IQueryable<Attachment> Scoped(Guid purchaseId, Guid? paymentId)
        => db.Attachments.AsNoTracking().Where(attachment => attachment.BusinessId == currentUser.BusinessId
            && attachment.PurchaseId == purchaseId && attachment.PaymentId == paymentId);

    private async Task EnsureOwnershipAsync(Guid purchaseId, Guid? paymentId, CancellationToken ct)
    {
        if (!await db.Purchases.AnyAsync(purchase => purchase.Id == purchaseId && purchase.BusinessId == currentUser.BusinessId, ct))
            throw new ApiException("resource_not_found", 404);
        if (paymentId.HasValue && !await db.Payments.AnyAsync(payment => payment.Id == paymentId.Value
                && payment.PurchaseId == purchaseId && payment.BusinessId == currentUser.BusinessId, ct))
            throw new ApiException("resource_not_found", 404);
    }

    private string StorageRoot()
    {
        var root = Path.GetFullPath(options.Value.RootPath, environment.ContentRootPath);
        var webRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "wwwroot"));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (root.Equals(webRoot, comparison) || root.StartsWith(webRoot + Path.DirectorySeparatorChar, comparison))
            throw new ApiException("attachment_storage_unavailable", 503);
        return root;
    }

    private static async Task<byte[]> ReadLimitedAsync(Stream source, CancellationToken ct)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) != 0)
        {
            if (output.Length + read > MaximumLength) throw new ApiException("attachment_too_large", 413);
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        if (output.Length == 0) throw new ApiException("unsupported_attachment", 422);
        return output.ToArray();
    }

    private static string ValidateContent(byte[] bytes, string contentType)
    {
        if (contentType == "application/pdf" && bytes.AsSpan().StartsWith("%PDF-"u8)) return ".pdf";
        if (contentType == "image/png" && bytes.AsSpan().StartsWith(PngSignature)) return ".png";
        if (contentType == "image/jpeg" && bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255) return ".jpg";
        throw new ApiException("unsupported_attachment", 422);
    }

    private static string SafeFileName(string? supplied, string extension)
    {
        var leaf = (supplied ?? string.Empty).Replace('\\', '/').Split('/')[^1];
        leaf = string.Concat(leaf.Where(character => !char.IsControl(character)
            && CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.Format
            && !"<>:\"/\\|?*".Contains(character)));
        var declaredExtension = Path.GetExtension(leaf).ToLowerInvariant();
        if (declaredExtension != extension && !(extension == ".jpg" && declaredExtension == ".jpeg"))
            throw new ApiException("unsupported_attachment", 422);
        var basename = Path.GetFileNameWithoutExtension(leaf).Trim(' ', '.');
        if (basename.Length == 0) basename = "document";
        if (basename.Length > 140) basename = basename[..140];
        return basename + extension;
    }

    private static bool IsDuplicateAttachment(DbUpdateException exception) => exception.InnerException switch
    {
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
            => postgres.ConstraintName is "ux_attachments_purchase_receipt" or "ux_attachments_payment_voucher",
        SqliteException { SqliteExtendedErrorCode: 2067 } sqlite
            => sqlite.Message.Contains("attachments.", StringComparison.Ordinal),
        _ => MySqlErrors.IsDuplicate(exception.InnerException, "ux_attachments_purchase_receipt", "ux_attachments_payment_voucher")
    };

    private static AttachmentResource ToResource(Attachment attachment)
        => new(attachment.Id, attachment.PurchaseId, attachment.PaymentId, attachment.FileName,
            attachment.ContentType, attachment.Length, attachment.CreatedAt, attachment.PaymentId.HasValue
                ? $"/api/v1/purchases/{attachment.PurchaseId}/payments/{attachment.PaymentId}/voucher"
                : $"/api/v1/purchases/{attachment.PurchaseId}/receipt");

    private void DeleteUnreferenced(string path)
    {
        try { File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { logger.LogWarning(exception, "Could not remove an unreferenced attachment blob."); }
    }
}
