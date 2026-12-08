# Ruedi

A keyboard-first app launcher for Windows 11, built with WinUI 3 (Windows App SDK 2.6) and .NET 10. It is the spiritual
successor of [ueli](https://github.com/oliverschwendener/ueli).

![Ruedi open over the desktop with an empty search box, listing installed apps in its Apps section](docs/example.png)

**A personal project.** I build Ruedi for my own use, and it does what I need. I'm not developing it for others and make no promises about features, fixes, support or releases. You can open issues and pull requests, but I may not respond to them or merge them.

**100% vibe coded.** Every line of Ruedi was written by AI. I don't understand a single line of the code, and I have no intention of doing so. So don't ask me how something works. It's open source so you can copy it and change it to fit your own needs. See [License](#license).

## Installation

Get Ruedi from the [Microsoft Store](https://apps.microsoft.com/detail/9n69qpbr8zkj), or install it from the command line with [winget](https://learn.microsoft.com/windows/package-manager/winget/), which
gets it from the Store as well:

```powershell
winget install --id 9N69QPBR8ZKJ --source msstore
```

Either way, the Store keeps it up to date. To build and run it from source instead, see [Run](#run).

## Features

- Runs in the background with a tray icon, light or dark to match the taskbar. Press **Alt+Space** to open it.
- Start typing right away. Results filter on each keystroke.
- **↑/↓** (or PageUp/PageDown) to move, **Enter** to launch, **Esc** to close. Clicking outside the window also closes it. **Ctrl+,** opens settings.
- With an empty search the launcher lists all results. To see only the search bar until you type, set General → **When the
  search is empty** to **Show only the search bar**; **↓** then shows the list without typing.
- Drag the search field (around the text) or the footer to move the window. It opens there again, as long as the mouse is on
  that monitor; on another monitor it opens in its usual spot, centered in the upper part. Tray menu → **Reset window position**
  puts it back there and opens it.
- Lists the same apps as Start's "All apps" (classic and Microsoft Store apps), with the same names and icons.
- Finds the **bookmarks** of Microsoft Edge, Google Chrome, Brave, Vivaldi, Opera and Opera GX (every profile), by title or by address. Each one shows
  its site next to the title and the icon of the browser it comes from, or, if chosen in the settings, the website's own
  icon (favicon) from the browser's cache. **Enter** opens it in the default browser,
  **Ctrl+Shift+C** copies the URL; the action panel also has **Copy name**. A page bookmarked in several browsers shows once.
  Only web pages (`http`/`https`) are listed, not bookmarklets or browser-internal pages. Changes in the browser show up
  within a second or two.
- Finds **Windows Settings pages** (76 of them: Bluetooth, Display, Wi-Fi, Taskbar, Installed apps, …) by their name as the Settings
  app shows it, or by other words for them: "dark mode" finds **Colors**, "wallpaper" **Background**, "uninstall" **Installed apps**.
  Each shows its group in Settings next to the title. **Enter** opens the page, **Ctrl+Shift+C** copies its `ms-settings:` link.
- **Calculates:** typing `12*7` shows **84** as the top result; **Enter** copies it, **Ctrl+Shift+C** copies `12*7 = 84`. Knows
  `+ - * / ^` (also `×` `÷`), parentheses and signs; results are rounded to 10 decimals, so `0.1*3` is `0.3`. A comma works as the
  decimal point unless your number format groups thousands with it. A plain number or an unfinished expression shows nothing.
- **Converts units:** `100 km in m` shows **100000 m** as the top result; **Enter** copies the number, **Ctrl+Shift+C** copies
  `100 km = 100000 m`. Length, mass, volume, area, temperature, speed, time and data sizes, written as symbols (`km`, `°F`, `GiB`)
  or as words in English or German (`miles`, `Meilen`, `Zoll`, `Grad Celsius`). Between the two units goes `in`, `to`, `nach` or
  `->`; `12 in in cm` works too. Where usage differs, one meaning is fixed: `m` is meters (minutes are `min`), `gal`/`qt`/`pt`
  are US units, `kB` is 1000 bytes (`KiB` is 1024).
- **Searches files and folders** in a search of its own, so they don't crowd the main search: choose **Search files and
  folders** (or type "files", "folder", "Dateien" …) and press **Enter**. Inside, every word you type must start a word of
  the file name (`bud 26` finds `Budget 2026.xlsx`); results come from the Windows Search index (what File Explorer's search
  box finds, in the locations Settings → Privacy & security → Searching Windows indexes), with their own icons and named as
  Explorer names them. **Enter** opens, **Ctrl+Shift+E** shows in File Explorer, **Ctrl+Shift+C** copies the path; the
  action panel also has **Copy name**. **Esc**, **Backspace** in the empty search box or the back button return to the main
  search.
- **Searches the web** with **Google**, **DuckDuckGo** or **Brave Search**, each in a search of its own: the main search
  lists **Search Google**, **Search DuckDuckGo** and **Search Brave Search** (also found by "web", "internet" …; Settings →
  Web search chooses which engines are on). Inside one, the first result searches for exactly what you typed, and the
  engine's suggestions follow as you type. **Enter** opens the engine's results page in the default browser, **Ctrl+Shift+C**
  copies the link. Only inside an engine's search is anything sent to it: what you type there, for its suggestions (after
  a short pause in typing; without a connection, the typed query still works).
- **Translates with DeepL**, in a search of its own: choose **Translate with DeepL** (or type "translate", "übersetzen" …)
  and press **Enter**, then type into the input box; the translation appears in the box below it. Two drop-downs in the
  header pick the languages: the source language (**Ctrl+Shift+L**), "Detect language" unless you pick one, and the
  target language (**Ctrl+L**), preset to the Windows display language; Settings → Translator can preset others. **Ctrl+Enter** copies the translation,
  **Ctrl+Shift+C** copies "original → translation", **Ctrl+Shift+Enter** opens it on DeepL's website. Needs a DeepL API
  key (the free plan translates 500,000 characters a month), entered under Settings → Translator and kept in Windows'
  Credential Manager, not in `settings.json`. Without one, the translator shows a notice whose button opens that page; a
  rejected key, a used-up quota or no connection each get their own notice. What you type there is sent to DeepL after a short pause.
- **Converts colors:** `#ff8800` shows the color as **rgb(255, 136, 0)**, **hsl(32, 100%, 50%)**, **hsv(32, 100%, 100%)**,
  **cmyk(0%, 47%, 100%, 0%)** and, last, the typed notation written cleanly (**#ff8800**), each with a swatch of the color;
  **Enter** copies the value. Reads hex (`#f80`, `#ff8800`, `#ff880080`; without `#` only 6 or 8 digits that mix numbers
  and letters, so `123456` stays a number), `rgb()`/`rgba()`, `hsl()`/`hsla()`, `hsv()`/`hsb()` and `cmyk()`, with commas
  or CSS's spaces and slash (`rgb(255 136 0 / 50%)`). Alpha carries over to HEX, RGB and HSL. CMYK is the plain formula,
  without a print color profile.
- **System commands:** **Lock**, **Sleep**, **Sign out**, **Restart**, **Shut down**, **Switch to dark mode** / **Switch to
  light mode** (only the one that changes something; sets the mode for apps and Windows, like Settings → Personalization →
  Colors) and **Empty Recycle Bin**, found by name or by other words for them ("power off", "reboot", "log out", "trash").
  **Enter** runs the command; the ones that close your apps or delete files (sign out, restart, shut down, empty the
  Recycle Bin) ask first.
- **Ruedi's own commands:** **Open Ruedi settings**, **Reset launcher position** and **Quit Ruedi**, found by name or by
  other words for them ("exit", "preferences", "center"). **Enter** runs the command; quitting asks first (**Enter**
  confirms, **Esc** cancels).
- **Ctrl+K** (or right-click, the Menu key, Shift+F10) opens an action panel for the selected app. Type to filter actions:

  | Action | Shortcut | Available for |
  | --- | --- | --- |
  | Open | Enter | all apps |
  | Run as administrator | Ctrl+Shift+Enter | `.exe`, `.msc`, `.bat`, `.cmd` |
  | Show in File Explorer | Ctrl+Shift+E | classic apps whose target file exists |
  | Properties | Alt+Enter | classic apps whose target file exists |
  | Add to / Remove from favorites | Ctrl+D | all apps |
  | Copy name | – | all apps |
  | Copy path | Ctrl+Shift+C | classic apps with a file target |
  | Copy app ID | – | apps with a real AppUserModelID |
  | Hide from results | Ctrl+H | all apps |

  The shortcuts also work directly from the search box, without opening the panel.
- **Favorites** (Ctrl+D) get their own **Favorites** section at the top. With an empty search it lists all favorites; while typing,
  the matching ones (ranked by match quality); when no favorite matches, the section disappears. Stored in `settings.json`
  (`favorites`). Below it, every search source has its own section, titled with its name; while typing, the one with the best
  match comes first. To get one **Results** list instead, ranked across all sources with the best match first, set General →
  **Group search results** to **One list**. Favorites keep their own section either way, and inside a search of its own (files,
  web, …) the results stay under their source's name.
- **Hiding** (Ctrl+H, or **Hide from results** in the action panel) removes a result from the launcher for good: from every
  search, and from the favorites. For a few seconds the footer offers **Ctrl+Z** to undo. Settings → **Hidden results** lists
  everything hidden, named as its source names it now (or by its ID, if the source no longer has it), each with **Show again**.
  Works for every source; not for one-off results like a calculation. Stored in `settings.json` (`hidden`, IDs only).
- Settings (tray menu → **Settings**, or **Ctrl+,**), laid out like the Windows Settings app with a sidebar. **General**: activation shortcut, start with Windows, language, app theme, window backdrop (Mica, Mica Alt, Acrylic, None), the size of the search results (small, medium, large), whether results are grouped by search source or shown in one list, how loose fuzzy matches are and whether matches are highlighted (see Search ranking). Below it, every search source has its own page with a switch that turns it off (its results disappear from the launcher) and its own settings: for **Bookmarks**, browser or website icons and which browsers to read. Changes apply immediately; a launcher that is open stays open behind the settings window, so they show up in it right away.
- Available in English, German and Swiss German. By default the language follows the Windows display language; any other language falls back to English. Settings → General → **Language** picks one instead; it takes effect after a restart, which the settings window offers right there. Number and date formats keep following the Windows region settings.

## Run

Requires the .NET 10 SDK and the [winapp CLI](https://github.com/microsoft/WinAppCli).

```bash
cd src/Ruedi
winapp run
```

`winapp run` builds the app, registers it as a packaged (MSIX) development app and launches it with package identity.
Starting it again while it is running just shows the launcher (single instance). Use **Quit Ruedi** in the tray menu to exit.

## Test

Unit tests (also run by CI on every push, with warnings treated as errors):

```bash
dotnet test Ruedi.sln
```

That runs the core tests (`tests/Ruedi.Tests`) and each feature's own tests (`features/<Feature>/Ruedi.<Feature>.Tests`).
The core tests also check the repository's own rules: which projects may reference which, and that every
`Strings.txt` is well-formed and matches its generated `.resw` files.

CI also checks formatting (`dotnet format Ruedi.sln --verify-no-changes`; `dotnet format Ruedi.sln` fixes it). To run
the same checks (formatting, build, tests) before every push, enable the versioned hook once per clone:

```bash
git config core.hooksPath .githooks
```

Smoke test of the real app (builds, starts it with `winapp run` and drives it via UI automation; takes 1–2 minutes,
don't touch keyboard or mouse meanwhile; your settings and clipboard are restored afterwards):

```bash
pwsh tests/smoke.ps1
```

## Layout

| Path | What |
| --- | --- |
| `src/Ruedi.Core` | UI-independent logic shared by everything: the search-source contract (`ISearchProvider`, `SearchResult`, `ResultAction`), querying and ranking across sources (`SearchAggregator`, `SearchRanking`), keyboard routing (`LauncherKeyMap`), action rules (`LauncherActions`, `ActionPolicy`), numbers as users write them (`UserNumbers`), hotkey parsing, settings. Knows no feature. |
| `src/Ruedi.Platform` | Windows helpers shared by the app and the features: shell icons (`ShellIcons`), an STA thread (`StaWorker`), clipboard, foreground permission, a feature's own strings (`FeatureStrings`). Knows no feature. |
| `src/Ruedi` | WinUI 3 app: launcher window, view models, tray/hotkey host. Registers the features in `App.xaml.cs`, the only place that knows them. |
| `features/Apps` | Installed apps: `Ruedi.Apps.Core` (which actions an app gets; pure, tested), `Ruedi.Apps` (`AppsProvider`, shell:AppsFolder enumeration, launching, action execution, its strings), `Ruedi.Apps.Tests` |
| `features/Bookmarks` | Browser bookmarks: `Ruedi.Bookmarks.Core` (browsers, parsing, results, actions, which favicon a page shows; pure, tested), `Ruedi.Bookmarks` (`BookmarksProvider`: reading, watching, browser icons, favicons from the `Favicons` databases, opening, its strings), `Ruedi.Bookmarks.Tests` |
| `features/WindowsSettings` | Windows Settings pages: `Ruedi.WindowsSettings.Core` (the page list, results, actions; pure, tested), `Ruedi.WindowsSettings` (`WindowsSettingsProvider`: titles and keywords in the user's language, opening, the Settings app's icon, its strings), `Ruedi.WindowsSettings.Tests` |
| `features/Calculator` | The calculator: `Ruedi.Calculator.Core` (evaluating with [NCalc](https://github.com/ncalc/ncalc), which only gets plain arithmetic; number formats, the answer and its actions; pure, tested), `Ruedi.Calculator` (`CalculatorProvider`: copying, the Calculator app's icon, its strings), `Ruedi.Calculator.Tests` |
| `features/Conversions` | Unit conversion: `Ruedi.Conversions.Core` (the units and how they are written, reading "<number> <unit> in <unit>", converting with [UnitsNet](https://github.com/angularsen/UnitsNet), the answer and its actions; pure, tested), `Ruedi.Conversions` (`ConversionsProvider`: copying, the icon, its strings), `Ruedi.Conversions.Tests` |
| `features/Files` | Files and folders: `Ruedi.Files.Core` (what is typed → a Windows Search index query, the index's rows → results with real paths and Explorer's names, the actions; pure, tested), `Ruedi.Files` (`FilesProvider`: querying the index through OLE DB (`Search.CollatorDSO`), its scope, opening, revealing, copying, the files' own icons, its strings), `Ruedi.Files.Tests` |
| `features/WebSearch` | Web search: `Ruedi.WebSearch.Core` (the engines, their results and suggestion URLs, reading suggestions, an engine as a scope, what a search inside one shows, the actions; pure, tested), `Ruedi.WebSearch` (`WebSearchProvider`: one scope per enabled engine, fetching suggestions after a pause in typing, opening, copying, the engines' icons (embedded PNGs rendered from the SVGs in `Assets`), its strings), `Ruedi.WebSearch.Tests` |
| `features/Translator` | Translation with DeepL: `Ruedi.Translator.Core` (the source and target languages and the default target, DeepL's API (endpoint, request, answer, errors), the scope with its two language choices, translations and hints, the actions; pure, tested), `Ruedi.Translator` (`TranslatorProvider`: the API key setting, asking DeepL after a pause in typing, copying, opening the website, DeepL's logo (an embedded PNG rendered from the SVG in `Assets`), its strings), `Ruedi.Translator.Tests` |
| `features/Colors` | Color conversion: `Ruedi.Colors.Core` (reading the notations, converting through sRGB, writing them, the results, the swatch icon drawn from the color; pure, tested), `Ruedi.Colors` (`ColorsProvider`: copying, its strings), `Ruedi.Colors.Tests` |
| `features/SystemCommands` | System commands: `Ruedi.SystemCommands.Core` (the commands, which ones ask first, which theme switch is offered, matching; pure, tested), `Ruedi.SystemCommands` (`SystemCommandsProvider`: locking, sleep, `shutdown.exe` for signing out, restarting and shutting down, the theme in the registry (`SystemTheme`), emptying the Recycle Bin, icons, its strings), `Ruedi.SystemCommands.Tests` |
| `tests/Ruedi.Tests` | xUnit tests for the core library |
| `tests/smoke.ps1` | End-to-end smoke test of the running app (`winapp run` + `winapp ui`) |
| `tools/Update-Strings.ps1` | Regenerates every project's `.resw` files from its `Strings.txt` (English/German) |
| `tools/New-StorePackage.ps1` | Builds the Microsoft Store upload (unsigned, self-contained `.msixbundle`, x64/ARM64/x86) into `artifacts/store` (see [docs/store/RELEASING.md](docs/store/RELEASING.md)) |
| `build/*.props` | Shared settings for the Windows libraries and the test projects |
| `.github/workflows/ci.yml`, `Directory.Build.props`, `global.json`, `.editorconfig` | CI and strict, reproducible builds |
| `.github/workflows/store.yml` | Builds the Store upload for a tag, started by hand |
| `docs/store/RELEASING.md` | How to release to the Microsoft Store |
| `.githooks/pre-push` | Runs CI's checks (formatting, build, tests) before a push; enable with `git config core.hooksPath .githooks` |
| `.github/renovate.json` | Weekly dependency update PRs (Renovate); minor and patch updates merge themselves once CI passes |

Features are independent: a feature project references only `Ruedi.Core`, `Ruedi.Platform` and its own `.Core`
project, never another feature, and a `.Core` project references only `Ruedi.Core`; `ArchitectureTests` fails the test
run otherwise. Removing a feature means deleting its
folder, its two lines in `App.xaml.cs` and `Ruedi.csproj`, and its three projects in `Ruedi.sln`.

## How it works

- **Search sources:** everything in the result list comes from an `ISearchProvider` (registered in `App.xaml.cs`). A provider
  returns `SearchResult`s (with an ID namespaced by the provider, e.g. `apps:<AUMID>`), declares the actions each result gets
  (title, glyph, shortcut, whether it opens something or copies, and optionally a question to ask first, which the launcher
  shows in a dialog however the action is started), runs them, and loads icons by key. The launcher adds the
  favorite toggle and handles the keyboard, the action panel and favorites generically. There are eleven providers: installed apps, browser bookmarks, files and folders, web search and the translator (each in a scope of its own), Windows Settings pages, the calculator, unit conversion, color conversion, system commands and Ruedi's own commands. Ruedi's commands (`RuediCommandsProvider`) live in the app rather than in a feature, since running them needs the app; their list is in `Ruedi.Core/Commands` (tested). Everything with a title and keywords (commands, scope entries, Windows Settings pages) is matched by `TitleKeywordSearch` (see Search ranking).
- **Scopes:** a source that would crowd the main search (files, the web) declares searches of its own
  (`ISearchProvider.Scopes`: per scope an ID, a name, title, placeholder, keywords and icon; one for files, one per engine
  for the web). It isn't asked in the main search; the aggregator lists an entry per scope there instead (in its section,
  found by title or keyword like commands, a favorite or hidden like any result). **Enter** on an entry
  (`LauncherActions.EnterScope`) switches the launcher to that scope: only its source answers, asked with the scope
  (`QueryAsync(scope, query, …)`), the header shows a back button and the scope's name, and **Esc**, **Backspace** in an
  empty search box or the back button return to the main search as it was. The launcher always reopens in the main
  search. A source can update what a scope shows by raising `ResultsChanged` (the web search does when suggestions
  arrive). Nothing about scopes is specific to a source.
- **Layouts:** a scope says how the launcher shows it (`SearchScope.Layout`); the launcher knows each layout, a source only
  picks one. `ScopeLayout.List` (the default) is the result list under the search line. `ScopeLayout.TextEditor` (the
  translator) replaces both with a multi-line input box and a read-only output box: what is typed is the query, the first
  result's title is the output (its subtitle the label above it), and a result marked `SearchResult.IsNotice` (a
  "key missing" hint) shows as a notice bar with a button for its main action instead. **Enter** makes a new line and
  **Tab** moves between the boxes; **Ctrl+Enter** runs the main action, **Esc** goes back, and **Ctrl+K**, **Ctrl+L** and
  the result's own shortcuts work as in the list (`LauncherKeyMap.ForEditor`, tested). A new layout is an enum value, an
  area in `LauncherWindow.xaml` shown for it, and its keys in `LauncherKeyMap`.
- **Feature settings:** each provider also has a description and a glyph, and can describe settings of its own (`ISearchProvider.Settings`,
  a `ChecklistSetting` or a `ChoiceSetting`) with localized texts. The settings window draws one sidebar page per provider from that: an on/off switch
  every source gets, then its settings. Values live in the source's own object in `settings.json` (`features.<provider id>`), read and
  written through `FeatureSettings` (Core), which saves right away and raises `Changed`. A source that is off isn't queried.
  A `SecretSetting` (an API key) is a password field whose value goes to Windows' Credential Manager (`ISecretStore`,
  resource "Ruedi"), never into `settings.json`. A result can offer `LauncherActions.OpenSourceSettings` (e.g. a "key
  missing" hint): the launcher then opens the settings window on its source's page. A scope can carry options
  (`SearchScope.Choices`, e.g. a source and a target language), shown as drop-downs next to the scope's name in their
  order. **Ctrl+L** opens the main one (`ScopeChoice.IsMain`, else the first; the footer shows its hint), **Ctrl+Shift+L**
  the first other one. The source reads the picked values from the scope it's asked with (`SearchScope.ValueOf(id)`).
- **Querying and ranking:** `SearchAggregator` (Core) sends each query to all providers at once and publishes a `SearchSnapshot`
  (favorites first, then one section per source, the best match leading, or one list of all of them, `ResultGrouping`). A result can bring its own score instead of
  being ranked by its title (`SearchResult.Score`): the answers of the calculator and of unit conversion use `SearchRanking.AnswerScore`, above any title match, and
  can't be a favorite (`CanBeFavorite`). The footer names what **Enter** does to the selected result. A provider can ask for a debounce (`QueryDelay`) when
  querying costs something; a newer keystroke cancels older queries. Sources that answer from memory, like apps, answer before
  the keystroke is processed, so typing never shows an intermediate list. A slow source's previous results stay while they still
  match, and a failing source shows no results without affecting the others.
- **App discovery:** enumerates `shell:AppsFolder` (the virtual folder Start's "All apps" is built from) on a dedicated STA thread.
  Icons come from `IShellItemImageFactory`, so they match Start. The list refreshes automatically when Start menu
  shortcuts change or packages are installed or removed.
- **Launching:** hands `shell:AppsFolder\<id>` to the running shell (`explorer.exe`), the same path as clicking an entry in Start.
  Launched apps are therefore not children of Ruedi's package.
- **Hotkey and tray:** a hidden Win32 window registers the global hotkey (`RegisterHotKey`) and owns the tray icon (`Shell_NotifyIcon`).
  If the hotkey is already taken (for example by PowerToys Run), a tray notification says so.
- **Settings:** stored in `settings.json` in the package's LocalState folder (`hotkey`, `language`, `theme`, `backdrop`, `resultSize`, `layout`, `grouping`, `highlightMatches`, `fuzzyMatching`, `launcherPosition`, `favorites`, `hidden`, `features`).
  The settings window writes it immediately. "Start with Windows" isn't stored there: it uses the MSIX `StartupTask` (`RuediStartup`), so it also
  shows up in Windows Settings → Apps → Startup.
- **Action panel:** which actions an app gets is decided in `features/Apps/Ruedi.Apps.Core/AppActions.cs` (unit-tested), based on the
  shortcut's target path (`System.Link.TargetParsingPath`) and package family name read from shell:AppsFolder. Store apps have no
  "App settings" action on purpose: `ms-settings:appsfeatures-app` ignores its package parameter and always opens the calling app's page.
- **Shortcut picker:** while the shortcut dialog is open, a low-level keyboard hook captures combinations that never reach XAML
  (Alt+Space, Win+…). It only listens while the settings window is in the foreground and is removed when the dialog closes.
- **Localization:** every project with strings has a `Strings.txt` (key|English|German): the app (launcher, settings, tray;
  XAML uses `x:Uid`, code uses `Loc`) and each feature (section title, action titles; read with `FeatureStrings`, which finds
  them in the app's resources.pri under `<AssemblyName>/Resources`). `tools/Update-Strings.ps1` generates
  `Strings/<lang>/Resources.resw` next to each, so the languages never drift apart. `de-CH` is generated from the German
  column in Swiss spelling (ss for ß), so Swiss Windows gets Swiss Standard German. To add a language, add a column and a
  folder entry in the script, and a member to `AppLanguage` (with its tag in `AppLanguages.Tag`) plus an entry in the
  settings window's language list.

## Search ranking

Results are ordered by match quality, then alphabetically: exact, then name prefix, then word prefix ("code" → Visual Studio **Code**),
then all words in any order ("code vis"), then acronym ("vsc", "ps" → **P**ower**S**hell), then substring, then a tight fuzzy subsequence.

Items with keywords (Windows Settings pages, commands, scope entries) are matched by their title in the same way, and
additionally by their keywords, but only at the start of a keyword's words and from two letters on (`TitleKeywordSearch`):
`power` or `off` finds **Shut down** through "power off", `wer` doesn't. Keyword matches come after title matches. So
`suchen` finds **Mein Gerät suchen** first and, further down, **Google durchsuchen**.

How loose the fuzzy tier is, is a setting (General → **Fuzzy matches**, `SearchRanking.Fuzziness`): **Off**; **Strict**,
the default: pieces that start words in order (`vscode` → **V**isual **S**tudio **Code**) or, from three letters on, a
typo inside one word (`notepd` → Notepad), but not letters scattered across words; **Loose**: the letters in order
anywhere (`msedge` → Microsoft Edge), as before the setting.

The result list shows why each result is there: the letters that matched are highlighted (`SearchRanking.Highlights`,
the same tiers as the score; General → **Highlight matches** turns it off), and a result found only by a keyword shows
that keyword in a chip next to it.

## Adding a search source

1. Create `features/<Source>/` with three projects, like `features/Bookmarks`: `Ruedi.<Source>.Core` (pure logic: parsing,
   which actions a result gets), `Ruedi.<Source>` (the `ISearchProvider`, importing `build/WindowsLibrary.props`) and
   `Ruedi.<Source>.Tests` (importing `build/Tests.props`). Reference only `Ruedi.Core`, `Ruedi.Platform` and your own
   `.Core` project; never another feature. Add them to `Ruedi.sln`.
2. Put its strings (section title, description, action titles) in `Ruedi.<Source>/Strings.txt` and run `tools/Update-Strings.ps1`.
   Its settings page comes for free (name, `Description`, `Glyph` and the on/off switch). For settings of its own, return them
   from `Settings` and take a `FeatureSettings` in the constructor (`SettingsService.Feature(<provider id>)` in `App.xaml.cs`), like `BookmarksProvider`.
3. If the source would crowd the main search, give it scopes (`ISearchProvider.Scopes`): the launcher then lists an entry
   per scope and asks it only inside one. A scope that isn't a list of results (text in, text out) can ask for the
   text editor layout (`ScopeLayout.TextEditor`).
4. Reference the provider project from `src/Ruedi/Ruedi.csproj` and register it in `App.xaml.cs`. If querying it is
   slow, set `QueryDelay` so it is asked only after a pause in typing.
5. Add a case to `tests/smoke.ps1`, then run `dotnet test` and the smoke test before committing.

## Ideas

Not planned, just collected so they aren't forgotten. Move one into a commit (or an issue) when it's picked up.

- **More browsers:** Arc and other Chromium-based browsers are one line in `ChromiumBrowser.All` each; Firefox would
  need its own reader (`places.sqlite`).
- **Currency conversion:** `100 USD in CHF`, like unit conversion, but with exchange rates from a web service, cached for
  offline use.

## Privacy

Ruedi has no account, telemetry or analytics; it reads your apps, bookmarks and files on your PC only. Two optional
features contact the internet while you use them: web search suggestions and translation with DeepL. See the
[privacy statement](PRIVACY.md) for what is read, stored and sent, and how to turn it off. A change to what Ruedi does
with data updates it in the same commit.

## License

Copyright (C) 2026 Oliver Schwendener

Ruedi is free software: you can redistribute it and/or modify it under the terms of the
[GNU General Public License](LICENSE) as published by the Free Software Foundation, either version 3 of the License,
or (at your option) any later version.

In short: copy it, change it and use it however you like. If you share your version with others, it has to stay open
source under the same license, with its source code available. Ruedi comes without any warranty; see the license for details.

Have fun with it, and make it your own! 🚀
