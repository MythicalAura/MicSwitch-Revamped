<#
.SYNOPSIS
    Applies the title-bar Restart fixes to the PoeEye submodule.

.DESCRIPTION
    Sources/PoeShared.Squirrel is a junction into the PoeEye submodule
    (Submodules/PoeEye), whose remote is iXab3r/PoeEye - a repo we never push
    to. Two defects of the title-bar Restart button live there:

    1. Restart race (ApplicationUpdaterModel.Restart): the successor instance is
       spawned before the predecessor exits, so the successor's single-instance
       gate in Sources/MicSwitch/App.xaml.cs sees the overlap as a duplicate
       launch: "Application is already running !" box, then both instances are
       gone. Fix: Restart appends a --restarting marker to the spawned args,
       dropping any marker a previous restart may have left behind. The
       wait-side half of the fix is tracked in this repo (Sources/MicSwitch/
       App.xaml.cs): with the marker present, the gate waits for the mutex
       instead of rejecting the overlap.

    2. Elevation failure in debug builds (ApplicationUpdaterViewModel.
       RestartCommandExecuted): the command always spawns the installed
       launcher stub, whose manifest requires elevation. Debug builds run
       unelevated (asInvoker manifest, see MicSwitch.debug.manifest) and live
       outside the Squirrel layout, so the spawn fails with Win32 error 740
       ("The requested operation requires elevation"). Fix: under #if DEBUG
       the command restarts the running executable instead; Release keeps
       going through the launcher so the newest installed version comes back.

    3. Updater version display (ApplicationUpdaterViewModel +
       IApplicationUpdaterViewModel): status messages and the update info
       interpolate System.Version directly, printing the internal four-part
       numbering ("v0.1.2.0"). Fix: LatestVersion becomes a formatted string
       (x.y.z, trailing-zero revision dropped) via a FormatPublicVersion
       helper. (UpdateInfo is left alone: its release versions are
       NuGet.SemanticVersion, which already prints three components.)

    The fixes cannot be pushed upstream, so this script applies them in place.
    It is idempotent: safe to run repeatedly, and safe to run on an
    already-patched tree.

    Used by .github/workflows/build.yml and .github/workflows/release.yml on
    every run; run it once manually after cloning on a fresh machine.

    DELETE this script (and its CI steps / README mention) if the submodule is
    forked/re-pointed to a fixed copy.
#>
[CmdletBinding()]
param(
    [string]$FilePath,
    [string]$ViewModelFilePath
)

$ErrorActionPreference = 'Stop'

# Defaults resolved in the body, not in the param() defaults - $PSScriptRoot is
# empty there under Windows PowerShell 5.1.
if ([string]::IsNullOrWhiteSpace($FilePath)) {
    $FilePath = Join-Path $PSScriptRoot 'Submodules/PoeEye/PoeEye/PoeShared.Squirrel/Updater/ApplicationUpdaterModel.cs'
}
if ([string]::IsNullOrWhiteSpace($ViewModelFilePath)) {
    $ViewModelFilePath = Join-Path (Split-Path -Parent $FilePath) 'ApplicationUpdaterViewModel.cs'
}

foreach ($target in @($FilePath, $ViewModelFilePath)) {
    if (-not (Test-Path -LiteralPath $target)) {
        Write-Host "ERROR: file not found: $target"
        Write-Host "Run 'git submodule update --init' from the repository root first."
        exit 1
    }
}

function Read-Patched([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $hadBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    return @{ Text = [System.IO.File]::ReadAllText($path); Bom = $hadBom }
}

function Write-Patched([string]$path, [string]$text, [bool]$bom) {
    # Preserve the file's BOM state; UTF-8 otherwise.
    [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($bom)))
}

# The submodule files carry the repo's line endings; the here-strings carry
# whatever line endings the script file itself uses. Normalize before matching.
function Normalize-Newlines([string]$text, [string]$target) {
    $nl = if ($target.Contains("`r`n")) { "`r`n" } else { "`n" }
    $text.Replace("`r`n", "`n").Replace("`n", $nl)
}

$patched = @()
$missing = @()

# --- Fix 1: restart marker in ApplicationUpdaterModel.Restart -----------------
$model = Read-Patched $FilePath
if ($model.Text.Contains('--restarting')) {
    Write-Host "OK: $FilePath is already patched - nothing to do."
}
else {
    $oldSignature = @'
    private async Task Restart(FileInfo executable)
'@

    $newSignature = @'
    /// <summary>
    ///     Marker passed to the spawned successor instance: the predecessor exits only after
    ///     spawning it, so the two processes briefly overlap. The successor's single-instance
    ///     gate (see MicSwitch.App) treats this marker as "a restart is in progress" and waits
    ///     for the mutex to be released instead of rejecting the overlap as a duplicate launch.
    /// </summary>
    private const string RestartMarker = "--restarting";

    private async Task Restart(FileInfo executable)
'@

    $oldSpawn = @'
        Log.Debug(() => $"Starting application @ '{executable.FullName}', args: {appArguments.StartupArgs} ...");
        var updaterProcess = Process.Start(executable.FullName, appArguments.StartupArgs);
'@

    $newSpawn = @'
        // Keep the original startup args (profile, debug flag, ...) but drop any marker a previous
        // restart may have left behind, so repeated restarts don't accumulate them
        var spawnArgs = string.Join(
            " ",
            appArguments.StartupArgs
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(x => !string.Equals(x, RestartMarker, StringComparison.OrdinalIgnoreCase))
                .Append(RestartMarker));
        Log.Debug(() => $"Starting application @ '{executable.FullName}', args: {spawnArgs} ...");
        var updaterProcess = Process.Start(executable.FullName, spawnArgs);
'@

    $text = $model.Text
    $oldSignature = Normalize-Newlines $oldSignature $text
    $newSignature = Normalize-Newlines $newSignature $text
    $oldSpawn = Normalize-Newlines $oldSpawn $text
    $newSpawn = Normalize-Newlines $newSpawn $text

    $notFound = @()
    if (-not $text.Contains($oldSignature)) { $notFound += 'the Restart method signature' }
    if (-not $text.Contains($oldSpawn)) { $notFound += 'the spawn-args lines' }
    if ($notFound.Count -gt 0) {
        $missing += "$FilePath : $($notFound -join ' and ')"
    }
    else {
        $text = $text.Replace($oldSignature, $newSignature).Replace($oldSpawn, $newSpawn)
        Write-Patched $FilePath $text $model.Bom
        $patched += $FilePath
    }
}

# --- Fix 2: debug builds restart themselves in RestartCommandExecuted ---------
$viewModel = Read-Patched $ViewModelFilePath
if ($viewModel.Text.Contains('#if DEBUG')) {
    Write-Host "OK: $ViewModelFilePath is already patched - nothing to do."
}
else {
    $oldCommand = @'
            IsOpen = true;
            SetStatus("Restarting application...");

            await updaterModel.RestartApplicationViaLauncher();
'@

    $newCommand = @'
            IsOpen = true;
            SetStatus("Restarting application...");

#if DEBUG
            // Debug builds run unelevated (asInvoker manifest, see MicSwitch.debug.manifest) and live
            // outside the Squirrel layout, so spawning the installed launcher stub would fail with
            // Win32 error 740 ("the requested operation requires elevation") - and would come up as
            // the release app anyway. A debug instance restarts itself. The build-configuration check
            // mirrors the manifest split (see MainWindowViewModel.IsDebugBuild - IsDebugMode is
            // profile-based and says nothing about the configuration).
            await updaterModel.RestartApplication();
#else
            await updaterModel.RestartApplicationViaLauncher();
#endif
'@

    $text = $viewModel.Text
    $oldCommand = Normalize-Newlines $oldCommand $text
    $newCommand = Normalize-Newlines $newCommand $text

    if (-not $text.Contains($oldCommand)) {
        $missing += "$ViewModelFilePath : the RestartCommandExecuted body"
    }
    else {
        $text = $text.Replace($oldCommand, $newCommand)
        Write-Patched $ViewModelFilePath $text $viewModel.Bom
        $patched += $ViewModelFilePath
    }
}

# --- Fix 3: public x.y.z version display in the updater UI --------------------
$interfaceFilePath = Join-Path (Split-Path -Parent $ViewModelFilePath) 'IApplicationUpdaterViewModel.cs'
if (-not (Test-Path -LiteralPath $interfaceFilePath)) {
    Write-Host "ERROR: file not found: $interfaceFilePath"
    Write-Host "Run 'git submodule update --init' from the repository root first."
    exit 1
}

$viewModel = Read-Patched $ViewModelFilePath
if ($viewModel.Text.Contains('FormatPublicVersion')) {
    Write-Host "OK: $ViewModelFilePath is already patched (version display) - nothing to do."
}
else {
    $oldLatestVersion = @'
    public Version LatestVersion => LatestUpdate?.FutureReleaseEntry?.Version?.Version;
'@

    $newLatestVersion = @'
    public string LatestVersion => FormatPublicVersion(LatestUpdate?.FutureReleaseEntry?.Version?.Version);

    /// <summary>
    ///     Public version display: x.y.z. Internal assembly/release versions carry a fourth
    ///     (revision) component; a trailing-zero revision is dropped so dialogs and status
    ///     messages never show the internal four-part numbering (v0.1.2.0 -> v0.1.2).
    /// </summary>
    private static string FormatPublicVersion(Version version)
    {
        if (version == null)
        {
            return null;
        }

        return version.Revision == 0
            ? $"{version.Major}.{version.Minor}.{version.Build}"
            : version.ToString();
    }
'@

    $text = $viewModel.Text
    $oldLatestVersion = Normalize-Newlines $oldLatestVersion $text
    $newLatestVersion = Normalize-Newlines $newLatestVersion $text

    if (-not $text.Contains($oldLatestVersion)) {
        $missing += "$ViewModelFilePath : the LatestVersion property"
    }
    else {
        $text = $text.Replace($oldLatestVersion, $newLatestVersion)
        Write-Patched $ViewModelFilePath $text $viewModel.Bom
        $patched += $ViewModelFilePath
    }
}

$interface = Read-Patched $interfaceFilePath
if ($interface.Text.Contains('string LatestVersion { get; }')) {
    Write-Host "OK: $interfaceFilePath is already patched (version display) - nothing to do."
}
else {
    $oldMember = @'
    Version LatestVersion { get; }
'@

    $newMember = @'
    string LatestVersion { get; }
'@

    $text = $interface.Text
    $oldMember = Normalize-Newlines $oldMember $text
    $newMember = Normalize-Newlines $newMember $text

    if (-not $text.Contains($oldMember)) {
        $missing += "$interfaceFilePath : the LatestVersion interface member"
    }
    else {
        $text = $text.Replace($oldMember, $newMember)
        Write-Patched $interfaceFilePath $text $interface.Bom
        $patched += $interfaceFilePath
    }
}

if ($missing.Count -gt 0) {
    Write-Host "WARNING: could not locate the following in the submodule files:"
    $missing | ForEach-Object { Write-Host "  $_" }
    Write-Host "The submodule layout may have changed - inspect the files manually."
    exit 1
}

$patched | ForEach-Object { Write-Host "Patched: $_" }
exit 0