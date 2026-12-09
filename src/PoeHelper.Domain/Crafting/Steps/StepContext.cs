namespace PoeHelper.Domain.Crafting;

internal delegate IEnumerable<(double P, IReadOnlyList<AffixMod> Added)>? AttemptOutcomes(SlotState state);

internal sealed record AddDistribution(double Hit, List<(AffixMod Mod, double P)> Dist);

internal sealed class StepContext
{
    private readonly Dictionary<string, List<(double, IReadOnlyList<AffixMod>)>?> _outcomes = new();
    private readonly Dictionary<(AffixKind Kind, string Text), AffixMod> _normalByText;

    public StepContext(CraftAnalysis analysis, CraftTarget target)
    {
        Analysis = analysis;
        Target = target;
        Ilvl = Item.ItemLevel > 0 ? Item.ItemLevel : 100;
        Mods = analysis.Mods.Select(i => new PresentMod(i.Mod.Kind, i.Match?.Level ?? 0, i.Match?.Families ?? [],
            i.Match?.LadderKey, i.Mod.Origin == ModOrigin.Fractured, i.Mod.Origin == ModOrigin.Desecrated,
            i.Match?.Tier ?? 1, i.Match?.Source == AffixSource.Essence)).ToList();
        (MaxPrefixes, MaxSuffixes) = CraftAnalysis.Slots(Item);
        HitTest = new TargetHit(Pool, Ilvl, target);
        State = new SlotState(Mods, MaxPrefixes, MaxSuffixes);
        FreeKinds = (State.Free(AffixKind.Prefix) ? 1 : 0) + (State.Free(AffixKind.Suffix) ? 1 : 0);
        _normalByText = Pool.Normal.GroupBy(m => (m.Kind, m.Text)).ToDictionary(g => g.Key, g => g.First());
    }

    public CraftAnalysis Analysis { get; }
    public CraftItem Item => Analysis.Item;
    public ModPool Pool => Analysis.Pool;
    public CraftTarget Target { get; }
    public int Ilvl { get; }
    public IReadOnlyList<PresentMod> Mods { get; }
    public int MaxPrefixes { get; }
    public int MaxSuffixes { get; }
    public TargetHit HitTest { get; }
    public int FreeKinds { get; }

    public SlotState State { get; set; }

    public List<PresentMod> Removable => Mods.Where(m => !m.Fractured).ToList();

    public bool Hit(AffixMod m) => HitTest.Matches(m);

    public bool IsTarget(PresentMod p) =>
        p.Ladder != null && Target.Ladders.Contains(p.Ladder) && (!p.Desecrated || Target.CountsDesecrated(p.Ladder)) &&
        (p.AnyTier || Target.TierOk(p.Ladder, p.Tier, HitTest.BestTier(p.Ladder)));

    public bool DesecrateHit(AffixMod m) => Hit(m) && Target.CountsDesecrated(m.LadderKey);

    public AffixMod AsNormal(AffixMod essence) => _normalByText.GetValueOrDefault((essence.Kind, essence.Text)) ?? essence;

    public List<AffixMod> Candidates(SlotState s, int minLevel, AffixKind? only) =>
        ModCandidates.Normal(Pool, Ilvl, s.Families, s.Free, minLevel, only);

    // allow: a further limit on the mods (Homogenising omens).
    public AddDistribution? AddOne(SlotState s, int minLevel, AffixKind? only, Func<AffixMod, bool>? hit = null, Func<AffixMod, bool>? allow = null)
    {
        hit ??= Hit;
        var c = Candidates(s, minLevel, only);
        if (allow != null)
            c = c.Where(allow).ToList();
        double total = c.Sum(m => m.Weight!.Value);
        if (total <= 0)
            return null;
        var dist = c.Select(m => (m, m.Weight!.Value / total)).ToList();
        return new AddDistribution(dist.Where(d => hit(d.m)).Sum(d => d.Item2), dist);
    }

    // A target ladder shows the chance of its target tiers only (with the best tier's text): the whole ladder's share
    // under the T1 text read as the T1 chance. Other ladders show the share of the whole ladder.
    public List<(string, double)> Top(List<(AffixMod Mod, double P)> dist) =>
        dist.GroupBy(d => d.Mod.LadderKey)
            .Select(g =>
            {
                var hits = g.Where(d => Hit(d.Mod)).ToList();
                var shown = hits.Count > 0 ? hits : g.ToList();
                return (Text: shown.MinBy(d => d.Mod.Tier).Mod.Text, P: shown.Sum(d => d.P), IsHit: hits.Count > 0);
            })
            .OrderByDescending(x => x.IsHit).ThenByDescending(x => x.P).Take(4)
            .Select(x => (x.Text, x.P)).ToList();

    public AttemptOutcomes Memo(string key, AttemptOutcomes outcomes) => s =>
    {
        var k = $"{key}#{s.MaxPrefixes}/{s.MaxSuffixes}#" +
                string.Join(";", s.Mods.Select(m => $"{m.Kind}:{string.Join(",", m.Families)}").Order(StringComparer.Ordinal));
        if (!_outcomes.TryGetValue(k, out var cached))
            _outcomes[k] = cached = outcomes(s)?.Select(o => (o.P, o.Added)).ToList();
        return cached;
    };

    public static IReadOnlyList<MissLoop> Loops(params MissLoop?[] loops) => loops.OfType<MissLoop>().ToList();
}
