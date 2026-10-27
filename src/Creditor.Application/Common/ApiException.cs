namespace Creditor.Application.Common;

/// <summary>Represents an expected application failure with a stable machine-readable code.</summary>
public sealed class ApiException(
    string code,
    int statusCode = 400,
    Dictionary<string, string[]>? errors = null) : Exception(code)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
