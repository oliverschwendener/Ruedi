# Privacy statement

_Last updated: December 1, 2026_

Ruedi is a keyboard launcher for Windows. This statement explains what data Ruedi reads, stores and sends, and how
you stay in control of it.

## In short

- Ruedi has **no account, no telemetry, no analytics, no crash reporting and no ads**. The developer receives no data
  from your use of Ruedi.
- Almost everything Ruedi does happens **on your PC**. Your apps, bookmarks, files and settings are read locally and
  never leave your PC.
- Only **two optional features** contact the internet, and only while you use them: **web search suggestions** and
  **translation with DeepL**. Both are described below, together with how to turn them off.

## Data Ruedi reads on your PC

To show search results, Ruedi reads the following. It is used only to show results while Ruedi runs and is never sent
anywhere.

| Source | What is read |
| --- | --- |
| **Apps** | The apps in your Start menu (`shell:AppsFolder`) and the list of installed packaged apps, to find and launch them. |
| **Bookmarks** | The bookmarks of the Chromium-based browsers you turn on in Ruedi's settings (Microsoft Edge, Google Chrome, Brave, Vivaldi, Opera, Opera GX). If website icons are turned on, Ruedi also reads the browser's `Favicons` database. Because the browser keeps that file open, Ruedi reads a temporary copy in your temp folder and deletes it right after. Browser history, passwords and cookies are never read. |
| **Files** | Results from the Windows Search index. Ruedi only sees the locations Windows indexes (Settings → Privacy & security → Searching Windows). |
| **Windows settings** | A built-in list of Windows Settings pages, and the current light or dark theme, read from your user registry. |

## Data Ruedi stores on your PC

- **Settings file (`settings.json`).** This holds:
  - your shortcut and appearance choices (theme, backdrop, result size, highlighting, how loosely titles match);
  - where you moved the launcher;
  - the results you marked as favorites or hid;
  - each feature's own settings.

  Favorites and hidden results are saved by their IDs. An ID can include an app ID, a bookmark's web address or a file
  path.

  When Ruedi is installed as an app package, the file is in the package's own local app data folder. Otherwise it is
  in `%LOCALAPPDATA%\Ruedi\settings.json`. If the file is damaged, Ruedi keeps a copy of it next to it as
  `settings.json.bak`.
- **DeepL API key.** If you enter one, it is stored in Windows Credential Manager (under "Web credentials", resource
  "Ruedi"), where it is protected by your Windows sign-in. It is never written to the settings file.
- **Start with Windows.** If you turn this on, Windows registers Ruedi as a startup app. You can turn it off in Ruedi or
  in Windows' Startup apps.

Ruedi keeps **no search history**. What you type, the suggestions and the translations are kept in memory only while
Ruedi runs, and are gone when it quits.

## Data sent over the internet

### Web search suggestions

Ruedi offers searches on Google, DuckDuckGo and Brave Search. In the main search, these appear as entries such as
"Search Google"; showing those entries sends nothing.

When you **open one of these searches** and type, Ruedi sends to that search engine, after a short pause in typing:

- what you typed;
- your Windows display language (for example `en`), so the suggestions match your language.

Each request asks for suggestions and goes only to the engine you opened:

| Engine | Sent to |
| --- | --- |
| Google | `suggestqueries.google.com` |
| DuckDuckGo | `duckduckgo.com` |
| Brave Search | `search.brave.com` |

When you run a search, Ruedi opens the engine's results page in your default browser.

Like any web request, these requests also reveal your IP address to the search engine. Ruedi identifies itself as
"Ruedi" and sends no cookies or identifiers.

The engine's own privacy policy applies to what it receives:
- [Google](https://policies.google.com/privacy)
- [DuckDuckGo](https://duckduckgo.com/privacy)
- [Brave Search](https://search.brave.com/help/privacy-policy)

**To turn this off:** in Ruedi's settings, uncheck the engines you don't want on the Web search page, or turn the Web
search source off completely.

### Translation with DeepL

The translator only works with your own DeepL API key and is unused until you enter one.

While you type in the translator, Ruedi sends the following to DeepL's API (`api-free.deepl.com` for a free key,
`api.deepl.com` otherwise):
- the text you typed;
- the target language;
- the source language, if you picked one;
- your API key, which DeepL needs to accept the request.

"Open in DeepL" opens deepl.com in your default browser with the text in the address.

[DeepL's privacy policy](https://www.deepl.com/privacy) and the terms of your DeepL plan apply to what DeepL receives.

**To turn this off:** remove the API key in Ruedi's settings, or turn the Translator source off.

## Clipboard

Ruedi writes to the clipboard only when you choose a copy action, for example "Copy path". The copied text stays
available after Ruedi quits. Ruedi never reads your clipboard.

## Removing your data

- **Settings:** uninstalling the Ruedi package removes its settings. If Ruedi runs without a package, delete
  `%LOCALAPPDATA%\Ruedi`.
- **DeepL API key:** clear it in Ruedi's settings, or remove the "Ruedi" entry under Control Panel → Credential Manager
  → Web credentials.

## Changes and questions

If what Ruedi does with data changes, this statement is updated in the same change, and its date above changes with it.

Ruedi is open source, so you can check everything described here in its code. For questions, please open an issue on
[GitHub](https://github.com/oliverschwendener/Ruedi/issues).
