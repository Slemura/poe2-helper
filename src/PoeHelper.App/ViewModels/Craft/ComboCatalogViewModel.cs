namespace PoeHelper.App.ViewModels.Craft;

public sealed record ComboCatalogRow(string Label, string Effect, string Status, double Opacity);

public sealed record ComboCatalogGroup(string Title, string Hint, IReadOnlyList<ComboCatalogRow> Rows);

public sealed record IgnoredOmenRow(string Omen, string Why);

// The list the crafting steps are built from (CraftCombos), for reading: every combination with what it does.
public sealed class ComboCatalogViewModel
{
    public IReadOnlyList<ComboCatalogGroup> Groups { get; } = CraftCombos.Currencies.Select(Group).ToList();

    public IReadOnlyList<IgnoredOmenRow> Ignored { get; } = CraftCombos.Ignored.Select(i => new IgnoredOmenRow(i.Omen, i.Why.Text())).ToList();

    private static ComboCatalogGroup Group(ComboCurrency currency) =>
        new(PhraseText.Template($"ComboCurrency_{currency}"), PhraseText.Template($"ComboCurrencyHint_{currency}"),
            CraftCombos.For(currency).Select(Row).ToList());

    private static ComboCatalogRow Row(CraftCombo combo)
    {
        var effect = combo.Omens.Count == 0 ? Strings.Combo_Plain : string.Join("; ", combo.Omens.Select(o => o.Effect.Text()));
        if (combo.Note is { } note)
            effect += " — " + note.Text();
        return new ComboCatalogRow(GameNames.Of(combo.Label(CraftCombos.Orb(combo.Currency))), effect, combo.Status.Text(), combo.Computed ? 1 : 0.55);
    }
}
