# PMR Package AI API

Source: `Editor/PMR_PackageManager/PMR_ModulePackageAI.cs`.

## MCP entry

Unity MCP exposes `pmr_package` through its default `core` and `full` profiles. Use flat tool arguments matching the API fields below, with `git_url` mapping to `gitUrl` and `workspace_path` mapping to `workspacePath`. `action` defaults to `status`; `confirm` and `overwrite` default to false. The tool returns the API JSON unchanged and returns `editor_busy` during compilation, asset refresh, or Play Mode. Custom Tool Exposure lists must explicitly include `pmr_package`.

Example tool arguments:

```json
{"action":"list","scope":"local"}
```

```json
{"action":"update","id":"PMR.UI","confirm":true,"overwrite":true}
```

```json
{"action":"update_framework","confirm":true,"overwrite":true}
```

Run the update first with `confirm:false` to inspect its preflight. When `refreshQueued` is true, wait for refresh/compilation and reconnect if the MCP module reloaded. Inspect current state before retrying a write whose result was interrupted.

## Editor API

Call the public static method from the Unity Editor:

```csharp
string responseJson = PMR_ModulePackageAI.Execute(requestJson);
```

The protocol is `com.pmr.framework.package-ai` version `1.5.0`. The `protocol` request field is optional, but a supplied value must match.

## Operations

| Action | Required fields | Behavior |
| --- | --- | --- |
| `status` | none | Returns supported actions, catalog path, and live package counts |
| `list` | optional `scope`, `query` | Lists `all`, `official`, `local`, or `custom` package records |
| `get` | `id`; optional `scope` | Exact match against module ID, registry ID, package name, config path, or workspace path |
| `sync` | `confirm:true` | Rebuilds the derived local module catalog |
| `download` / `install` | `id`, then `confirm:true` | Downloads the official registration's Git source and installs into `Modules`; both actions share the same implementation |
| `import` | `source`; `path` for disk or bundle, or `gitUrl` for Git; then `confirm:true` | Imports one or more module workspaces |
| `check_updates` | optional `id` | Fetches Git-backed local modules and reports the remote version without changing `Modules` |
| `update` | `id`, then `confirm:true` and `overwrite:true` | Replaces the selected local module workspace with a newer Git package |
| `update_framework` | `confirm:true` and `overwrite:true` | Overwrites local framework files from `PMR_Framework.GitUrl` and preserves `Modules` |
| `uninstall` | `id`; then `confirm:true` and exact `workspacePath` | Deletes only a package-manager external import directly below `Modules` |

Set `pretty:true` for indented responses. `overwrite` defaults to false and is considered only for a confirmed `download`, `install`, `import`, `update`, or `update_framework`.

Every response contains `protocol`, `protocolVersion`, `action`, `ok`, `code`, and `message`. Package records include identity, category, install/removal state, paths, `version`/`frameworkVersion`/`minUnityVersion`, `unityCompatibility` (`undeclared`, `compatible`, `incompatible`, `invalid`), `unityCompatibilityMessage`, and Git source resolved from module JSON `gitUrl`, then import origin, then the official registry. The framework is not a package record; update it with `update_framework`.

Package records do not expose a dependencies field; read the module JSON at `configPath` or use the package-manager dependency UI. `download` and `install` resolve the named registration to its Git source; they do not parse `module.dependencies` to install missing dependencies. The shared importer then discovers all top-level module workspaces in that source, without filtering them again by the selected package ID. One Git source can therefore import multiple workspaces; inspect `importedWorkspacePaths` for the actual result. Use the package-manager window's **连带依赖安装** for a dependency-first plan, or install the dependencies explicitly. Verify discovery in `PMR_ModulePackageImporter.FindWorkspaceRoots` and the AI dispatch in `PMR_ModulePackageAI.Install`; dependency planning lives in `PMR_ModuleDependencyResolver` and `PMR_ModuleInstallPlanner`.

For `check_updates`, inspect each package's `updateStatus`: a top-level `ok:true` can still contain `check_failed: ...` entries. `update` checks version availability before confirmation and returns `up_to_date` when no newer version is found, even with `overwrite:true`; that flag acknowledges replacement and does not force same-version refresh.

Important response codes:

| Code | Meaning |
| --- | --- |
| `ok` | The read or mutation completed |
| `already_installed` | The requested official package already has a local instance; this is successful and idempotent |
| `confirmation_required` | Preflight succeeded; inspect the response and explicitly confirm |
| `overwrite_required` | Existing workspace paths conflict; decide whether to retry with `overwrite:true` |
| `ambiguous_package` | More than one exact identity matched; use a returned exact path |
| `no_packages_found` | A disk source contains no parseable PMR module configs |
| `workspace_mismatch` | Confirmed uninstall did not echo the preflight workspace |
| `package_not_removable` | The target is not recorded as an external import |

`confirmation_required` deliberately returns `ok:false`; it means no mutation occurred.

Package records returned by `check_updates` and `update` include `remoteVersion`, `updateAvailable`, and `updateStatus`.

Optional update flow:

```json
{"action":"check_updates","id":"PMR.UI"}
```

If `updateAvailable` is true, confirm replacement explicitly:

```json
{"action":"update","id":"PMR.UI"}
```

```json
{"action":"update","id":"PMR.UI","confirm":true,"overwrite":true}
```

Update the framework independently of module packages:

```json
{"action":"update_framework"}
```

```json
{"action":"update_framework","confirm":true,"overwrite":true}
```

## Examples

Discover official packages:

```json
{"action":"list","scope":"official","query":"UI"}
```

Download and install an official package using its returned exact ID (no Git URL required). `install` remains compatible. Existing packages return `already_installed`; use `update` to replace them:

```json
{"action":"download","id":"PMR.UI"}
```

```json
{"action":"download","id":"PMR.UI","confirm":true}
```

Import a disk workspace:

```json
{"action":"import","source":"disk","path":"D:/PMRModules/MyModule"}
```

```json
{"action":"import","source":"disk","path":"D:/PMRModules/MyModule","confirm":true}
```

Import a module integration pack JSON (`com.pmr.framework.module-bundle`). The pack stores a package name plus module display names, Git URLs, and optional dependency references. Its current ordering matches references against each entry's trimmed displayName, not the imported module JSON's module.id; blank names have no dependency-match identity. Each Git URL is imported in the resulting order, with matched dependencies before their dependents:

```json
{"action":"import","source":"bundle","path":"Assets/pmr_-framework/Editor/PMR_PackageManager/Config/Bundles/Starter.json"}
```

```json
{"action":"import","source":"bundle","path":"Assets/pmr_-framework/Editor/PMR_PackageManager/Config/Bundles/Starter.json","confirm":true}
```

Uninstall uses the exact path returned by preflight:

```json
{"action":"uninstall","id":"PMR.UI"}
```

```json
{
  "action": "uninstall",
  "id": "PMR.UI",
  "workspacePath": "Assets/pmr_-framework/Modules/pmr_-ui",
  "confirm": true
}
```

## Unity compatibility

Module config 1.7.0 declares `module.minUnityVersion`; official registry 1.4.0 declares it on each source; catalog 1.3.0 copies it from module metadata. The package editor requires a valid declaration when creating or saving a module, and the creator defaults to the current editor version. Supported forms include `2022.3`, `6000.4.0`, and `6000.5.3f1`. Numeric components and alpha/beta/final/patch release ordering determine compatibility; never compare version strings lexically.

Legacy missing/empty declarations remain `undeclared`: show a warning and allow installation. Malformed declarations and versions above the current editor block installation, including transitive dependencies. Installed local dependencies take precedence over registry definitions. The importer validates actual source JSON before staging or overwriting workspaces, including Git, disk, bundle and update paths. `unity_version_incompatible` identifies a compatibility rejection. Bundles retain their existing protocol and obtain requirements from the referenced modules.

`check_updates` records additionally expose `remoteMinUnityVersion` and `remoteUnityCompatibility`. An available version is not necessarily compatible. Confirmed updates still validate the downloaded documents before replacement.
