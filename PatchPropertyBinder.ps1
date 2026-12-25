<#
.SYNOPSIS
    Fixes the Lokad.ILPack restore condition in the PropertyBinder submodule.

.DESCRIPTION
    Submodules/PropertyBinder/PropertyBinder/PropertyBinder.csproj gates the
    Lokad.ILPack PackageReference on:

        $(DefineConstants.Contains('NETSTANDARD'))

    TFM compile constants (NETSTANDARD2_1, etc.) are NOT defined at MSBuild
    evaluation time, so this condition is always false and the package is
    never restored. The netstandard2.1 build then fails with:

        error CS0246: The type or namespace name 'Lokad' could not be found

    The fix cannot be pushed upstream (iXab3r/PropertyBinder), so this script
    applies the known-good condition in place. It is idempotent: safe to run
    repeatedly, and safe to run on an already-patched tree.

    Used by .github/workflows/build.yml on every CI run; run it once manually
    after cloning on a fresh machine (see README build steps).

    DELETE this script (and its CI step / README mention) if the submodule is
    forked/re-pointed to a fixed copy, or if upstream fixes the condition.
#>
[CmdletBinding()]
param(
    [string]$CsprojPath
)

$ErrorActionPreference = 'Stop'

# Default target: the submodule csproj next to this script's repository root.
# Resolved in the body, not in the param() default - $PSScriptRoot is empty
# there under Windows PowerShell 5.1.
if ([string]::IsNullOrWhiteSpace($CsprojPath)) {
    $CsprojPath = Join-Path $PSScriptRoot 'Submodules/PropertyBinder/PropertyBinder/PropertyBinder.csproj'
}

if (-not (Test-Path -LiteralPath $CsprojPath)) {
    Write-Host "ERROR: csproj not found: $CsprojPath"
    Write-Host "Run 'git submodule update --init' from the repository root first."
    exit 1
}

# Original (broken) condition - literal text; single-quoted so $ stays literal.
$brokenCondition = '<ItemGroup Condition="$(DefineConstants.Contains(''NETSTANDARD''))">'

# Replacement condition - checks the actual TargetFramework instead of compile
# constants. Backtick-escaped `"$ and `$ keep them literal in the double-quoted
# string. Resulting text:
#   <ItemGroup Condition="'$(TargetFramework)' == 'netstandard2.1' or '$(TargetFramework)' == ''">
$fixedCondition = "<ItemGroup Condition=`"'`$(TargetFramework)' == 'netstandard2.1' or '`$(TargetFramework)' == ''`">"

$content = [System.IO.File]::ReadAllText($CsprojPath)

if ($content.Contains($fixedCondition)) {
    Write-Host "OK: $CsprojPath is already patched - nothing to do."
    exit 0
}

if ($content.Contains($brokenCondition)) {
    $content = $content.Replace($brokenCondition, $fixedCondition)
    # UTF-8 without BOM, preserving the rest of the file byte-for-byte.
    [System.IO.File]::WriteAllText($CsprojPath, $content, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "Patched: $CsprojPath"
    exit 0
}

Write-Host "WARNING: neither the broken nor the fixed condition was found in $CsprojPath."
Write-Host "The submodule layout may have changed - inspect the file manually."
exit 1