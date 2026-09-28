# Compiles the PMR framework Editor + Core sources against the installed Unity 6.6 reference
# assemblies, without launching the Editor. Use this to verify changes before committing them
# for a real Unity compile.
#
# Usage:  pwsh -File .tmp-build/compile-check.ps1

$ErrorActionPreference = 'Stop'

$unityRoot = 'C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Data'
if (-not (Test-Path $unityRoot)) {
    throw "Unity editor not found at $unityRoot. Update the path in this script."
}

$dotnet = Join-Path $unityRoot 'DotNetSdk\dotnet.exe'
$csc = Join-Path $unityRoot 'DotNetSdk\sdk\8.0.318\Roslyn\bincore\csc.dll'
if (-not (Test-Path $csc)) {
    $csc = (Get-ChildItem (Join-Path $unityRoot 'DotNetSdk\sdk') -Recurse -Filter 'csc.dll' |
        Select-Object -First 1).FullName
}

# .tmp-build lives directly inside the framework root, so one level up is the framework root.
$framework = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $framework 'PMRFramework.asmdef'))) {
    throw "Framework root not resolved from $PSScriptRoot (looked in $framework)."
}

# UnityEditor.CoreModule carries the real types; UnityEditor.dll is a type-forwarding facade
# and referencing both produces spurious CS0433 duplicate-type errors.
$refs = @()
$refs += Get-ChildItem (Join-Path $unityRoot 'Managed\UnityEngine') -Filter *.dll |
    ForEach-Object { $_.FullName }
$refs += Get-ChildItem (Join-Path $unityRoot 'Managed') -Filter 'UnityEditor*.dll' |
    Where-Object { $_.Name -ne 'UnityEditor.dll' } |
    ForEach-Object { $_.FullName }
$refs += Get-ChildItem (Join-Path $unityRoot 'NetStandard\ref\2.1.0') -Filter *.dll |
    ForEach-Object { $_.FullName }

$sources = @()
foreach ($dir in @('Editor', 'Core', 'Base', 'Utilities', 'Interfaces')) {
    $sources += Get-ChildItem (Join-Path $framework $dir) -Recurse -Filter *.cs |
        ForEach-Object { $_.FullName }
}

$out = Join-Path $env:TEMP 'pmr-compile-check.dll'
$refArgs = $refs | ForEach-Object { "-r:`"$_`"" }

$output = & $dotnet $csc -nologo -target:library -langversion:9.0 -out:$out `
    -define:UNITY_EDITOR `
    -define:UNITY_6000_0_OR_NEWER `
    -define:UNITY_6000_3_OR_NEWER `
    -define:UNITY_6000_6_OR_NEWER `
    @refArgs @sources 2>&1

$errors = $output | Where-Object { $_ -match ': error ' }
if ($errors) {
    Write-Host "COMPILE FAILED ($($errors.Count) errors):" -ForegroundColor Red
    $errors | Select-Object -First 60 | ForEach-Object { Write-Host $_ }
    exit 1
}

$warnings = $output | Where-Object { $_ -match ': warning ' }
Write-Host "Compile OK - $($sources.Count) sources, $($warnings.Count) warnings, 0 errors." -ForegroundColor Green
exit 0
