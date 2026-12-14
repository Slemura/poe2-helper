using System.Globalization;
using System.Text.RegularExpressions;

namespace PoeHelper.Domain.Crafting;

public enum DamageType { Physical, Fire, Cold, Lightning, Chaos }

// Current: the item's roll; Average and Max: the middle and the top of the mod's range.
public enum RollPick { Current, Average, Max }

// Local stats change the weapon's tooltip; the global ones (Elemental Damage with Attacks, Gain as Extra) only the
// character's damage with it.
public enum WeaponStat
{
    IncreasedPhysical, IncreasedSpeed, IncreasedCritChance, AddedCritChance, CritBonus,
    IncreasedElementalAttacks, IncreasedFire, IncreasedCold, IncreasedLightning,
    GainedPhysical, GainedFire, GainedCold, GainedLightning, GainedChaos,
}

public readonly record struct Hit(double Min, double Max)
{
    public double Average => (Min + Max) / 2;
    public static Hit operator +(Hit a, Hit b) => new(a.Min + b.Min, a.Max + b.Max);
    public static Hit operator -(Hit a, Hit b) => new(a.Min - b.Min, a.Max - b.Max);
}

public sealed partial class WeaponEffect
{
    private static readonly int StatCount = Enum.GetValues<WeaponStat>().Length;

    private static readonly Dictionary<string, WeaponStat> Single = new(StringComparer.Ordinal)
    {
        ["#% increased Physical Damage"] = WeaponStat.IncreasedPhysical,
        ["#% increased Attack Speed"] = WeaponStat.IncreasedSpeed,
        ["#% increased Critical Hit Chance"] = WeaponStat.IncreasedCritChance,
        ["+#% to Critical Hit Chance"] = WeaponStat.AddedCritChance,
        ["+#% to Critical Damage Bonus"] = WeaponStat.CritBonus,
        ["#% increased Elemental Damage with Attacks"] = WeaponStat.IncreasedElementalAttacks,
        ["#% increased Fire Damage"] = WeaponStat.IncreasedFire,
        ["#% increased Cold Damage"] = WeaponStat.IncreasedCold,
        ["#% increased Lightning Damage"] = WeaponStat.IncreasedLightning,
        ["Gain #% of Damage as Extra Physical Damage"] = WeaponStat.GainedPhysical,
        ["Gain #% of Damage as Extra Fire Damage"] = WeaponStat.GainedFire,
        ["Gain #% of Damage as Extra Cold Damage"] = WeaponStat.GainedCold,
        ["Gain #% of Damage as Extra Lightning Damage"] = WeaponStat.GainedLightning,
        ["Gain #% of Damage as Extra Chaos Damage"] = WeaponStat.GainedChaos,
    };

    private readonly Hit[] _added = new Hit[5];
    private readonly double[] _stats = new double[StatCount];

    public static WeaponEffect None { get; } = new();

    public Hit Added(DamageType type) => _added[(int)type];

    public double this[WeaponStat stat] => _stats[(int)stat];

    public double Gained(DamageType type) => _stats[(int)WeaponStat.GainedPhysical + (int)type];

    public double Increased(DamageType type) => type switch
    {
        DamageType.Fire => this[WeaponStat.IncreasedFire],
        DamageType.Cold => this[WeaponStat.IncreasedCold],
        DamageType.Lightning => this[WeaponStat.IncreasedLightning],
        _ => 0,
    };

    public bool IsEmpty => _stats.All(v => v == 0) && _added.All(h => h == default);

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
            for (var i = 0; i < StatCount; i++)
                sum._stats[i] += effect._stats[i];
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
        // "reduced" is a negative "increased" (a desecrated prefix trades attack speed for damage).
        var sign = 1;
        if (template.Contains("% reduced ", StringComparison.Ordinal))
        {
            template = template.Replace("% reduced ", "% increased ", StringComparison.Ordinal);
            sign = -1;
        }
        if (Added().Match(template) is { Success: true } added && values.Count == 2)
            _added[(int)Enum.Parse<DamageType>(added.Groups["type"].Value)] += new Hit(values[0], values[1]);
        else if (Single.TryGetValue(template, out var stat) && values.Count == 1)
            _stats[(int)stat] += sign * values[0];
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
