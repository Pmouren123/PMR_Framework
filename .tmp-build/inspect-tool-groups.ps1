$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::LoadFrom('E:/engine/U6/Editor/Data/Managed/UnityEngine/UnityEngine.CoreModule.dll')
[void][Reflection.Assembly]::LoadFrom('E:/engine/U6/Editor/Data/Managed/UnityEngine/UnityEngine.JSONSerializeModule.dll')
$mcpAssembly = [Reflection.Assembly]::LoadFrom((Resolve-Path .tmp-build/PMR.UnityMCP.Editor.dll))
$mcpRegistry = $mcpAssembly.GetType('PMR.UnityMCP.Editor.Tools.ToolRegistry')
$mcpGroups = $mcpAssembly.GetType('PMR.UnityMCP.Editor.MCP.Server.MCPToolGroups')
$mcpPolicy = $mcpAssembly.GetType('PMR.UnityMCP.Editor.MCP.Server.MCPToolExportPolicy')
$mcpProfiles = $mcpAssembly.GetType('PMR.UnityMCP.Editor.MCP.Server.MCPToolExportProfile')
$mcpOperations = @()
foreach ($mcpSource in Get-ChildItem Modules/pmr_-unity-mcp/Editor/Tools/Builtins -Filter '*.cs') {
    $mcpText = Get-Content -Raw $mcpSource.FullName
    if ($mcpText -notmatch '\[ToolProvider\(') { continue }
    $mcpClass = [regex]::Match($mcpText, 'internal static class (\w+)').Groups[1].Value
    $mcpType = $mcpAssembly.GetType('PMR.UnityMCP.Editor.Tools.Builtins.' + $mcpClass)
    foreach ($mcpMethod in $mcpType.GetMethods([Reflection.BindingFlags]'Public,Static')) {
        $mcpName = $mcpRegistry.GetMethod('ToSnakeCase').Invoke($null, @($mcpMethod.Name))
        $mcpGroup = $mcpGroups.GetMethod('GetGroup').Invoke($null, @($mcpName, $mcpMethod))
        $mcpOperations += [pscustomobject]@{ name=$mcpName; group=$mcpGroup; method=$mcpMethod }
    }
}
foreach ($mcpProfileName in @('Core','Full')) {
    $mcpEnum = [Enum]::Parse($mcpProfiles, $mcpProfileName)
    $mcpAllowed = @($mcpOperations | Where-Object { $mcpPolicy.GetMethod('IsToolAllowed').Invoke($null, @($_.name, $mcpEnum, $false, $null, $false, $null)) })
    $mcpExposed = @($mcpAllowed | ForEach-Object { if ($_.group) { $_.group } else { $_.name } } | Sort-Object -Unique)
    Write-Output "$mcpProfileName built-in surface: $($mcpAllowed.Count) operations -> $($mcpExposed.Count) tools"
    Write-Output ($mcpExposed -join ', ')
}
$mcpOperations | ForEach-Object { [pscustomobject]@{ name=$_.name; group=$_.group } } | ConvertTo-Json | Set-Content .tmp-build/tool-groups.json
$mcpSchemaBuilder = $mcpAssembly.GetType('PMR.UnityMCP.Editor.Tools.ToolSchemaBuilder')
$mcpSchemaBuilder.GetMethod('BuildFromMethod').Invoke($null, @('pmr_package', $mcpRegistry.GetMethod('GetMethod'))) | Out-Null
