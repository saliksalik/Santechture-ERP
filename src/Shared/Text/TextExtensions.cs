namespace Santechture.Shared.Text;

public static class TextExtensions
{
    public static string? Truncate(this string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? null : value[..Math.Min(value.Length, maxLength)];
}
