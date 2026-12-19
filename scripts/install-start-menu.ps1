# David's Cardboard Server - Start menu installer (Windows 10/11, per-user).
# Copies the server bundle to %LOCALAPPDATA%\Programs\DavidsCardboard, adds the hidden
# launcher (launch-server.vbs) and creates the Start menu entry "David's Cardboard" with
# the server icon. Launching it starts the server in the system tray (no console window)
# and opens the dashboard; if the server is already running it only opens the dashboard.
#
# Examples:
#   powershell -ExecutionPolicy Bypass -File scripts\install-start-menu.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\install-start-menu.ps1 -Source C:\path\to\server -LinkOnly
#   powershell -ExecutionPolicy Bypass -File scripts\install-start-menu.ps1 -Uninstall
[CmdletBinding()]
param(
    [string]$Source,
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\DavidsCardboard'),
    [switch]$LinkOnly,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$exeName = 'DavidsCardboard.Server.exe'
$launcherName = 'launch-server.vbs'
$shortcutName = "David's Cardboard.lnk"
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$shortcutPath = Join-Path $startMenuDir $shortcutName

function Resolve-ServerDir {
    param([string]$Requested)

    if ($Requested) {
        if (-not (Test-Path -LiteralPath $Requested -PathType Container)) {
            throw "Cartella non trovata: $Requested"
        }
        $dir = (Resolve-Path -LiteralPath $Requested).Path
        if (-not (Test-Path -LiteralPath (Join-Path $dir $exeName))) {
            throw "$exeName non trovato in: $dir"
        }
        return $dir
    }

    $candidates = @(
        $PSScriptRoot,
        (Join-Path $PSScriptRoot '..\publish\server'),
        (Join-Path $PSScriptRoot '..\server\src\DavidsCardboard.Server\bin\Release\net8.0-windows\win-x64\publish'),
        (Join-Path $PSScriptRoot '..\server\src\DavidsCardboard.Server\bin\Release\net8.0-windows'),
        (Join-Path (Get-Location).Path 'publish\server'),
        (Join-Path (Get-Location).Path 'server\src\DavidsCardboard.Server\bin\Release\net8.0-windows\win-x64\publish'),
        (Join-Path (Get-Location).Path 'server\src\DavidsCardboard.Server\bin\Release\net8.0-windows')
    )
    foreach ($candidate in $candidates) {
        $full = [System.IO.Path]::GetFullPath($candidate)
        if (Test-Path -LiteralPath (Join-Path $full $exeName)) {
            return $full
        }
    }
    throw "$exeName non trovato. Passa -Source <cartella> (bundle estratto o output di build/publish)."
}

function Stop-ServerInDir {
    param([string]$Dir)

    $prefix = $Dir.TrimEnd('\') + '\'
    Get-Process -Name 'DavidsCardboard.Server' -ErrorAction SilentlyContinue | ForEach-Object {
        $path = $null
        try { $path = $_.Path } catch { }
        if ($path -and $path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            Write-Host "[..]   Arresto del server in esecuzione da $Dir (PID $($_.Id))"
            Stop-Process -Id $_.Id -Force
        }
    }
    Start-Sleep -Milliseconds 600
}

if ($Uninstall) {
    if (Test-Path -LiteralPath $shortcutPath) {
        Remove-Item -LiteralPath $shortcutPath -Force
        Write-Host "[OK]   Voce menu Start rimossa: $shortcutPath"
    } else {
        Write-Host "[--]   Voce menu Start non presente: $shortcutPath"
    }

    $targetDir = [System.IO.Path]::GetFullPath($InstallDir)
    if ($LinkOnly -or -not (Test-Path -LiteralPath $targetDir)) {
        Write-Host "[OK]   File del server non rimossi."
        return
    }
    if (-not (Test-Path -LiteralPath (Join-Path $targetDir $exeName))) {
        Write-Host "[--]   $targetDir non contiene ${exeName}: cartella non rimossa."
        return
    }
    Stop-ServerInDir $targetDir
    Remove-Item -LiteralPath $targetDir -Recurse -Force
    Write-Host "[OK]   Cartella di installazione rimossa: $targetDir"
    return
}

$sourceDir = Resolve-ServerDir $Source
$scriptLauncher = Join-Path $PSScriptRoot $launcherName

if ($LinkOnly) {
    $targetDir = $sourceDir
    $launcherPath = $scriptLauncher
    if (-not (Test-Path -LiteralPath $launcherPath)) {
        throw "$launcherName non trovato accanto allo script: $launcherPath"
    }
    Write-Host "[OK]   Collegamento diretto a $targetDir (nessuna copia)"
} else {
    $targetDir = [System.IO.Path]::GetFullPath($InstallDir)
    $sameDir = $targetDir.TrimEnd('\').Equals($sourceDir.TrimEnd('\'), [System.StringComparison]::OrdinalIgnoreCase)
    if (-not $sameDir) {
        Stop-ServerInDir $targetDir
        New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
        Copy-Item -Path (Join-Path $sourceDir '*') -Destination $targetDir -Recurse -Force
        Write-Host "[OK]   Server copiato in $targetDir"
    } else {
        Write-Host "[OK]   Server gia' in $targetDir"
    }

    $launcherPath = Join-Path $targetDir $launcherName
    if ((Test-Path -LiteralPath $scriptLauncher) -and
        (-not [System.IO.Path]::GetFullPath($scriptLauncher).Equals([System.IO.Path]::GetFullPath($launcherPath), [System.StringComparison]::OrdinalIgnoreCase))) {
        Copy-Item -LiteralPath $scriptLauncher -Destination $launcherPath -Force
    }
    if (-not (Test-Path -LiteralPath $launcherPath)) {
        throw "$launcherName non trovato in: $targetDir"
    }
}

New-Item -ItemType Directory -Path $startMenuDir -Force | Out-Null
$wscript = Join-Path $env:SystemRoot 'System32\wscript.exe'
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcutPath)
$shortcut.TargetPath = $wscript
$shortcut.Arguments = '"' + $launcherPath + '" "' + $targetDir + '"'
$shortcut.WorkingDirectory = $targetDir
$shortcut.IconLocation = (Join-Path $targetDir $exeName) + ',0'
$shortcut.Description = "David's Cardboard Server"
$shortcut.Save()
Write-Host "[OK]   Voce menu Start creata: $shortcutPath"
Write-Host "[OK]   Cerca 'David's Cardboard' nello Start (o fissalo in evidenza)."
