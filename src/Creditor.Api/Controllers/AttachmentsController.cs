using System.ComponentModel.DataAnnotations;
using Creditor.Application.Attachments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Controllers;

/// <summary>Accepts and downloads private purchase receipts and payment vouchers.</summary>
[ApiController]
[Authorize]
[Route("api/v1/purchases/{purchaseId:guid}")]
public sealed class AttachmentsController(IAttachmentService service) : ControllerBase
{
    /// <summary>Uploads one PDF, PNG or JPEG receipt of at most 2 MiB. Existing receipts cannot be replaced.</summary>
    [HttpPost("receipt")]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 3 * 1024 * 1024)]
    [ProducesResponseType(typeof(AttachmentResource), StatusCodes.Status201Created)]
    public async Task<ActionResult<AttachmentResource>> UploadReceipt(Guid purchaseId,
        [FromForm] UploadAttachmentForm form, CancellationToken ct)
    {
        await using var content = form.File.OpenReadStream();
        var resource = await service.StoreReceiptAsync(purchaseId,
            new(content, form.File.FileName, form.File.ContentType, form.File.Length), ct);
        return CreatedAtAction(nameof(DownloadReceipt), new { purchaseId }, resource);
    }

    /// <summary>Downloads a receipt as an attachment after checking the authenticated business.</summary>
    [HttpGet("receipt")]
    public async Task<IActionResult> DownloadReceipt(Guid purchaseId, CancellationToken ct)
    {
        var download = await service.GetReceiptAsync(purchaseId, ct);
        Response.Headers.CacheControl = "no-store";
        return File(download.Content, download.ContentType, download.FileName);
    }

    /// <summary>Uploads one private payment voucher of at most 2 MiB with matching file type and signature.</summary>
    [HttpPost("payments/{paymentId:guid}/voucher")]
    [Authorize(Roles = "Owner,FinanceAdmin")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 3 * 1024 * 1024)]
    [ProducesResponseType(typeof(AttachmentResource), StatusCodes.Status201Created)]
    public async Task<ActionResult<AttachmentResource>> UploadVoucher(Guid purchaseId, Guid paymentId,
        [FromForm] UploadAttachmentForm form, CancellationToken ct)
    {
        await using var content = form.File.OpenReadStream();
        var resource = await service.StoreVoucherAsync(purchaseId, paymentId,
            new(content, form.File.FileName, form.File.ContentType, form.File.Length), ct);
        return CreatedAtAction(nameof(DownloadVoucher), new { purchaseId, paymentId }, resource);
    }

    /// <summary>Downloads a payment voucher belonging to the current business and purchase.</summary>
    [HttpGet("payments/{paymentId:guid}/voucher")]
    public async Task<IActionResult> DownloadVoucher(Guid purchaseId, Guid paymentId, CancellationToken ct)
    {
        var download = await service.GetVoucherAsync(purchaseId, paymentId, ct);
        Response.Headers.CacheControl = "no-store";
        return File(download.Content, download.ContentType, download.FileName);
    }
}

/// <summary>Multipart upload with a required file field, exposed as binary data in OpenAPI.</summary>
public sealed class UploadAttachmentForm
{
    [Required]
    public IFormFile File { get; init; } = null!;
}
