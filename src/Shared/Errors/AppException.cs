namespace Santechture.Shared.Errors;

public sealed class AppException(
    string code,
    int statusCode,
    string title,
    string detail,
    int? retryAfterSeconds = null,
    IReadOnlyDictionary<string, object?>? extensions = null) : Exception(detail)
{
    public string Code { get; } = code;

    public int StatusCode { get; } = statusCode;

    public string Title { get; } = title;

    public int? RetryAfterSeconds { get; } = retryAfterSeconds;

    public IReadOnlyDictionary<string, object?>? Extensions { get; } = extensions;
}
