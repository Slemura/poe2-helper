using System.Text.RegularExpressions;
using PoeHelper.Domain.Crafting;

namespace PoeHelper.Domain.Farming;

// Waystone and tablet mod lines in the game client's language and in English, paired from poe2db's pages in both
// languages (the same rows in the same order). Item lines are matched by template, so values and ranges do not matter.
public sealed partial class FarmLocale
{
    private readonly Dictionary<string, string> _english = new(StringComparer.Ordinal);
    // By word stems: the game declines words by the value ("an additional shrine" for 1) where poe2db has one form for
    // all ("additional shrines: 1"). Null when the stems are shared by different mods.
    private readonly Dictionary<string, string?> _stems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _local = new(StringComparer.Ordinal);

    // English and local poe2db lines of one row, in the same order.
    public FarmLocale(IEnumerable<(string English, string Local)> lines)
    {
        foreach (var (english, local) in lines)
        {
            _english.TryAdd(FarmMods.Template(local), english);
            _local.TryAdd(FarmMods.Template(english), local);
            var stems = Stems(local);
            if (!_stems.TryGetValue(stems, out var known))
                _stems[stems] = english;
            else if (known != null && FarmMods.Template(known) != FarmMods.Template(english))
                _stems[stems] = null;
        }
    }

    public int Count => _english.Count;

    // "+32(30-34)% к сопротивлению монстров стихиям" -> "+32(30-34)% to Monster Elemental Resistances"; null if unknown.
    public string? English(string localLine) =>
        _english.TryGetValue(FarmMods.Template(localLine), out var english) || _stems.TryGetValue(Stems(localLine), out english) && english != null
            ? CraftTranslation.WithValues(localLine, english)
            : null;

    // The mod with its lines in the client's language; Key stays English, presets keep finding it.
    public FarmMod Localize(FarmMod mod) => mod with
    {
        Templates = mod.Templates.Select(t => _local.TryGetValue(t, out var local) ? FarmMods.Template(local) : t).ToList(),
        Tiers = mod.Tiers.Select(t => t with { Lines = t.Lines.Select(l => Local(l) ?? l).ToList() }).ToList(),
    };

    // Words cut to five letters, without numbers and punctuation.
    private static string Stems(string line) =>
        string.Join(" ", Word().Matches(line.ToLowerInvariant()).Select(m => m.Value.Length > 5 ? m.Value[..5] : m.Value));

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    // The other way, for an English item line or a poe2db line; null if unknown.
    public string? Local(string englishLine) =>
        _local.TryGetValue(FarmMods.Template(englishLine), out var local) ? CraftTranslation.WithValues(englishLine, local) : null;
}
