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

    public static AppException Validation(string detail, IReadOnlyDictionary<string, object?>? extensions = null) =>
        new(ErrorCodes.ValidationFailed, 400, "Validation failed", detail, extensions: extensions);

    public static AppException NotFound(string detail) =>
        new(ErrorCodes.NotFound, 404, "Not Found", detail);

    public static AppException Forbidden(string title, string detail) =>
        new(ErrorCodes.Forbidden, 403, title, detail);
}
