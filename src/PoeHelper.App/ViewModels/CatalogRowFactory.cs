using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;

namespace PoeHelper.App.ViewModels;

internal sealed class CatalogRowFactory(IconCache icons, Dispatcher dispatcher)
{
    private static readonly Brush UpBrush = FrozenBrush.Of(Color.FromRgb(0x66, 0xBB, 0x6A));
    private static readonly Brush DownBrush = FrozenBrush.Of(Color.FromRgb(0xEF, 0x53, 0x50));
    private static readonly Brush WarnBrush = FrozenBrush.Of(Color.FromRgb(0xFF, 0xB7, 0x4D));
    private static readonly Brush QuietBrush = FrozenBrush.Of(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));

    // Some rows have no currency icon yet: rebuild once the currency icons arrive.
    public bool IconsMissing { get; private set; }

    public List<CatalogRow> Rows(PriceQuery query, NinjaGame game)
    {
        IconsMissing = false;
        return query.Index.Entries.Select(e => Row(query, game, e)).ToList();
    }

    private CatalogRow Row(PriceQuery query, NinjaGame game, PriceEntry e)
    {
        var money = query.MoneyParts(e.Value);
        var icon = icons.Get(game.Id, money.Unit);
        if (icon == null)
            IconsMissing = true;
        var trend = PriceQuery.ShownTrend(new PriceAnswer("Price", e.Name, e.Value, null, null, "") { Change = e.Change, LowData = e.LowData });
        var stash = game.StashTypes.Contains(e.Type);
        // A non-English client: the name as the client writes it, the English one (poe.ninja, trade) below it.
        var names = query.Names;
        var local = names == null ? null : e.IsUnique ? names.LocalUnique(e.Name) : names.LocalItem(e.Name);
        var detail = Detail(e, names);
        return new CatalogRow
        {
            Type = e.Type,
            IconUrl = e.Icon,
            Icons = icons,
            Dispatcher = dispatcher,
            Name = local ?? e.Name,
            Detail = local == null ? detail : string.Join(" · ", new[] { detail, e.Name }.Where(p => p.Length > 0)),
            Value = e.Value,
            Amount = money.Amount,
            CurrencyIcon = icon,
            CurrencyText = icon == null ? money.Symbol : "",
            PriceOpacity = e.LowData ? 0.6 : 1,
            TrendText = trend is { } t ? $"{(t > 0 ? "▲" : "▼")} {Math.Abs(t):0}%" : "",
            TrendBrush = trend > 0 ? UpBrush : DownBrush,
            ChangeSort = e.Change ?? 0,
            DataText = e.LowData ? Strings.Catalog_LowData : stash ? UiText.Format(Strings.Catalog_Listings, e.Liquidity.ToString("0", CultureInfo.InvariantCulture)) : "",
            DataBrush = e.LowData ? WarnBrush : QuietBrush,
            Liquidity = e.Liquidity,
        };
    }

    // Second line: base and links of a unique, level, quality and corruption of a gem.
    private static string Detail(PriceEntry e, LocalNames? names)
    {
        var parts = new List<string>();
        if (e.IsUnique && e.BaseType != null)
            parts.Add(names?.LocalBase(e.BaseType) ?? e.BaseType);
        if (e.Links is >= 5)
            parts.Add($"{e.Links}L");
        if (e.IsGem)
        {
            if (e.GemLevel is { } level)
                parts.Add(UiText.Format(Strings.Catalog_Level, level));
            if (e.GemQuality is { } quality)
                parts.Add(UiText.Format(Strings.Catalog_Quality, quality));
            if (e.Corrupted)
                parts.Add(Strings.Catalog_Corrupted);
        }
        else if (e.Variant != null && e.Links is not >= 5)
            parts.Add(e.Variant);
        return string.Join(" · ", parts);
    }
}
