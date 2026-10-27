using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Creditor.IntegrationTests;

public sealed class PrivateAttachmentsTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Count 0 /Kids [] >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC");
    private static readonly byte[] Jpeg = Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD3+iiigD//2Q==");

    public static IEnumerable<object[]> ValidFiles()
    {
        yield return [Pdf, "application/pdf", "receipt.pdf"];
        yield return [Png, "image/png", "receipt.png"];
        yield return [Jpeg, "image/jpeg", "receipt.jpg"];
    }

    [Theory]
    [MemberData(nameof(ValidFiles))]
    public async Task ReceiptRoundTripsPrivatelyAndDoesNotExposeStoragePaths(byte[] bytes, string contentType, string fileName)
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        var metadata = await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, bytes, contentType, fileName), HttpStatusCode.Created);
        Assert.Equal(contentType, metadata.GetProperty("contentType").GetString());
        Assert.Equal(bytes.Length, metadata.GetProperty("length").GetInt64());
        AssertPrivateMetadata(metadata, factory);

        var download = await owner.Client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(contentType, download.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task DuplicateUploadCannotReplaceAnExistingReceipt()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Pdf, "application/pdf", "first.pdf"), HttpStatusCode.Created);
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Png, "image/png", "replacement.png"), HttpStatusCode.Conflict);
        Assert.Equal(Pdf, await (await owner.Client.GetAsync(path)).Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task AnotherBusinessCannotUploadOrDownloadAReceipt()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var outsider = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Pdf, "application/pdf", "receipt.pdf"), HttpStatusCode.Created);
        await ApiScenario.ReadAsync(await outsider.Client.GetAsync(path), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await UploadAsync(outsider.Client, path, Pdf, "application/pdf", "forbidden.pdf"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ViewerCanReadTheirBusinessReceiptButCannotUploadOne()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Pdf, "application/pdf", "receipt.pdf"), HttpStatusCode.Created);
        var email = $"attachment-viewer-{Guid.NewGuid():N}@example.com";
        await ApiScenario.ReadAsync(await owner.Client.PostAsJsonAsync("/api/v1/users", new
        {
            name = "Receipt Viewer", email, password = ApiScenario.Password, role = "Viewer"
        }), HttpStatusCode.Created);
        using var viewer = factory.CreateApiClient();
        var session = await ApiScenario.ReadAsync(await viewer.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email, password = ApiScenario.Password
        }), HttpStatusCode.OK);
        viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(path)).StatusCode);
        await ApiScenario.ReadAsync(await UploadAsync(viewer, path, Png, "image/png", "forbidden.png"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UploadRejectsContentTypeSignatureAndExtensionDisagreement()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Png, "application/pdf", "fake.pdf"), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Pdf, "application/pdf", "fake.png"), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Encoding.UTF8.GetBytes("Not a PDF"), "application/pdf", "fake.pdf"), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, [], "application/pdf", "empty.pdf"), HttpStatusCode.UnprocessableEntity);
        await ApiScenario.ReadAsync(await owner.Client.GetAsync(path), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UploadRejectsMoreThanTwoMebibytesWithoutCreatingAReceipt()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var path = $"/api/v1/purchases/{purchase.GetProperty("id").GetGuid()}/receipt";
        var bytes = new byte[2 * 1024 * 1024 + 1];
        Pdf.CopyTo(bytes, 0);
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, bytes, "application/pdf", "oversized.pdf"), HttpStatusCode.RequestEntityTooLarge);
        await ApiScenario.ReadAsync(await owner.Client.GetAsync(path), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PaymentVoucherIsBoundToBothItsPurchaseAndItsBusiness()
    {
        using var factory = new CreditorApiFactory();
        using var owner = await ApiScenario.RegisterAsync(factory);
        using var outsider = await ApiScenario.RegisterAsync(factory);
        var (_, purchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var purchaseId = purchase.GetProperty("id").GetGuid();
        var payment = await ApiScenario.ReadAsync(await ApiScenario.PayAsync(owner.Client, purchaseId, 30m), HttpStatusCode.Created);
        var paymentId = payment.GetProperty("id").GetGuid();
        var path = $"/api/v1/purchases/{purchaseId}/payments/{paymentId}/voucher";
        var metadata = await ApiScenario.ReadAsync(await UploadAsync(owner.Client, path, Png, "image/png", "voucher.png"), HttpStatusCode.Created);
        Assert.Equal(paymentId, metadata.GetProperty("paymentId").GetGuid());
        AssertPrivateMetadata(metadata, factory);
        Assert.Equal(Png, await (await owner.Client.GetAsync(path)).Content.ReadAsByteArrayAsync());
        await ApiScenario.ReadAsync(await outsider.Client.GetAsync(path), HttpStatusCode.NotFound);
        var (_, anotherPurchase) = await ApiScenario.CreateObligationAsync(owner.Client);
        var wrongPath = $"/api/v1/purchases/{anotherPurchase.GetProperty("id").GetGuid()}/payments/{paymentId}/voucher";
        await ApiScenario.ReadAsync(await owner.Client.GetAsync(wrongPath), HttpStatusCode.NotFound);
        await ApiScenario.ReadAsync(await UploadAsync(owner.Client, wrongPath, Pdf, "application/pdf", "wrong.pdf"), HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string path, byte[] bytes, string contentType, string fileName)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return await client.PostAsync(path, form);
    }

    private static void AssertPrivateMetadata(JsonElement metadata, CreditorApiFactory factory)
    {
        Assert.False(metadata.TryGetProperty("storedName", out _));
        Assert.False(metadata.TryGetProperty("rootPath", out _));
        Assert.False(metadata.TryGetProperty("path", out _));
        var name = metadata.GetProperty("fileName").GetString()!;
        Assert.False(Path.IsPathRooted(name));
        Assert.DoesNotContain("/", name);
        Assert.DoesNotContain("\\", name);
        Assert.DoesNotContain(factory.StoragePath, metadata.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("/api/v1/purchases/", metadata.GetProperty("downloadUrl").GetString());
    }
}
