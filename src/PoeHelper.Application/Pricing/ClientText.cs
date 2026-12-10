namespace PoeHelper.Application.Pricing;

// Item text copied from a non-English client, rewritten with the English labels the parsers read ("Класс предмета: "
// -> "Item Class: ", "Редкость: Уникальный" -> "Rarity: Unique"). Item names and mods stay as they are: names are
// translated by LocalNames when pricing.
// Russian labels are from items copied in the game (2026-12) and the trade site's filters; marked "unverified" are not
// yet seen in a copied item.
public static class ClientText
{
    private static readonly (string Local, string English)[] RussianPrefixes =
    [
        ("Класс предмета: ", "Item Class: "),
        ("Редкость: ", "Rarity: "),
        ("Размер стопки: ", "Stack Size: "),
        ("Качество: ", "Quality: "), // unverified
        ("Уровень: ", "Level: "), // gem level, unverified
        ("Гнёзда: ", "Sockets: "), // PoE 1, unverified
    ];

    private static readonly Dictionary<string, string> RussianLines = new(StringComparer.Ordinal)
    {
        ["Осквернено"] = "Corrupted",
        ["Неопознано"] = "Unidentified", // unverified
    };

    private static readonly Dictionary<string, string> RussianRarities = new(StringComparer.Ordinal)
    {
        ["Обычный"] = "Normal",
        ["Волшебный"] = "Magic",
        ["Редкий"] = "Rare",
        ["Уникальный"] = "Unique",
        ["Валюта"] = "Currency",
        ["Камень"] = "Gem", // unverified
    };

    public static bool IsRussian(string text) => text.StartsWith(RussianPrefixes[0].Local, StringComparison.Ordinal);

    // English text is returned as is.
    public static string ToEnglishLabels(string text)
    {
        if (!IsRussian(text))
            return text;
        var lines = text.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
            lines[i] = Line(lines[i]);
        return string.Join("\n", lines);
    }

    private static string Line(string line)
    {
        var trimmed = line.TrimEnd();
        if (RussianLines.TryGetValue(trimmed, out var english))
            return english;
        foreach (var (local, prefix) in RussianPrefixes)
        {
            if (!trimmed.StartsWith(local, StringComparison.Ordinal))
                continue;
            var value = trimmed[local.Length..];
            if (prefix == "Rarity: " && RussianRarities.TryGetValue(value, out var rarity))
                value = rarity;
            return prefix + value;
        }
        return line;
    }
}
