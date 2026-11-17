using System.Security.Cryptography;

namespace RommClient.Contracts;

/// <summary>
/// The short reference a player quotes when they write in about a report: eight characters in two groups of four, such as
/// <c>K7QM-2XDF</c>. It uses capital letters and digits without the ones that are easily mixed up (I, O, 0, 1).
/// </summary>
public static class ReportReference
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // 32 characters: five bits each

    /// <summary>A new random reference.</summary>
    public static string New()
    {
        Span<byte> bytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(bytes);
        return Format(bytes);
    }

    /// <summary>
    /// A reference worked out from an id, for a report stored before references existed (or by a service that does not send one).
    /// The same id always gives the same reference.
    /// </summary>
    public static string FromId(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        return Format(bytes[8..]);   // the last eight bytes are random in every kind of GUID this service makes
    }

    private static string Format(ReadOnlySpan<byte> bytes)
    {
        Span<char> text = stackalloc char[9];
        for (var i = 0; i < 8; i++) text[i < 4 ? i : i + 1] = Alphabet[bytes[i] & 31];
        text[4] = '-';
        return new string(text);
    }

    /// <summary>The reference in its standard form (capitals, with the dash) when the text is one, otherwise null. Case and the dash are forgiven.</summary>
    public static string? Parse(string? text)
    {
        if (text is null) return null;
        var plain = new string([.. text.ToUpperInvariant().Where(c => c != '-' && !char.IsWhiteSpace(c))]);
        return plain.Length == 8 && plain.All(Alphabet.Contains) ? plain[..4] + "-" + plain[4..] : null;
    }
}
