using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PoeHelper.App.ViewModels;
using PoeHelper.Application.Farming;
using PoeHelper.Application.Ports;
using PoeHelper.Infrastructure.Logging;
using PoeHelper.Infrastructure.Time;

namespace PoeHelper.App.Composition;

public static class AppHost
{
    public static IHost Build(FileLog log)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Logging.ClearProviders().AddProvider(new FileLoggerProvider(log)).SetMinimumLevel(LogLevel.Information);
        var services = builder.Services;
        services.AddSingleton(log);
        AddApplication(services);
        AddUi(services);
        return builder.Build();
    }

    private static void AddApplication(IServiceCollection services)
    {
        services.AddSingleton(sp => new JsonSettingsFile(AppPaths.SettingsFile, sp.GetRequiredService<ILogger<JsonSettingsFile>>()));
        services.AddSingleton<ILeagueSettings, LeagueSettings>();
        services.AddSingleton<IPriceSource>(_ => new NinjaPriceSource(AppPaths.NinjaCache));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ILocalNamesSource>(_ => new TradeNamesSource(AppPaths.NamesCache, AppPaths.NamesMaxAge));
        services.AddSingleton<PriceCatalog>();
        services.AddSingleton<ClipboardPriceCheck>();
        services.AddSingleton<IFarmModSource>(_ => new Poe2DbFarmModSource(AppPaths.Poe2DbCache, AppPaths.Poe2DbMaxAge));
        services.AddSingleton<IFarmPresetStore>(_ => new JsonFarmPresetStore(AppPaths.FarmPresets));
        services.AddSingleton<IFarmTradeSearch>(_ => new TradeFarmSearch(AppPaths.TradeCache));
        services.AddSingleton<FarmLibrary>();
    }

    private static void AddUi(IServiceCollection services)
    {
        services.AddSingleton<IconCache>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<LiveStatus>();
        services.AddSingleton<PlatePresenter>();
        services.AddSingleton<WindowMessages>();
        services.AddSingleton<HoverController>();
        services.AddSingleton<ClipboardController>();
        services.AddSingleton<ZoneHintsController>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<CatalogViewModel>();
        services.AddSingleton<PlateViewModel>();
        services.AddSingleton<DebugViewModel>();
        services.AddSingleton<IDesktop, Desktop>();
        services.AddSingleton<FarmStatus>();
        services.AddSingleton<FarmModCatalog>();
        services.AddSingleton<FarmPartsViewModel>();
        services.AddSingleton<FarmModsViewModel>();
        services.AddSingleton<FarmRegexViewModel>();
        services.AddSingleton<FarmViewModel>();
        services.AddSingleton<CraftGoals>();
        services.AddSingleton<CraftState>();
        services.AddSingleton<CraftPricing>();
        services.AddSingleton<AffixCatalogViewModel>();
        services.AddSingleton<CraftItemViewModel>();
        services.AddSingleton<CraftStepsViewModel>();
        services.AddSingleton<CraftUpgradeViewModel>();
        services.AddSingleton<CraftPlanViewModel>();
        services.AddSingleton<CraftSandboxViewModel>();
        services.AddSingleton<CraftViewModel>();
        services.AddSingleton<LevellingNoticeController>();
        services.AddSingleton<LevellingHints>();
        services.AddSingleton<LevellingViewModel>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddSingleton<ICraftItemInbox>(sp => sp.GetRequiredService<CraftViewModel>());
        services.AddSingleton<IFarmItemCheck, FarmCopyCheck>();
        AddLazy<ICraftItemInbox>(services);
        AddLazy<IFarmItemCheck>(services);
        AddLazy<FarmViewModel>(services);
    }

    // Lazy, so a service used by the main window can reach handlers that live in it.
    private static void AddLazy<T>(IServiceCollection services) where T : notnull =>
        services.AddSingleton(sp => new Lazy<T>(sp.GetRequiredService<T>));
}
