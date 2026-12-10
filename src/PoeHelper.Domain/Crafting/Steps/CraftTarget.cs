namespace PoeHelper.Domain.Crafting;

// Fracture: the target to fix with a Fracturing Orb (an item holds one fractured mod). The plan collects it first and
// fractures it right away; a fracture that fixes any other mod is a miss. Whole: on a plan stage's target, all the plan's
// ladders (a recovery inside the stage must still keep the desecration slot for a lord mod that comes later).
public sealed record CraftTarget(IReadOnlySet<string> Ladders, int TopTiers = 0, IReadOnlySet<string>? NormalOnly = null,
    IReadOnlyDictionary<string, int>? MaxTier = null, IReadOnlyDictionary<string, double>? MinValue = null,
    IReadOnlyDictionary<string, int>? ValueTier = null, string? Fracture = null, IReadOnlySet<string>? Whole = null)
{
    // The fracture target is still to be fixed: it is set and the item has no fractured mod yet.
    public string? FractureFirst(CraftAnalysis analysis) =>
        Fracture != null && Ladders.Contains(Fracture) && !analysis.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured) ? Fracture : null;

    public bool CountsDesecrated(string ladder) => NormalOnly?.Contains(ladder) != true;

    public bool TierOk(string ladder, int tier, int bestAtIlvl) =>
        (MaxTier != null && MaxTier.TryGetValue(ladder, out var max)
            ? tier <= max
            : TopTiers <= 0 || tier <= bestAtIlvl + TopTiers - 1) &&
        (ValueTier == null || !ValueTier.TryGetValue(ladder, out var worst) || tier <= worst);
}
