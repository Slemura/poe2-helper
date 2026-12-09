namespace PoeHelper.Domain.Crafting;

// Markov chain over "how many junk prefixes/suffixes, which targets, is a desecrated miss on the item":
// attempt; if the target count grew we are done, otherwise annul every junk mod added (or annul first when full).
// Solving (I - Q)x = r gives the expected attempts and annulments.
// A target the attempt cannot roll (an essence or a lord mod) that an annulment strips is brought back another way:
// the state stays as it was and the strip is counted, so its recovery is priced by the plan.
internal sealed class AnnulChain
{
    private const int MaxStates = 400;

    private readonly StepContext _ctx;
    private readonly AttemptOutcomes _outcomes;
    private readonly bool _desecrated;
    private readonly bool _byKind;
    private readonly AffixKind? _only;
    private readonly List<PresentMod> _fixedMods;
    private readonly List<PresentMod> _junkPrefixes;
    private readonly List<PresentMod> _junkSuffixes;
    private readonly int _targetCount;
    private readonly Dictionary<string, PresentMod> _byLadder;
    private readonly HashSet<string> _unrollable;
    private readonly List<Dictionary<string, double>> _strips = [];
    private readonly Dictionary<string, int> _keys = new();
    private readonly List<ChainNode> _states = [];

    private readonly List<Dictionary<int, double>> _rows = [];
    private readonly List<double> _tries = [];
    private readonly List<double> _annuls = [];
    private readonly List<double> _annulsSuffix = [];

    public AnnulChain(StepContext ctx, AttemptOutcomes outcomes, bool desecrated, bool byKind, AffixKind? only)
    {
        _ctx = ctx;
        _outcomes = outcomes;
        _desecrated = desecrated;
        _byKind = byKind;
        _only = only;
        var mods = ctx.Mods;
        _fixedMods = mods.Where(m => m.Fractured).ToList();
        _junkPrefixes = mods.Where(m => !m.Fractured && !ctx.IsTarget(m) && m.Kind == AffixKind.Prefix).ToList();
        _junkSuffixes = mods.Where(m => !m.Fractured && !ctx.IsTarget(m) && m.Kind == AffixKind.Suffix).ToList();
        var targetMods = mods.Where(m => !m.Fractured && ctx.IsTarget(m)).ToList();
        _targetCount = targetMods.Count;
        _byLadder = targetMods.GroupBy(m => m.Ladder!).ToDictionary(g => g.Key, g => g.First());
        var normal = ctx.Pool.Normal.Select(m => m.LadderKey).ToHashSet();
        _unrollable = _byLadder.Keys.Where(l => !normal.Contains(l)).ToHashSet();
    }

    public (double[] Tries, double[] Annuls, double[]? Suffix, IReadOnlyDictionary<string, double> Strips)? Solve()
    {
        Index(new ChainNode(_junkPrefixes.Count, _junkSuffixes.Count, [.. _byLadder.Keys.Order(StringComparer.Ordinal)], 0));
        for (var i = 0; i < _states.Count; i++)
        {
            if (_states.Count > MaxStates)
                return null;
            AddRow(_states[i]);
        }
        var size = _states.Count;
        var m = new double[size, size];
        for (var i = 0; i < size; i++)
        {
            m[i, i] = 1;
            foreach (var (j, q) in _rows[i])
                m[i, j] -= q;
        }
        var lost = _unrollable.Order(StringComparer.Ordinal).ToList();
        double[][] rewards = [[.. _tries], [.. _annuls], .. _byKind ? new[] { _annulsSuffix.ToArray() } : [],
            .. lost.Select(l => _strips.Select(s => s.GetValueOrDefault(l)).ToArray())];
        if (LinearSolver.Solve(m, rewards) is not { } solved || solved[0][0] is not (> 0 and < 1e7))
            return null;
        var first = _byKind ? 3 : 2;
        var strips = lost.Select((l, i) => (l, solved[first + i][0])).Where(x => x.Item2 > 1e-9).ToDictionary(x => x.l, x => x.Item2);
        return (solved[0], solved[1], _byKind ? solved[2] : null, strips);
    }

    private void AddRow(ChainNode x)
    {
        var concreteMods = new List<PresentMod>(_fixedMods);
        concreteMods.AddRange(x.T.Select(l => _byLadder[l]));
        AddJunk(concreteMods, _junkPrefixes, x.A, AffixKind.Prefix);
        AddJunk(concreteMods, _junkSuffixes, x.B, AffixKind.Suffix);
        var row = new Dictionary<int, double>();
        var strips = new Dictionary<string, double>();
        _strips.Add(strips);
        var outs = _desecrated && x.D != 0 ? null : _outcomes(_ctx.State with { Mods = concreteMods })?.ToList();
        if (outs is not { Count: > 0 })
        {
            _tries.Add(0);
            AffixKind? forced = _byKind ? ForcedKind(x) : null;
            _annuls.Add(forced == AffixKind.Suffix ? 0 : 1);
            _annulsSuffix.Add(forced == AffixKind.Suffix ? 1 : 0);
            Go(row, strips, 1, x, [forced]);
            _rows.Add(row);
            return;
        }
        double expectedAnnuls = 0, expectedSuffix = 0;
        foreach (var (key, g) in GroupOutcomes(x, outs))
        {
            if (key == "done")
                continue;
            if (_byKind)
            {
                expectedAnnuls += g.P * g.Ja;
                expectedSuffix += g.P * g.Jb;
                Go(row, strips, g.P, g.Node, [.. Enumerable.Repeat<AffixKind?>(AffixKind.Prefix, g.Ja), .. Enumerable.Repeat<AffixKind?>(AffixKind.Suffix, g.Jb)]);
            }
            else
            {
                expectedAnnuls += g.P * (g.Ja + g.Jb);
                Go(row, strips, g.P, g.Node, Enumerable.Repeat<AffixKind?>(null, g.Ja + g.Jb));
            }
        }
        _tries.Add(1);
        _annuls.Add(expectedAnnuls);
        _annulsSuffix.Add(expectedSuffix);
        _rows.Add(row);
    }

    private Dictionary<string, (double P, ChainNode Node, int Ja, int Jb)> GroupOutcomes(ChainNode x,
        List<(double P, IReadOnlyList<AffixMod> Added)> outs)
    {
        var grouped = new Dictionary<string, (double P, ChainNode Node, int Ja, int Jb)>();
        foreach (var (p, added) in outs)
        {
            var hits = added.Where(_ctx.Hit).ToList();
            foreach (var h in hits)
                _byLadder.TryAdd(h.LadderKey, new PresentMod(h.Kind, h.Level, h.Families, h.LadderKey, false, false));
            int a = added.Count(m => !_ctx.Hit(m) && m.Kind == AffixKind.Prefix), b = added.Count(m => !_ctx.Hit(m) && m.Kind == AffixKind.Suffix);
            var tNext = x.T.Concat(hits.Select(h => h.LadderKey)).Distinct().Order(StringComparer.Ordinal).ToArray();
            var d = _desecrated && a + b > 0 ? (a > 0 ? 1 : 2) : x.D;
            var key = tNext.Length > _targetCount ? "done" : $"{a}/{b}/{d}/{string.Join("|", tNext)}";
            var g = grouped.GetValueOrDefault(key);
            grouped[key] = (g.P + p, new ChainNode(x.A + a, x.B + b, tNext, d), a, b);
        }
        return grouped;
    }

    private void Go(Dictionary<int, double> row, Dictionary<string, double> strips, double p, ChainNode to, IEnumerable<AffixKind?> annulments)
    {
        var dist = new List<(double P, ChainNode S)> { (p, to) };
        foreach (var kind in annulments)
            dist = dist.SelectMany(d => Annul(d.S, kind).Select(a => (d.P * a.P, a.S))).ToList();
        // A stripped target the attempt cannot roll comes back by its recovery: the state keeps it.
        dist = dist.Select(d =>
        {
            foreach (var l in _unrollable.Where(l => to.T.Contains(l) && !d.S.T.Contains(l)))
            {
                strips[l] = strips.GetValueOrDefault(l) + d.P;
                d.S = d.S with { T = [.. d.S.T.Append(l).Order(StringComparer.Ordinal)] };
            }
            return d;
        }).ToList();
        foreach (var (q, s2) in dist)
        {
            var j = Index(s2);
            row[j] = row.GetValueOrDefault(j) + q;
        }
    }

    private int Index(ChainNode x)
    {
        var key = $"{x.A}/{x.B}/{x.D}/{string.Join("|", x.T)}";
        if (!_keys.TryGetValue(key, out var i))
        {
            _keys[key] = i = _states.Count;
            _states.Add(x);
        }
        return i;
    }

    // Extra junk takes the heaviest junk ladder of its kind: annulments are random, so heavy ladders tend to stay.
    private void AddJunk(List<PresentMod> list, List<PresentMod> real, int count, AffixKind kind)
    {
        list.AddRange(real.Take(count));
        for (var k = real.Count; k < count; k++)
        {
            var heaviest = _ctx.Candidates(_ctx.State with { Mods = list }, 0, kind).Where(m => !_ctx.Hit(m)).GroupBy(m => m.LadderKey)
                .MaxBy(g => g.Sum(m => m.Weight!.Value))?.First();
            list.Add(heaviest == null
                ? new PresentMod(kind, 0, [], null, false, false)
                : new PresentMod(kind, heaviest.Level, heaviest.Families, heaviest.LadderKey, false, false));
        }
    }

    private List<(double P, ChainNode S)> Annul(ChainNode x, AffixKind? kind)
    {
        if (kind is { } k)
            return AnnulOfKind(x, k);
        var total = x.A + x.B + x.T.Length;
        if (total == 0)
            return [(1, x)];
        var next = new List<(double, ChainNode)>();
        int otherA = x.A - (x.D == 1 ? 1 : 0), otherB = x.B - (x.D == 2 ? 1 : 0);
        if (x.D != 0)
            next.Add((1.0 / total, new ChainNode(x.D == 1 ? x.A - 1 : x.A, x.D == 2 ? x.B - 1 : x.B, x.T, 0)));
        if (otherA > 0)
            next.Add((otherA / (double)total, x with { A = x.A - 1 }));
        if (otherB > 0)
            next.Add((otherB / (double)total, x with { B = x.B - 1 }));
        next.AddRange(x.T.Select(l => (1.0 / total, x with { T = x.T.Where(o => o != l).ToArray() })));
        return next;
    }

    private List<(double P, ChainNode S)> AnnulOfKind(ChainNode x, AffixKind k)
    {
        var junkOfKind = k == AffixKind.Prefix ? x.A : x.B;
        var targetsOfKind = x.T.Where(l => _byLadder[l].Kind == k).ToList();
        var ofKind = junkOfKind + targetsOfKind.Count;
        if (ofKind == 0)
            return [(1, x)];
        var byType = new List<(double, ChainNode)>();
        if (junkOfKind > 0)
            byType.Add((junkOfKind / (double)ofKind, k == AffixKind.Prefix ? x with { A = x.A - 1 } : x with { B = x.B - 1 }));
        byType.AddRange(targetsOfKind.Select(l => (1.0 / ofKind, x with { T = x.T.Where(o => o != l).ToArray() })));
        return byType;
    }

    private AffixKind ForcedKind(ChainNode x)
    {
        if (_only is { } k)
            return k;
        double Share(AffixKind kind)
        {
            var junkOfKind = kind == AffixKind.Prefix ? x.A : x.B;
            var targetsOfKind = x.T.Count(l => _byLadder[l].Kind == kind);
            return junkOfKind + targetsOfKind == 0 ? double.MaxValue : targetsOfKind / (double)(junkOfKind + targetsOfKind);
        }
        return Share(AffixKind.Suffix) < Share(AffixKind.Prefix) ? AffixKind.Suffix : AffixKind.Prefix;
    }

    private readonly record struct ChainNode(int A, int B, string[] T, int D);
}
