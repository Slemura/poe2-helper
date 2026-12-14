using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace PoeHelper.App.Services;

// Ctrl+Alt+C in the game puts the item text on the clipboard: show the exact price, the farm verdict or a note.
public sealed class ClipboardController(
    ClipboardPriceCheck check, WindowMessages messages, PlatePresenter plate, HoverController hover, LiveStatus status,
    Lazy<ICraftItemInbox> craft, Lazy<IFarmItemCheck> farm, LevellingHints levelling, ILogger<ClipboardController> log)
{
    private int _copy;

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
        // A copy from the Russian client is read with English labels.
        var english = ClientText.ToEnglishLabels(text);
        if (!ClipboardPriceCheck.IsItemText(english))
            return;
        // A PoE 2 item with affixes goes to the craft tab (a rare one too: no price, but the breakdown is useful).
        var inCraft = game.Game == "poe2" && craft.Value.Offer(text);
        var copy = new CopyContext(game, AnchorNear(game), Cursor(), eventTs);
        var number = ++_copy;
        switch (check.Check(game.Game, english, inCraft))
        {
            case FarmItemCopied item:
                _ = farm.Value.CheckAsync(text, item.Kind, copy);
                break;
            case CopiedWithoutPrice note:
                if (note.Note == CopiedNote.PricesLoading)
                    log.LogInformation("Ctrl+Alt+C: prices are not loaded yet");
                var detail = CopiedNoteText.Format(note);
                ShowNote(detail, copy);
                if (game.Game == "poe2")
                    _ = AddLevellingAsync(text, detail, copy, number);
                break;
            case CopiedPriced priced:
                ShowPrice(priced, copy);
                break;
        }
    }

    // The note is shown at once; the levelling lines (bases from cache, the mod pool parsed once) follow it,
    // unless another copy came first.
    private async Task AddLevellingAsync(string text, string detail, CopyContext copy, int number)
    {
        try
        {
            var lines = await levelling.ForAsync(text);
            if (lines.Count == 0 || number != _copy)
                return;
            plate.ShowCopiedNote(detail + "\n" + string.Join("\n", lines.Select(l => "• " + l)), copy.Anchor, copy.Game.Screen, copy.Cursor,
                PlatePresenter.PinFor);
            log.LogInformation("Ctrl+Alt+C levelling: {Lines}", string.Join(" | ", lines));
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Ctrl+Alt+C levelling hint failed");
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
