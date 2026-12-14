using Microsoft.Extensions.Logging;
using PoeHelper.App.ViewModels;
using PoeHelper.Domain.Levelling;

namespace PoeHelper.App.Services;

// Lines that Ctrl+Alt+C adds over a levelling item (campaign item level): a higher base that drops already or soon,
// and the better tiers of its mods by item level, so an alchemy orb is not spent on a base that is about to be beaten.
public sealed class LevellingHints(SettingsService settings, LevellingViewModel levelling, ILogger<LevellingHints> log)
{
    // Area levels of the campaign end about here; past it the base ladder is the endgame's.
    private const int CampaignEnd = 65;
    private const int MaxTierLines = 4;

    private readonly Dictionary<string, Task<ModPool>> _pools = [];

    public async Task<IReadOnlyList<string>> ForAsync(string text)
    {
        if (!settings.Current.LevellingCopyHints || CraftItem.Parse(text) is not { } item || item.ItemLevel is <= 0 or >= CampaignEnd ||
            ModPages.For(item) is not { Group: ModPageGroup.Weapons or ModPageGroup.Armour or ModPageGroup.Jewellery } page)
            return [];
        var lines = new List<string>();
        // Rings, amulets and belts differ by implicit, not by level: a higher base there is not a better one.
        if (page.Group != ModPageGroup.Jewellery)
        {
            try
            {
                var bases = await Task.Run(() => Poe2DbBases.LoadAsync(page.Id, AppPaths.Poe2DbCache, AppPaths.Poe2DbMaxAge));
                var advice = LevellingBases.Advise(bases, item.BaseType, levelling.AreaLevel ?? item.ItemLevel);
                if (advice.BetterNow is { } now)
                    lines.Add(UiText.Format(Strings.Levelling_HintBetterNow, now.Name, now.Level));
                if (advice.Next is { } next)
                    lines.Add(UiText.Format(Strings.Levelling_HintNext, next.Name, next.Level, levelling.ZoneText(next.Level)));
            }
            catch (Exception e)
            {
                log.LogWarning(e, "Levelling hint: bases of {Page} could not be loaded", page.Id);
            }
        }
        try
        {
            var pool = await PoolAsync(page);
            if (LevellingBases.NextTierUnlock(pool, item.ItemLevel) is { } unlock)
                lines.Add(UiText.Format(Strings.Levelling_HintUnlock, unlock.Level, unlock.Count, levelling.ZoneText(unlock.Level)));
            if (item.Mods.Count > 0)
                foreach (var step in LevellingBases.TierSteps(CraftAnalysis.Create(item, pool)).Take(MaxTierLines))
                    lines.Add(UiText.Format(Strings.Levelling_HintTier, step.Mod.Lines.Count > 0 ? step.Mod.Lines[0] : step.Match.Template,
                        step.Match.Tier, step.Better!.Tier, step.Better.Level));
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Levelling hint: mods of {Page} could not be loaded", page.Id);
        }
        return lines;
    }

    // Called on the UI thread only; a failed load is forgotten so the next copy tries again.
    private Task<ModPool> PoolAsync(ModPage page)
    {
        if (_pools.TryGetValue(page.Id, out var cached) && !cached.IsFaulted)
            return cached;
        var task = Task.Run(() => Poe2DbClient.LoadModsAsync(page.Id, AppPaths.Poe2DbCache, AppPaths.Poe2DbMaxAge));
        _pools[page.Id] = task;
        return task;
    }
}
