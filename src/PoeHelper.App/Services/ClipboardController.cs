using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace PoeHelper.App.Services;

// Ctrl+Alt+C in the game puts the item text on the clipboard: show the exact price, the farm verdict or a note.
public sealed class ClipboardController(
    ClipboardPriceCheck check, WindowMessages messages, PlatePresenter plate, HoverController hover, LiveStatus status,
    Lazy<ICraftItemInbox> craft, Lazy<IFarmItemCheck> farm, ILogger<ClipboardController> log)
{
    public void Start() => messages.ClipboardUpdated += OnClipboardUpdated;

    public void ShowNote(string detail, CopyContext copy)
    {
        plate.ShowCopiedNote(detail, copy.Anchor, copy.Game.Screen, copy.Cursor);
        Report(detail);
    }

    public void Report(string result)
    {
        log.LogInformation("Ctrl+Alt+C: {Result}", result);
        status.Current = $"Ctrl+Alt+C: {result}";
    }

    private void OnClipboardUpdated(long eventTs)
    {
        // Only copies from the game: the clipboard of other programs is left alone.
        if (GameWindow.FromForeground() is not { } game)
            return;
        var text = ClipboardText.Read();
        if (text == null)
            return;
        // A copy from the Russian client is priced with English labels. Its item class stays Russian, so it never
        // reaches the farm check; craft still needs the English client.
        var localized = ClientText.IsRussian(text);
        var english = ClientText.ToEnglishLabels(text);
        if (!ClipboardPriceCheck.IsItemText(english))
            return;
        // A PoE 2 item with affixes goes to the craft tab (a rare one too: no price, but the breakdown is useful).
        var inCraft = game.Game == "poe2" && !localized && craft.Value.Offer(text);
        var copy = new CopyContext(game, AnchorNear(game), Cursor(), eventTs);
        switch (check.Check(game.Game, english, inCraft))
        {
            case FarmItemCopied item:
                _ = farm.Value.CheckAsync(text, item.Kind, copy);
                break;
            case CopiedWithoutPrice note:
                if (note.Note == CopiedNote.PricesLoading)
                    log.LogInformation("Ctrl+Alt+C: prices are not loaded yet");
                ShowNote(CopiedNoteText.Format(note), copy);
                break;
            case CopiedPriced priced:
                ShowPrice(priced, copy);
                break;
        }
    }

    private void ShowPrice(CopiedPriced priced, CopyContext copy)
    {
        var (query, answer) = (priced.Query, priced.Answer);
        plate.ShowPinnedPrice(query.View(answer), copy.Game.Game, copy.Anchor, copy.Game.Screen, copy.Cursor);
        var ms = Stopwatch.GetElapsedTime(copy.EventTs).TotalMilliseconds;
        log.LogInformation("Ctrl+Alt+C '{Title}' ({Rarity}) -> {Price}; clipboard to plate {Ms:0.0} ms",
            priced.Title, priced.Rarity, query.Format(answer), ms);
        status.Current = $"Ctrl+Alt+C: {query.Format(answer)}";
    }

    // Over the header when passive mode sees it near the cursor, otherwise over the cursor.
    private ScreenRect AnchorNear(GameWindow game)
    {
        var cursor = Cursor();
        return hover.LastHeader is { } h && h.DistanceTo(cursor.X, cursor.Y) < game.Height * 0.8
            ? h
            : new ScreenRect(cursor.X - 1, cursor.Y - 20, 2, 2);
    }

    private static Native.POINT Cursor()
    {
        Native.GetCursorPos(out var cursor);
        return cursor;
    }
}
