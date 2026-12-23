namespace Santechture.Modules.Trace.Services;

/// <summary>Deterministic serial format and QR payload: PREFIX-YYYY-NNNNNN, payload T1|type|year|seq|check.</summary>
public static class TraceSerial
{
    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    private static readonly Dictionary<string, string> TypeCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["device"] = "D",
        ["kit"] = "K",
        ["carton"] = "C",
        ["crate"] = "R",
        ["pallet_in"] = "I",
        ["pallet_out"] = "P",
        ["asset"] = "A"
    };

    public static string TypeCodeFor(string unitType) =>
        TypeCodes.TryGetValue(unitType, out var code) ? code : "X";

    public static string CheckChar(string typeCode, int year, int sequence)
    {
        var body = $"T1|{typeCode}|{year}|{sequence:D6}";
        var sum = 0;
        for (var index = 0; index < body.Length; index++)
        {
            sum = (sum + body[index] * (index + 1)) % 36;
        }

        return Alphabet[sum].ToString();
    }

    public static string Format(string prefix, int year, int sequence) => $"{prefix}-{year:D4}-{sequence:D6}";

    public static string Payload(string unitType, int year, int sequence)
    {
        var typeCode = TypeCodeFor(unitType);
        return $"T1|{typeCode}|{year}|{sequence:D6}|{CheckChar(typeCode, year, sequence)}";
    }

    public static bool TryParse(string? serial, out string prefix, out int year, out int sequence)
    {
        prefix = string.Empty;
        year = 0;
        sequence = 0;
        if (string.IsNullOrWhiteSpace(serial))
        {
            return false;
        }

        var parts = serial.Trim().ToUpperInvariant().Split('-');
        if (parts.Length == 3
            && parts[0].Length is > 0 and <= 10
            && parts[0].All(char.IsLetter)
            && parts[1].Length == 4
            && int.TryParse(parts[1], out year)
            && parts[2].Length == 6
            && int.TryParse(parts[2], out sequence))
        {
            prefix = parts[0];
            return true;
        }

        return false;
    }
}
