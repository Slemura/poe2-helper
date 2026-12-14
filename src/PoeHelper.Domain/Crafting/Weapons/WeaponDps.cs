namespace PoeHelper.Domain.Crafting;

public enum DpsMetric { Total, Physical, Elemental }

// The weapon without its affixes, worked back from what it shows: damage per second for any set of affixes.
// Quality multiplies local physical damage after the increased modifiers (PoE 2: "more", not "increased").
public sealed class WeaponDps
{
    private readonly Hit[] _flat = new Hit[5];
    private readonly double _quality;
    private readonly double _otherPhysical;
    private readonly double _otherSpeed;
    private readonly double _speed;

    public WeaponDps(WeaponProperties weapon)
    {
        var mods = Effect(weapon.ShownMods, RollPick.Current);
        (_quality, _otherPhysical, _otherSpeed) = (weapon.Quality, weapon.Other.IncreasedPhysical, weapon.Other.IncreasedSpeed);
        var scale = PhysicalScale(mods.IncreasedPhysical);
        for (var i = 0; i < _flat.Length; i++)
        {
            var shown = weapon.Shown[i];
            var added = mods.Added((DamageType)i);
            _flat[i] = i == (int)DamageType.Physical ? new Hit(shown.Min / scale, shown.Max / scale) - added : shown - added;
        }
        _speed = weapon.AttacksPerSecond / (1 + (_otherSpeed + mods.IncreasedSpeed) / 100);
    }

    public static WeaponEffect Effect(IEnumerable<CraftMod> mods, RollPick pick) =>
        WeaponEffect.Sum(mods.Select(m => WeaponEffect.Of(m.Lines, pick)));

    public double Of(WeaponEffect mods, DpsMetric metric)
    {
        var speed = _speed * (1 + (_otherSpeed + mods.IncreasedSpeed) / 100);
        double damage = 0;
        foreach (var type in Enum.GetValues<DamageType>())
        {
            if (!Counts(type, metric))
                continue;
            var hit = _flat[(int)type] + mods.Added(type);
            damage += type == DamageType.Physical ? hit.Average * PhysicalScale(mods.IncreasedPhysical) : hit.Average;
        }
        return Math.Max(0, damage) * speed;
    }

    private double PhysicalScale(double increased) => (1 + (_otherPhysical + increased) / 100) * (1 + _quality / 100);

    private static bool Counts(DamageType type, DpsMetric metric) => metric switch
    {
        DpsMetric.Physical => type == DamageType.Physical,
        DpsMetric.Elemental => type is DamageType.Fire or DamageType.Cold or DamageType.Lightning,
        _ => true,
    };
}
