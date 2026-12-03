param([string]$OutputRoot)
$ErrorActionPreference = 'Stop'
if (-not $OutputRoot) { $OutputRoot = Join-Path ([IO.Path]::GetTempPath()) ('PMREnvironmentChecks-' + [guid]::NewGuid().ToString('N')) }
$pmrEnvironmentProject = Join-Path $PSScriptRoot 'EnvironmentChecks.csproj'
$pmrEnvironmentCases = @(
    @{ Name='Android'; Symbols='UNITY_ANDROID%3BENABLE_IL2CPP'; Target='Android'; Editor='false'; Aot='true' },
    @{ Name='iOS'; Symbols='UNITY_IOS%3BENABLE_IL2CPP'; Target='IOS'; Editor='false'; Aot='true' },
    @{ Name='WindowsMono'; Symbols='UNITY_STANDALONE_WIN%3BENABLE_MONO'; Target='Windows'; Editor='false'; Aot='false' },
    @{ Name='WindowsAot'; Symbols='UNITY_STANDALONE_WIN%3BENABLE_IL2CPP'; Target='Windows'; Editor='false'; Aot='true' },
    @{ Name='macOS'; Symbols='UNITY_STANDALONE_OSX%3BENABLE_IL2CPP'; Target='MacOS'; Editor='false'; Aot='true' },
    @{ Name='WebGL'; Symbols='UNITY_WEBGL%3BENABLE_IL2CPP'; Target='WebGL'; Editor='false'; Aot='true' },
    @{ Name='EditorAndroid'; Symbols='UNITY_EDITOR%3BUNITY_ANDROID%3BENABLE_IL2CPP'; Target='Android'; Editor='true'; Aot='false' },
    @{ Name='Unknown'; Symbols='PMR_TEST_UNKNOWN'; Target='Unknown'; Editor='false'; Aot='false' }
)
foreach ($pmrEnvironmentCase in $pmrEnvironmentCases) {
    $pmrCaseRoot = Join-Path $OutputRoot $pmrEnvironmentCase.Name
    dotnet run --project $pmrEnvironmentProject "-p:DefineConstants=$($pmrEnvironmentCase.Symbols)" "-p:BaseIntermediateOutputPath=$pmrCaseRoot/obj/" "-p:OutputPath=$pmrCaseRoot/bin/" -- $pmrEnvironmentCase.Target $pmrEnvironmentCase.Editor $pmrEnvironmentCase.Aot
    if ($LASTEXITCODE -ne 0) { throw ('Environment check failed: ' + $pmrEnvironmentCase.Name) }
}
