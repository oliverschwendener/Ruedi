<#
.SYNOPSIS
    End-to-end smoke test of the running Ruedi app (UI automation via the winapp CLI).

.DESCRIPTION
    Builds and starts Ruedi with `winapp run`, then drives it like a user: hotkey, typing, shortcuts,
    action panel, favorites and sections, launching an app, settings and theme switching, system commands (the
    Windows theme is switched and back; power commands are only searched, never run), Ruedi's own commands (the last
    one quits the app). Exits with 0 when
    every check passes, 1 otherwise.

    It uses the real keyboard and focus: don't touch keyboard or mouse while it runs (about 1–2 minutes).
    Your settings.json and clipboard are backed up first and restored at the end, and Ruedi is restarted
    with your settings. Windows it opens (PowerShell) are closed again.

    Requirements: an unlocked interactive desktop, the winapp CLI, Ruedi's hotkey set to Alt+Space.
    Checks avoid localized UI text where possible (AutomationIds, app names that are the same in every language).

.PARAMETER NoBuild
    Skip building; run the existing build output.

.EXAMPLE
    pwsh tests/smoke.ps1
#>
[CmdletBinding()]
param([switch]$NoBuild)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repo 'src\Ruedi'

# German UI text as the app shows it: Swiss Windows (de-CH) gets Swiss spelling, ss for ß.
function German([string]$text) {
    if ((Get-UICulture).Name -eq 'de-CH') { $text.Replace('ß', 'ss') } else { $text }
}

# ----- Result tracking -----------------------------------------------------------------------------

$script:results = [System.Collections.Generic.List[object]]::new()

function Check([string]$name, [bool]$passed, [string]$detail = '') {
    $script:results.Add([pscustomobject]@{ Name = $name; Passed = $passed; Detail = $detail })
    $mark = if ($passed) { '[PASS]' } else { '[FAIL]' }
    $color = if ($passed) { 'Green' } else { 'Red' }
    Write-Host ("{0} {1}{2}" -f $mark, $name, $(if ($detail) { " — $detail" } else { '' })) -ForegroundColor $color
}

# ----- winapp / UI helpers -------------------------------------------------------------------------

function Ui([string[]]$arguments) { & winapp ui @arguments 2>&1 | Out-String }

function UiJson([string[]]$arguments) {
    $text = & winapp ui @arguments --json 2>&1 | Out-String
    try { return $text | ConvertFrom-Json } catch { return $null }
}

function RuediProcess { Get-Process Ruedi -ErrorAction SilentlyContinue | Select-Object -First 1 }

function Windows([string]$titlePattern) {
    $proc = RuediProcess
    if (-not $proc) { return @() }
    @(UiJson @('list-windows', '-a', "$($proc.Id)")) | Where-Object { $_ -and $_.title -match $titlePattern }
}

function LauncherHwnd { (Windows '^Ruedi$' | Select-Object -First 1).hwnd }

function SettingsHwnd { (Windows '^Ruedi.+(Settings|Einstellungen)' | Select-Object -First 1).hwnd }

function TrayHwnd {
    (@(UiJson @('list-windows', '-a', 'explorer')) | Where-Object className -eq 'Shell_TrayWnd' | Select-Object -First 1).hwnd
}

function Keys([long]$hwnd, [string]$keys) { $null = Ui @('send-keys', $keys, '-w', "$hwnd", '--via', 'send-input') }

function TypeText([long]$hwnd, [string]$text) { $null = Ui @('send-keys', '--verbatim', $text, '-w', "$hwnd", '--via', 'send-input') }

function Focused([long]$hwnd) { UiJson @('get-focused', '-w', "$hwnd") }

function FocusedId([long]$hwnd) { $f = Focused $hwnd; if ($f -and $f.element) { $f.element.automationId } else { $null } }

function Find([long]$hwnd, [string]$text) {
    $r = UiJson @('search', $text, '-w', "$hwnd", '--max', '50')
    if ($r -and $r.matches) { @($r.matches) } else { @() }
}

# True when a text element with one of the given (localized) names is on screen, e.g. a section header.
function HasHeader([long]$hwnd, [string[]]$names) {
    foreach ($n in $names) {
        if (Find $hwnd $n | Where-Object { $_.type -eq 'Text' -and $_.name -eq $n }) { return $true }
    }
    $false
}

function ShowLauncher {
    if (-not (LauncherHwnd)) {
        Keys (TrayHwnd) 'alt+space'
        Start-Sleep -Milliseconds 800
    }
    $hwnd = LauncherHwnd
    if ($hwnd) { $null = Ui @('focus', 'SearchBox', '-w', "$hwnd") }
    $hwnd
}

function SetQuery([long]$hwnd, [string]$text) {
    Keys $hwnd 'ctrl+a'
    if ($text) { TypeText $hwnd $text } else { Keys $hwnd 'backspace' }
    Start-Sleep -Milliseconds 700
}

function Alive { [bool](RuediProcess) }

# ----- Setup ---------------------------------------------------------------------------------------

if (-not (Get-Command winapp -ErrorAction SilentlyContinue)) { throw 'The winapp CLI is required (https://github.com/microsoft/WinAppCli).' }

$packageName = ([xml](Get-Content (Join-Path $project 'Package.appxmanifest'))).Package.Identity.Name
Write-Host "Ruedi smoke test — please don't touch keyboard or mouse until it finishes." -ForegroundColor Yellow

$clipboardBackup = Get-Clipboard -Raw -ErrorAction SilentlyContinue
$script:themeBackup = $null
$settingsFile = $null
$settingsBackup = $null
$launchedPowerShell = @()

Get-Process Ruedi -ErrorAction SilentlyContinue | Stop-Process -Force
$runArgs = @('run', $project, '--devtools', 'off', '--detach')
if ($NoBuild) { $runArgs += '--no-build' }
$runLog = & winapp @runArgs 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { Write-Host $runLog; throw 'winapp run failed.' }

try {
    # A manual start shows the launcher once. Wait for that, not a fixed time: after a rebuild the first start is
    # slower, and a launcher that appears in the middle of the first steps takes their keystrokes and focus.
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline -and -not ((Alive) -and (LauncherHwnd))) { Start-Sleep -Milliseconds 500 }
    Start-Sleep -Seconds 2 # let it finish loading the first results
    Check 'App starts and stays running' (Alive)
    if (-not (Alive)) { throw 'Ruedi is not running; aborting.' }

    $settingsFile = Get-ChildItem "$env:LOCALAPPDATA\Packages\${packageName}_*\LocalState\settings.json" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($settingsFile) { $settingsBackup = Get-Content $settingsFile.FullName -Raw }
    $favoritesBefore = if ($settingsBackup) { @(($settingsBackup | ConvertFrom-Json).favorites) } else { @() }

    # --- Hotkey and focus -------------------------------------------------------------------------
    $lh = LauncherHwnd
    if ($lh) { Keys $lh 'escape'; Start-Sleep -Milliseconds 500 }
    Keys (TrayHwnd) 'alt+space'
    Start-Sleep -Milliseconds 900
    $lh = LauncherHwnd
    Check 'Alt+Space shows the launcher' ([bool]$lh)
    Check 'Search box has keyboard focus' ((FocusedId $lh) -eq 'SearchBox') "focused: $(FocusedId $lh)"

    # --- Typing filters -----------------------------------------------------------------------------
    SetQuery $lh 'Windows PowerShell'
    $items = Find $lh 'Windows PowerShell' | Where-Object type -eq 'ListItem'
    Check 'Typing filters the results' ($items.Count -ge 1) "$($items.Count) matching list item(s)"

    # --- Direct action shortcut: copy path --------------------------------------------------------
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Ctrl+Shift+C copies the app path' ($clip -match 'powershell\.exe$') $clip

    # --- Action panel -------------------------------------------------------------------------------
    Keys $lh 'ctrl+k'
    Start-Sleep -Milliseconds 600
    Check 'Ctrl+K opens the action panel' ((FocusedId $lh) -eq 'ActionSearchBox') "focused: $(FocusedId $lh)"
    Keys $lh 'escape'
    Start-Sleep -Milliseconds 500
    Check 'Esc closes only the panel' ((LauncherHwnd) -and (FocusedId $lh) -eq 'SearchBox') "focused: $(FocusedId $lh)"

    # --- Favorites and sections ---------------------------------------------------------------------
    $powerShellIsFavorite = $favoritesBefore | Where-Object { $_ -match 'powershell\.exe$' }
    if (-not $powerShellIsFavorite) {
        Keys $lh 'ctrl+d'
        Start-Sleep -Milliseconds 700
        $favs = @((Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).favorites)
        Check 'Ctrl+D adds a favorite' ([bool]($favs | Where-Object { $_ -match 'powershell\.exe$' }))

        SetQuery $lh ''
        # With the collapsed layout (the user's setting), the empty launcher shows only the search bar: ↓ shows the list.
        if ((Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).layout -eq 'Collapsed') {
            Keys $lh 'down'
            Start-Sleep -Milliseconds 700
        }
        Check 'Empty search shows a Favorites section' (HasHeader $lh 'Favorites', 'Favoriten')
        # Every source's section has a header with the source's name, even when it is the only one.
        Check 'Empty search shows an Apps section' (HasHeader $lh 'Apps')

        SetQuery $lh 'Windows PowerShell'
        Check 'Search shows the matching favorite in Favorites' (HasHeader $lh 'Favorites', 'Favoriten')
        Check 'Search shows the other matches under Apps' (HasHeader $lh 'Apps')

        SetQuery $lh 'zzzz-no-such-app'
        Check 'No Favorites section when no favorite matches' (-not (HasHeader $lh 'Favorites', 'Favoriten'))
        SetQuery $lh 'Windows PowerShell'

        Keys $lh 'ctrl+d'
        Start-Sleep -Milliseconds 700
        $favs = @((Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).favorites)
        Check 'Ctrl+D removes the favorite again' (-not ($favs | Where-Object { $_ -match 'powershell\.exe$' }))
    }
    else {
        Check 'Favorites test skipped (Windows PowerShell is already your favorite)' $true
    }

    # --- Hiding: Ctrl+H hides, Ctrl+Z undoes, the settings page shows it again ---------------------------
    function HiddenIds { @((Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).hidden) | Where-Object { $_ } }
    function PowerShellListed { [bool](Find $lh 'Windows PowerShell' | Where-Object { $_.type -eq 'ListItem' -and $_.name -eq 'Windows PowerShell' }) }
    if (-not (HiddenIds | Where-Object { $_ -match 'powershell\.exe$' })) {
        SetQuery $lh 'Windows PowerShell'
        Keys $lh 'ctrl+h'
        Start-Sleep -Milliseconds 800
        Check 'Ctrl+H hides the selected result' ((-not (PowerShellListed)) -and [bool](HiddenIds | Where-Object { $_ -match 'powershell\.exe$' }))
        Keys $lh 'ctrl+z'
        Start-Sleep -Milliseconds 800
        Check 'Ctrl+Z right after shows it again' ((PowerShellListed) -and -not (HiddenIds | Where-Object { $_ -match 'powershell\.exe$' }))

        Keys $lh 'ctrl+h'
        Start-Sleep -Milliseconds 800
        Keys $lh 'ctrl+vk=0xBC'
        Start-Sleep -Seconds 2
        $sh = SettingsHwnd
        if ($sh) {
            $null = Ui @('invoke', 'Nav_Hidden', '-w', "$sh")
            Start-Sleep -Seconds 1
            Check 'The Hidden results page lists it by name' ([bool](Find $sh 'Windows PowerShell' | Where-Object { $_.type -eq 'Text' }))
            $showAgain = if ((Get-UICulture).Name -like 'de*') { 'Windows PowerShell wieder einblenden' } else { 'Show Windows PowerShell again' }
            $null = Ui @('invoke', $showAgain, '-w', "$sh")
            Start-Sleep -Milliseconds 800
            Check '"Show again" on the settings page shows it again' ((-not (HiddenIds | Where-Object { $_ -match 'powershell\.exe$' })) -and (PowerShellListed))
            $closeTitle = if ((Get-UICulture).Name -like 'de*') { German 'Schließen' } else { 'Close' }
            $null = Ui @('invoke', $closeTitle, '--type', 'Button', '-w', "$sh")
            Start-Sleep -Seconds 1
        }
        else {
            Check 'Ctrl+, opens the settings window (for hidden results)' $false
        }
        $lh = ShowLauncher
    }
    else {
        Check 'Hiding test skipped (Windows PowerShell is hidden in your settings)' $true
    }

    # --- Scopes: "Search files and folders" opens a search of its own; Esc / Backspace go back ------------
    $german = (Get-UICulture).Name -like 'de*'
    $filesEntry = if ($german) { 'Dateien und Ordner durchsuchen' } else { 'Search files and folders' }
    $filesScope = if ($german) { 'Dateien und Ordner' } else { 'Files and folders' }
    # The scope's name in the header (AutomationId ScopeTitle) is only there inside a scope.
    function InFilesScope { (UiJson @('get-value', 'ScopeTitle', '-w', "$lh")).text -eq $filesScope }
    SetQuery $lh $filesEntry
    Check 'The main search lists the files entry' ([bool](Find $lh $filesEntry | Where-Object { $_.type -eq 'ListItem' }))
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 800
    Check 'Enter on the entry opens the files search' ((InFilesScope) -and (FocusedId $lh) -eq 'SearchBox') "focused: $(FocusedId $lh)"
    TypeText $lh 'Windows PowerShell'
    Start-Sleep -Seconds 2
    Check 'The files search finds an indexed folder' ([bool](Find $lh 'Windows PowerShell' | Where-Object { $_.type -eq 'ListItem' }))
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    # The real path, not Explorer's translated one ("Startmenü").
    Check 'Ctrl+Shift+C copies the real path' ($clip -match '^C:\\ProgramData\\Microsoft\\Windows\\Start Menu\\Programs\\.*PowerShell') $clip
    Keys $lh 'escape'
    Start-Sleep -Milliseconds 800
    $query = (UiJson @('get-value', 'SearchBox', '-w', "$lh")).text
    Check 'Esc goes back to the main search as it was' ((-not (InFilesScope)) -and [bool](LauncherHwnd) -and $query -eq $filesEntry) "query: $query"
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 800
    Keys $lh 'backspace'
    Start-Sleep -Milliseconds 800
    Check 'Backspace in an empty files search goes back' ((-not (InFilesScope)) -and [bool](LauncherHwnd))

    # --- Web search: an entry per engine, each its own scope; the typed query first, then the engine's suggestions -
    # Copies the link, opens nothing. Suggestions need the internet.
    $engineEntries = if ($german) { 'Google durchsuchen', 'DuckDuckGo durchsuchen', 'Brave Search durchsuchen' } else { 'Search Google', 'Search DuckDuckGo', 'Search Brave Search' }
    SetQuery $lh 'web'
    $listed = @($engineEntries | Where-Object { $e = $_; [bool](Find $lh $e | Where-Object { $_.type -eq 'ListItem' -and $_.name -eq $e }) })
    Check 'The main search lists an entry per engine ("web")' ($listed.Count -eq 3) ($listed -join ', ')
    SetQuery $lh $engineEntries[0]
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 800
    Check 'Enter on "Search Google" opens the Google search' ((UiJson @('get-value', 'ScopeTitle', '-w', "$lh")).text -eq 'Google')
    TypeText $lh 'zürich w'
    Start-Sleep -Seconds 2
    $rows = @(Find $lh 'zürich w' | Where-Object type -eq 'ListItem')
    Check 'The typed query and Google''s suggestions show (needs internet)' ($rows.Count -ge 2) "$($rows.Count) row(s)"
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Ctrl+Shift+C copies the link for exactly what was typed' ($clip -eq 'https://www.google.com/search?q=z%C3%BCrich%20w') $clip
    Keys $lh 'escape'
    Start-Sleep -Milliseconds 600
    # --- Translator: its own scope with the target language in the header; without a DeepL key, a hint that ------
    # opens the settings page; with one, a translation. Never writes or removes a key.
    $translateEntry = if ($german) { 'Mit DeepL übersetzen' } else { 'Translate with DeepL' }
    $missingKeyHint = if ($german) { 'DeepL-API-Schlüssel eingeben, um zu übersetzen' } else { 'Enter your DeepL API key to translate' }
    SetQuery $lh $translateEntry
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 800
    Check 'Enter on "Translate with DeepL" opens the translator' ((UiJson @('get-value', 'ScopeTitle', '-w', "$lh")).text -eq 'DeepL')
    $windowsLanguage = (Get-UICulture).Parent.NativeName
    $picked = (UiJson @('get-value', 'ScopeChoice_target', '-w', "$lh")).text
    Check 'The target language starts as the Windows language' ($picked -like "$($windowsLanguage.Substring(0, 1).ToUpper())$($windowsLanguage.Substring(1))*") "picked: $picked"
    $detect = if ($german) { 'Sprache erkennen' } else { 'Detect language' }
    $source = (UiJson @('get-value', 'ScopeChoice_source', '-w', "$lh")).text
    Check 'The source language starts as "Detect language"' ($source -eq $detect) "source: $source"
    Keys $lh 'ctrl+shift+l'
    Start-Sleep -Milliseconds 600
    Check 'Ctrl+Shift+L opens the source language' ((FocusedId $lh) -eq 'ScopeChoice_source' -or [bool](Find $lh $detect | Where-Object type -eq 'ListItem')) "focused: $(FocusedId $lh)"
    Keys $lh 'escape'
    Start-Sleep -Milliseconds 600
    # The translator uses the text editor layout: an input box (focused) and an output box instead of the list.
    Check 'The translator shows the editor, focused, instead of the list' ((FocusedId $lh) -eq 'EditorInput' -and -not (Find $lh 'SearchBox' | Where-Object { $_.automationId -eq 'SearchBox' })) "focused: $(FocusedId $lh)"
    TypeText $lh 'Guten'
    Keys $lh 'enter'
    TypeText $lh 'Morgen'
    Start-Sleep -Milliseconds 300
    $typed = (UiJson @('get-value', 'EditorInput', '-w', "$lh")).text
    Check 'Enter makes a new line in the input box' ($typed -match '^Guten\r?\n?\r?Morgen$') "input: $typed"
    if (Find $lh $missingKeyHint) {
        $noticeAsRow = [bool](Find $lh $missingKeyHint | Where-Object type -eq 'ListItem')
        $output = (UiJson @('get-value', 'EditorOutput', '-w', "$lh")).text
        Check 'Without a key, the hint shows as a notice bar, not as a result or a translation' (-not $noticeAsRow -and -not $output) "output: $output"
        $null = Ui @('invoke', 'NoticeAction', '-w', "$lh")
        Start-Sleep -Seconds 2
        $sh = SettingsHwnd
        Check 'The notice''s button opens the key field in the settings' ($sh -and [bool](Find $sh 'DeepL' | Where-Object { $_.type -eq 'Edit' -or $_.type -eq 'Text' })) "settings window: $sh"
        if ($sh) {
            $closeTitle = if ($german) { German 'Schließen' } else { 'Close' }
            $null = Ui @('invoke', $closeTitle, '--type', 'Button', '-w', "$sh")
            Start-Sleep -Seconds 1
        }
        $lh = ShowLauncher
    }
    else {
        Start-Sleep -Seconds 3
        $output = (UiJson @('get-value', 'EditorOutput', '-w', "$lh")).text
        Check 'With a key, a translation shows in the output box' ([bool]$output) "output: $output"
        Keys $lh 'escape'
        Start-Sleep -Milliseconds 600
    }

    # --- Bookmarks (Edge, Chrome, Brave, Vivaldi, Opera): uses one of yours, copies its URL, opens nothing -
    $bookmarkFiles = @(
        foreach ($root in "$env:LOCALAPPDATA\Microsoft\Edge\User Data",
                          "$env:LOCALAPPDATA\Google\Chrome\User Data",
                          "$env:LOCALAPPDATA\BraveSoftware\Brave-Browser\User Data",
                          "$env:LOCALAPPDATA\Vivaldi\User Data") {
            if (Test-Path $root) { Get-ChildItem $root -Directory | ForEach-Object { Join-Path $_.FullName 'Bookmarks' } }
        }
        # Opera keeps its main profile in the data folder itself and others under _side_profiles.
        foreach ($root in "$env:APPDATA\Opera Software\Opera Stable", "$env:APPDATA\Opera Software\Opera GX Stable") {
            Join-Path $root 'Bookmarks'
            if (Test-Path "$root\_side_profiles") {
                Get-ChildItem "$root\_side_profiles" -Directory | ForEach-Object { Join-Path $_.FullName 'Bookmarks' }
            }
        }
    ) | Where-Object { Test-Path $_ }
    function BookmarkNodes($node) {
        if ($node.type -eq 'url') { $node } elseif ($node.children) { foreach ($c in $node.children) { BookmarkNodes $c } }
    }
    $webBookmarks = @(foreach ($f in $bookmarkFiles) {
        $json = Get-Content $f -Raw | ConvertFrom-Json
        foreach ($r in $json.roots.PSObject.Properties) { BookmarkNodes $r.Value }
    }) | Where-Object { $_.url -match '^https?://' }
    # A plain title that names exactly one page, so the top result is predictable.
    $bookmark = $webBookmarks |
        Where-Object { $_.name -match '^[A-Za-z][A-Za-z0-9 .\-]{3,40}$' } |
        Where-Object { $n = $_.name; @($webBookmarks | Where-Object name -eq $n | Select-Object -ExpandProperty url -Unique).Count -eq 1 } |
        Select-Object -First 1
    if ($bookmark) {
        SetQuery $lh $bookmark.name
        $items = Find $lh $bookmark.name | Where-Object type -eq 'ListItem'
        Check 'Bookmarks show up in search' ($items.Count -ge 1) "searched: $($bookmark.name)"
        $bookmarkHits = $items.Count
        Set-Clipboard -Value 'smoke-test'
        Keys $lh 'ctrl+shift+c'
        Start-Sleep -Milliseconds 600
        $clip = Get-Clipboard -Raw
        Check 'Ctrl+Shift+C copies the bookmark URL' ($clip -eq $bookmark.url) $clip
    }
    else {
        Check 'Bookmark test skipped (no bookmarks in Edge, Chrome, Brave, Vivaldi or Opera)' $true
    }

    # --- Windows Settings pages: found by name and by keyword; copies the link, opens nothing ------------
    $taskbarTitle = if ((Get-UICulture).Name -like 'de*') { 'Taskleiste' } else { 'Taskbar' }
    SetQuery $lh $taskbarTitle
    $items = Find $lh $taskbarTitle | Where-Object type -eq 'ListItem'
    Check 'Settings pages show up in search' ($items.Count -ge 1) "searched: $taskbarTitle"
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Ctrl+Shift+C copies the settings link' ($clip -eq 'ms-settings:taskbar') $clip
    SetQuery $lh 'wallpaper'
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'A keyword finds its settings page (wallpaper → Background)' ($clip -eq 'ms-settings:personalization-background') $clip

    # --- Calculator: the answer is the top hit; Enter copies it, Ctrl+Shift+C the whole calculation -----
    SetQuery $lh '12*7'
    $items = Find $lh '84' | Where-Object type -eq 'ListItem'
    Check 'A calculation shows its answer' ($items.Count -ge 1) "searched: 12*7"
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Enter copies the answer (and keeps the launcher open)' ($clip -eq '84' -and (LauncherHwnd)) $clip
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Ctrl+Shift+C copies the calculation' ($clip -eq '12*7 = 84') $clip

    # --- Unit conversion: same as a calculation; Enter copies the number, Ctrl+Shift+C the whole conversion ---------
    SetQuery $lh '100 km in m'
    $items = Find $lh '100000 m' | Where-Object type -eq 'ListItem'
    Check 'A unit conversion shows its answer' ($items.Count -ge 1) "searched: 100 km in m"
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Enter copies the converted number' ($clip -eq '100000' -and (LauncherHwnd)) $clip
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'ctrl+shift+c'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Ctrl+Shift+C copies the conversion' ($clip -eq '100 km = 100000 m') $clip

    # --- Colors: a hex color shows its other notations at the top; Enter copies the first one -----------------
    SetQuery $lh '#ff8800'
    $items = Find $lh 'rgb(255, 136, 0)' | Where-Object type -eq 'ListItem'
    Check 'A color shows its other notations' (($items.Count -ge 1) -and [bool](Find $lh 'hsl(32, 100%, 50%)' | Where-Object type -eq 'ListItem')) "searched: #ff8800"
    Set-Clipboard -Value 'smoke-test'
    Keys $lh 'enter'
    Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Check 'Enter copies the converted color (and keeps the launcher open)' ($clip -eq 'rgb(255, 136, 0)' -and (LauncherHwnd)) $clip

    # --- Alt+Enter on a Store app must not launch it ----------------------------------------------
    SetQuery $lh 'Microsoft Store'
    $storeBefore = @(Get-Process WinStore.App -ErrorAction SilentlyContinue).Count
    Keys $lh 'alt+enter'
    Start-Sleep -Milliseconds 1500
    $storeAfter = @(Get-Process WinStore.App -ErrorAction SilentlyContinue).Count
    Check 'Alt+Enter on a Store app does not launch it' ($storeAfter -le $storeBefore -and [bool](LauncherHwnd))

    # --- Enter launches the selected app ------------------------------------------------------------
    SetQuery $lh 'Windows PowerShell'
    $psBefore = @(Get-Process powershell -ErrorAction SilentlyContinue).Id
    Keys $lh 'enter'
    Start-Sleep -Seconds 3
    $launchedPowerShell = @(Get-Process powershell -ErrorAction SilentlyContinue | Where-Object { $psBefore -notcontains $_.Id })
    Check 'Enter launches the selected app' ($launchedPowerShell.Count -ge 1)
    Check 'Launcher hides after launching' (-not (LauncherHwnd))
    $launchedPowerShell | Stop-Process -Force -ErrorAction SilentlyContinue

    # --- Esc hides ------------------------------------------------------------------------------------
    $lh = ShowLauncher
    Keys $lh 'escape'
    Start-Sleep -Milliseconds 500
    Check 'Esc hides the launcher' (-not (LauncherHwnd))

    # --- Settings and theme switching ---------------------------------------------------------------
    $lh = ShowLauncher
    Keys $lh 'ctrl+,'
    Start-Sleep -Milliseconds 800
    if (-not (SettingsHwnd)) { Keys $lh 'ctrl+vk=0xBC' }
    Start-Sleep -Seconds 2
    $sh = SettingsHwnd
    Check 'Ctrl+, opens the settings window' ([bool]$sh)
    Check 'The launcher stays open behind the settings window' ([bool](LauncherHwnd))
    if ($sh) {
        # Result size: saved, and back to what it was.
        function ResultSize { $v = (Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).resultSize; if ($v) { $v } else { 'Small' } }
        $sizeTitles = if ((Get-UICulture).Name -like 'de*') { @{ Small = 'Klein'; Medium = 'Mittel'; Large = (German 'Groß') } } else { @{ Small = 'Small'; Medium = 'Medium'; Large = 'Large' } }
        $sizeBefore = ResultSize
        $sizeOther = if ($sizeBefore -eq 'Large') { 'Small' } else { 'Large' }
        function ChooseSize([string]$size) {
            $null = Ui @('invoke', 'ResultSizeComboBox', '-w', "$sh")
            Start-Sleep -Milliseconds 600
            $null = Ui @('invoke', $sizeTitles[$size], '--type', 'ListItem', '-w', "$sh")
            Start-Sleep -Milliseconds 800
        }
        ChooseSize $sizeOther
        Check 'The result size is saved' ((ResultSize) -eq $sizeOther) "resultSize: $(ResultSize)"
        ChooseSize $sizeBefore
        Check 'The result size goes back' ((ResultSize) -eq $sizeBefore) "resultSize: $(ResultSize)"

        # When the search is empty (layout): saved, and back to what it was (Expanded unless the file says otherwise).
        function LauncherLayout { $v = (Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).layout; if ($v) { $v } else { 'Expanded' } }
        $layoutTitles = if ((Get-UICulture).Name -like 'de*') { @{ Expanded = 'Alle Ergebnisse anzeigen'; Collapsed = 'Nur die Suchleiste anzeigen' } } else { @{ Expanded = 'Show all results'; Collapsed = 'Show only the search bar' } }
        $layoutBefore = LauncherLayout
        $layoutOther = if ($layoutBefore -eq 'Collapsed') { 'Expanded' } else { 'Collapsed' }
        function ChooseLayout([string]$layout) {
            $null = Ui @('invoke', 'LayoutComboBox', '-w', "$sh")
            Start-Sleep -Milliseconds 600
            $null = Ui @('invoke', $layoutTitles[$layout], '--type', 'ListItem', '-w', "$sh")
            Start-Sleep -Milliseconds 800
        }
        ChooseLayout $layoutOther
        Check 'The layout is saved' ((LauncherLayout) -eq $layoutOther) "layout: $(LauncherLayout)"
        if ($layoutOther -ne 'Collapsed') { ChooseLayout 'Collapsed' } # The user's own layout was collapsed.
        if ((LauncherLayout) -eq 'Collapsed') {
            # The launcher stays open behind the settings window and follows right away: only the search bar while
            # nothing is typed, the whole window once something is, and ↓ shows the list too.
            function LauncherHeight { (Windows '^Ruedi$' | Select-Object -First 1).height }
            $lh = LauncherHwnd
            $null = Ui @('focus', 'SearchBox', '-w', "$lh")
            SetQuery $lh ''
            $collapsedHeight = LauncherHeight
            SetQuery $lh 'a'
            $typedHeight = LauncherHeight
            SetQuery $lh ''
            $clearedHeight = LauncherHeight
            Keys $lh 'down'
            Start-Sleep -Milliseconds 700
            $downHeight = LauncherHeight
            $heights = "empty: $collapsedHeight, typed: $typedHeight, cleared: $clearedHeight, after ↓: $downHeight"
            Check 'Collapsed, the empty launcher shows only the search bar' ($collapsedHeight -gt 0 -and $collapsedHeight -lt $typedHeight / 3) $heights
            Check 'Collapsed, clearing the search collapses again' ($clearedHeight -eq $collapsedHeight) $heights
            Check 'Collapsed, ↓ shows the list' ($downHeight -eq $typedHeight) $heights
            SetQuery $lh ''
        }
        ChooseLayout $layoutBefore
        Check 'The layout goes back' ((LauncherLayout) -eq $layoutBefore) "layout: $(LauncherLayout)"

        # Highlighting matches: saved, and back to what it was (on unless the file says false).
        function HighlightMatches { (Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).highlightMatches -ne $false }
        $highlightBefore = HighlightMatches
        $null = Ui @('invoke', 'HighlightToggle', '-w', "$sh")
        Start-Sleep -Milliseconds 800
        Check 'The highlight switch is saved' ((HighlightMatches) -eq (-not $highlightBefore)) "highlightMatches: $(HighlightMatches)"
        $null = Ui @('invoke', 'HighlightToggle', '-w', "$sh")
        Start-Sleep -Milliseconds 800
        Check 'The highlight switch goes back' ((HighlightMatches) -eq $highlightBefore) "highlightMatches: $(HighlightMatches)"

        # Fuzzy matches: saved, and back to what it was (Strict unless the file says otherwise).
        function FuzzyMatching { $v = (Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).fuzzyMatching; if ($v) { $v } else { 'Strict' } }
        $fuzzyTitles = if ((Get-UICulture).Name -like 'de*') { @{ Off = 'Aus'; Strict = 'Streng'; Loose = 'Locker' } } else { @{ Off = 'Off'; Strict = 'Strict'; Loose = 'Loose' } }
        $fuzzyBefore = FuzzyMatching
        $fuzzyOther = if ($fuzzyBefore -eq 'Loose') { 'Strict' } else { 'Loose' }
        function ChooseFuzzy([string]$level) {
            $null = Ui @('invoke', 'FuzzyComboBox', '-w', "$sh")
            Start-Sleep -Milliseconds 600
            # Only the list entry: the card's description also contains "Streng" / "Strict".
            $null = Ui @('invoke', $fuzzyTitles[$level], '--type', 'ListItem', '-w', "$sh")
            Start-Sleep -Milliseconds 800
        }
        ChooseFuzzy $fuzzyOther
        Check 'The fuzzy matching level is saved' ((FuzzyMatching) -eq $fuzzyOther) "fuzzyMatching: $(FuzzyMatching)"
        ChooseFuzzy $fuzzyBefore
        Check 'The fuzzy matching level goes back' ((FuzzyMatching) -eq $fuzzyBefore) "fuzzyMatching: $(FuzzyMatching)"

        $null = Ui @('focus', 'ThemeComboBox', '-w', "$sh")
        $themeOk = $true
        foreach ($step in 'up up up', 'down down', 'up', 'down', 'up up') {   # System, Dark, Light, Dark, System
            Keys $sh $step
            Start-Sleep -Milliseconds 900
            if (-not (Alive)) { $themeOk = $false; break }
        }
        Check 'Switching the theme Dark ↔ Light does not crash' $themeOk

        # --- Each search source has its own page; its switch turns it off and on ----------------------
        function BookmarksEnabled { (Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).features.bookmarks.enabled }
        $null = Ui @('invoke', 'Nav_bookmarks', '-w', "$sh")
        Start-Sleep -Milliseconds 800
        Check 'The Bookmarks page opens from the sidebar' ([bool](Find $sh 'Microsoft Edge' | Where-Object type -eq 'Text'))
        $wasOn = (BookmarksEnabled) -ne $false
        $null = Ui @('invoke', 'FeatureEnabledToggle', '-w', "$sh")
        Start-Sleep -Milliseconds 800
        Check 'The switch on a source page is saved' ((BookmarksEnabled) -eq (-not $wasOn)) "enabled: $(BookmarksEnabled)"
        if ($wasOn -and $bookmark) {
            $lh = ShowLauncher
            SetQuery $lh $bookmark.name
            $items = Find $lh $bookmark.name | Where-Object type -eq 'ListItem'
            # Apps may match the same text; the bookmark itself must be gone.
            Check 'A source that is off shows no results' ($items.Count -lt $bookmarkHits) "searched: $($bookmark.name), $($items.Count) of $bookmarkHits left"
            Keys $lh 'escape'
            Start-Sleep -Milliseconds 500
        }
        $null = Ui @('invoke', 'FeatureEnabledToggle', '-w', "$sh")
        Start-Sleep -Milliseconds 800
        Check 'The switch turns the source back on' ((BookmarksEnabled) -eq $wasOn) "enabled: $(BookmarksEnabled)"

        # A choice setting (bookmark icons) is saved; set back to what it was afterwards.
        function BookmarkIcons { $v = (Get-Content $settingsFile.FullName -Raw | ConvertFrom-Json).features.bookmarks.icons; if ($v) { $v } else { 'browser' } }
        $german = (Get-UICulture).Name -like 'de*'
        $optionTitle = @{
            browser = if ($german) { 'Symbol des Browsers' } else { 'Browser icon' }
            website = if ($german) { 'Symbol der Website (Favicon)' } else { 'Website icon (favicon)' }
        }
        $iconsBefore = BookmarkIcons
        $iconsOther = if ($iconsBefore -eq 'website') { 'browser' } else { 'website' }
        function ChooseIcons([string]$choice) {
            $null = Ui @('invoke', 'Setting_icons', '-w', "$sh")
            Start-Sleep -Milliseconds 600
            $null = Ui @('invoke', $optionTitle[$choice], '-w', "$sh")
            Start-Sleep -Milliseconds 800
        }
        ChooseIcons $iconsOther
        Check 'A drop-down setting is saved (bookmark icons)' ((BookmarkIcons) -eq $iconsOther) "icons: $(BookmarkIcons)"
        ChooseIcons $iconsBefore
        Check 'The drop-down setting goes back' ((BookmarkIcons) -eq $iconsBefore) "icons: $(BookmarkIcons)"
        Check 'Settings window survives page switching' (Alive)

        # Closing the settings window hides the launcher behind it (it's not the active window).
        $lh = ShowLauncher
        Keys $lh 'ctrl+vk=0xBC'
        Start-Sleep -Seconds 1
        $closeTitle = if ((Get-UICulture).Name -like 'de*') { German 'Schließen' } else { 'Close' }
        $null = Ui @('invoke', $closeTitle, '--type', 'Button', '-w', "$sh")
        Start-Sleep -Seconds 1
        Check 'Closing the settings window hides the launcher behind it' ((-not (SettingsHwnd)) -and (-not (LauncherHwnd)) -and (Alive))
    }

    # --- System commands: found by title and keyword; the theme switch works and is switched back ----------
    # Never runs shut down, restart, sign out or emptying the Recycle Bin: if asking first ever broke, the test would
    # do it for real. Asking first is covered by "Quit Ruedi" below.
    $german = (Get-UICulture).Name -like 'de*'
    $shutDown = if ($german) { 'Herunterfahren' } else { 'Shut down' }
    $lh = ShowLauncher
    SetQuery $lh 'power off'
    Check 'A keyword finds its system command (power off → Shut down)' ([bool](Find $lh $shutDown | Where-Object { $_.type -eq 'ListItem' }))

    $personalize = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
    $themeBefore = Get-ItemProperty $personalize -ErrorAction SilentlyContinue
    if ($null -ne $themeBefore.AppsUseLightTheme) {
        $script:themeBackup = $themeBefore
        $wasLight = $themeBefore.AppsUseLightTheme -ne 0
        $toOther = if ($wasLight) { if ($german) { 'Zum dunklen Modus wechseln' } else { 'Switch to dark mode' } } else { if ($german) { 'Zum hellen Modus wechseln' } else { 'Switch to light mode' } }
        $toBack = if ($wasLight) { if ($german) { 'Zum hellen Modus wechseln' } else { 'Switch to light mode' } } else { if ($german) { 'Zum dunklen Modus wechseln' } else { 'Switch to dark mode' } }
        SetQuery $lh $toBack
        Check 'The current theme is not offered' (-not (Find $lh $toBack | Where-Object { $_.type -eq 'ListItem' }))
        SetQuery $lh $toOther
        Keys $lh 'enter'
        Start-Sleep -Seconds 2
        $now = Get-ItemProperty $personalize
        Check 'The theme command switches apps and Windows' ($now.AppsUseLightTheme -eq [int](-not $wasLight) -and $now.SystemUsesLightTheme -eq [int](-not $wasLight)) "apps: $($now.AppsUseLightTheme), system: $($now.SystemUsesLightTheme)"
        $lh = ShowLauncher
        SetQuery $lh $toBack
        Keys $lh 'enter'
        Start-Sleep -Seconds 2
        $now = Get-ItemProperty $personalize
        Check 'The other theme command switches back' ($now.AppsUseLightTheme -eq $themeBefore.AppsUseLightTheme) "apps: $($now.AppsUseLightTheme)"
    }
    else {
        Check 'Theme test skipped (no theme set in the registry)' $true
    }

    # --- Ruedi's own commands: found by title and keyword under a "Ruedi" header; Enter runs them ---------
    # Quitting comes last: it ends the app this test drives.
    $command = @{
        OpenSettings  = if ($german) { 'Ruedi-Einstellungen öffnen' } else { 'Open Ruedi settings' }
        ResetPosition = if ($german) { 'Launcher-Position zurücksetzen' } else { 'Reset launcher position' }
        Quit          = if ($german) { 'Ruedi beenden' } else { 'Quit Ruedi' }
    }
    function CommandShown([long]$hwnd, [string]$title) { [bool](Find $hwnd $title | Where-Object { $_.type -eq 'ListItem' }) }

    $lh = ShowLauncher
    SetQuery $lh $command.Quit
    Check 'A Ruedi command shows up in search' (CommandShown $lh $command.Quit) "searched: $($command.Quit)"
    Check 'Ruedi commands have a "Ruedi" section header' (HasHeader $lh 'Ruedi')
    SetQuery $lh 'exit'
    Check 'A keyword finds its Ruedi command (exit → Quit Ruedi)' (CommandShown $lh $command.Quit)

    SetQuery $lh $command.OpenSettings
    Keys $lh 'enter'
    Start-Sleep -Seconds 2
    $sh = SettingsHwnd
    Check 'The "Open Ruedi settings" command opens the settings window' ([bool]$sh)
    if ($sh) {
        $closeTitle = if ($german) { German 'Schließen' } else { 'Close' }
        $null = Ui @('invoke', $closeTitle, '--type', 'Button', '-w', "$sh")
        Start-Sleep -Seconds 1
    }

    $lh = ShowLauncher
    SetQuery $lh $command.ResetPosition
    Keys $lh 'enter'
    Start-Sleep -Seconds 1
    Check 'The "Reset launcher position" command shows the launcher again' ([bool](LauncherHwnd) -and (Alive))

    # Quitting asks first: Esc keeps Ruedi running, Enter confirms.
    $question = if ($german) { 'Ruedi beenden?' } else { 'Quit Ruedi?' }
    function QuestionShown([long]$hwnd) { [bool](Find $hwnd $question | Where-Object { $_.name -eq $question }) }
    $lh = ShowLauncher
    SetQuery $lh $command.Quit
    Keys $lh 'enter'
    Start-Sleep -Seconds 1
    Check 'The "Quit Ruedi" command asks first' ((QuestionShown $lh) -and (Alive))
    Keys $lh 'escape'
    Start-Sleep -Seconds 1
    Check 'Cancelling keeps Ruedi and the launcher open' ((Alive) -and [bool](LauncherHwnd) -and -not (QuestionShown $lh) -and (FocusedId $lh) -eq 'SearchBox') "focused: $(FocusedId $lh)"
    Keys $lh 'enter'
    Start-Sleep -Seconds 1
    Keys $lh 'enter'
    Start-Sleep -Seconds 3
    Check 'Confirming the "Quit Ruedi" command ends the app' (-not (Alive))
}
catch {
    Check "Unexpected error: $($_.Exception.Message)" $false
}
finally {
    $launchedPowerShell | Stop-Process -Force -ErrorAction SilentlyContinue

    # Restore the user's state: quit, put settings back, start again with them.
    Get-Process Ruedi -ErrorAction SilentlyContinue | Stop-Process -Force
    if ($settingsFile -and $null -ne $settingsBackup) { Set-Content $settingsFile.FullName $settingsBackup -NoNewline -Encoding utf8 }
    if ($null -ne $clipboardBackup) { Set-Clipboard -Value $clipboardBackup }
    if ($script:themeBackup) {
        # Only if the theme test left it switched; apps pick it up at their next theme change.
        $personalize = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
        foreach ($name in 'AppsUseLightTheme', 'SystemUsesLightTheme') {
            if ((Get-ItemProperty $personalize).$name -ne $script:themeBackup.$name) {
                Set-ItemProperty $personalize $name $script:themeBackup.$name
            }
        }
    }
    $null = & winapp run $project --devtools off --detach --no-build 2>&1

    $failed = @($script:results | Where-Object { -not $_.Passed })
    Write-Host ''
    Write-Host ("{0} checks, {1} passed, {2} failed" -f $script:results.Count, ($script:results.Count - $failed.Count), $failed.Count) `
        -ForegroundColor $(if ($failed.Count) { 'Red' } else { 'Green' })
    if ($failed.Count) { exit 1 }
}
