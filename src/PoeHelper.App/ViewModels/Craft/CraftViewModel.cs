using System.Globalization;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace PoeHelper.App.ViewModels.Craft;

// The craft tab (PoE 2): an item from Ctrl+Alt+C against the affix catalog of its class from poe2db.
public sealed partial class CraftViewModel : ObservableObject, ICraftItemInbox
{
    private readonly Dictionary<string, ModPool> _pools = [];
    private readonly CraftPricing _pricing;
    private readonly IDesktop _desktop;
    private readonly AppSettings _settings;
    private readonly ILogger<CraftViewModel> _log;
    private readonly DispatcherTimer _iconTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private int _loadVersion;
    // A class picked by hand: logged with the time until the tab is drawn.
    private System.Diagnostics.Stopwatch? _switch;
    private bool _settingPage;

    [ObservableProperty]
    private ModPage? _selectedPage;

    public CraftViewModel(CraftState state, AffixCatalogViewModel catalog, CraftItemViewModel item, CraftStepsViewModel steps,
        CraftPlanViewModel plan, CraftSandboxViewModel sandbox, CraftPricing pricing, IconCache icons, IDesktop desktop,
        SettingsService settings, ILogger<CraftViewModel> log)
    {
        (State, Catalog, Item, Steps, Plan, Sandbox) = (state, catalog, item, steps, plan, sandbox);
        (_pricing, _desktop, _settings, _log) = (pricing, desktop, settings.Current, log);
        state.RefreshRequested += Refresh;
        plan.Enabled = _settings.CraftPlan;
        plan.EnabledChanged += on => _settings.SaveCraftPlan(on);
        // Source icons arrive in a burst in the background: rebuild once it settles.
        _iconTimer.Tick += (_, _) =>
        {
            _iconTimer.Stop();
            Refresh(CraftRefresh.All);
        };
        var dispatcher = Dispatcher.CurrentDispatcher;
        icons.Loaded += () => dispatcher.BeginInvoke(() =>
        {
            if (!_pricing.IconsMissing)
                return;
            _iconTimer.Stop();
            _iconTimer.Start();
        });
    }

    public IReadOnlyList<PageChoice> Pages { get; } = ModPages.All.Select(p => new PageChoice(p, p.Label.Text())).ToList();
    public CraftState State { get; }
    public AffixCatalogViewModel Catalog { get; }
    public CraftItemViewModel Item { get; }
    public CraftStepsViewModel Steps { get; }
    public CraftPlanViewModel Plan { get; }
    public CraftPricing Pricing => _pricing;
    public CraftSandboxViewModel Sandbox { get; }

    public double? ItemWidth => _settings.CraftItemWidth;

    public static void SaveItemWidth(double? width) => AppSettings.SaveCraftItemWidth(width);

    public bool Offer(string itemText)
    {
        if (CraftItem.Parse(itemText) is not { } item || ModPages.For(item) is not { } page)
            return false;
        Show(item, page);
        return true;
    }

    [RelayCommand]
    private void Paste()
    {
        var text = _desktop.PastedText();
        if (text == null || CraftItem.Parse(text) is not { } item)
        {
            State.Status = Strings.Craft_NoItemText;
            return;
        }
        if (ModPages.For(item) is not { } page)
        {
            State.Status = UiText.Format(Strings.Craft_NoAffixesForClass, item.ItemClass);
            return;
        }
        if (!CraftItem.HasAdvancedMods(text) && item.Rarity != "Normal")
            State.Status = Strings.Craft_NeedAdvancedCopy;
        Show(item, page);
    }

    private void Show(CraftItem item, ModPage page)
    {
        Sandbox.Reset();
        State.Item = item;
        _settingPage = true;
        SelectedPage = page;
        State.Quiet = true;
        State.IlvlText = item.ItemLevel > 0 ? item.ItemLevel.ToString(CultureInfo.InvariantCulture) : "";
        State.Quiet = false;
        _settingPage = false;
        _ = LoadPoolAsync(page);
    }

    partial void OnSelectedPageChanged(ModPage? value)
    {
        State.Page = value;
        if (_settingPage || value == null)
            return;
        // Another class picked by hand: the parsed item and the sandbox no longer apply.
        Sandbox.Leave();
        _switch = System.Diagnostics.Stopwatch.StartNew();
        if (State.Item != null && ModPages.For(State.Item)?.Id != value.Id)
            State.Item = null;
        _ = LoadPoolAsync(value);
    }

    private async Task LoadPoolAsync(ModPage page)
    {
        var version = ++_loadVersion;
        if (!_pools.TryGetValue(page.Id, out var pool))
        {
            State.Pool = null;
            Refresh(CraftRefresh.All);
            State.Status = UiText.Format(Strings.Craft_LoadingMods, page.Label.Text());
            try
            {
                // Parsing a page (hundreds of mods) on the UI thread would stall it.
                pool = await Task.Run(() => Poe2DbClient.LoadModsAsync(page.Id, AppPaths.Poe2DbCache, AppPaths.Poe2DbMaxAge));
                _pools[page.Id] = pool;
                _log.LogInformation("poe2db {Page}: {Normal} normal, {Desecrated} desecrated, {Essence} essence mods",
                    page.Id, pool.Normal.Count, pool.Desecrated.Count, pool.Essence.Count);
            }
            catch (Exception e)
            {
                _log.LogError(e, "poe2db {Page} could not be loaded", page.Id);
                if (version == _loadVersion)
                    State.Status = UiText.Format(Strings.Craft_ModsFailed, page.Label.Text(), e.Message);
                return;
            }
        }
        if (version != _loadVersion)
            return;
        State.Pool = pool;
        var loaded = _switch?.ElapsedMilliseconds;
        Refresh(CraftRefresh.All);
        if (_switch is { } watch)
        {
            _switch = null;
            var built = watch.ElapsedMilliseconds;
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
                _log.LogInformation("Craft page {Page}: mods ready in {Loaded} ms, tab built in {Built} ms, drawn in {Drawn} ms",
                    page.Id, loaded, built - loaded, watch.ElapsedMilliseconds - built));
        }
    }

    private void Refresh(CraftRefresh what)
    {
        if (what == CraftRefresh.Layout)
            return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var analysis = State.Analysis();
        if (what == CraftRefresh.Steps)
        {
            Steps.Show(analysis);
            return;
        }
        if (what == CraftRefresh.Catalog)
        {
            Catalog.Show(analysis);
            return;
        }
        if (what == CraftRefresh.All)
            _pricing.IconsMissing = false;
        Item.Show(analysis, Sandbox.Previous);
        if (what == CraftRefresh.All)
            Sandbox.Show();
        var item = watch.ElapsedMilliseconds;
        Plan.Show(analysis);
        var plan = watch.ElapsedMilliseconds;
        Steps.Show(analysis);
        var steps = watch.ElapsedMilliseconds;
        if (what == CraftRefresh.All)
            Catalog.Show(analysis);
        // Slow rebuilds only, with their parts, to find what stalls the window.
        if (watch.ElapsedMilliseconds >= 100)
            _log.LogInformation("Craft refresh {What}: {Total} ms (item {Item}, plan {Plan}, steps {Steps}, catalog {Catalog})",
                what, watch.ElapsedMilliseconds, item, plan - item, steps - plan, watch.ElapsedMilliseconds - steps);
    }
}

public sealed record PageChoice(ModPage Page, string Label);
