$ErrorActionPreference = 'Stop'
$checkRoot = $PSScriptRoot
$checkProject = Join-Path $checkRoot 'CommandUndoChecks.csproj'
$templateOutput = Join-Path $checkRoot 'obj/TemplateChecks'
& dotnet run --project $checkProject -p:NuGetAudit=false -- --templates $templateOutput
if ($LASTEXITCODE -ne 0) { throw 'Command template generation failed.' }
$templateProject = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <NuGetAudit>false</NuGetAudit>
    <DefineConstants>UNITY_EDITOR</DefineConstants>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include="../../CommandUndoChecks.csproj" /></ItemGroup>
</Project>
'@
Set-Content -LiteralPath (Join-Path $templateOutput 'GeneratedTemplates.csproj') -Value $templateProject -Encoding utf8
& dotnet build (Join-Path $templateOutput 'GeneratedTemplates.csproj') -p:NuGetAudit=false --nologo
if ($LASTEXITCODE -ne 0) { throw 'Generated Command templates did not compile.' }
