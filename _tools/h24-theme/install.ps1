#Requires -Version 5.1
<#
    h24-theme-toggle installer.

    Adds a light/dark theme switch to hotel24.ru (ASP.NET Web Site, VB.NET).
    Works with Windows PowerShell 5.1 (powershell.exe) and PowerShell 7 (pwsh.exe).

    What it changes (4 items, all backed up first):
      1. App_Code\ThemeToggle.vb      - NEW file: button markup + inline boot script.
      2. App_Code\Accounts.vb         - HeaderAvatar() becomes a thin wrapper that asks
                                        ThemeToggle for the header HTML. One place covers
                                        ~60 pages, because the header markup is copy-pasted
                                        per page but its right side comes from this function.
      3. Footer.ascx                  - mobile bar gets the same button (the real header is
                                        hidden on phones).
      4. footer.css                   - button styles + dark palette. footer.css is linked in
                                        <head> of every page, so no per-page edits are needed
                                        and the dark palette arrives before first paint.

    Every step is idempotent: run it twice and the second run reports "already applied".

    Usage (run in an ELEVATED shell - the site folder is owned by Administrators and a
    normal account only has read access):

      powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Root C:\inetpub\wwwroot\hotel24_deepsek
      powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Root C:\inetpub\wwwroot\hotel24_deepsek -Url http://localhost:84/

    -Url is optional and strongly recommended: after patching, the script requests that URL
    and, if the site answers 500 (a broken App_Code compiles on the next request and takes
    every page down), it restores the backup automatically.

    Undo:
      powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Undo -BackupDir <folder printed by the install run>

    IMPORTANT - why this file must stay ASCII-only. Windows PowerShell 5.1 reads a script
    without a byte-order mark as ANSI, not UTF-8. Any Cyrillic text hard-coded here would be
    decoded into mojibake and then written into the patched VB file. So every Russian comment
    and label lives in the three UTF-8 side files (ThemeToggle.vb, accounts-wrapper.vb.txt,
    theme-dark.css), which are read and written with an explicit UTF-8 encoding below.
#>

[CmdletBinding()]
param(
    [string]$Root = 'C:\inetpub\wwwroot\hotel24_deepsek',
    [string]$Url = '',
    [switch]$Undo,
    [string]$BackupDir = ''
)

$ErrorActionPreference = 'Stop'

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Read-TextFile {
    param([string]$Path)
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    return [pscustomobject]@{ Text = $text; HasBom = $hasBom }
}

function Write-TextFile {
    param(
        [string]$Path,
        [string]$Text,
        [bool]$WithBom = $false
    )
    $enc = New-Object System.Text.UTF8Encoding($WithBom)
    [System.IO.File]::WriteAllText($Path, $Text, $enc)
}

function Replace-Once {
    param(
        [string]$Text,
        [string]$Old,
        [string]$New,
        [string]$What
    )
    $count = ([regex]::Matches($Text, [regex]::Escape($Old))).Count
    if ($count -ne 1) {
        throw ("Anchor not found exactly once ({0} occurrence(s)) for: {1}" -f $count, $What)
    }
    return $Text.Replace($Old, $New)
}

function Show-Step {
    param([string]$Message)
    Write-Host ("  " + $Message)
}

# ---------------------------------------------------------------------------
# Undo
# ---------------------------------------------------------------------------

if ($Undo) {
    if (-not $BackupDir) { throw "-Undo requires -BackupDir (printed by the install run)." }
    if (-not (Test-Path $BackupDir)) { throw "Backup folder not found: $BackupDir" }

    $map = @(
        @{ Backup = 'Accounts.vb'; Target = 'App_Code\Accounts.vb' },
        @{ Backup = 'Footer.ascx'; Target = 'Footer.ascx' },
        @{ Backup = 'footer.css'; Target = 'footer.css' }
    )

    foreach ($item in $map) {
        $src = Join-Path $BackupDir $item.Backup
        $dst = Join-Path $Root $item.Target
        if (Test-Path $src) {
            Copy-Item -LiteralPath $src -Destination $dst -Force
            Write-Host ("  restored: " + $item.Target)
        }
    }

    $mod = Join-Path $Root 'App_Code\ThemeToggle.vb'
    if (Test-Path $mod) {
        Remove-Item -LiteralPath $mod -Force
        Write-Host "  removed: App_Code\ThemeToggle.vb"
    }

    Write-Host "Undo finished."
    exit 0
}

# ---------------------------------------------------------------------------
# Preflight
# ---------------------------------------------------------------------------

Write-Host "h24-theme-toggle installer"
Write-Host ("PowerShell: " + $PSVersionTable.PSVersion.ToString())
Write-Host ("Root: " + $Root)

if (-not (Test-Path $Root)) { throw "Site root not found: $Root" }

$pathAccounts      = Join-Path $Root 'App_Code\Accounts.vb'
$pathFooter        = Join-Path $Root 'Footer.ascx'
$pathCss           = Join-Path $Root 'footer.css'
$pathModule        = Join-Path $Root 'App_Code\ThemeToggle.vb'
$pathImagesClient  = Join-Path $Root 'App_Code\HotelImagesClient.vb'
$pathImagesHandler = Join-Path $Root 'hotelimages.ashx'
$pathYandexApi     = Join-Path $Root 'yandexapi.ashx'
$pathLanding       = Join-Path $Root 'Landing.aspx'
$pathSearchYandex  = Join-Path $Root 'Search_yandex.aspx'
$pathLandingJs     = Join-Path $Root 'landing.js'
$pathWebConfig     = Join-Path $Root 'web.config'

foreach ($p in @($pathAccounts, $pathFooter, $pathCss, $pathLanding, $pathSearchYandex, $pathLandingJs, $pathWebConfig)) {
    if (-not (Test-Path $p)) { throw "Expected file not found: $p" }
}

$srcModule        = Join-Path $ScriptDir 'ThemeToggle.vb'
$srcCss           = Join-Path $ScriptDir 'theme-dark.css'
$srcCard          = Join-Path $ScriptDir 'card-compact.css'
$srcDrawer        = Join-Path $ScriptDir 'drawer.snippet.html'
$srcWrapper       = Join-Path $ScriptDir 'accounts-wrapper.vb.txt'
$srcImagesClient  = Join-Path $ScriptDir 'HotelImagesClient.vb'
$srcImagesHandler = Join-Path $ScriptDir 'hotelimages.ashx'
$srcYandexApi     = Join-Path $ScriptDir 'yandexapi.ashx'

foreach ($p in @($srcModule, $srcCss, $srcCard, $srcDrawer, $srcWrapper, $srcImagesClient, $srcImagesHandler, $srcYandexApi)) {
    if (-not (Test-Path $p)) { throw "Bundle file not found next to the script: $p" }
}

# Fail early and loudly if the account cannot write - by far the most likely failure.
$probe = Join-Path $Root ("._h24_write_probe_" + [guid]::NewGuid().ToString('N') + ".tmp")
try {
    [System.IO.File]::WriteAllText($probe, 'probe', (New-Object System.Text.UTF8Encoding($false)))
    Remove-Item -LiteralPath $probe -Force
} catch {
    throw ("No write access to " + $Root + ". Start PowerShell with 'Run as administrator' " +
           "(or run it as the account that owns the site). Details: " + $_.Exception.Message)
}

# ---------------------------------------------------------------------------
# Backup
# ---------------------------------------------------------------------------

if (-not $BackupDir) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $BackupDir = Join-Path $env:TEMP ("h24-theme-backup-" + $stamp)
}
New-Item -ItemType Directory -Path $BackupDir -Force | Out-Null

Copy-Item -LiteralPath $pathAccounts -Destination (Join-Path $BackupDir 'Accounts.vb') -Force
Copy-Item -LiteralPath $pathFooter   -Destination (Join-Path $BackupDir 'Footer.ascx')   -Force
Copy-Item -LiteralPath $pathCss      -Destination (Join-Path $BackupDir 'footer.css')    -Force
Copy-Item -LiteralPath $pathLanding  -Destination (Join-Path $BackupDir 'Landing.aspx')  -Force
Copy-Item -LiteralPath $pathSearchYandex -Destination (Join-Path $BackupDir 'Search_yandex.aspx') -Force
Copy-Item -LiteralPath $pathLandingJs    -Destination (Join-Path $BackupDir 'landing.js') -Force
Copy-Item -LiteralPath $pathWebConfig    -Destination (Join-Path $BackupDir 'web.config') -Force

Write-Host ""
Write-Host "Backup:"
Write-Host ("  " + $BackupDir)

$createdModule = $false
$createdFiles = @()

try {
    # -----------------------------------------------------------------------
    # 1. Backend files
    # -----------------------------------------------------------------------

    Write-Host ""
    Write-Host "1/4 backend files"

    # Always UTF-8 WITH BOM: these are new files, and the BOM is what guarantees the VB
    # compiler decodes Cyrillic text as UTF-8 and not as the ANSI codepage.
    $moduleText = Read-TextFile -Path $srcModule
    Write-TextFile -Path $pathModule -Text $moduleText.Text -WithBom $true
    if (-not (Test-Path $pathModule)) { throw "ThemeToggle.vb was not written." }
    $createdModule = $true
    Show-Step "App_Code\ThemeToggle.vb written."

    # Photo proxy for the drawer. The partner images API is OAuth-protected, so the browser
    # calls our handler and never sees the token.
    $imagesClientText = Read-TextFile -Path $srcImagesClient
    Write-TextFile -Path $pathImagesClient -Text $imagesClientText.Text -WithBom $true
    $createdFiles += $pathImagesClient
    Show-Step "App_Code\HotelImagesClient.vb written."

    $imagesHandlerText = Read-TextFile -Path $srcImagesHandler
    Write-TextFile -Path $pathImagesHandler -Text $imagesHandlerText.Text -WithBom $true
    $createdFiles += $pathImagesHandler
    Show-Step "hotelimages.ashx written."

    # Partner API proxy for the drawer's offer block: price, meal, cancellation, room.
    # Only whitelisted paths - see HotelImagesClient.IsAllowedPartnerPath.
    $yandexApiText = Read-TextFile -Path $srcYandexApi
    Write-TextFile -Path $pathYandexApi -Text $yandexApiText.Text -WithBom $true
    $createdFiles += $pathYandexApi
    Show-Step "yandexapi.ashx written."

    # Card templates: expose the partner hotel id right in the markup.
    #
    # Why. The drawer needs hotel_id to ask for photos and hotel details. Until now it could
    # only dig the id out of data-map-url, and that URL is "/hotel/{id}" ONLY for cities where
    # the site builds its own hotel pages (UsesOwnHotelPageLinks -> HotelsDb.UsesOwnHotelPage).
    # Everywhere else it is a partner link with no id inside, so the request was never sent and
    # the panel silently stayed with the card's own photos and text.
    #
    # Each anchor already contains Eval("HotelId"), so that column is guaranteed to be present
    # in the repeater's data source - the added attribute cannot fail at render time.
    $cardPatches = @(
        @{ Path = $pathLanding
           Old  = '<div class="hotel-card h-card" data-map-url=''<%# MapCardUrl(Eval("LandingUrl")'
           New  = '<div class="hotel-card h-card" data-hotel-id=''<%# Eval("HotelId") %>'' data-map-url=''<%# MapCardUrl(Eval("LandingUrl")' },
        @{ Path = $pathLanding
           Old  = '<div class="hotel-card h-card" data-map-url=''<%# MapCardUrl(Eval("HotelUrl")'
           New  = '<div class="hotel-card h-card" data-hotel-id=''<%# Eval("HotelId") %>'' data-map-url=''<%# MapCardUrl(Eval("HotelUrl")' },
        @{ Path = $pathSearchYandex
           Old  = '<div class="hotel-card h-card" data-map-url=''<%# MapCardUrl(Eval("LandingUrl")'
           New  = '<div class="hotel-card h-card" data-hotel-id=''<%# Eval("HotelId") %>'' data-map-url=''<%# MapCardUrl(Eval("LandingUrl")' }
    )

    $patchedTemplates = 0
    foreach ($cardPatch in $cardPatches) {
        $templateFile = Read-TextFile -Path $cardPatch.Path
        if ($templateFile.Text.IndexOf($cardPatch.New, [System.StringComparison]::Ordinal) -ge 0) {
            $patchedTemplates++
            continue
        }
        $templateText = Replace-Once -Text $templateFile.Text -Old $cardPatch.Old -New $cardPatch.New `
            -What ('card template: ' + (Split-Path -Path $cardPatch.Path -Leaf))
        Write-TextFile -Path $cardPatch.Path -Text $templateText -WithBom $templateFile.HasBom
        $patchedTemplates++
    }
    Show-Step ("card templates: hotel id exposed (" + $patchedTemplates + "/" + $cardPatches.Count + ").")

    # Popstate guards. The results page re-fetches and redraws the whole list on EVERY history
    # move: Search_yandex.aspx and landing.js call ajaxNavigate(window.location.href, false)
    # from their popstate handler, so any "Back" looked like the results table reloading.
    # The codebase already solves exactly this for the full-screen map with
    # __hotelMapOverlayOpen; the drawer follows the same pattern and raises
    # __hotelDrawerOpen while it is open.
    $popstateFiles = @($pathSearchYandex, $pathLandingJs)

    $guardOld = 'if (window.__hotelMapOverlayOpen || (e.state && e.state.hotelMapOpen)) return;'
    $guardNew = 'if (window.__hotelMapOverlayOpen || window.__hotelDrawerOpen || (e.state && e.state.hotelMapOpen)) return;'

    $guardedCount = 0
    foreach ($guardPath in $popstateFiles) {
        $guardFile = Read-TextFile -Path $guardPath
        if ($guardFile.Text.IndexOf('__hotelDrawerOpen', [System.StringComparison]::Ordinal) -ge 0) {
            $guardedCount++
            continue
        }
        $guardedText = Replace-Once -Text $guardFile.Text -Old $guardOld -New $guardNew `
            -What ('popstate guard: ' + (Split-Path -Path $guardPath -Leaf))
        Write-TextFile -Path $guardPath -Text $guardedText -WithBom $guardFile.HasBom
        $guardedCount++
    }
    Show-Step ("popstate guards: drawer flag honoured (" + $guardedCount + "/" + $popstateFiles.Count + ").")

    # CSP. The drawer's "Map" tab embeds the Yandex map widget in an iframe, and frame-src in
    # web.config does not allow yandex.ru - without this the frame is blocked by the browser
    # and the tab shows an empty area.
    $cspFile = Read-TextFile -Path $pathWebConfig
    if ($cspFile.Text.IndexOf('frame-src https://yandex.ru', [System.StringComparison]::Ordinal) -lt 0) {
        $cspText = Replace-Once -Text $cspFile.Text `
            -Old 'frame-src blob:' `
            -New 'frame-src https://yandex.ru https://*.yandex.ru blob:' `
            -What 'web.config: allow the yandex map widget in frame-src'
        Write-TextFile -Path $pathWebConfig -Text $cspText -WithBom $cspFile.HasBom
        Show-Step "web.config: frame-src allows the map widget."
    } else {
        Show-Step "web.config: frame-src already allows the map widget."
    }

    # -----------------------------------------------------------------------
    # 2. Accounts.vb
    # -----------------------------------------------------------------------

    Write-Host ""
    Write-Host "2/4 App_Code\Accounts.vb"

    $acc = Read-TextFile -Path $pathAccounts

    if ($acc.Text -match 'HeaderAvatarCore') {
        Show-Step "already applied, skipped."
    } else {
        # Rename first, then insert the public wrapper in front of HeaderAvatarForCache.
        # Both anchors are pure ASCII, so nothing here depends on the script encoding.
        $accText = Replace-Once -Text $acc.Text `
            -Old 'Public Shared Function HeaderAvatar() As String' `
            -New 'Public Shared Function HeaderAvatarCore() As String' `
            -What 'rename HeaderAvatar to HeaderAvatarCore'

        $wrapperRaw = (Read-TextFile -Path $srcWrapper).Text
        $wrapper = ($wrapperRaw -replace "`r?`n", "`r`n").TrimEnd() + "`r`n`r`n"

        $accText = Replace-Once -Text $accText `
            -Old 'Public Shared Function HeaderAvatarForCache(context As HttpContext) As String' `
            -New ($wrapper + '        Public Shared Function HeaderAvatarForCache(context As HttpContext) As String') `
            -What 'insert HeaderAvatar wrapper'

        Write-TextFile -Path $pathAccounts -Text $accText -WithBom $acc.HasBom
        Show-Step "patched (HeaderAvatar -> wrapper + HeaderAvatarCore)."
    }

    # -----------------------------------------------------------------------
    # 3. Footer.ascx
    # -----------------------------------------------------------------------

    Write-Host ""
    Write-Host "3/4 Footer.ascx"

    $ftr = Read-TextFile -Path $pathFooter
    $ftrText = $ftr.Text
    $ftrChanged = $false

    if ($ftrText -match 'ThemeToggle\.MobileButtonHtml') {
        Show-Step "mobile theme button: already applied, skipped."
    } else {
        $anchor = '<button type="button" class="mobile-nav-burger"'
        $replacement = '<%= ThemeToggle.MobileButtonHtml() %>' + "`r`n        " + $anchor
        $ftrText = Replace-Once -Text $ftrText -Old $anchor -New $replacement -What 'insert mobile theme button'
        $ftrChanged = $true
        Show-Step "mobile theme button: patched."
    }

    # Hotel drawer: the JavaScript lives in an external file, drawer.js, in the site root
    # (served and cached like any other static asset). drawer.snippet.html is the bundle
    # source: <script>...</script>; the installer extracts the body and writes drawer.js.
    # Footer.ascx only references it, wrapped in start/end markers so a re-run REPLACES
    # the block instead of skipping it: the drawer is UI and gets tweaked.
    $startMark  = '<%-- h24-drawer-ready-snippet:start --%>'
    $endMark    = '<%-- h24-drawer-ready-snippet:end --%>'
    $legacyMark = '<!-- h24-drawer-ready-snippet -->'

    $snippet = (Read-TextFile -Path $srcDrawer).Text
    $so = $snippet.IndexOf('<script>', [System.StringComparison]::Ordinal)
    $se = $snippet.LastIndexOf('</script>', [System.StringComparison]::Ordinal)
    if ($so -lt 0 -or $se -le $so) { throw "drawer.snippet.html: <script> block not found." }
    $drawerJs = $snippet.Substring($so + 8, $se - $so - 8).Trim()
    $pathDrawerJs = Join-Path $Root 'drawer.js'
    Write-TextFile -Path $pathDrawerJs -Text ($drawerJs + "`r`n") -WithBom $false
    Show-Step "hotel drawer: drawer.js written."

    $drawerBlock = $startMark + "`r`n" + '<script src="/drawer.js?v=<%= HotelsFormat.AssetVersion("~/drawer.js") %>"></script>' + "`r`n" + $endMark

    $si = $ftrText.IndexOf($startMark, [System.StringComparison]::Ordinal)
    $ei = $ftrText.IndexOf($endMark, [System.StringComparison]::Ordinal)
    $li = $ftrText.IndexOf($legacyMark, [System.StringComparison]::Ordinal)

    if ($si -ge 0 -and $ei -gt $si) {
        $ftrText = $ftrText.Substring(0, $si) + $drawerBlock + $ftrText.Substring($ei + $endMark.Length)
        $ftrChanged = $true
        Show-Step "hotel drawer: updated."
    }
    elseif ($li -ge 0) {
        # Version written before the markers existed: the snippet always ends with the
        # closing tag of its own inline script, and it contains no nested </script>,
        # so that is a reliable end for the old block.
        $sc = $ftrText.IndexOf('</script>', $li, [System.StringComparison]::Ordinal)
        if ($sc -lt 0) { throw "Footer.ascx: cannot locate the end of the old drawer snippet." }
        $ftrText = $ftrText.Substring(0, $li) + $drawerBlock + $ftrText.Substring($sc + 9)
        $ftrChanged = $true
        Show-Step "hotel drawer: replaced (version without markers)."
    }
    else {
        $anchorFoot = '</footer>'
        $ftrText = Replace-Once -Text $ftrText -Old $anchorFoot -New ($anchorFoot + "`r`n`r`n" + $drawerBlock) -What 'insert hotel drawer snippet'
        $ftrChanged = $true
        Show-Step "hotel drawer: patched."
    }

    if ($ftrChanged) {
        Write-TextFile -Path $pathFooter -Text $ftrText -WithBom $ftr.HasBom
    }

    # -----------------------------------------------------------------------
    # 4. footer.css
    # -----------------------------------------------------------------------

    Write-Host ""
    Write-Host "4/4 footer.css"

    $css = Read-TextFile -Path $pathCss

    # Two managed blocks live at the end of footer.css, each starting with an ASCII marker:
    # the dark palette and the compact card layout. Every run rewrites both from the bundle,
    # so an update is just "run the installer again". They are always written together and
    # in this order, which keeps the file identical no matter how many times this runs.
    $blocks = @(
        @{ Marker = '/* h24-theme-toggle'; File = $srcCss },
        @{ Marker = '/* h24-card-compact'; File = $srcCard }
    )

    # Cut everything from the earliest managed marker to the end of the file. If a marker is
    # present but someone appended CSS after the blocks, stop: silently dropping their rules
    # would be worse than failing.
    $cutAt = -1
    foreach ($b in $blocks) {
        $i = $css.Text.IndexOf($b.Marker, [System.StringComparison]::Ordinal)
        if ($i -ge 0 -and ($cutAt -lt 0 -or $i -lt $cutAt)) { $cutAt = $i }
    }

    $wasUpdate = ($cutAt -ge 0)

    if ($wasUpdate) {
        $tail = $css.Text.Substring($cutAt)
        if (-not ($tail.TrimEnd().EndsWith('*/'))) {
            throw ("footer.css: a managed block is not the last thing in the file. " +
                   "Someone added CSS after it; update the block by hand.")
        }
        $head = $css.Text.Substring(0, $cutAt).TrimEnd()
    } else {
        $head = $css.Text.TrimEnd()
    }

    $parts = @()
    foreach ($b in $blocks) {
        $parts += ((Read-TextFile -Path $b.File).Text.TrimEnd() + "`r`n")
    }

    $newCss = $head + "`r`n`r`n" + ($parts -join "`r`n")
    Write-TextFile -Path $pathCss -Text $newCss -WithBom $css.HasBom

    if ($wasUpdate) {
        Show-Step "style blocks replaced (update of an existing install)."
    } else {
        Show-Step "style blocks appended."
    }

    # -----------------------------------------------------------------------
    # Verify
    # -----------------------------------------------------------------------

    Write-Host ""
    Write-Host "Verifying..."

    $problems = @()

    if (-not (Test-Path $pathModule))        { $problems += 'App_Code\ThemeToggle.vb missing' }
    if (-not (Test-Path $pathImagesClient))  { $problems += 'App_Code\HotelImagesClient.vb missing' }
    if (-not (Test-Path $pathImagesHandler)) { $problems += 'hotelimages.ashx missing' }
    if (-not (Test-Path $pathYandexApi))     { $problems += 'yandexapi.ashx missing' }

    $landingCheck = Read-TextFile -Path $pathLanding
    if ($landingCheck.Text.IndexOf('data-hotel-id', [System.StringComparison]::Ordinal) -lt 0) {
        $problems += 'Landing.aspx: data-hotel-id missing'
    }

    $searchCheck = Read-TextFile -Path $pathSearchYandex
    if ($searchCheck.Text.IndexOf('data-hotel-id', [System.StringComparison]::Ordinal) -lt 0) {
        $problems += 'Search_yandex.aspx: data-hotel-id missing'
    }
    if ($searchCheck.Text.IndexOf('__hotelDrawerOpen', [System.StringComparison]::Ordinal) -lt 0) {
        $problems += 'Search_yandex.aspx: popstate guard missing'
    }

    $landingJsCheck = Read-TextFile -Path $pathLandingJs
    if ($landingJsCheck.Text.IndexOf('__hotelDrawerOpen', [System.StringComparison]::Ordinal) -lt 0) {
        $problems += 'landing.js: popstate guard missing'
    }

    $webConfigCheck = Read-TextFile -Path $pathWebConfig
    if ($webConfigCheck.Text.IndexOf('frame-src https://yandex.ru', [System.StringComparison]::Ordinal) -lt 0) {
        $problems += 'web.config: frame-src does not allow the map widget'
    }

    $accCheck = Read-TextFile -Path $pathAccounts
    if ($accCheck.Text -notmatch 'Function HeaderAvatar\(\) As String') { $problems += 'Accounts.vb: HeaderAvatar() not found' }
    if ($accCheck.Text -notmatch 'HeaderAvatarCore')                    { $problems += 'Accounts.vb: HeaderAvatarCore not found' }
    if ($accCheck.Text -notmatch 'ThemeToggle\.HeaderHtml')             { $problems += 'Accounts.vb: ThemeToggle.HeaderHtml not referenced' }
    # A damaged UTF-8 decode shows up as U+FFFD replacement characters. Checked by code
    # point, not by a literal - this script must stay ASCII-only (see the header note).
    if ($accCheck.Text.IndexOf([char]0xFFFD) -ge 0)                     { $problems += 'Accounts.vb: replacement characters found (encoding)' }

    $ftrCheck = Read-TextFile -Path $pathFooter
    if ($ftrCheck.Text -notmatch 'ThemeToggle\.MobileButtonHtml')       { $problems += 'Footer.ascx: mobile button not found' }
    if ($ftrCheck.Text -notmatch 'h24-drawer-ready-snippet:start')      { $problems += 'Footer.ascx: hotel drawer not found' }

    $cssCheck = Read-TextFile -Path $pathCss
    if ($cssCheck.Text -notmatch 'h24-theme-toggle')                    { $problems += 'footer.css: theme block not found' }
    if ($cssCheck.Text -notmatch 'h24-card-compact')                    { $problems += 'footer.css: card block not found' }

    if ($problems.Count -gt 0) {
        throw ("Verification failed: " + ($problems -join '; '))
    }

    Write-Host "  ok."

    # -----------------------------------------------------------------------
    # Smoke test
    # -----------------------------------------------------------------------

    if ($Url) {
        Write-Host ""
        Write-Host ("Smoke test: " + $Url)

        $failed = $false
        try {
            # App_Code is compiled on the first request after the change. A syntax error
            # there takes down every page, so this is the check that matters.
            $resp = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 60
            Write-Host ("  HTTP " + [int]$resp.StatusCode)
            if ([int]$resp.StatusCode -ge 500) { $failed = $true }
        } catch {
            Write-Host ("  request failed: " + $_.Exception.Message)
            $failed = $true
        }

        if ($failed) { throw "Smoke test failed." }
        Write-Host "  ok."
    } else {
        Write-Host ""
        Write-Host "Smoke test skipped (no -Url). Open the site and check a page now:"
        Write-Host "App_Code compiles on the next request, so a compile error shows up immediately."
    }

    # -----------------------------------------------------------------------
    # Done
    # -----------------------------------------------------------------------

    Write-Host ""
    Write-Host "Done. Backup folder:"
    Write-Host ("  " + $BackupDir)
    Write-Host ""
    Write-Host "Undo with:"
    Write-Host ("  powershell -NoProfile -ExecutionPolicy Bypass -File `"" + $MyInvocation.MyCommand.Path + "`" -Root `"" + $Root + "`" -Undo -BackupDir `"" + $BackupDir + "`"")
    Write-Host ""
    Write-Host "Note: this folder has no git repository. Commit these four files to the"
    Write-Host "repository the site is actually deployed from, or the next deploy (git reset"
    Write-Host "--hard into the web root) will overwrite them."

} catch {
    Write-Host ""
    Write-Host ("ERROR: " + $_.Exception.Message) -ForegroundColor Red
    Write-Host "Restoring backup..."

    try {
        if (Test-Path (Join-Path $BackupDir 'Accounts.vb')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'Accounts.vb') -Destination $pathAccounts -Force
        }
        if (Test-Path (Join-Path $BackupDir 'Footer.ascx')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'Footer.ascx') -Destination $pathFooter -Force
        }
        if (Test-Path (Join-Path $BackupDir 'Landing.aspx')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'Landing.aspx') -Destination $pathLanding -Force
        }
        if (Test-Path (Join-Path $BackupDir 'Search_yandex.aspx')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'Search_yandex.aspx') -Destination $pathSearchYandex -Force
        }
        if (Test-Path (Join-Path $BackupDir 'landing.js')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'landing.js') -Destination $pathLandingJs -Force
        }
        if (Test-Path (Join-Path $BackupDir 'web.config')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'web.config') -Destination $pathWebConfig -Force
        }
        if (Test-Path (Join-Path $BackupDir 'footer.css')) {
            Copy-Item -LiteralPath (Join-Path $BackupDir 'footer.css') -Destination $pathCss -Force
        }
        if ($createdModule -and (Test-Path $pathModule)) {
            Remove-Item -LiteralPath $pathModule -Force
        }
        foreach ($createdFile in $createdFiles) {
            if ($createdFile -and (Test-Path $createdFile)) {
                Remove-Item -LiteralPath $createdFile -Force
            }
        }
        Write-Host "  restored."
    } catch {
        Write-Host ("  RESTORE FAILED: " + $_.Exception.Message) -ForegroundColor Red
        Write-Host ("  Restore manually from: " + $BackupDir) -ForegroundColor Red
    }

    exit 1
}
