using System.Globalization;
using System.Text.RegularExpressions;

namespace PoeHelper.Domain.Crafting;

// The damage, speed and critical chance an attack weapon shows, with the mods it showed them with. Runes and implicits
// are kept apart: their increased damage and speed scale what the affixes add.
public sealed partial record WeaponProperties(
    double Quality, IReadOnlyList<Hit> Shown, double AttacksPerSecond, double CritChance, int Sockets, WeaponEffect Other,
    IReadOnlyList<CraftMod> ShownMods)
{
    private static readonly string[] OtherMarks = [" (rune)", " (enchant)"];

    // Null: not an attack weapon (no attacks per second).
    public static WeaponProperties? Parse(IReadOnlyList<string> lines, IReadOnlyList<CraftMod> mods)
    {
        double quality = 0, speed = 0, crit = 0;
        var sockets = 0;
        var shown = new Hit[5];
        var other = new List<string>();
        var implicitSection = false;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith('{'))
                implicitSection = line.StartsWith("{ Implicit Modifier", StringComparison.Ordinal);
            else if (line == "--------")
                implicitSection = false;
            else if (implicitSection)
                other.Add(line);
            else if (OtherMarks.FirstOrDefault(m => line.EndsWith(m, StringComparison.Ordinal)) is { } mark)
                other.Add(line[..^mark.Length]);
            else if (line.StartsWith("Sockets: ", StringComparison.Ordinal))
                sockets = line["Sockets: ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            else if (Labelled(line, "Quality: ") is { } q)
                quality = q;
            else if (Labelled(line, "Attacks per Second: ") is { } a)
                speed = a;
            else if (Labelled(line, "Critical Hit Chance: ") is { } c)
                crit = c;
            else if (Property().Match(line) is { Success: true } p)
                foreach (Match range in Range().Matches(p.Groups["ranges"].Value))
                    shown[(int)TypeOf(p.Groups["type"].Value, range.Groups["note"].Value)] += new Hit(D(range.Groups["a"].Value), D(range.Groups["b"].Value));
        }
        return speed > 0 ? new WeaponProperties(quality, shown, speed, crit, sockets, WeaponEffect.Of(other, RollPick.Current), mods) : null;
    }

    private static double? Labelled(string line, string label) =>
        line.StartsWith(label, StringComparison.Ordinal) && Number().Match(line[label.Length..].Replace(',', '.')) is { Success: true } m ? D(m.Value) : null;

    // "Elemental Damage: 11-18 (cold), 5-9 (fire)" names each range's element in brackets.
    private static DamageType TypeOf(string label, string note) => label switch
    {
        "Elemental" => note switch { "fire" => DamageType.Fire, "lightning" => DamageType.Lightning, _ => DamageType.Cold },
        _ => Enum.Parse<DamageType>(label),
    };

    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@"^(?<type>Physical|Fire|Cold|Lightning|Chaos|Elemental) Damage: (?<ranges>.+)$")]
    private static partial Regex Property();

    [GeneratedRegex(@"(?<a>\d+)-(?<b>\d+)(?: \((?<note>\w+)\))?")]
    private static partial Regex Range();
}
