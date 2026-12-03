param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$pmrGeneratorProject = Join-Path $PSScriptRoot 'PMR.RegistrationGenerator.csproj'
dotnet build $pmrGeneratorProject -c $Configuration --source https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw 'PMR generator build failed.' }
$pmrFrameworkRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$pmrAnalyzerDirectory = Join-Path $pmrFrameworkRoot 'Analyzers'
New-Item -ItemType Directory -Path $pmrAnalyzerDirectory -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "bin/$Configuration/netstandard2.0/PMR.RegistrationGenerator.dll") -Destination $pmrAnalyzerDirectory
