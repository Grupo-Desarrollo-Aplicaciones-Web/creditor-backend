using System.Text.Json;
using Creditor.Api.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Creditor.IntegrationTests;

public sealed class ProblemMiddlewareTests
{
    [Theory]
    [InlineData(400, "validation_failed")]
    [InlineData(413, "attachment_too_large")]
    public async Task InvalidRequestsPreservePayloadTooLargeStatus(int status, string code)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new ApiExceptionMiddleware(
            _ => throw new BadHttpRequestException("Internal details must not be returned.", status),
            NullLogger<ApiExceptionMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(status, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(status, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.DoesNotContain("Internal details", json.RootElement.GetProperty("detail").GetString());
    }
}
