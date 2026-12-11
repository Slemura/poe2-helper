# PoE Helper

[Русская версия](README.ru.md)

A Windows overlay for **Path of Exile 1 and 2**: item prices under the cursor, a crafting advisor and a waystone/tablet
farming helper for PoE 2. Prices come from [poe.ninja](https://poe.ninja), affix data from [poe2db.tw](https://poe2db.tw).

The app interface is in Russian; the game client should be English. With a Russian client, hover and Ctrl+Alt+C prices
and crafting work experimentally (choose the client language on the plate tab); farming and zone hints need the English
client.

![Price plates](docs/images/plates.png)

## Features

- **Hover prices.** While the game is in the foreground the app grabs the game window ~15 times per second, finds the
  tooltip header near the cursor, reads it with Windows OCR and shows the poe.ninja price on a plate next to the
  tooltip. Currency, fragments, essences, uniques and gems are priced; rare, magic and normal items are not.
  The app never reads game memory and never sends input to the game.
- **Ctrl+Alt+C.** The game copies the item text to the clipboard; the app shows the exact price: stack total,
  links, gem level, quality and corruption. In PoE 2 cut gems are priced as the uncut gem they are made from.
- **Craft tab (PoE 2).** Breaks an item down against the affix catalog of its class (tiers, weights, chances on this
  item level). Mark target mods and get:
  - the next step: every orb, omen, essence and bone with its chance, risk and cost per hit;
  - a plan to reach all targets, with Fracturing Orb and Divine Orb stages, next to the scheme players follow by hand;
  - where to start a finishing craft: which rare items of the same base, already holding all targets but one or two,
    are the cheapest to finish, to know what to buy on trade;
  - a sandbox to try actions on a copy of the item.
- **Farm tab (PoE 2).** Presets of wanted and banned waystone/tablet mods turn into a stash search regex,
  a trade search link and a "fits / does not fit" verdict on Ctrl+Alt+C.
- **Zone hints (PoE 2 campaign).** On entering a zone the app shows layout notes and images, detected from the
  game log (`Client.txt`). Ctrl+Alt+Z hides the hint until the next zone.

![Craft tab](docs/images/craft.png)

![Farm tab](docs/images/farm.png)

## Requirements

- Windows 10 2004 or later, or Windows 11.
- English game client in **Windowed Fullscreen** or Windowed mode (overlays cannot cover exclusive fullscreen).
- 4K, 1440p or 1080p with the default in-game UI scale.
- English Windows OCR. If the app reports it missing, run in an elevated PowerShell:

  ```powershell
  Add-WindowsCapability -Online -Name "Language.OCR~~~en-US~0.0.1.0"
  ```

## Install

Download `PoeHelper.zip` from [Releases](../../releases), unpack it and run `PoeHelper.exe`. It is a self-contained
single file: .NET does not need to be installed. Windows SmartScreen may warn about an unknown publisher.

Settings, caches and logs live in `%LOCALAPPDATA%\PoeHelper`.

## Build

Requires the .NET 8 SDK.

```powershell
dotnet build -c Release
dotnet run -c Release --project src/PoeHelper.App
```

Single-file release build:

```powershell
dotnet publish src/PoeHelper.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/PoeHelper
```

## Tests

```powershell
dotnet test tests/PoeHelper.Tests -c Release
```

The tests run offline on fixtures in `tests/PoeHelper.Tests/Fixtures`. Crafting and farming results are compared with
approved snapshots in `tests/PoeHelper.Tests/Snapshots`; set `ACCEPT_SNAPSHOTS=1` to accept new ones.
Recognition tests over a screenshot corpus (`Category=Corpus`) are skipped when `corpus/` is absent.

## Releases

Releases are built by GitHub Actions ([release.yml](.github/workflows/release.yml)). Keep the changes of the next
version at the top of `CHANGELOG.md` under an unreleased section (`## Не выпущено`); the release notes are taken from it.

**From GitHub:** Actions → Release → Run workflow (branch `main`), enter the version, e.g. `0.6.0`. The workflow sets
`<Version>` in `src/PoeHelper.App/PoeHelper.App.csproj`, renames the unreleased section to `## 0.6.0 — DD.MM.YYYY`,
runs the tests, builds `PoeHelper.exe`, then pushes the "Release v0.6.0" commit with the `v0.6.0` tag and creates
the GitHub release with `PoeHelper.zip`. Nothing is pushed if a step fails.

**From a local tag:** do the same edits by hand or with `./tools/release/Set-ReleaseVersion.ps1 -Version 0.6.0`,
commit, then:

```powershell
git tag v0.6.0
git push origin main v0.6.0
```

The workflow checks that the tag matches `<Version>` and that `CHANGELOG.md` has the section of that version.
If it fails after the tag was pushed, fix the problem and move the tag: `git tag -f v0.6.0`, `git push -f origin v0.6.0`.

## Architecture

Clean Architecture with MVVM in the WPF layer. Dependencies point inwards and are checked by tests,
as is the 300-line limit per type.

```mermaid
flowchart LR
    App["PoeHelper.App<br/>WPF, MVVM, composition root"] --> Infrastructure
    App --> Application
    Infrastructure["PoeHelper.Infrastructure<br/>capture, OCR, HTTP, storage"] --> Application
    Application["PoeHelper.Application<br/>use cases and ports"] --> Domain
    Infrastructure --> Domain
    Domain["PoeHelper.Domain<br/>pricing, crafting, farming, zones"]
```

| Project | Contents |
|---|---|
| `src/PoeHelper.Domain` | Pure model, no I/O: price index and queries, item parsing, craft step evaluation and planning, farm presets and regex, zone guide |
| `src/PoeHelper.Application` | Use cases (hover and clipboard price checks, price catalog) and ports they depend on |
| `src/PoeHelper.Infrastructure` | Windows.Graphics.Capture, tooltip detection and Windows OCR, poe.ninja, poe2db and trade clients, file storage, logging |
| `src/PoeHelper.App` | WPF views and view models (CommunityToolkit.Mvvm), overlays, Generic Host with DI |
| `tools/PoeHelper.Collector` | Developer tool that records labelled tooltip screenshots for the recognition corpus |
| `tools/ui-scripts` | UI Automation scripts that drive the app and take screenshots |
| `tests/PoeHelper.Tests` | xUnit tests, snapshot tests (Verify) and architecture tests |

## Data sources and fair use

- Prices: [poe.ninja](https://poe.ninja). Data is downloaded at startup and every 30 minutes and cached locally.
- Affixes: [poe2db.tw](https://poe2db.tw), CC BY-NC-SA 4.0. One class page at a time, cached for 7 days.
- Trade search: the official [pathofexile.com](https://www.pathofexile.com/trade2) trade API, within its rate limits.
- Zone notes and layout images: [Path of Levelling 2](https://github.com/Kami-Guru/path-of-levelling-2), MIT.

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.

## License

[MIT](LICENSE). Third-party data and images keep their own licenses.
