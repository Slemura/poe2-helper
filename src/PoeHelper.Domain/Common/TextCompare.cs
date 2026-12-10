using System.Text;

namespace PoeHelper.Domain.Common;

public static class TextCompare
{
    // The game renders headers in small caps: compare upper case letters, digits, apostrophes, hyphens and commas only.
    // Ё counts as Е.
    public static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text.ToUpperInvariant())
        {
            // OCR often reads Ё as Е, and the game itself is not consistent about it.
            var c = raw is '’' or '‘' or '`' or '´' ? '\'' : raw == 'Ё' ? 'Е' : raw;
            if (char.IsLetterOrDigit(c) || c is '\'' or '-' or ',')
                sb.Append(c);
            else if (char.IsWhiteSpace(c) && sb.Length > 0 && sb[^1] != ' ')
                sb.Append(' ');
        }
        return sb.ToString().Trim();
    }

    // Cyrillic letters drawn like Latin ones. OCR mixes scripts within a word ("0RB ор CHANCE"), so name lookup
    // compares them as one letter.
    // А В Е К М Н О Р С Т У Х
    private const string Cyrillic = "\u0410\u0412\u0415\u041A\u041C\u041D\u041E\u0420\u0421\u0422\u0423\u0425";
    private const string Latin = "ABEKMHOPCTYX";

    // The key for name lookup: Normalize, then lookalike Cyrillic letters as Latin.
    public static string NameKey(string text)
    {
        var chars = Normalize(text).ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (Cyrillic.IndexOf(chars[i]) is var k and >= 0)
                chars[i] = Latin[k];
        return new string(chars);
    }

    public static string Join(IEnumerable<string> lines) =>
        string.Join(" | ", lines.Select(Normalize).Where(l => l.Length > 0));

    // Character error rate: Levenshtein distance divided by the expected length.
    public static double Cer(string expected, string actual)
    {
        if (expected.Length == 0)
            return actual.Length == 0 ? 0 : 1;
        return Math.Min(1.0, Levenshtein(expected, actual) / (double)expected.Length);
    }

    public static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
            prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
