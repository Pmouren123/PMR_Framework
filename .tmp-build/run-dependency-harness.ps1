# Compiles the framework into a library, then runs the dependency harness against the real
# resolver and install-planner code. Verifies behavior, not just compilation.
#
# Usage:  pwsh -File .tmp-build/run-dependency-harness.ps1

$ErrorActionPreference = 'Stop'

$unityRoot = 'C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Data'
if (-not (Test-Path $unityRoot)) {
    throw "Unity editor not found at $unityRoot. Update the path in this script."
}

$dotnet = Join-Path $unityRoot 'DotNetSdk\dotnet.exe'
$csc = Join-Path $unityRoot 'DotNetSdk\sdk\8.0.318\Roslyn\bincore\csc.dll'

$framework = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $framework 'PMRFramework.asmdef'))) {
    throw "Framework root not resolved from $PSScriptRoot (looked in $framework)."
}

# UnityEditor.CoreModule carries the real types; UnityEditor.dll type-forwards to it.
$refs = @()
$refs += Get-ChildItem (Join-Path $unityRoot 'Managed\UnityEngine') -Filter *.dll |
    ForEach-Object { $_.FullName }
$refs += Get-ChildItem (Join-Path $unityRoot 'Managed') -Filter 'UnityEditor*.dll' |
    Where-Object { $_.Name -ne 'UnityEditor.dll' } |
    ForEach-Object { $_.FullName }
$refs += Get-ChildItem (Join-Path $unityRoot 'NetStandard\ref\2.1.0') -Filter *.dll |
    ForEach-Object { $_.FullName }
$refArgs = $refs | ForEach-Object { "-r:`"$_`"" }

$defines = @(
    '-define:UNITY_EDITOR',
    '-define:UNITY_6000_0_OR_NEWER',
    '-define:UNITY_6000_3_OR_NEWER',
    '-define:UNITY_6000_6_OR_NEWER'
)

$sources = @()
foreach ($dir in @('Editor', 'Core', 'Base', 'Utilities', 'Interfaces')) {
    $sources += Get-ChildItem (Join-Path $framework $dir) -Recurse -Filter *.cs |
        ForEach-Object { $_.FullName }
}

# Step 1: framework library. The harness file must be excluded here.
$libOut = Join-Path $env:TEMP 'pmr-harness-lib.dll'
$libSources = $sources | Where-Object { $_ -notlike '*DependencyHarness.cs' }

$libOutput = & $dotnet $csc -nologo -target:library -langversion:9.0 -out:$libOut `
    @defines @refArgs @libSources 2>&1
$libErrors = $libOutput | Where-Object { $_ -match ': error ' }
if ($libErrors) {
    Write-Host "FRAMEWORK COMPILE FAILED:" -ForegroundColor Red
    $libErrors | Select-Object -First 40 | ForEach-Object { Write-Host $_ }
    exit 1
}

# Step 2: harness executable linked against the library.
$harness = Join-Path $PSScriptRoot 'DependencyHarness.cs'
$exeOut = Join-Path $env:TEMP 'pmr-dep-harness.exe'
$exeOutput = & $dotnet $csc -nologo -target:exe -langversion:9.0 -out:$exeOut `
    @defines @refArgs "-r:`"$libOut`"" $harness 2>&1
$exeErrors = $exeOutput | Where-Object { $_ -match ': error ' }
if ($exeErrors) {
    Write-Host "HARNESS COMPILE FAILED:" -ForegroundColor Red
    $exeErrors | Select-Object -First 40 | ForEach-Object { Write-Host $_ }
    exit 1
}

# Step 3: run. Unity types are referenced but not executed, so the DLLs only need to resolve.
# A runtimeconfig is required because csc emits a bare assembly with no framework descriptor.
$runtimeConfig = [System.IO.Path]::ChangeExtension($exeOut, '.runtimeconfig.json')
@'
{
  "runtimeOptions": {
    "tfm": "net8.0",
    "framework": { "name": "Microsoft.NETCore.App", "version": "8.0.0" }
  }
}
'@ | Set-Content -Path $runtimeConfig -Encoding UTF8

& $dotnet $exeOut
exit $LASTEXITCODE
