using System.Collections;
using System.Globalization;
using System.Windows.Threading;
using static PoeHelper.App.ViewModels.Craft.AffixRowFactory;

namespace PoeHelper.App.ViewModels.Craft;

// The affix catalog of the item class: ladders with their chance to roll on this item, filtered by source and search.
public sealed partial class AffixCatalogViewModel : ObservableObject
{
    private static readonly string[] TableSections = ["normal", "desecrated", "essence", "perfect_essence"];

    private readonly CraftState _state;
    private readonly CraftPricing _pricing;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _minValueTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    [ObservableProperty]
    private IList? _prefixRows;

    [ObservableProperty]
    private IList? _suffixRows;

    public AffixCatalogViewModel(CraftState state, CraftPricing pricing)
    {
        (_state, _pricing) = (state, pricing);
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            _state.Refresh(CraftRefresh.Catalog);
        };
        _minValueTimer.Tick += (_, _) =>
        {
            _minValueTimer.Stop();
            _state.Refresh(CraftRefresh.Targets);
        };
        state.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CraftState.Search))
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            }
        };
    }

    private IEnumerable<CraftRow> AllRows => (PrefixRows?.OfType<CraftRow>() ?? []).Concat(SuffixRows?.OfType<CraftRow>() ?? []);

    public void Show(CraftAnalysis? analysis)
    {
        if (_state.Pool is not { } pool)
        {
            PrefixRows = SuffixRows = null;
            return;
        }
        var ilvl = _state.Ilvl ?? 100;
        var rows = Filter(BuildRows(pool, analysis, ilvl));
        var query = _pricing.Query;
        foreach (var r in rows)
            r.Sources = r.SourceOptions.Select(o => _pricing.Chip(o, query)).ToList();
        var prefixes = rows.Where(r => r.Kind == AffixKind.Prefix).ToList();
        var suffixes = rows.Where(r => r.Kind == AffixKind.Suffix).ToList();
        SetChanceBars(prefixes);
        SetChanceBars(suffixes);
        PrefixRows = Reuse(PrefixRows, prefixes);
        SuffixRows = Reuse(SuffixRows, suffixes);
        SlotsNote = SlotsText(analysis);
        _state.Status = StatusText(pool, prefixes.Count, suffixes.Count, ilvl);
    }

    // Shown once above the tables instead of on every row: orbs cannot add mods of a full side.
    [ObservableProperty]
    private string _slotsNote = "";

    private static string SlotsText(CraftAnalysis? analysis)
    {
        if (analysis == null || analysis.MaxPrefixes + analysis.MaxSuffixes == 0)
            return "";
        var (prefixes, suffixes) = (analysis.Prefixes >= analysis.MaxPrefixes, analysis.Suffixes >= analysis.MaxSuffixes);
        return prefixes && suffixes ? Strings.Affix_NoteBothFull
            : prefixes ? Strings.Affix_NotePrefixesFull
            : suffixes ? Strings.Affix_NoteSuffixesFull : "";
    }

    private List<CraftRow> BuildRows(ModPool pool, CraftAnalysis? analysis, int ilvl)
    {
        var goals = _state.Goals;
        var targets = goals.Targets(pool.Page);
        var blocked = analysis?.BlockedFamilies ?? new HashSet<string>();
        // No free slot of this kind: such mods cannot roll. A normal item has 0+0 slots, but orbs change its rarity first.
        var full = new HashSet<AffixKind>();
        if (analysis != null && analysis.MaxPrefixes + analysis.MaxSuffixes > 0)
        {
            if (analysis.Prefixes >= analysis.MaxPrefixes) full.Add(AffixKind.Prefix);
            if (analysis.Suffixes >= analysis.MaxSuffixes) full.Add(AffixKind.Suffix);
        }
        var modSearch = new ModSearch((_state.Search ?? "").Trim());
        bool SearchOk(AffixMod m) => modSearch.Matches(m.Text, m.Name, CraftLocal.Text(m), CraftLocal.Name(m));

        var essencesByTemplate = pool.Essence.ToLookup(m => (m.Kind, m.Template));
        var orbs = AffixSources.Orbs();
        var bone = AffixSources.Bone(pool.Page);
        var possible = pool.Normal.Where(m => m.Level <= ilvl && m.Weight != null && !m.SharesFamily(blocked)).ToList();
        var totals = possible.GroupBy(m => m.Kind).ToDictionary(g => g.Key, g => (double)g.Sum(m => m.Weight!.Value));
        var rows = pool.Normal.GroupBy(m => m.LadderKey)
            .Where(g => g.Any(SearchOk) || essencesByTemplate[(g.First().Kind, g.First().Template)].Any(SearchOk))
            .Select(g =>
            {
                var ladder = g.OrderBy(m => m.Tier).ToList();
                var top = ladder[0];
                List<SourceOption> options = [orbs];
                if (bone != null)
                    options.Add(bone);
                options.AddRange(AffixSources.Essences(essencesByTemplate[(top.Kind, top.Template)]));
                return LadderRow(ladder, ilvl, blocked, full, analysis, totals, targets, options, goals.NormalOnly(pool.Page),
                    goals.TierPick(pool.Page), CraftLocal.Group("normal"));
            }).ToList();

        rows.AddRange(pool.Desecrated.GroupBy(m => m.LadderKey)
            .Where(g => g.Any(SearchOk))
            .Select(g =>
            {
                var ladder = g.OrderBy(m => m.Tier).ToList();
                var lordBone = AffixSources.Bone(pool.Page, AffixSources.Lord(ladder[0]));
                return LadderRow(ladder, ilvl, blocked, full, analysis, [], targets, lordBone != null ? [lordBone] : [], null,
                    goals.TierPick(pool.Page), CraftLocal.Group("desecrated"));
            }));

        var normalLadders = pool.Normal.GroupBy(m => (m.Kind, m.Template)).ToDictionary(g => g.Key, g => g.First().LadderKey);
        rows.AddRange(pool.Essence
            .GroupBy(m => (m.Kind, m.Template, m.PerfectEssence))
            .Where(g => g.Any(SearchOk))
            .Select(g => EssenceRow(g.OrderBy(m => m.Level).ToList(), ilvl, normalLadders.GetValueOrDefault((g.Key.Kind, g.Key.Template)), targets,
                blocked, full, analysis)));

        rows.AddRange(pool.Others.GroupBy(m => (m.Category, m.LadderKey))
            .Where(g => g.Any(SearchOk))
            .Select(g => OtherRow(g.OrderBy(m => m.Tier).ToList(), ilvl)));

        var minValues = goals.MinValues(pool.Page);
        var fracture = goals.Fracture(pool.Page);
        foreach (var row in rows)
        {
            row.IsFracture = row.LadderKey != null && row.LadderKey == fracture;
            row.HasRange = row.LadderKey != null && DivineOdds.FirstRange(row.Text) != null;
            row.MinValueText = row.LadderKey != null && minValues.TryGetValue(row.LadderKey, out var mv) ? mv.ToString(CultureInfo.InvariantCulture) : "";
        }
        return rows;
    }

    // Orb-rollable mods first by chance, then available before unavailable, normal before essence-only and lord mods.
    private List<CraftRow> Filter(List<CraftRow> rows) => rows
        .Where(r => _state.Source switch
        {
            "orbs" => r.SourceOptions.Any(o => o.Kind == SourceKind.Orbs),
            "desecration" => r.SourceOptions.Any(o => o.Kind == SourceKind.Desecration),
            "essence" => r.SourceOptions.Any(o => o.Kind == SourceKind.Essence),
            _ => true,
        })
        .OrderByDescending(r => r.ChanceSort)
        .ThenByDescending(r => r.RowOpacity)
        .ThenBy(r => r.SourceOptions.Any(o => o.Kind == SourceKind.Orbs) ? 0 : r.SourceOptions.Any(o => o.Kind == SourceKind.Essence) ? 1 : 2)
        .ThenByDescending(r => r.WeightSort)
        .ThenBy(r => r.Text).ToList();

    // The same ladders again (another item, a sandbox step): the shown rows take the new values, so the table keeps
    // its scroll position and expanded ladder, and target marks reach the rows on screen.
    private static List<CraftRow> Reuse(IList? current, List<CraftRow> next)
    {
        if (current is not { } shown || shown.Count != next.Count)
            return next;
        var byKey = new Dictionary<string, CraftRow>(shown.Count);
        foreach (var row in shown.OfType<CraftRow>())
            if (!byKey.TryAdd(row.Key, row))
                return next;
        var result = new List<CraftRow>(next.Count);
        foreach (var row in next)
        {
            if (!byKey.Remove(row.Key, out var old) || old.Group.Order != row.Group.Order)
                return next;
            result.Add(old);
        }
        for (var i = 0; i < next.Count; i++)
            result[i].CopyFrom(next[i]);
        return result;
    }

    private static void SetChanceBars(List<CraftRow> rows)
    {
        var max = rows.Count > 0 ? rows.Max(r => r.ChanceSort) : 0;
        foreach (var r in rows)
            r.ChanceBarWidth = max > 0 && r.ChanceSort > 0 ? Math.Max(2, 44 * r.ChanceSort / max) : 0;
    }

    private string StatusText(ModPool pool, int prefixes, int suffixes, int ilvl)
    {
        var otherSections = pool.Others.Select(m => m.Category).ToHashSet();
        var elsewhere = pool.Sections.Where(s => !TableSections.Contains(s.Key) && !otherSections.Contains(s.Key))
            .OrderBy(s => AffixSources.Category(s.Key).Order).Select(s => $"{CraftLocal.Group(s.Key).Label} — {s.Count}").ToList();
        return UiText.Format(Strings.Catalog_Counts, _state.Page?.Label.Text(), prefixes, suffixes, ilvl == 100 ? Strings.Catalog_AnyIlvl : ilvl) +
               (elsewhere.Count > 0 ? UiText.Format(Strings.Catalog_Elsewhere, string.Join(", ", elsewhere)) : "") +
               Strings.Catalog_ChanceHint +
               (pool.WeightsGuessed ? Strings.Catalog_WeightsGuessed : "") +
               UiText.Format(Strings.Catalog_Source, Strings.Poe2Db_Source, pool.FetchedAt.ToLocalTime());
    }

    public void SetTarget(string ladder, bool on)
    {
        if (_state.Pool is not { } pool || !_state.Goals.SetTarget(pool.Page, ladder, on))
            return;
        // The same ladder may show both among base mods and essences.
        foreach (var row in AllRows.Where(r => r.LadderKey == ladder))
            row.SetTarget(on);
        _state.Refresh(CraftRefresh.Targets);
    }

    public void SetNormalOnly(string ladder, bool on)
    {
        if (_state.Pool is { } pool && _state.Goals.SetNormalOnly(pool.Page, ladder, on))
            _state.Refresh(CraftRefresh.Targets);
    }

    // One mark per item: the rows of the previous one lose it.
    public void SetFracture(string ladder, bool on)
    {
        if (_state.Pool is not { } pool || !_state.Goals.SetFracture(pool.Page, ladder, on))
            return;
        var fracture = _state.Goals.Fracture(pool.Page);
        foreach (var row in AllRows)
            row.SetFracture(row.LadderKey != null && row.LadderKey == fracture);
        _state.Refresh(CraftRefresh.Targets);
    }

    public void SetTier(string ladder, int tier)
    {
        if (_state.Pool is not { } pool || !_state.Goals.SetTier(pool.Page, ladder, tier))
            return;
        foreach (var row in AllRows.Where(r => r.LadderKey == ladder))
            row.SelectedTier = tier;
        _state.Refresh(CraftRefresh.Targets);
    }

    public void SetMinValue(string ladder, string text)
    {
        if (_state.Pool is not { } pool || !_state.Goals.SetMinValue(pool.Page, ladder, text))
            return;
        foreach (var row in AllRows.Where(r => r.LadderKey == ladder))
            row.MinValueText = text;
        _minValueTimer.Stop();
        _minValueTimer.Start();
    }

    public void ClearFilters()
    {
        _state.Quiet = true;
        _state.Search = "";
        _state.SourceIndex = 0;
        _state.Quiet = false;
        _searchTimer.Stop();
        _state.Refresh(CraftRefresh.Catalog);
    }
}
