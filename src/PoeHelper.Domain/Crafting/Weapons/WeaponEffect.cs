using System.Globalization;
using System.Text.RegularExpressions;

namespace PoeHelper.Domain.Crafting;

public enum DamageType { Physical, Fire, Cold, Lightning, Chaos }

// Current: the item's roll; Average and Max: the middle and the top of the mod's range.
public enum RollPick { Current, Average, Max }

public readonly record struct Hit(double Min, double Max)
{
    public double Average => (Min + Max) / 2;
    public static Hit operator +(Hit a, Hit b) => new(a.Min + b.Min, a.Max + b.Max);
    public static Hit operator -(Hit a, Hit b) => new(a.Min - b.Min, a.Max - b.Max);
}

// What mods add to the weapon's own damage and speed: local mods only, the numbers the weapon's tooltip shows.
public sealed partial class WeaponEffect
{
    private readonly Hit[] _added = new Hit[5];

    public double IncreasedPhysical { get; private set; }
    public double IncreasedSpeed { get; private set; }

    public Hit Added(DamageType type) => _added[(int)type];

    public bool IsEmpty => IncreasedPhysical == 0 && IncreasedSpeed == 0 && _added.All(h => h == default);

    public static WeaponEffect Of(IEnumerable<string> lines, RollPick pick)
    {
        var effect = new WeaponEffect();
        foreach (var line in lines)
            effect.AddLine(line, pick);
        return effect;
    }

    public static WeaponEffect Of(AffixMod mod, RollPick pick) => Of(mod.Text.Split(" / "), pick);

    public WeaponEffect Plus(WeaponEffect other) => Sum([this, other]);

    public static WeaponEffect Sum(IEnumerable<WeaponEffect> effects)
    {
        var sum = new WeaponEffect();
        foreach (var effect in effects)
        {
            for (var i = 0; i < sum._added.Length; i++)
                sum._added[i] += effect._added[i];
            sum.IncreasedPhysical += effect.IncreasedPhysical;
            sum.IncreasedSpeed += effect.IncreasedSpeed;
        }
        return sum;
    }

    private void AddLine(string line, RollPick pick)
    {
        var values = new List<double>();
        var template = Number().Replace(line.Trim(), m =>
        {
            values.Add(Pick(m, pick));
            return "#";
        });
        if (Added().Match(template) is { Success: true } added && values.Count == 2)
            _added[(int)Enum.Parse<DamageType>(added.Groups["type"].Value)] += new Hit(values[0], values[1]);
        else if (template == "#% increased Physical Damage" && values.Count == 1)
            IncreasedPhysical += values[0];
        else if (template == "#% increased Attack Speed" && values.Count == 1)
            IncreasedSpeed += values[0];
    }

    // "11(8-12)" from Ctrl+Alt+C, "(8–12)" from poe2db, or a plain "11".
    private static double Pick(Match m, RollPick pick)
    {
        if (!m.Groups["a"].Success)
            return D(m.Groups["v"].Value);
        var (lo, hi) = (D(m.Groups["a"].Value), D(m.Groups["b"].Value));
        return pick switch
        {
            RollPick.Max => Math.Max(lo, hi),
            RollPick.Current when m.Groups["v"].Success => D(m.Groups["v"].Value),
            _ => (lo + hi) / 2,
        };
    }

    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<v>\d+(?:\.\d+)?)?\((?<a>\d+(?:\.\d+)?)[–-](?<b>\d+(?:\.\d+)?)\)|(?<v>\d+(?:\.\d+)?)")]
    private static partial Regex Number();

    [GeneratedRegex(@"^Adds # to # (?<type>Physical|Fire|Cold|Lightning|Chaos) Damage$")]
    private static partial Regex Added();
}
