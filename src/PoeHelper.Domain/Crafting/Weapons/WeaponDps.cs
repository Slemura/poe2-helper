namespace PoeHelper.Domain.Crafting;

public enum DpsMetric { Total, Physical, Elemental, Critical }

// Character: also the weapon's global mods (Elemental Damage with Attacks, Gain as Extra), as if the character had
// no other modifiers. Critical: the whole hit with the weapon's critical chance and bonus (base bonus +100%).
public readonly record struct DpsView(DpsMetric Metric, bool Character = false);

// The weapon without its affixes, worked back from what it shows: damage per second for any set of affixes.
// Quality multiplies local physical damage after the increased modifiers (PoE 2: "more", not "increased").
public sealed class WeaponDps
{
    public const double MaxQuality = 20;
    private const double BaseCritBonus = 100;

    private readonly Hit[] _flat = new Hit[5];
    private readonly WeaponEffect _other;
    private readonly double _quality;
    private readonly double _speed;
    private readonly double _crit;

    public WeaponDps(WeaponProperties weapon)
    {
        var mods = Effect(weapon.ShownMods, RollPick.Current);
        (_quality, _other) = (weapon.Quality, weapon.Other);
        var scale = PhysicalScale(mods, _quality);
        for (var i = 0; i < _flat.Length; i++)
        {
            var shown = weapon.Shown[i];
            var added = mods.Added((DamageType)i);
            _flat[i] = i == (int)DamageType.Physical ? new Hit(shown.Min / scale, shown.Max / scale) - added : shown - added;
        }
        _speed = weapon.AttacksPerSecond / (1 + (_other[WeaponStat.IncreasedSpeed] + mods[WeaponStat.IncreasedSpeed]) / 100);
        _crit = weapon.CritChance / (1 + (_other[WeaponStat.IncreasedCritChance] + mods[WeaponStat.IncreasedCritChance]) / 100)
                - _other[WeaponStat.AddedCritChance] - mods[WeaponStat.AddedCritChance];
    }

    public double Quality => _quality;

    public static WeaponEffect Effect(IEnumerable<CraftMod> mods, RollPick pick) =>
        WeaponEffect.Sum(mods.Select(m => WeaponEffect.Of(m.Lines, pick)));

    // A new white base of the same type: no quality, runes or affixes.
    public WeaponProperties Bare() =>
        new(0, _flat.ToList(), _speed, Math.Max(0, _crit), 0, WeaponEffect.None, []);

    public double Of(WeaponEffect mods, DpsView view, double? quality = null)
    {
        var all = _other.Plus(mods);
        var hits = new double[_flat.Length];
        foreach (var type in Enum.GetValues<DamageType>())
        {
            // Flat damage of runes and implicits is part of _flat: only the affixes add to it.
            var hit = (_flat[(int)type] + mods.Added(type)).Average;
            hits[(int)type] = type == DamageType.Physical ? hit * PhysicalScale(mods, quality ?? _quality)
                : view.Character && type != DamageType.Chaos
                    ? hit * (1 + (all[WeaponStat.IncreasedElementalAttacks] + all.Increased(type)) / 100)
                    : hit;
        }
        if (view.Character)
        {
            var total = hits.Sum();
            foreach (var type in Enum.GetValues<DamageType>())
                hits[(int)type] += total * all.Gained(type) / 100;
        }
        var damage = Math.Max(0, Enum.GetValues<DamageType>().Where(t => Counts(t, view.Metric)).Sum(t => hits[(int)t]));
        if (view.Metric == DpsMetric.Critical)
            damage *= 1 + CritChance(all) / 100 * (BaseCritBonus + all[WeaponStat.CritBonus]) / 100;
        return damage * _speed * (1 + all[WeaponStat.IncreasedSpeed] / 100);
    }

    private double CritChance(WeaponEffect all) =>
        Math.Clamp((_crit + all[WeaponStat.AddedCritChance]) * (1 + all[WeaponStat.IncreasedCritChance] / 100), 0, 100);

    private double PhysicalScale(WeaponEffect mods, double quality) =>
        (1 + (_other[WeaponStat.IncreasedPhysical] + mods[WeaponStat.IncreasedPhysical]) / 100) * (1 + quality / 100);

    private static bool Counts(DamageType type, DpsMetric metric) => metric switch
    {
        DpsMetric.Physical => type == DamageType.Physical,
        DpsMetric.Elemental => type is DamageType.Fire or DamageType.Cold or DamageType.Lightning,
        _ => true,
    };
}
