# crater

> **If you can support author:** [Place](https://www.roblox.com/games/104318394065422/donating)

A project manager for Luau and Roblox, and for [SkidLang](#skidlang-projects), written in C# on .NET 10.

One `crater.json` describes the whole project: the packages it uses, the tools it needs (Rojo, luau-lsp, StyLua and others), its scripts and how it is published. crater creates the project from a template, installs packages from the crater registry, Wally, pesde, Forest, Ember and LuaRocks, pins the same tool versions for the whole team, runs Rojo with a live reinstall and checks the project with `doctor` and `audit`.

It started as a package manager like Wally or pesde, borrows ideas from Cargo and npm, and keeps its registry in a plain GitHub repository where anyone can publish through a pull request.

**The project**

- `crater init --template game|library|plugin` creates a ready Rojo project, `crater import` converts `wally.toml` and `pesde.toml`
- Pinned tools: `crater tool add rojo luau-lsp` puts the versions into `crater.json`, everyone who clones the project gets the same ones. The list of known tools lives in [`tools.json`](tools.json) and grows without a release
- `crater run` for project scripts, `crater dev` for Rojo plus a reinstall every time `crater.json` changes
- `crater doctor` checks the setup, `crater audit` checks the packages: deprecated versions, scripts that run in your game, licenses, backdoor patterns, updates
- `crater build` for [SkidLang projects](#skidlang-projects), which are described by a `<name>.crater` file in TOML
- Workspaces, [monorepositories](#monorepositories) you pick parts from, [interfaces](#interfaces) with `crater find-interface`, `crater bump` for versions, `crater self-update`, Tab completion for PowerShell, bash, zsh and fish

**The packages**

- Three dependency groups (`import_client`, `import_server`, `import_develop`), each installed into a folder you name
- Short version syntax: `scope/name^`, `=1.2.3`, `+1.2.3`, `^1.2.3`, `~1.2.3`
- Aliases (`Promise:evaera/promise^4`), local folders (`@path:../lib`) and git repositories (`@git+https://...#v1`)
- Every package is installed once per folder, and `overrides` force one version for the whole tree
- Link files re-export `export type` declarations, so luau-lsp sees package types
- Lock file with sha256 checks, parallel downloads, a summary of what changed
- Installs from the crater registry, Wally, pesde, Forest, Ember and LuaRocks (plain Lua rocks), also mixed in one project
- `outdated`, interactive `update -i`, `why`, `bisect` to find the update that broke your test, `graph`, `search`, `info`, `patch`, `unused`, `size`, `licenses`
- Changelogs and deprecation messages from package authors, shown on install, update and the website
- Optional updates of `.luaurc` aliases and the luau-lsp definition files in VS Code
- Optional confirmation before every action that changes files, colored output

**The registry**

- A git registry with pull request checks that scan every package for backdoors
- A static package website with search, popular packages, versions and changelogs
- Private registries for teams, on a private GitHub repository

---

## Contents

1. [Installation](#installation)
2. [Quick start](#quick-start)
3. [crater.json](#craterjson)
4. [crater.settings.json](#cratersettingsjson) and [.crater-declare](#crater-declare)
5. [Dependency syntax](#dependency-syntax)
6. [Aliases](#aliases)
7. [One copy per package and overrides](#one-copy-per-package-and-overrides)
8. [Local and git dependencies](#local-and-git-dependencies), [Vendored dependencies](#vendored-dependencies)
9. [Workspaces](#workspaces), [Monorepositories](#monorepositories), [Interfaces](#interfaces)
10. [Realms and transitive dependencies](#realms-and-transitive-dependencies)
11. [Relative dependencies](#relative-dependencies)
12. [What gets installed](#what-gets-installed)
13. [Editor integration](#editor-integration)
14. [crater.lock](#craterlock)
15. [Everyday commands](#everyday-commands)
16. [Patching packages](#patching-packages)
17. [Tools](#tools)
18. [Aliases in game code](#aliases-in-game-code), [Live development](#live-development), [Azul](#azul)
19. [Package reports](#package-reports)
20. [SkidLang projects](#skidlang-projects)
21. [The registry](#the-registry)
22. [Publishing](#publishing)
23. [The package website](#the-package-website)
24. [Releasing crater](#releasing-crater)
25. [Command reference](#command-reference)
26. [Environment variables](#environment-variables)
27. [Limitations](#limitations)
28. [Source layout](#source-layout)

---

## Installation

One script for every system. It detects Windows, Linux or macOS and the processor (x64 or arm64) by itself.

**Windows** (PowerShell):

```powershell
irm https://raw.githubusercontent.com/TheExeDEV/crater/main/installers/install | iex
```

**Linux, macOS, Git Bash:**

```bash
curl -fsSL https://raw.githubusercontent.com/TheExeDEV/crater/main/installers/install | sh
```

Both lines run the same file. It downloads the latest release into `%LOCALAPPDATA%\crater\bin` (Windows) or `~/.crater/bin` and adds that folder to `PATH`: the user `PATH` on Windows, `~/.bashrc`, `~/.zshrc`, `~/.profile` and fish on Linux and macOS. Open a new terminal and run `crater --version`. Update later with `crater self-update`; once a day crater checks for a new version and tells you after a command finishes.

Options, set before the command: `CRATER_VERSION=0.1.0` installs a specific version, `CRATER_INSTALL_DIR` changes the folder, `CRATER_NO_PATH=1` leaves `PATH` alone. In PowerShell: `$env:CRATER_VERSION = "0.1.0"`.

**Manually:** download `crater-<platform>` from [the latest release](https://github.com/TheExeDEV/crater/releases/latest), rename it to `crater` (or `crater.exe`) and put it on your `PATH`.

### Tab completion

```bash
crater completion
```

Run it once, open a new terminal, type `crater ` and press Tab. It completes commands, flags, subcommands like `crater tool add`, your dependencies after `remove`, `update`, `why` and `patch`, and your scripts after `run`. It picks your shell by itself: PowerShell (both 5 and 7 profiles) on Windows, otherwise bash, zsh or fish from `$SHELL`. Name it to choose: `crater completion install zsh`. Running it again replaces the old block instead of adding a second one. `crater completion powershell` (or `bash`, `zsh`, `fish`) only prints the script, if you want to add it to your profile yourself.

### Uninstall

Also one script for every system:

```powershell
irm https://raw.githubusercontent.com/TheExeDEV/crater/main/installers/uninstall | iex
```

```bash
curl -fsSL https://raw.githubusercontent.com/TheExeDEV/crater/main/installers/uninstall | sh
```

It removes the crater executable and the `PATH` entries the installer added. Other files in the install folder stay. The download cache and settings are kept; to remove them too:

```powershell
$env:CRATER_PURGE = 1; irm https://raw.githubusercontent.com/TheExeDEV/crater/main/installers/uninstall | iex
```

```bash
curl -fsSL https://raw.githubusercontent.com/TheExeDEV/crater/main/installers/uninstall | sh -s -- --purge
```

Installed as a .NET tool instead? Run `dotnet tool uninstall -g crater`.


The default registry is [TheExeDEV/crater-registry](https://github.com/TheExeDEV/crater-registry), browse it at [registry.crater-dev.workers.dev](https://registry.crater-dev.workers.dev/). It works without any config.

**As a .NET tool** (needs the .NET 10 SDK):

```bash
dotnet pack src/Crater -c Release -o nupkg
```

```bash
dotnet tool install -g crater --add-source ./nupkg
```

**From source:**

```bash
dotnet build src/Crater -c Release
```

```bash
dotnet src/Crater/bin/Release/net10.0/crater.dll --help
```

---

## Quick start

```bash
crater init
```

This creates `crater.json` and `crater.settings.json` with everything filled in: the package name comes from your GitHub login (after `crater login`, otherwise from your computer user name) and the folder name, `"registry": "https://github.com/TheExeDEV/crater-registry"` is already set.

To start a whole project instead of only the config, pick a template:

| Command | What you get |
|---|---|
| `crater init --template game` | `default.project.json` for a place (`ReplicatedStorage.Shared`, `ServerScriptService.Server`, `StarterPlayerScripts.Client`, the package folders), a server and a client script, a shared module, `.gitignore`. `can_publish` is `false`. |
| `crater init --template library` | `src/init.luau`, `default.project.json`, `README.md` with install instructions, `CHANGELOG.md`, `.gitignore`. Ready for `crater publish`. |
| `crater init --template plugin` | A Studio plugin script with a toolbar button, `default.project.json` for `rojo build -o plugin.rbxm`, `.gitignore`. |
| `crater init --template skid` | `<name>.crater`, `src/Main.skid` and `.gitignore` for a program in SkidLang, see [SkidLang projects](#skidlang-projects). |

Existing files are never overwritten. Add packages and install:

```bash
crater add evaera/promise^4 --client
```

```bash
crater install
```

```
» Resolving dependencies
████████████████████████ 1/1 downloading evaera/promise@4.0.0

  + evaera/promise 4.0.0  client

✓ 1 change, 1 package installed in 0.4s
```

In code:

```luau
local Promise = require(ReplicatedStorage.Packages.promise)
```

---

## crater.json

Every project and every package has a `crater.json`. `crater init` writes every field below (except `icon`), empty ones included, so you can see what exists and fill in what you need. crater keeps the fields in groups separated by empty lines and writes them in the same order every time it saves the file. The first line, `"$schema"`, points at [`schemas/crater.schema.json`](schemas/crater.schema.json): VS Code and other editors then explain every field when you hover it, suggest fields as you type and underline mistakes. `crater.settings.json` gets [its own schema](schemas/crater.settings.schema.json).

```json
{
  "$schema": "https://raw.githubusercontent.com/TheExeDEV/crater/main/schemas/crater.schema.json",

  "name": "theexedev/my-game",
  "version": "1.0.0",
  "description": "My game",
  "authors": ["TheExeDEV"],
  "license": "MIT",
  "keywords": ["game"],
  "repository": "https://github.com/TheExeDEV/my-game",

  "registry": ["crater", "team"],
  "registries": { "team": "https://github.com/MyStudio/team-registry" },
  "can_publish": true,
  "publish_also_in": ["team"],
  "import_to": "shared",

  "path_to_main": "src/init.luau",
  "icon": "assets/icon.png",
  "path_to_definition_files": ["types/api.d.luau", "defs", "extra/*.d.luau"],
  "package_files": { "exclude": ["tests/"], "allow": ["scripts/setup.sh"] },

  "import_client": ["beta/adof+0.12.44", "Promise:evaera/promise^4", "team#mystudio/combat^1"],
  "import_server": ["dep/dependency^"],
  "import_develop": ["roblox/testez^0.4"],
  "import_relative": ["bebra/zxc^1"],
  "relative": "src",
  "overrides": ["evaera/promise^4.1.0"],

  "workspace": ["packages/*"],
  "scripts": { "build": "rojo build -o build.rbxl" },
  "tools": { "rojo": "rojo-rbx/rojo@7.7.1", "luau-lsp": "JohnnyMorganz/luau-lsp@1.70.1" },
  "package_scripts": { "block": false, "allow": ["sleitnick/cmdr"] },

  "monorepository-elements": {},
  "interface": false,
  "realized_interfaces": []
}
```

| Field | Description |
|---|---|
| `name` | `scope/name`, lowercase letters, digits, `_` and `-`. In a GitHub registry the scope is your GitHub login in lowercase. |
| `authors`, `description`, `license`, `keywords` | Shown by `info`, `search` and the website. |
| `version` | Three numbers, `MAJOR.MINOR.PATCH`, for example `1.0.0` (not `1.0`), optional `-prerelease`. A project that is never published can keep any value. |
| `registry` | Where dependencies without a prefix come from and where `publish` goes: a name (`crater`, `wally`, `pesde`, `forest`, `ember` or one from `registries`), a URL or a folder, or a list of them tried in order. `crater init` writes `"crater"`. See [Several registries](#several-registries) and [Registry locations](#registry-locations). |
| `repository` | Source code URL, shown on the website. |
| `registries` | Names for your own registries: with `"team": "https://github.com/MyStudio/team-registry"` you write `team#mystudio/combat^1` in dependencies and `"team"` in `registry`. `crater`, `wally`, `pesde`, `forest` and `ember` are built in. See [Several registries](#several-registries). |
| `can_publish` | `true` lets `crater publish` send the package. `crater init` sets `true`; use `false` for games that are never published. |
| `publish_also_in` | Extra registries `crater publish` sends to after the first one in `registry`: a name (`crater`, `wally`, `pesde`, `forest`, `ember` or one from `registries`), a URL or a folder, or a list of them. A version already present in an extra registry is skipped. See [Several registries](#several-registries). |
| `package_scripts` | `block: true` refuses packages that run scripts in your game, except the ones in `allow`. See [Packages that run scripts](#packages-that-run-scripts). The old fields `block_package_scripts` and `allow_scripts_from` still work and are combined with it. |
| `import_to` | Where the package may run: `client`, `server` or `shared`. A `server` package cannot go into `import_client` and the other way round. |
| `path_to_main` | Entry module, for example `src/init.luau`. Empty or a folder without `init.luau` makes the package a [collection of modules](#packages-without-a-main-module). |
| `icon` | Optional picture of the package for the registry website, a path inside the package like `"assets/icon.png"`: `.png`, `.jpg`, `.webp`, `.gif` or `.svg`, at most 256 KB (256x256 pixels is plenty). `crater pack` and `crater publish` check it. Without an icon (and for Wally and pesde packages, which have none) the site shows the GitHub avatar of the scope, or a neutral placeholder. |
| `path_to_definition_files` | `.d.luau` files added to VS Code settings on install. Each entry is a file, a folder (every `.d.luau` inside it) or a pattern with `*` / `**`. Empty means every `*.d.luau` in the package (up to 10). The old single-file field `path_to_definition_file` still works. |
| `path_to_definition_files` entries | Instead of a path, an entry can be `{ "path": "src/core.d.luau", "name": "funny_core_types", "priority": 100, "show_as_module": true }` to set the name, the [lunaut](#editor-integration) priority and `show_as_module` of those files alone. |
| `definition_priority` | Load priority of the package's `.d.luau` files in [lunaut](#editor-integration): higher loads first. Set it on a package whose types others extend. Unset leaves the `--!priority` line of the file, or `0`. |
| `definition_show_as_module` | `true` makes lunaut show the types of the package's `.d.luau` files as a module named after the package: `core.pointer` instead of `pointer`. |
| `import_client`, `import_server`, `import_develop` | Dependencies, see [Dependency syntax](#dependency-syntax). |
| `import_relative`, `relative` | Dependencies a package expects next to its code, see [Relative dependencies](#relative-dependencies). |
| `overrides` | Force one version (or a local or git copy) of a package for the whole tree. See [overrides](#one-copy-per-package-and-overrides). |
| `vendor_packages` | Internal dependencies the package embeds instead of the consumer installing them: `{ "import_client": [...], "import_server": [...], "import_develop": [...] }`. See [Vendored dependencies](#vendored-dependencies). |
| `package_root` | Folder to pack and publish instead of the project folder, for example `"bin/core"` with a build output. See [Publishing a build](#publishing-a-build). |
| `workspace` | Folders of a monorepo, see [Workspaces](#workspaces). |
| `scripts` | Commands for `crater run`. |
| `tools` | Tools pinned to the project, `owner/repo@version`, written by `crater tool add`. See [Tools](#tools). |
| `package_files` | `exclude`: extra glob patterns left out of the published archive, on top of `.gitignore` and `.craterignore`. `allow`: scripts (`.sh`, `.bat`, `.ps1`...) to keep, see [What goes into the package](#what-goes-into-the-package); programs cannot be allowed. The old fields `exclude` and `allow_files` still work and are combined with it. |
| `monorepository-elements` | The packages of a monorepository; not empty makes this package one, see [Monorepositories](#monorepositories). |
| `interface`, `realized_interfaces` | Marks the package as an interface, or lists the interfaces it implements, see [Interfaces](#interfaces). |
| `$schema` | Lets editors show the descriptions of the fields. crater ignores it. |

---

## crater.settings.json

Install settings of your project. The folder names live here and only here: crater has no built-in folder names. `crater init` writes a full file:

```json
{
  "$schema": "https://raw.githubusercontent.com/TheExeDEV/crater/main/schemas/crater.settings.schema.json",
  "client": { "path": "Packages", "alias": "" },
  "server": { "path": "ServerPackages", "alias": "" },
  "develop": { "path": "DevPackages", "alias": "" },
  "luaurc": ".luaurc",
  "vscode_definitions": true,
  "confirm": true,
  "link_style": "roblox"
}
```

| Field | Description |
|---|---|
| `client`, `server`, `develop` | Where the packages of `import_client`, `import_server` and `import_develop` go. `path` is the folder (required when the list has dependencies, nested paths work); `alias` is its name in `.luaurc`, so `"Shared"` gives `require("@Shared/promise")`, empty means the folder name (`@Packages`). A plain string, `"client": "Packages"`, sets only the folder. |
| `luaurc` | Which `.luaurc` gets an alias for every package folder on install, or `false` to leave `.luaurc` alone. If `.vscode/settings.json` already has `"luau-lsp.server.baseLuaurc"`, that file is used instead. Another file, for example `"src/config.luaurc"`, gets the aliases with paths relative to it (`"../Packages"`), and crater sets `"luau-lsp.server.baseLuaurc"` so luau-lsp uses it. |
| `vscode_definitions` | Keep `luau-lsp.types.definitionFiles` in `.vscode/settings.json` up to date with the `.d.luau` files of installed packages. When it is `false` and a new or updated package comes with `.d.luau` files, `install` says once that luau-lsp will not see them. |
| `confirm` | Ask before every change. `-y` skips the questions for one run. |
| `link_style` | `roblox` (default) or `string`, see [Link styles](#link-styles). |
| `language_server` | `auto` (default), `luau-lsp`, `lunaut` or `both`: which language server gets the `.d.luau` files of installed packages, see [Editor integration](#editor-integration). |
| `darklua` | `true` (default): when your code requires through aliases like `@Packages/promise`, `install` sets up darklua so the code works in Roblox, see [Aliases in game code](#aliases-in-game-code). `false` turns it off. |
| `sync` | `auto` (default), `rojo` or `azul`: which tool syncs the project with Studio, see [Azul](#azul). `auto` picks Rojo when `default.project.json` exists and Azul when a `sync/` folder exists. |
| `vendor` | Where `vendor_packages` go: `client`, `server` and `develop`, each with `path` (`_vendor/<realm>` when empty) and `alias`, like the package folders above. See [Vendored dependencies](#vendored-dependencies). |
| `self_update_repo` | Global settings only: `Owner/Repo` used by `crater self-update`. |

The long names of older crater versions are still read: `import_client_path` and `import_client_alias` (and the same for server and develop), `on_install_update_luaurc` with `luaurc_path`, `on_install_update_vscode_luau_definition_files` and `on_install_should_i_ask_your_permission_to_do_any_action`. When a file has both, the new name wins.

Settings are merged from two files, the project wins:

1. global: `%APPDATA%\crater\settings.json` (Windows) or `~/.config/crater/settings.json`
2. project: `crater.settings.json` next to `crater.json`

The registry is not a setting: it lives in `crater.json`, because it is part of the package and travels with it when published. If `registry` is empty, the registry built into crater is used.

Older projects keep working: `crater.config.json` is still read when there is no `crater.settings.json`, and the old field `repository_registry` in `crater.json` is still read when `registry` is empty. A `registry` left in a settings file is ignored with a warning.

### Confirmations

```
? Create folder Packages (4 packages: ...) [Y/n/a]
```

`Enter` or `y` does it, `n` skips it (refusing to build a package folder cancels the install), `a` says yes to everything for this run. Without a terminal the action is skipped with a warning, so use `-y` in CI.

---

## .crater-declare

`crater init` also writes `.crater-declare`, a JSON file that says crater manages this folder and tells other tools, for example package managers that migrate projects to or from crater, everything they need to read crater files without hard coding crater's rules:

```json
{
  "path_to_crater_settings": "crater.settings.json",
  "path_to_package_info": "crater.json",
  "api_version": 3,
  "features": { "dependencies": 1, "tools": 1, "scripts": 1, "workspaces": 1, "interfaces": 1, "monorepository": 2, "settings": 2, "package_rules": 3, "registry_names": 3, "sync": 3, "vendor_packages": 3, "definition_priority": 3, "definition_show_as_module": 3, "definition_file_options": 3 },
  "schemas": { "package_info": "https://.../crater.schema.json", "crater_settings": "https://.../crater.settings.schema.json" },
  "registries": { "crater": "...", "wally": "https://github.com/UpliftGames/wally-index", "pesde": "...", "forest": "...", "ember": "..." },
  "realms": { "import_client": "client", "import_server": "server", "import_develop": "develop" },
  "dependency": { "pattern": "...", "operators": { ... }, "sources": { ... }, "registry": "..." },
  "defaults": { "authors": [], "description": "", "registry": "crater", "package_scripts": { "block": false, "allow": [] }, ... },
  "path_to_lock_file": "crater.lock",
  "vendor": { "field": "vendor_packages", "realms": ["client", "server", "develop"], "folder": "_vendor", "lock_section": "vendor", "artifact_path": "...", "package_root": "package_root", "prepack_script": "prepack", "lists": { "import_client": "client", ... }, "folders": { "client": { "path": "_vendor/client", "alias": "client" }, ... }, "packed_realms": ["client", "server"], "marker_file": ".crater-vendor" },
  "cli": { "json_output": { "changelog": 1, "info": 1, "list": 1, "outdated": 1, "search": 1, "tags": 1 } },
  "sync": { "tool": "azul", "directory": "sync", "packages": { "Packages": "ReplicatedStorage.Packages", ... } }
}
```

| Key | What it tells other tools |
|---|---|
| `path_to_package_info`, `path_to_crater_settings` | Where `crater.json` and `crater.settings.json` are. |
| `api_version` | The format of the crater files, see the table below. |
| `features` | Each feature crater files use and the format version of that feature, so a tool can support some of them and skip the rest. |
| `schemas` | JSON schemas of both files: every field, its type and what it does. |
| `registries` | The built in registry names (`crater#`, `wally#`, `pesde#`, `forest#`, `ember#`, `luarocks#`) and their addresses. Names from `registries` in `crater.json` come on top. |
| `realms` | Which dependency list installs where. |
| `dependency` | How to read a dependency string like `Promise:wally#evaera/promise^4`: a regular expression with named groups (`alias`, `registry`, `scope`, `name`, `op`, `ver`, `source`), what every version operator means, the `@path:` and `@git+` sources, and which registry a dependency without a prefix comes from. |
| `defaults` | The value of every optional `crater.json` field that sets nothing: a field equal to it behaves as if it were missing, so a tool can drop it. An empty `registry` (`""` or `[]`) also means `crater`. |
| `path_to_lock_file` | Where `crater.lock` is: the exact installed versions, their registries and sha256. |
| `vendor` | How [vendored dependencies](#vendored-dependencies) work: the `crater.json` field and which list goes to which realm, the folder and alias of every realm, the section of `crater.lock`, which realms are shipped and the file that marks a shipped vendor folder, the field for [publishing a build](#publishing-a-build) and the script that runs before packing. |
| `sync` | Which tool syncs the project with Studio: `{ "tool": "rojo", "project": "default.project.json" }`, `{ "tool": "azul", "directory": "sync", "packages": { folder: place } }` with where each package folder goes in Studio, or `{ "tool": "none" }`. |
| `cli.json_output` | Each command that prints JSON with `--json` and the version of its JSON format, see [JSON output](#json-output). The version goes up when the output of that command changes, so a tool can check it before reading. A tool can run `crater outdated --all --json` instead of reading the registry itself. |

The file is hidden (a dot file, and marked hidden on Windows, so you only see it with "show hidden items" turned on), it stays out of published packages, and it should be committed with the project.

crater checks it on every command. When the file is missing, broken, points at files that do not exist, is out of date or describes an older API, crater says so and writes it again. New crater versions only add keys to this file and never rename or remove the old ones; when only new keys are missing, crater adds them without a message. `api_version` and `features` change when the format of crater files changes, so other tools can tell what they are reading:

| `api_version` | Format |
|---|---|
| `1` | crater 0.5.5: long names in `crater.settings.json` (`import_client_path`, `on_install_update_luaurc`...), `"monorepository": true` next to `monorepository-elements`. |
| `2` | crater 0.5.6: `crater.settings.json` uses `client`, `server`, `develop` (`path`, `alias`), `luaurc`, `vscode_definitions`, `confirm`; a package is a monorepository when `monorepository-elements` is not empty. Files in format 1 are still read. |
| `3` | crater 0.5.7: `crater.json` has `package_scripts` (`block`, `allow`) and `package_files` (`exclude`, `allow`), `registry` may name registries (`"crater"`, `"team"`), and fields come in groups. Files in formats 1 and 2 are still read. |

## Dependency syntax

```
[Alias:][registry#]scope/name<operator><version>
[Alias:]scope/name@<source>
```

| Spec | Meaning |
|---|---|
| `bebra/dbv^` or `bebra/dbv` | latest stable version |
| `bebra/zxc=1.2.3` | exactly 1.2.3 |
| `beta/adof+0.12.44` | 0.12.44 or newer |
| `a/b^1.2.3` | compatible: `>=1.2.3 <2.0.0` (for 0.x: `^0.2.3` is `<0.3.0`) |
| `a/b^1` | `>=1.0.0 <2.0.0` |
| `a/b@1.2.3` | the same as `a/b^1.2.3`, handy in the Windows terminal (see below) |
| `a/b~1.2.3` | patch updates only: `>=1.2.3 <1.3.0` |
| `Promise:evaera/promise^4` | any of the above with an [alias](#aliases) |
| `wally#sleitnick/knit^1` | from another registry, see [Several registries](#several-registries) |
| `me/lib@path:../lib` | a [local folder](#local-and-git-dependencies) |
| `me/lib@git+https://github.com/me/lib.git#v1.0.0` | a [git repository](#local-and-git-dependencies) at a tag, branch or commit |

- `=` needs a full `MAJOR.MINOR.PATCH`.
- Prereleases are picked only by `=` or by a requirement that names a prerelease of the same version.
- Names are case insensitive and stored in lowercase.
- In the Windows `cmd` terminal `^` is a special character and disappears from commands. Type `crater add a/b@1.2.3` or put the spec in quotes: `crater add "a/b^1.2.3"`. PowerShell, Git Bash and `crater.json` are not affected. If the sign gets lost, crater says so and suggests the `@` form.

---

## Aliases

The link file is named after the short package name: `beta/adof` becomes `adof.luau`. An alias picks the name yourself:

```json
"import_client": [
  "Promise:evaera/promise^4",
  "OtherPromise:other/promise^1",
  "Signal:bebra/zxc=1.2.3"
]
```

```luau
local Promise = require(ReplicatedStorage.Packages.Promise)
```

- Use it when two packages share a short name or the name is inconvenient.
- An alias starts with a letter and contains letters, digits, `_` and `-`.
- Link names must be unique per list, compared case insensitively (`Promise` and `promise` are the same file on Windows).
- Aliases work inside packages too: a package that lists `Signal:bebra/zxc^1` gets `Signal.luau` next to it.
- `crater add Alias:scope/name^` replaces an entry with the same link name. `remove` and `update` accept an alias or a full name.

When names collide crater suggests an alias:

```
✗ crater.json: dependencies evaera/promise and other/promise would both be linked as promise.
  Give one of them an alias, for example OtherPromise:other/promise^.
```

---

## One copy per package and overrides

Within one folder every package is installed **once**. If ten packages need `evaera/promise`, there is one `evaera_promise@4.0.0` folder and ten small link files pointing at it. crater picks the highest version that satisfies everybody. `crater list` marks repeats as `(shared)`:

```
Packages/ (import_client)
  x/new-user@1.0.0
  └ dep/dependency@2.0.0
  x/old-user@1.0.0
  └ dep/dependency@2.0.0 (shared)
```

When requirements cannot be satisfied together (one package needs `^1`, another `^2`), crater stops and shows who needs what:

```
✗ [client] No version of dep/dependency satisfies all requirements:
    x/old-user requires >=1.0.0 <2.0.0
    x/new-user requires >=2.0.0 <3.0.0
  Available versions: 1.0.0, 1.1.0, 2.0.0
  x/old-user@1.3.0 accepts dep/dependency@2.0.0: run crater update -i x/old-user.
  Or, to force one version for every package, add "overrides": ["dep/dependency^2.0.0"] to crater.json.
```

crater looks through the newer versions of the packages that block each other and names the update that ends the conflict without forcing anything: here `x/old-user` 1.3.0 already works with `dep/dependency` 2.0.0. When your own `crater.json` is the one asking for the old version, it says so and points at `crater update -i`. When no update helps yet, only `overrides` is suggested.

`overrides` force one version for the whole project, in every folder:

```json
"overrides": ["dep/dependency^2.0.0"]
```

```
! x/old-user wants dep/dependency >=1.0.0 <2.0.0, using 2.0.0 from overrides
```

An override can also point to your own modified copy of a package: `"overrides": ["evaera/promise@path:../my-promise"]` replaces it everywhere in the tree.

---

## Local and git dependencies

```json
"import_client": [
  "me/mylib@path:../mylib",
  "me/gitlib@git+https://github.com/me/gitlib.git#v1.2.0"
]
```

- The folder or repository must contain a `crater.json` whose `name` matches the dependency.
- Path dependencies are packed on every install. When the files change, the summary shows `~ me/mylib 0.1.0 (contents changed)`.
- Git dependencies need `git`. The ref can be a tag, branch or commit. The commit is stored in `crater.lock`, so `install` keeps it even when the branch moves, and `crater update me/gitlib` moves to the newest commit.
- Dependencies of a local package come from its own `registry` (relative to its folder) or from your registry.
- Published packages cannot have path or git dependencies.

---

## Vendored dependencies

`vendor_packages` are the internal dependencies of a package. crater installs them the same way as `import_*`, but the package embeds them inside itself, and nobody who installs the package resolves them. A library with many dependencies keeps working with the exact versions it was written for, whatever the game installs, and the game never has to sort out its dependency tree:

```json
"vendor_packages": {
  "import_client": ["evaera/promise^4"],
  "import_server": ["sleitnick/signal^2"],
  "import_develop": ["jsdotlua/jest^3"]
}
```

Their folders live in `crater.settings.json`, in the same form as the ordinary package folders:

```json
"vendor": {
  "client": { "path": "", "alias": "" },
  "server": { "path": "", "alias": "" },
  "develop": { "path": "", "alias": "" }
}
```

An empty `path` means `_vendor/client`, `_vendor/server` and `_vendor/develop`; an empty `alias` means the folder name. Folders cannot overlap each other or the `client`, `server` and `develop` package folders.

- `crater install` resolves vendored packages with their own dependencies, in a tree of their own, and installs them into the vendor folders with the usual layout (`promise.luau`, `_Index/...`). The exact versions go into the `vendor` section of `crater.lock`. The aliases go into `.luaurc` like the other folders, so `require("@client/promise")` works with luau-lsp and darklua.
- `crater pack` and `crater publish` copy the locked `import_client` and `import_server` packages, their dependencies and their licenses into the archive **at the same paths** as in your project, so every require path is the same during development and for consumers. If a folder does not match `crater.lock`, they ask you to run `crater install` first. `import_develop` packages are never shipped: they are for your tests and tools.
- Every shipped vendor folder carries a `.crater-vendor` file with its realm and packages. crater keeps such folders whole when it installs the package for a consumer.
- Consumers do not resolve or install vendored packages, so they never conflict with the versions the game uses. A game can use Promise 2 while your library carries Promise 1.
- Vendored dependencies may come from any registry, a path or git, since consumers never fetch them.
- The same package cannot be both vendored and in an import list. Two vendored packages that need incompatible versions of one dependency stop `install` with the conflict; `overrides` apply here too.
- There is no `shared` list: `import_client` packages already go to ReplicatedStorage and both sides see them.
- The format of crater 0.7.4 is still read: `"client"` and `"server"` lists in `vendor_packages`, and `"vendor": "_vendor"` as one folder with `client`, `server` and `develop` inside.

Two things to keep in mind:

- **A vendored package is a second copy.** A package that keeps state (Promise, signals, stores, anything that checks `instanceof` or a registry of objects) is a separate copy from the one the game installs. Do not pass its objects between your library and the game. `pack` and `publish` remind you of this.
- **Server packages travel with your package.** The server vendor folder is installed wherever your package goes; with `import_to: shared` that is ReplicatedStorage, so clients can read the code. Vendor only what may be public.

---

## Workspaces

A monorepo lists its packages in the root `crater.json`:

```json
{
  "name": "me/mono",
  "version": "0.0.0",
  "workspace": ["packages/*", "tools/build"]
}
```

- A dependency on another member (`"me/core^0.1.0"`) is taken from the member's folder instead of the registry, so changes are used right away.
- `crater install --workspace` installs the root and every member. `crater update --workspace` updates them all.
- `crater publish --workspace` publishes every member with `can_publish: true`, dependencies first.
- Each member keeps its own `crater.settings.json` and `crater.lock`.

## Monorepositories

A monorepository is a package that only points at other packages, so people can pick the parts they need. A package with a non-empty `monorepository-elements` is one:

```json
{
  "name": "studio/kit",
  "version": "1.0.0",
  "monorepository-elements": {
    "Signal": "studio/signal^1",
    "Promise": "studio/promise^2",
    "net": "studio/net^1"
  }
}
```

Each element is a short name and a dependency; a short name that differs from the package name becomes its alias. Elements without a registry come from the registry of the monorepository. `crater add studio/kit` lists them:

```
studio/kit@1.0.0 is a monorepository of 3 packages.
   0  all of them
   1  [ ] Signal  studio/signal^1
   2  [x] Promise  Promise:studio/promise^2
   3  [x] net  studio/net^1
? Type numbers to pick packages, then apply:
```

Type numbers to pick or unpick (`0` picks all of them), then `apply`. crater asks where they go: `import_client`, `import_server`, `import_develop`, or **require as package says**, which puts each package where its own `import_to` points (server packages into `import_server`, the rest into `import_client`). `--client`, `--server` or `--dev` skip that question. With `-y` (or without a terminal) crater adds all of them, as each package says. The monorepository itself is not installed.

## Interfaces

An interface is a package that describes an API, usually types, that other packages implement:

```json
{ "name": "studio/logger-api", "version": "1.0.0", "interface": true }
```

```json
{
  "name": "studio/file-logger",
  "version": "1.0.0",
  "path_to_main": "src/init.luau",
  "realized_interfaces": ["studio/logger-api"]
}
```

- An implementation needs an entry file named `init.luau` or `main.luau` (in `path_to_main`, or a folder with one). It cannot be a [collection of modules](#packages-without-a-main-module); `crater pack` and `crater publish` refuse it.
- An interface cannot implement other interfaces.
- `crater find-interface studio/logger-api` lists every package that implements it. The website shows the implementations on the page of the interface and the interfaces on the page of an implementation.
- `crater search logger interface` finds only interfaces, `crater search logger package` only packages, `crater search lint tool` the [tools](#tools) you can pin. `--type interface` works too.
- `crater search --tag ui` finds packages and interfaces by their `keywords`. Several tags are written with commas, `--tag ui,animation`, and a package must have all of them. The tag filter works with a word and a type too: `crater search button interface --tag ui`.
- `crater search --implements studio/logger-api` finds the packages that implement an interface, and can be combined with a word and `--tag`.
- `crater tags` lists the tags packages use, the most used first. `crater tags anim` shows only tags with that word.
- `--sort name` or `--sort updated` orders the results; without it the best matches come first.

### JSON output

`search`, `tags`, `info`, `changelog`, `outdated` and `list` take `--json` and then print only JSON, so scripts, editors and other package managers can read them. Warnings go to stderr and nothing else is printed:

```bash
crater search --tag ui --json
crater outdated --all --json
```

---

## Realms and transitive dependencies

Each list is resolved on its own, into its own folder.

| Package installed into | Its dependencies that come along |
|---|---|
| client folder | its `import_client` |
| server folder | its `import_server` |
| develop folder | its `import_client` and `import_server` |

`import_develop` of a dependency is never installed, like Cargo dev dependencies.

---

## Relative dependencies

Some packages are written to find their dependencies at a fixed relative path, for example `require("../dep")` from `src/init.luau`. Such a package lists them in `import_relative` and says where its code lives with `relative`:

```json
{
  "path_to_main": "src/init.luau",
  "relative": "src",
  "import_relative": ["dep/dependency^1"]
}
```

`relative` is a folder inside the package, relative to `crater.json`; an empty value or `"."` means the package root. Dependencies from `import_relative` are installed in the parent of that folder, so the code above finds `dep` at `../dep`:

```
Packages/
  my-package/
    src/            the package code, from "relative": "src"
      init.luau     require("../dep")
    dep/            the import_relative dependency
```

If `default.project.json` points at a folder, for example `{"name":"lib","tree":{"$path":"src"}}`, publish lifts that folder's contents to the package root. Write `relative` as it is in your source tree (`src/alpha/beta`); crater rewrites it to the lifted path (`alpha/beta`) before packing, so the installed copy keeps the same layout.

An empty `relative` is the only mode that puts dependencies next to the package folder instead of inside it: the package sits at `Packages/my-package` and `dep` at `Packages/dep`. This is handy when the whole install folder is mapped into the game at once, but the code using `require("../dep")` must then be at the package root; `relative` cannot climb above the package.

The rules are:

- The path is always relative to the package's own folder, so the same layout works in the registry and in your project.
- `relative` must stay inside the package: `..` and absolute paths are rejected.
- `import_relative` is installed in the first realm that has a folder in `crater.settings.json` (normally the client folder), like a shared dependency. Its dependencies are installed next to it, so transitive dependencies keep working.
- Each package gets its own copy of a relative dependency. Two packages can use different versions, or the same name under different aliases, without touching each other. Removing one package only removes the copies it owned; a copy still needed by another package stays.
- A package that only uses `import_relative` still gets its regular `import_client` / `import_server` dependencies next to it as usual.
- `import_relative` also works in the project you run `crater install` in. The copies are placed next to `relative` inside the project, so the project's own code finds them during development, and a reinstall stays idempotent.
- The project's own relative copies are always written to both `.gitignore` and `.craterignore` (creating the files when needed), so they are never committed and never packed into a published archive. The install folder remembers which folders they are in and removes them when the dependency is removed.

`crater add <spec> --relative` adds to `import_relative`; add `--relative=src` to also set `relative`. `crater remove <name> --relative` removes from `import_relative` only. Use these to prepare a package manifest or to use the same fixed layout in your own project.

---

## What gets installed

The folder is flat: every package is a normal folder, one copy each, no `_Index` and no versions in names. Relative dependencies are the exception: their copies live next to the code that expects them, inside the owning package (see [Relative dependencies](#relative-dependencies)).

```
Packages/
  signal/          your dependency, the package itself
  promise/         your dependency
  janitor/         a dependency of signal, sits right next to it
  Janitor.luau     signal requires it as "Janitor", so this small file points to janitor/
  .crater          list of what crater installed here
```

- `require(Packages.signal)` loads the package directly.
- Dependencies of dependencies sit next to the packages that need them, so a package's own `require(script.Parent.janitor)` works the same as it did in Wally.
- When a package uses another name for its dependency (an alias like `Janitor` or `Promise`), crater adds a one-line `Name.luau` file that returns the real folder.
- If the main module is not in the package root (`path_to_main` is `src/init.luau`), crater writes an `init.luau` into the package folder that returns `src`. When a package has a `default.project.json` that points at a folder (common for packages from other tools, like `lib/`), crater moves that folder's contents up into the package folder and drops the project file, so the package is called by its own name everywhere: in Rojo, in luau-lsp with or without a sourcemap, and in auto-import (`Promise`, not `lib`).
- When a package needs a dependency under a name another package already uses (your `Promise` is `evaera/promise`, but Janitor's `Promise` is `howmanysmall/typed-promise`), crater moves that package into `_Isolated/<name>/` together with its own links, so its `script.Parent.Promise` gets the right package. `Packages.janitor` still works from your code. Only two of your own dependencies under one name is an error.
- Programs and archives are never installed, from any registry (crater, Wally, pesde, Forest, Ember): `.exe`, `.dll`, `.so`, zip and the rest are recognized by their content and deleted right after download, with a warning. Scripts like `.sh` stay only if the package lists them in `allow_files`.
- Only what a package needs is kept: its code, license and definition files. READMEs, changelogs, docs, tests, examples and tool configs are dropped. The package's own manifest (`crater.json`, or one from another tool) is turned into a small `.crater-package` file with its name, version, license, dependencies in crater syntax and definition files; Rojo does not sync it, so no stray `crater` or manifest modules appear inside packages.
- Packages that were not made with crater (Wally and others) get their entry found automatically: `default.project.json`, then `init` in the root, then `src` (or `lib`, `Source`): its `init`, a module named like the package, or a collection of its modules; then the nearest `init` or module named like the package (case does not matter), skipping tests, docs and examples.

- When dependencies change, only the added or changed packages are unpacked again; the other package folders stay as they are.
- The folder belongs to crater and is rebuilt when it changes. Add it to `.gitignore`.
- crater refuses to touch an existing non-empty folder it did not create, so it cannot wipe your code.

### Link styles

`link_style` sets how generated files require: `roblox` (default, instance paths that work with Rojo and the luau-lsp sourcemap) or `string` (require by string).

```luau
return require(script.Parent["janitor"])  -- roblox
return require("./janitor")               -- string
```


### Packages that run scripts

A package is plain code until something requires it, unless it contains scripts that Roblox runs on its own: `*.server.luau`, `*.client.luau`, `*.legacy.luau`, `*.local.luau`, `*.plugin.luau` or `.rbxm` / `.rbxmx` models (which can hold scripts). `crater publish` lists those files in the registry index, the pull request check verifies the list against the archive, and `crater add` / `install` warn when a new package has them:

```
! someone/analytics@1.2.0 runs scripts in your game: src/Tracker.server.luau
```

`crater info` shows the same. To refuse such packages entirely, add to `crater.json`:

```json
"package_scripts": { "block": true, "allow": ["sleitnick/knit"] }
```

With that, `add` and `install` stop on any package with scripts that is not in `allow` and leave `crater.json` unchanged. Packages from Wally have no list in their index, so crater checks their files after download.

### Packages without a main module

Not every library has one entry point. A package of independent modules can leave `path_to_main` empty (or point it at a folder without `init.luau`):

```
utils/
  crater.json        "path_to_main": ""
  Signal.luau
  Promise.luau
  Spring/init.luau
  Spring/solver.luau
```

crater then generates a **collection**: requiring the package returns a table with one field per module.

```luau
local Utils = require(ReplicatedStorage.Packages.utils)

local changed = Utils.Signal.new()
local spring = Utils.Spring.new(0)
```

| `path_to_main` | What `require` returns |
|---|---|
| a file, or a folder with `init.luau` | that module |
| empty, and the package root has `init.luau` | the root module |
| empty (or a folder) without `init.luau` | a collection of the modules in that folder |
| nothing requirable at all | an error that names the package; `install`, `pack` and `publish` warn about it |

- **Members:** `.luau` and `.lua` files and folders that contain `init.luau`, one level deep. Scripts (`*.server.luau`, `*.client.luau`), tests (`*.spec.luau`, `*.test.luau`) and folders without `init.luau` are left out.
- **Lazy:** a module is required the first time its field is read, so a server-only module is not run on the client just because the package was required.
- **Typed:** the collection has an exported `Modules` type built from `typeof(require(...))` of every member, so luau-lsp completes `Utils.Signal` and reports `Utils.Nope` as an error. Verified with `luau-lsp analyze` in strict mode for both link styles.
- Names that are not identifiers or are Luau keywords work with brackets: `Utils["my-module"]`, `Utils["end"]`.
- `crater pack` and `crater publish` print the entry they found, for example `entry: collection of 3 modules (Promise, Signal, Spring)`.

### Type re-exports

Generated `init.luau` and alias files re-export every `export type` of the package's main module, so `Types.Point` works in your code:

```luau
-- Generated by crater. Do not edit.
local MODULE = require(script["src"])
export type Point = MODULE.Point
export type Pair<K, V = string> = MODULE.Pair<K, V>
return MODULE
```

Generics, defaults, function types, string literal types and packs are kept. Text in comments and strings is ignored, `export type function` is skipped. A default that uses a private type, `typeof(...)` or another module's type is re-exported as `any`, and `install` says so. Verified with `luau-lsp analyze` in strict mode for both link styles.

### Rojo

```json
{
  "name": "game",
  "tree": {
    "$className": "DataModel",
    "ReplicatedStorage": { "Packages": { "$path": "Packages" } },
    "ServerScriptService": { "ServerPackages": { "$path": "ServerPackages" } }
  }
}
```

`crater doctor` warns when a package folder is not mapped.

---

## Editor integration

**Rojo sourcemap:** if the project has `sourcemap.json` and `default.project.json` and `rojo` is installed, `install` regenerates the sourcemap after the folders change, so luau-lsp sees new packages right away.

**`.luaurc`:** an alias per installed folder, so `require("@Packages/adof")` works. Other settings are kept. With `"luaurc": "src/config.luaurc"` the aliases go into your own file instead, and `.vscode/settings.json` gets `"luau-lsp.server.baseLuaurc"` pointing at it.

**VS Code (luau-lsp):** the definition files of every installed package, including dependencies of dependencies, go into `luau-lsp.types.definitionFiles`. A package lists its files in `path_to_definition_files`; if the list is empty, crater uses every `*.d.luau` file inside it (up to 10). `crater pack` and `crater publish` fail when an entry matches no file. crater writes them in the object form luau-lsp uses, one entry per file named after the package folder and its version:

```json
"luau-lsp.types.definitionFiles": {
  "@signal@2.0.3": "Packages/signal/types/signal.d.luau"
}
```

Your own entries stay; only entries that point into crater folders are replaced. An old array is converted to this form.

**lunaut:** [lunaut](https://github.com/TheExeDEV/lunaut) loads definition files in priority order, higher first, so base types are ready before the files that extend them. crater writes the same files into `lunaut.definitions`, each with the `definition_priority` from the package's `crater.json`:

```json
"lunaut.definitions": [
  { "path": "types/game.d.luau", "name": "@game" },
  { "path": "Packages/core/core.d.luau", "name": "@core", "priority": 100, "show_as_module": true },
  { "path": "Packages/ui/ui.d.luau", "name": "@ui", "priority": 10 }
]
```

- A package author sets `"definition_priority": 100` on a package whose types others extend, and a lower number on the packages that build on it. Without it crater writes no priority, and lunaut takes the `--!priority` line of the file, or `0`.
- One file can differ from the rest of its package: an entry of `path_to_definition_files` can be an object, and its `name`, `priority`, `show_as_module` and `message` (the module description lunaut shows in completion) win over the package-wide values:

  ```json
  "path_to_definition_files": [
    { "path": "src/core.d.luau", "name": "funny_core_types", "priority": 100, "show_as_module": true },
    "src/extra.d.luau"
  ]
  ```

  The registry index keeps `path_to_definition_files` as plain paths and stores these options next to it in `definition_files`, so crater versions from before 0.8.3 still install the package, only without the options.
- Without a `name`, the name is the package folder (`@core`), so lunaut can show the types as a module. A package with `"definition_show_as_module": true` gets `"show_as_module": true`: hover shows `core.pointer`, and annotations can write `core.pointer`, `@core.pointer` or `pointer`. A package with several files gets one name per file (`@core_math`), and a name already used by your own entries or `@roblox` gets a number.
- A definition file can carry its own settings in comment lines at the top, the lunaut way (`--!priority 120`, `--!show_as_module true`, `--!show_module_name_message "fc_database"`, `--!show_description_message "..."`). Settings in `.vscode/settings.json` win over them, so crater writes only what `crater.json` sets, and leaves `name` out when the file names itself with `--!show_module_name_message`.
- Your own entries stay. When `lunaut.definitions` does not exist yet, crater starts it with your own entries from `luau-lsp.types.definitionFiles`. lunaut also reads `luau-lsp.types.definitionFiles`, and a file listed in both lists is loaded only once, from whichever list lunaut reads first, which differs between Windows and Linux. So crater never writes the same package file to both lists for lunaut.
- Which list crater writes is set by `language_server` in `crater.settings.json`, `auto` by default:
  - the project uses lunaut (it has [`.lunaut-declare`](https://github.com/TheExeDEV/lunaut#lunaut-declare), `lunaut.` keys in `.vscode/settings.json`, or `.vscode/extensions.json` recommends the lunaut extension): only `lunaut.definitions`, also when the project has `luau-lsp.` settings or recommends luau-lsp;
  - the project uses luau-lsp (`luau-lsp.` settings other than the definition list, or `.vscode/extensions.json` recommends luau-lsp): only the luau-lsp list, which lunaut reads too;
  - lunaut is installed on this computer (the `lunaut` command, or the lunaut extension in VS Code, VS Code Insiders, Cursor, Windsurf, VSCodium or Zed, so a plugin alone is enough): only `lunaut.definitions`;
  - otherwise only the luau-lsp list.

  `luau-lsp`, `lunaut` or `both` choose by hand. `both` is for a team where some people use the luau-lsp extension: lunaut then sees every package file twice, so prefer `auto` or `lunaut` when lunaut analyzes the project, for example in CI. When the luau-lsp list is not written, the package entries leave it and your own entries stay there.
- `crater doctor` checks the files of both lists.

Comments in these files are lost when crater rewrites them, and the prompt says so.

---

## crater.lock

Exact versions, sources, git commits and sha256 of everything installed. Commit it.

- `install` keeps locked versions while they still satisfy `crater.json`.
- `update` takes the newest matching versions, `update name` only for the given packages.
- A locked version whose sha256 changed in the registry stops the install (`crater update name` if that is expected).
- Local registry paths are stored relative to the project.
- `vendor_packages` are locked in a separate `vendor` section. Lock files without it, from older crater versions, are read as before.
- `crater install --locked` fails instead of changing `crater.lock` when it does not match `crater.json`. Use it in CI.
- Merge conflicts in `crater.lock` fix themselves: when two people added different packages and git leaves `<<<<<<<` markers in the lock file, resolve `crater.json` as usual and run `crater install`. crater reads both sides of the conflict, keeps the versions each side had, resolves again from `crater.json` and writes a clean `crater.lock`. `crater install --locked` refuses a lock file with conflict markers.
- When nothing changed since the last install (same `crater.json`, folders and patches), `install` finishes in a fraction of a second without touching the network. crater keeps a fingerprint of `crater.json` in `crater.lock` for that.
- Registry indexes are cached on disk and revalidated with a short "has it changed?" request. With `--offline` (or `CRATER_OFFLINE=1`) crater uses only the cache: installs, updates and `outdated` work without internet as long as the packages were downloaded once.

### Finding the update that broke something

`crater update` moved 30 packages and the game broke. `crater bisect` finds the one that did it:

```bash
crater bisect --good HEAD~1 --script test
crater bisect --good main -- lune run tests/run.luau
crater bisect --good old-crater.lock -- rojo build -o game.rbxl
```

- `--good` is the state that worked: a git commit, branch or tag (crater reads `crater.lock` from it) or a lock file.
- The test is a script from `crater.json` (`--script test`) or any command after `--`. It must exit with `0` when everything works.
- crater compares that lock file with the current one, then puts some packages back on their old versions, reinstalls and runs the test, halving the suspects each time: 30 updates take about 5 runs. A package goes back through `crater.lock` and a normal install, so its dependencies follow it.
- It checks both ends first: if the test already passes now, or still fails with the old versions, it says so and stops.
- At the end it names the package and both versions, checks that undoing it alone fixes the test, and points at `crater changelog` and `overrides`. `crater.lock` and the package folders are always put back as they were.

---

## Everyday commands

**`crater outdated`** compares the lock with the registry:

```
Package    Realm   Installed  Wanted  Latest  Requirement
bebra/zxc  client  1.2.3      1.2.3   2.0.0   =1.2.3
beta/adof  client  0.13.0     0.14.0  0.14.0  +0.12.44
```

*Wanted* is what `update` installs (same resolver), *Latest* is the newest version in the registry. `--all` shows every dependency. Below the table crater prints the changelog between your version and *Latest*, when the package has one (see [Changelog](#changelog)).

**Newer versions.** When `install` or `add` resolves, crater looks at your direct dependencies and tells you when a newer version exists that your requirement does not allow, for example `^1` while `2.0.0` is out:

```
Newer versions exist outside the requirement in crater.json: evaera/promise 4.0.0 → 5.1.0
  crater update -i can move to them. To keep a version on purpose, pin it with =, for example scope/name=1.2.3.
```

It stays quiet for versions pinned with `=` (you chose that version on purpose), for local and git dependencies, and for updates your requirement already allows (`crater update` takes those). Deprecated packages and versions are always reported, see [Deprecating](#deprecating).

After an update that moves a direct dependency to a newer version, crater shows what changed:

```
  ↑ evaera/promise 4.0.0 → 4.1.0  client

What changed in evaera/promise
  4.1.0 (2026-10-24)
    - Added Promise.each
```

`crater outdated` shows the same notes for versions you have not installed yet. A long list is cut short; `crater changelog evaera/promise` prints the notes of every version and marks the installed one, `crater changelog Promise 4.1.0` only one version.

**`crater graph`** prints the installed tree as a [Mermaid](https://mermaid.js.org) diagram from `crater.lock`, nothing is downloaded. `crater graph -o deps.md` writes it as a Markdown file that GitHub shows as a picture, so you can put it in a README or a pull request. `--client`, `--server` or `--dev` draws one folder, `--depth 1` only your direct dependencies. Aliases are written on the arrows.

```mermaid
graph LR
  root["me/game"]
  subgraph client["Packages"]
    client_0["sleitnick/knit<br/>1.7.0"]
    client_1["evaera/promise<br/>4.0.0"]
  end
  root --> client_0
  client_0 -->|Promise| client_1
```

**`crater update -i`** lets you pick with the arrow keys:

```
? Select packages to update
  ↑/↓ move, space toggle, a all, enter confirm, esc cancel
› ◉ beta/adof 0.13.0 → 0.14.0  client
  ○ bebra/zxc 1.2.3 → 2.0.0  client changes =1.2.3 to =2.0.0
```

Picking a version outside the requirement rewrites it in `crater.json` (keeping the operator and alias) and installs, with rollback if the install fails.

**`crater add --packages-list`** opens a search instead of asking for an exact name. Type a word, pick a package from the crater registry, Wally or pesde with the arrow keys, then pick the version (the newest is preselected). crater writes the right prefix (`wally#`, `pesde#`) when the package comes from a registry your project does not search first. `crater add --packages-list promise` starts with that search.

**Same name in several registries.** When your `registry` list has more than one registry and `crater add scope/name` finds the package in more than one of them, crater asks which one to use and writes its name before `#` if you pick anything but the first. With `-y` or outside a terminal it takes the first one and says where else the package exists.

**`crater why dep/dependency`** shows every chain that pulls a package in:

```
Packages/ (import_client)
  crater.json → beta/adof@0.13.0 → bebra/zxc@1.2.3 → dep/dependency@2.0.0
```

**`crater search signal`**, **`crater info theexedev/signal`**, **`crater versions theexedev/signal`** read the registry.

**`crater run build -- --verbose`** runs a script from `crater.json` in the project folder. `CRATER_PROJECT_DIR`, `CRATER_PACKAGE_NAME` and `CRATER_PACKAGE_VERSION` are set. `crater run` lists the scripts.

**`crater doctor`** checks the config, registry access, lock vs manifest, package folders and links, local dependency folders (`@path:`), `.luaurc`, every definition file listed in `.vscode/settings.json`, Rojo mapping and git. If one check breaks, the others still run and the broken one is named.

**`crater import`** converts `wally.toml` or `pesde.toml`. Run it anywhere, for example `crater import ../wally.toml`: `crater.json` is written next to the file you import. A Wally project gets `"registry": ["https://github.com/TheExeDEV/crater-registry", "https://github.com/UpliftGames/wally-index"]`, a pesde project gets `pesde#` and `wally#` before its dependencies, so `crater install` works right away. `--force` overwrites an existing `crater.json`. Wally aliases are kept (so `require(Packages.Promise)` still works), `[server-dependencies]` go to `import_server`, `[dev-dependencies]` to `import_develop`, version ranges are converted. Anything without an equivalent is reported.

**`crater self-update`** downloads the newest release for your platform and replaces the executable. `--check` only reports.

---

## Patching packages

Found a bug in someone else's package? Fix it in place and keep the fix, no fork needed.

1. Edit the files of the installed package, for example `Packages/promise/lib/init.lua`.
2. Save the change:

   ```bash
   crater patch promise
   ```

   crater compares the folder with the original package and stores only what you changed in `patches/evaera_promise@4.0.0/` (changed files, plus a `.deleted` list for removed ones).
3. Commit the `patches/` folder. Every `crater install`, on any machine, puts the original package down and applies your patch on top.

| Command | What it does |
|---|---|
| `crater patch <name>` | Save your edits of an installed package (name, short name or alias). Run it again after more edits. |
| `crater patch` | List patches and whether they are applied. |
| `crater patch <name> --remove` | Delete the patch; the next `install` restores the original. |

A patch belongs to one exact version. After an update crater says the old patch was not applied: make the change again and run `crater patch` again. Packages from `path:` or `git+` sources are changed at their source instead.

---

## Tools

crater pins the tools of a project (Rojo, luau-lsp, selene, StyLua, darklua, Lune, any GitHub release) like rokit or aftman, in `crater.json`:

```json
"tools": {
  "rojo": "rojo-rbx/rojo@7.7.1",
  "luau-lsp": "JohnnyMorganz/luau-lsp@1.70.1"
}
```

```bash
crater tool add rojo luau-lsp selene stylua
```

`tool add` takes a known name or any `owner/repo`, with an optional `@version`; without one it takes the latest release. It downloads the build for your system and processor (a bare executable, `.zip`, `.tar.gz`, or `.tar.xz`, `.tar.bz2` and `.tar.zst`, which are unpacked with the system `tar`) and puts a small launcher into crater's folder on `PATH`, so `rojo serve` runs the version pinned in the project you are in. Someone who clones the project gets the same versions with `crater install`.

| Command | What it does |
|---|---|
| `crater tool add <name>[@version]` | Pin and install a tool for this project. `--global` pins it for folders without a project. |
| `crater tool known` | Every tool you can add by name, with its repository. |
| `crater tool list` | Pinned tools and whether they are installed. |
| `crater tool remove <name>` | Unpin a tool (`--global` for global ones). |
| `crater tool install` | Install every tool of the project (`crater install` does this too). |
| `crater tool run <name> [args]` | Run a tool directly, what the launchers call. |

Tools live in `%LOCALAPPDATA%\crater\tools` or `~/.crater/tools`, one folder per version. If rokit or aftman put their own `rojo` earlier on `PATH`, `tool add` says so.

Tools published on npm instead of GitHub releases are pinned as `npm:package@version`. crater installs them with npm into its own tools folder, so Node.js is needed, and runs them like any other tool. `crater tool add azul` is the short form for [Azul](#azul):

```json
"tools": { "azul": "npm:azul-sync@2.4.0" }
```

### The tool list

The known names are not built into crater. They come from [`tools.json`](tools.json) in the crater repository, which crater downloads when you add a tool by name (and keeps a copy of for offline use and Tab completion). A new tool shows up for everyone as soon as it is added to that file, without a new crater release:

```json
{
  "tools": {
    "rojo": {
      "repository": "rojo-rbx/rojo",
      "description": "Sync files into Roblox Studio and build places and models"
    },
    "odd-tool": {
      "repository": "someone/odd-tool",
      "executable": "odd",
      "assets": { "windows-x64": "odd-*-pc.zip", "linux-x64": "odd-*-linux.tar.gz" }
    }
  }
}
```

| Field | Description |
|---|---|
| `repository` | The GitHub `owner/repo` that publishes the releases. Required. |
| `description` | Shown by `crater tool known`. |
| `executable` | The program name inside the archive, when it differs from the tool name. |
| `assets` | Which release file to download per platform (`windows`, `macos` or `linux`, plus `-x64` or `-arm64`), `*` matches anything. Without it crater guesses from the file names, which works for almost every tool. |

`CRATER_TOOLS_URL` points crater at another list: a URL, a local file or `file://...`, for example a company list of approved tools.

---

## Aliases in game code

luau-lsp understands `require("@Packages/promise")` through the aliases crater writes to `.luaurc`, but Roblox does not read `.luaurc`. When `install` finds such requires in the code of a project with `default.project.json`, it offers to set up [darklua](https://darklua.com), which turns them into instance paths:

```luau
local Promise = require("@Packages/promise")
local Thing = require("../shared/Thing")
-- becomes
local Promise = require(game:GetService('ReplicatedStorage'):FindFirstChild('Packages'):FindFirstChild('promise'))
local Thing = require(game:GetService('ReplicatedStorage'):FindFirstChild('Shared'):FindFirstChild('Thing'))
```

crater writes:

| File | What it is |
|---|---|
| `.darklua.json` | A `convert_require` rule from Luau requires to Roblox instances through `sourcemap.json`. crater fills in the aliases darklua cannot find on its own, with paths from the project root. With `use_luau_configuration` (`true` when it is not set, and crater writes it into a new rule) darklua reads the nearest `.luaurc` itself, so its aliases stay out of the rule, and a copy crater wrote before is removed. That way the rule also works when darklua runs on another tree with its own `.luaurc`. Package folders missing from `.luaurc`, and every alias of a custom luaurc like `src/config.luaurc` or of a rule with `"use_luau_configuration": false`, are written as before. Aliases and options you add to the rule yourself, and other rules in the file, are kept. |
| `build.project.json` | A copy of `default.project.json` that serves the converted code from `dist/` instead of `src/`. Package folders stay as they are. |
| `scripts.build` | `crater run build`: sourcemap, darklua, then `rojo build build.project.json --output build.rbxl`. Added once, edit it as you like. |
| `.gitignore` | `dist/` and `build.project.json`, both are generated. |

`crater dev` notices the setup: it runs `darklua process --watch` next to `rojo sourcemap --watch` and serves `build.project.json`, so Studio gets the converted code while you keep writing aliases. luau-lsp still reads `src/`. Pin the tools with `crater tool add darklua rojo` so everyone uses the same versions. Set `"darklua": false` in `crater.settings.json` to turn this off.

---

## Live development

```bash
crater dev
```

Installs, then starts `rojo serve` (and `rojo sourcemap --watch` when `sourcemap.json` exists), or `azul` in an [Azul](#azul) project, and watches `crater.json` and `crater.settings.json`. Save a change there, for example a new dependency, and crater installs it at once; Rojo picks up the new `Packages` folder by itself. If Rojo stops during an install it is started again, reconnect the plugin in Studio if it shows disconnected. An error in the file is shown and crater keeps watching, so fix it and save again. `Ctrl+C` stops everything. `--no-serve` only watches and installs; arguments after `--` go to `rojo serve`, for example `crater dev -- --port 34873`.

### Azul

[Azul](https://github.com/Ransomwave/azul) is a two-way sync where Studio is the source of truth: it mirrors the whole place into `sync/` and back. crater works with it when `crater.settings.json` has `"sync": "azul"`, or by itself when the project has a `sync/` folder and no `default.project.json` (`"sync": "auto"`, the default; `"rojo"` forces Rojo).

Packages are not part of the place, so crater sends them into Studio with `azul push`:

| Folder | In Studio |
|---|---|
| `Packages` (`client`) | `ReplicatedStorage.Packages` |
| `ServerPackages` (`server`) | `ServerStorage.ServerPackages` |
| `DevPackages` (`develop`) | `ReplicatedStorage.DevPackages` |

- `crater push` sends every package folder (`azul push -s <folder> -d <place> --destructive --rojo`). Open the place and connect the Azul plugin: the push waits for it.
- `crater dev` runs `azul` instead of `rojo serve`. It pushes the packages before it starts when Studio does not have the installed versions yet, and again whenever an install changes them: it stops `azul`, pushes, and starts it again, because both use the same port.
- After an install that changed the packages, crater reminds you that Studio does not have them yet.
- Azul copies the pushed packages back into `sync/ReplicatedStorage/Packages` and so on. crater adds these folders to `.gitignore` and leaves them out of `unused`, `size` and the other code checks, which read the code in `sync/`.
- Azul writes its own `sourcemap.json`, so crater does not run `rojo sourcemap`, and darklua is not set up: the code in `sync/` comes from Studio.
- `.crater-declare` says which tool syncs the project, see `sync` in [.crater-declare](#crater-declare).

Pin Azul for everyone on the project with `crater tool add azul` (it needs Node.js).

---

## Package reports

**`crater unused`** finds dependencies in `crater.json` that your code never requires, and requires of packages you did not declare (for example a package that only came as a dependency of another one). It understands `Packages.Name`, `Packages["Name"]`, `WaitForChild("Name")`, `"@Packages/Name"` and local variables that hold the folder; comments are ignored.

**`crater size`** shows how much Luau code each installed package adds, alone and together with its dependencies, largest first.

**`crater audit`** checks the whole project in one go: deprecated packages and versions, packages that run scripts in your game, missing and copyleft licenses, suspicious code in the installed package folders (the same scan as `crater registry scan`), updates within and beyond your version ranges, and whether the installed packages still match `crater.json`. Problems (a deprecated version, a backdoor pattern) make it exit with `1`; `--strict` does the same for warnings, handy in CI.

```
Problems (1)
  ✗ someone/lib@1.2.0  src/init.luau:4: requires a Roblox asset by id, the most common backdoor

Warnings (1)
  ! other/thing@2.0.0  runs scripts in your game: ServerScriptService/Loader

Notes (1)
  · evaera/promise@4.0.0  5.0.0 is out, outside your requirement ^4
```

**`crater licenses`** lists the license of every installed package and marks the ones that need attention: no license, copyleft (`GPL`, `AGPL`) and file-level copyleft (`MPL`, `LGPL`). It is a hint, not legal advice.

---

## SkidLang projects

A project in SkidLang has a `<name>.crater` file instead of `crater.json`. The file is TOML, `skid` (the compiler) reads the same one, and `crater.settings.json` is not needed.

```bash
crater init --template skid
```

```bash
crater build
```

```toml
[package]
name = "me/game"
version = "0.0.1"
type = "exe"
registry = "crater"

[build]
windowed = true

[dependencies]
json = "theexedev/json^0.0.1"
engine = "me/engine@path:../engine"
```

| Section | What it holds |
|---|---|
| `[package]` | `name`, `version`, `type` (`exe`, `dll`, `driver` or `package`), `entry` (the first module, `Main` by default), `description`, `authors`, `license`, `keywords`, `repository`, `registry`, `icon`, `exclude` and `publish`. The common keys mean the same as in [crater.json](#craterjson), `publish` is `can_publish`. |
| `[build]` | Settings of the compiler: `output`, `windowed`, `bounds_checks`, `cpu`, `libraries`, and `packages`, the folder for installed packages (`SkidPackages` by default). |
| `[dependencies]` | `name = "scope/name^1.0.0"`. The key is the name you `import`, so it has only letters, digits and `_`. The text follows the [dependency syntax](#dependency-syntax), `@path:` and `@git+` included. |
| `[overrides]` | `"scope/name" = "=1.0.0"` forces one version for every package. |
| `[workspace]` | `members = ["apps/*"]`, see [Workspaces](#workspaces). |
| `[scripts]`, `[tools]`, `[registries]` | The same as in `crater.json`. |

A folder holds one project file. `add`, `remove` and `bump` change only the lines they need, your comments and the order stay. `crater doctor` lists settings crater does not know.

**Building.** `crater build` installs missing packages and runs `skid build`, `--release` makes an optimized build. `skid` has to be on `PATH`. In the root of a workspace it builds every program, `-p name` picks one. In a Luau project `crater build` runs the `build` script from `crater.json`.

**Packages.** A package has `type = "package"` and is compiled together with the program that imports it. crater puts the sources into `SkidPackages/<scope>/<name>/` and writes `SkidPackages/packages.toml`, which tells `skid` where every package is. Local folders and workspace members are used in place. Set `publish = true` to send a package to the registry with `crater publish`. SkidLang and Luau packages share the registry, and the website marks SkidLang packages with a badge, but a project can only use packages of its own language.

**Crates.** For several programs and packages in one repository there is a layout like in Cargo:

```toml
[workspace]
crates = true
```

Every folder in `crates/` with a project file is then a member of the workspace. `crates = "libs"` uses another folder. `crater init --template skid --crates` creates such a project with a program and a package.

`dev`, `patch`, `unused`, `size` and `--client`, `--server`, `--dev` are only for Luau projects.

---

## The registry

A registry is a folder tree. In the GitHub setup every user owns one folder, named after their GitHub login in lowercase, and each package is a folder inside it:

```
crater-registry/
  registry.json              name, URLs, maintainers
  theexedev/                 the folder of GitHub user TheExeDEV
    signal/
      index.json             versions, sha256, manifests
      1.4.0.zip
      1.5.0.zip
      source/                the unpacked code of the latest version, for reading on GitHub
    cool-lib/
      index.json
      1.0.0.zip
  .github/workflows/
    check.yml                validates pull requests
    publish.yml              asks the website to rebuild after merge
```

Why lowercase: GitHub logins are case insensitive, but raw file URLs are not, so `TheExeDEV` and `theexedev` must map to one folder.

### Registry locations

| Value | Meaning |
|---|---|
| `https://github.com/TheExeDEV/crater-registry` | the GitHub repository, branch `main` (what `crater init` writes) |
| `https://github.com/TheExeDEV/crater-registry/tree/dev` | the same, branch `dev` |
| `github:TheExeDEV/crater-registry`, `github:TheExeDEV/crater-registry@dev` | short forms of the two lines above, still supported |
| `https://github.com/UpliftGames/wally-index` | the Wally registry, see [Wally packages](#wally-packages) |
| `https://example.com/registry` | any static host with the same layout |
| `../registry`, `C:/registries/team`, `file:///...` | a local folder |

Set `CRATER_REGISTRY_TOKEN` for private HTTP registries outside GitHub (sent as a bearer token to that registry only). For private GitHub registries see [Private registries](#private-registries).

### Wally packages

crater can install straight from Wally. Point `registry` at the Wally index:

```json
"registry": "https://github.com/UpliftGames/wally-index"
```

Then `crater add sleitnick/knit^1`, `install`, `update`, `outdated`, `info` and `search signal` work as usual. crater recognizes the Wally format by its `config.json` and downloads packages from the Wally API. Dependencies of Wally packages are installed with the names they use (`Promise`, `Comm`), version ranges like `>=1.0.0, <2.0.0` are understood, and `[server-dependencies]` only go into the server folder. Wally does not publish checksums, so these archives are cached by name and version instead of sha256. Publishing to Wally is done with `wally publish`.

Any other registry with the Wally layout (a git repository with `config.json` and an API) works the same way.

### pesde packages

pesde packages install the same way, from the pesde index:

```json
"import_client": [
  "pesde#alicesaidhi/conch_ast^0.2",
  "Jecs:pesde#marked/jecs^0.11"
]
```

or with `"registry": "https://github.com/pesde-pkg/index"`. crater recognizes the pesde format by its `config.toml`, reads the index file of each package and downloads the archive from the pesde API. Only the Roblox builds are used: the `roblox` target, or `roblox_server` (installed into the server folder) when a version has no `roblox` build. The entry module is the `lib` of that target. Dependencies of pesde packages come from pesde, their Wally dependencies from Wally; `dev` dependencies are skipped. Yanked versions are treated as deprecated and package deprecation messages are shown.

pesde code requires its dependencies with string requires like `require("../roblox_packages/types")`. crater writes those `roblox_packages/<alias>.luau` files inside each pesde package, pointing at the installed dependency and re-exporting its `export type` declarations, so the code runs unchanged and luau-lsp sees the types. `crater search --registry pesde jecs`, `crater info pesde#marked/jecs` and `crater import pesde.toml` (which writes `pesde#` and `wally#` before the dependencies) work too. Publishing to pesde is done with `pesde publish`.

### Forest packages

Packages from [Forest](https://forest.dev) install the same way:

```json
"import_client": ["forest#sleitnick/knit^1"]
```

crater reads versions and dependencies from the public Forest API (`api.forest.dev`, no account needed) and downloads only the files a package needs: its code, type definitions and license. Docs, tests, examples and programs are not downloaded at all. Packages that Forest mirrors from Wally are unpacked to their original Wally layout, so their dependencies resolve like any Wally package. `crater search --registry forest knit`, `crater info forest#sleitnick/knit` and `crater add --packages-list` work too. Publishing to Forest is done with `forest publish`.

### Ember packages

Packages from [Ember](https://emberpm.dev) install with the `ember#` prefix:

```json
"import_client": ["ember#chief/core^0.2"]
```

crater reads the public Ember index (`github.com/ember-luau/index`), takes the Roblox builds (`roblox`, `shared` and server targets) and downloads the archive each version lists. The entry module comes from the `[target] main` of the `ember.toml` (or `lpm.toml`) inside the archive, so packages built into `out/` work. Dependencies keep their aliases, and dependencies on Wally, pesde or Forest packages are converted to `wally#`, `pesde#` and `forest#`. Publishing to Ember is done with `embr publish`.

### LuaRocks packages

Plain Lua libraries from [LuaRocks](https://luarocks.org) install with the `luarocks#` prefix. LuaRocks names have no scope, so they all live under `rocks/`:

```json
"import_client": ["luarocks#rocks/inspect^3", "luarocks#rocks/middleclass", "luarocks#rocks/lustache"]
```

```luau
local inspect = require(ReplicatedStorage.Packages.inspect)
```

LuaRocks is made for Lua on a computer, so crater turns each rock into something Roblox can load:

- **Only plain Lua.** Rocks with C modules (`luasocket`, `lpeg`, `luafilesystem`...) cannot run in Roblox, and `install` stops with a message that says so.
- **Modules become instances.** A rock's modules are laid out by name: `pl.utils` becomes `pl/utils.lua`, and a module with submodules becomes the `init.lua` of its folder, so `lustache` and `lustache.renderer` end up as a ModuleScript with a child.
- **Requires are rewritten.** `require("lustache.scanner")` inside the rock becomes `require(script.Parent["lustache"]["scanner"])`, requires of modules from another rock point at that rock's folder next to it, and `require("debug")` and the other standard libraries become the global (`debug`, `string`, `table`, `math`, `os`, `coroutine`, `utf8`, `bit32`). A require crater cannot resolve (a C module, or one built from a variable) stays as it is, and `install` names it.
- **Versions.** LuaRocks versions like `3.1.3-0` become `3.1.3`, the newest revision wins, and `scm` or `dev` versions are skipped. Dependencies are read from the rockspec and their ranges (`>= 1.0`, `~> 2.5`, `>= 1.5, < 2.0`) become crater requirements; `lua` itself is ignored.

Code written for Lua 5.2+ (`goto`, integer division, bitwise operators) or that uses `io`, `os.execute`, `package` or the Lua 5.1 `module()` function does not work in Luau even if it installs; crater warns about `module()`. `crater search --registry luarocks json` searches LuaRocks and `crater info luarocks#rocks/inspect` shows a rock. Publishing to LuaRocks is done with `luarocks upload`.

### Several registries

`registry` can be one registry or a list:

```json
"registry": [
  "https://github.com/TheExeDEV/crater-registry",
  "https://github.com/UpliftGames/wally-index"
]
```

A dependency without a prefix is looked up in the list from top to bottom and comes from the first registry that has it, so `"funnydevz/funny-core^0.1.0"` and `"sleitnick/knit^1"` work side by side. Dependencies of a package come from the registry the package came from, `crater.lock` remembers which one that was, `crater search` and `crater info` look in all of them, and `crater publish` sends to the first one. If two registries have a package with the same name, the one higher in the list wins; to take it from another one, name the registry explicitly as shown below.

To publish to more than one registry, list the extras in `publish_also_in`. They may be names from `registries` or full locations:

```json
"registry": "crater",
"publish_also_in": ["team", "https://github.com/MyStudio/public-mirror"]
```

`crater publish` sends to `registry` first and then to each extra in order. A version that already exists in an extra registry is skipped with a note, so adding a mirror later or publishing to an extra registry that already received the version does not fail. The primary registry still refuses a version that is already published there; bump the version for a new release.

A dependency can also name a registry before `#`, which skips the search:

```json
"import_client": [
  "funnydevz/funny-core^0.1.0",
  "wally#sleitnick/knit^1",
  "Promise:wally#evaera/promise^4"
]
```

Built in names: `crater` (the default crater registry), `wally` (the Wally index), `pesde` (the pesde index), `forest` (the Forest registry) and `ember` (the Ember index). Add your own in `crater.json`:

```json
"registries": {
  "team": "https://github.com/MyTeam/crater-registry"
}
```

Then `"team#myteam/tools^1"`. Dependencies of a package come from the registry the package came from. `crater add wally#sleitnick/knit`, `crater info wally#evaera/promise` and `crater search --registry wally signal` work the same way. Published packages may only use the built in names, because people who install them do not have your `registries`.

### Private registries

A registry can be a **private** GitHub repository, so only your team sees and installs its packages.

1. The owner creates it without the public website:

   ```bash
   crater registry init team-registry --repo MyTeam/team-registry --private
   ```

   pushes the folder into a private repository and adds people in *Settings → Collaborators* (or gives an organization team access).
2. Everyone who uses it runs `crater login --private` once.
3. Projects add it next to the main registry:

   ```json
   "registries": { "team": "https://github.com/MyTeam/team-registry" },
   "import_client": ["team#myteam/secret-lib^1"]
   ```

   or make it the main `registry`.

crater first asks GitHub without a token. A private repository answers "not found" to that, so crater checks the registry once and, if it is private, repeats every request to it with your GitHub token (from `crater login`, or `CRATER_GITHUB_TOKEN` / `GITHUB_TOKEN` / `GH_TOKEN`). The token is sent only to GitHub, never to other hosts. Without access you get a clear message: sign in, or ask the owner to add your account.

- `crater publish` works the same: a pull request inside the private repository, reviewed and merged by its owner.
- `crater search --registry https://github.com/MyTeam/team-registry lib` lists packages through the GitHub API, because a private repository has no free website.
- In GitHub Actions put a token that can read the registry into a secret and pass it as `CRATER_GITHUB_TOKEN`; the built in `GITHUB_TOKEN` only covers the repository the workflow runs in.
- Packages in a public registry cannot depend on a private one (`publish` refuses), since other people could not install them.

### Creating a GitHub registry

```bash
crater registry init crater-registry --repo TheExeDEV/crater-registry --crater-repo TheExeDEV/crater
```

This writes the README, contributing rules, pull request template, `.gitattributes`, `registry.json` (with you as maintainer), an empty catalog and the check workflow. Then:

1. Create the GitHub repository and push the folder to `main`.
2. Make sure the crater repository named in `--crater-repo` is public: the check workflow builds crater from it.
3. For a website, see [The package website](#the-package-website).

### Pull request checks

`check.yml` runs `crater registry check . --base origin/main --author <PR author>`. A pull request fails when:

- a changed file is outside the author's folder (the folder of their login, or of an organization where they are a public member)
- an existing version, archive or index entry was modified or removed
- `index.json` is invalid, names or versions are wrong, a version is listed twice
- an archive is missing, its sha256 does not match, or its `crater.json` has another name, version or dependencies
- a package depends on a local folder or git repository
- files outside package folders changed (`registry.json`, `.github/`, `packages.json`)
- a new version contains an executable (`.exe`, `.dll`, `.bat`, `.ps1` and similar)

Maintainers in `registry.json` (as it is on `main`, not in the pull request) may change anything. Run the same check locally:

```bash
crater registry check . --base origin/main --author yourlogin
```

After merge `publish.yml` asks the website to rebuild, including the catalog (`data/packages.json`) used by `crater search`. Nothing is committed back, so `main` changes only through merged pull requests.

### Reviewing pull requests

Routine updates merge by themselves; everything else waits for a maintainer. `crater registry check --verdict verdict.json` decides, and the check workflow merges the pull request only when all of these hold:

- the check passed;
- every changed package already exists: the first version of a new package is always read by a person;
- the scanner found nothing at the warning level or above;
- no new version runs scripts in games;
- the owners of no package change;
- nothing is deleted (a new version replacing `source/` is not a deletion) and nothing outside the package folders changes.

Pull requests from maintainers (in `registry.json`) skip the scanner, scripts, new package and owners rules, but deletions and changes outside the package folders wait for a review from them too. The **Summary** of the check run ends with a "Merge" section that says which way it went and why.

You never have to download anything to read a package, everything is on GitHub:

- **Files changed tab.** `crater publish` puts the unpacked code of the version next to its archive, in `<scope>/<package>/source/`. That folder always holds the latest version, so the **Files changed** tab of the pull request shows the code itself with syntax highlighting and a line-by-line diff against the previous version, and you can comment on lines. The check fails if `source/` differs from the archive in any byte, so what you read is exactly what gets installed.
- **Summary of the check.** A "What changed" section lists added, changed and removed files of every new version with expandable diffs, next to the scanner report.



To help with that, the check unpacks every new version and scans it. The report is shown in the log and in the **Summary** of the check run, with the file, the line and the code:

| Level | Looks for |
|---|---|
| blocked | executables in the archive; the pull request fails |
| danger | `require(<asset id>)` (the most common Roblox backdoor), also as hex, through `tonumber("...")` or a variable that holds the id, `loadstring`, looking up `loadstring` / `require` / `getfenv` by name (`_G["load" .. "string"]`, `rawget(getfenv(), "require")`), `InsertService` / `LoadAsset` / `GetObjects` |
| warning | `getfenv` / `setfenv`, purchase prompts, obfuscation (long escaped strings, `string.char` chains, encoded blobs, very long lines), `.rbxm` / `.rbxl` model files |
| info | `HttpService`, web addresses, `TeleportService`, `IsStudio` checks |

Comments are ignored, so `-- require(123)` in a comment is not reported. A finding is not a verdict: an HTTP library uses `HttpService` on purpose. Read the flagged lines and decide.

The same scan runs on your machine before `crater publish` and on demand:

```bash
crater registry scan path/to/package
```

### Branch protection

On the official registry `main` is protected with a ruleset: changes only through pull requests and a green **Check packages** are required, force pushes and branch deletion are blocked. The merge job of the check workflow merges with the workflow token, only the exact commit that was checked, and asks the website to rebuild. Everything it does not merge waits for a maintainer.

The check runs on `pull_request_target`: GitHub always takes the workflow from `main`, so a pull request cannot change the check that judges it. crater is built from the crater repository before the pull request is checked out, the checkout keeps no token, and the files of the pull request are only read, never run. Still never merge a pull request from someone else that touches `.github/` or `registry.json`.

---

## Publishing

Two commands, the same for everyone:

```bash
crater login
```

```bash
crater publish
```

`crater login` signs you in with your GitHub account. You do it once per computer. crater prints the link `https://github.com/login/device` and a one-time code like `5AFE-2162` right in the console: open the link in any browser (on this computer, your phone, anywhere), enter the code and confirm. On Windows and macOS the browser opens by itself; on Linux without a desktop (for example over SSH) just open the link yourself. Nothing else is needed: crater talks to GitHub itself and saves the sign-in in `%APPDATA%\crater\credentials.json` or `~/.config/crater/credentials.json` (readable only by you on Linux and macOS). `crater logout` deletes it, `crater whoami` shows the account.

By default crater asks GitHub only for what publishing needs: public repositories and reading your organizations. `crater login --private` also asks for private repositories, needed for [private registries](#private-registries). If you are already signed in to the GitHub CLI (`gh`), crater can use that sign-in too.

`crater publish` sends the package to the registry written in `crater.json` as a pull request. There is nothing to fill in: no paths, no flags. crater prints a link like this:

```
✓ Sent theexedev/cool-lib@1.1.0: https://github.com/TheExeDEV/crater-registry/pull/7
  The registry checks it in a minute. A new version of a package you already published is added by itself when the check finds nothing; a new package, or anything the check flags, waits for the registry owner. GitHub notifies you when it is accepted.
```

The commit carries the private address of your GitHub account (`<id>+<login>@users.noreply.github.com`), so your real email does not get into the registry. GitHub writes the merge commit itself: to hide your email there too, turn on "Keep my email addresses private" in the [email settings](https://github.com/settings/emails).

Once it is merged, everyone can install it with `crater add theexedev/cool-lib^1`. Until then it is not in the registry. Which pull requests merge by themselves is described in [Reviewing pull requests](#reviewing-pull-requests).

### Before the first publish

`crater init` already fills in everything, so usually you only change `version` and `description`:

```json
{
  "name": "theexedev/cool-lib",
  "version": "1.0.0",
  "registry": "https://github.com/TheExeDEV/crater-registry",
  "can_publish": true
}
```

| Field | What to write |
|---|---|
| `name` | `<your GitHub login in lowercase>/<package name>`. `crater init` puts your login there after `crater login`. Packages of other people's names are rejected. |
| `version` | Three numbers: `1.0.0`, `0.2.5`. Not `1.0`, not `v1`. Each publish needs a new version; a published version never changes. |
| `registry` | Already set by `crater init`. Leave it. |
| `can_publish` | `true`. Set it to `false` for games and projects that should never be published. |

### History

```bash
crater history
crater history theexedev/cool-lib
```

Shows who published, deprecated or changed what, and when: the whole registry, or one package. It reads the git history of the registry (through the GitHub API for a GitHub registry), so nothing extra is stored and nothing expires. `--limit 100` shows more; the default is 30 entries.

### Co-owners

A package belongs to its scope: your login, or an organization. To let a friend publish new versions of one of your packages without creating an organization, add them as an owner:

```bash
crater owner add theexedev/cool-lib friendlogin
crater owner list theexedev/cool-lib
crater owner remove theexedev/cool-lib friendlogin
```

This goes through review like a publish and stores the logins in `"owners"` of the package's `index.json`. After it is merged, `friendlogin` can `crater publish` new versions and `crater deprecate` that package. Owners cannot add or remove owners, publish other packages of your scope, or change published versions; the registry check enforces all three. Only the scope owner (or a public member of the organization, or a registry maintainer) can change the list. The website shows the owners on the package page.

### Publishing for a GitHub organization

A package can belong to an organization instead of you: name it `<organization in lowercase>/<package>`, for example `"name": "funnydevz/funny-core"`, and run `crater publish` as usual. Any member of the organization can publish and update its packages.

The registry check runs on GitHub and can only see **public** members. If your membership is hidden, `crater publish` offers to make it public; if GitHub does not allow that, open `https://github.com/orgs/<organization>/people`, find yourself and set the visibility to Public.

### Useful extras

| Command | What it does |
|---|---|
| `crater whoami` | Shows the GitHub account you are signed in with. |
| `crater bump` | Raises the version: `0.0.8` becomes `0.0.9`, `0.0.9` becomes `0.1.0`, `0.9.9` becomes `1.0.0`. `crater bump minor` and `crater bump major` raise the other numbers. |
| `crater pack` | Shows which files go into the package, without sending anything. |
| `crater publish --dry-run` | Does everything except sending. Good for a first try. |
| `crater publish --workspace` | Publishes every package of a workspace, dependencies first. |
| `crater login --force` | Switches to another GitHub account. |
| `crater logout` | Signs out. |

### Changelog

Keep a `CHANGELOG.md` in the package folder with a heading per version:

```markdown
# Changelog

## 1.1.0

- Added `Signal:Once`
- Fixed a leak when disconnecting during a fire

## 1.0.0

- First release
```

`## 1.1.0`, `## [1.1.0] - 2026-10-24` and `## v1.1.0` all work. When you publish, crater copies the section of the version you publish into the registry index, and `crater publish` warns if `CHANGELOG.md` has no section for it. The notes then show up:

- on the package website, in a Changelog block under the README with every version;
- in `crater info` (the newest version);
- in `crater outdated` and after `crater update`, for the versions between yours and the new one.

`CHANGES.md` and `HISTORY.md` are read too. The changelog is not installed into your game.

### Breaking changes

Versions promise something: `^1.2.0` lets people get 1.3.0 and 1.9.0 automatically, because a minor or patch release must not break their code. `crater publish` checks that promise. It reads the public API of the new version and of the last published one, compares them and shows what changed:

```
  API compared with 1.2.0:
    - removed retryWithDelay()
    - new() has a new required parameter executor
    + added fromEvent()
✗ 1.3.0 breaks code written for 1.2.0, but people who asked for ^1.2.0 would get it automatically. Publish it as 2.0.0, keep the old API, or pass --allow-breaking if crater got it wrong.
```

- The API is what the main module returns: the functions and fields of that table (`function M.new`, `M.Value = ...`, fields of `return { ... }`), the parameters of those functions, and `export type` declarations. For a collection of modules, every module and what it returns. A main module that only returns another one (`return require("@self/core")`, `require("./src/core")` or `require(script.core)`) is followed to that module. Names starting with `_` are private and not compared.
- Breaking: a removed function, field, type or module, a function that became a value, a new required parameter, an optional parameter that became required, a type that needs more or fewer type parameters. Adding things is never breaking. A parameter is required when it has a type that does not allow `nil`; untyped parameters are not checked.
- Before 1.0.0 the rules shift one place, the same as `^` does: 0.2.x may not break 0.2.3, but 0.3.0 may; any 0.0.x release may break.
- Adding API in a patch release of 1.0.0 or later only gets a warning that a minor release would say so.
- When crater cannot tell what the module returns, it says so and does not compare. `--allow-breaking` publishes anyway with a warning, for the cases where crater is wrong.

### Deprecating

Mark a package that is no longer maintained, or one bad version:

```bash
crater deprecate theexedev/cool-lib "use theexedev/better-lib instead"
crater deprecate theexedev/cool-lib@1.2.0 "breaks on mobile, use 1.2.1"
```

Nothing is deleted, projects that use it keep working.

- A deprecated **version** is skipped when crater picks a version, as long as another version fits the requirement. A lock file that already has it, or a pin with `=`, still installs it, with a warning.
- A deprecated **package** is still installed. `add`, `install`, `info` and `outdated` print the message, the website shows it on the package page and marks the package in the list.

Without a message crater writes a short default one. `--undo` removes the mark:

```bash
crater deprecate theexedev/cool-lib --undo
```

On a GitHub registry this goes through review like a publish: crater opens a pull request that changes only `index.json`, and the check allows it for the owner of the package. `--registry` picks another registry, `--dry-run` shows the change without sending it. On a local folder registry the change is written directly.

### Common errors

| Message | Fix |
|---|---|
| `You are not signed in to GitHub` | Run `crater login`. |
| `the package name must start with yourlogin/` | Change `name` in `crater.json` to the suggested value. |
| `make your membership public` | Make your membership in the organization public, see [Publishing for a GitHub organization](#publishing-for-a-github-organization). |
| `version '1.0' needs three numbers, write '1.0.0'` | Write the suggested version. |
| `theexedev/cool-lib@1.0.0 is already published` | Raise `version`, for example to `1.0.1`. |
| `Publishing is disabled` | Set `"can_publish": true`. |

### What happens behind the scenes

You do not need this to publish. The registry is a GitHub repository, and only its owner can change it. So crater keeps a copy of the registry under your GitHub account (created automatically on your first publish), adds your package to that copy and asks the owner to take it over. On GitHub this request is called a pull request; the owner sees your files, the automatic check and the scan report, then accepts or declines it. The registry owner skips the copy and sends the request from the registry itself.

crater does not download the registry for this: it reads the index of your package and uploads only the new archive and index through the GitHub API, so publishing takes a few seconds no matter how big the registry is.

### Publishing a build

`package_root` publishes a built folder instead of the sources:

```json
"package_root": "bin/core",
"path_to_main": "init.luau",
"scripts": { "prepack": "darklua process src bin/core" }
```

- `crater pack` and `crater publish` run the `prepack` script first, if there is one, and stop when it fails. Path dependencies on this package are packed without running it.
- The archive is the content of `bin/core`: `path_to_main`, `icon` and `path_to_definition_files` are relative to it. `crater.json`, `README`, `LICENSE`, `COPYING` and `CHANGELOG` come from the project folder.
- `.gitignore` does not apply inside the folder, because build output is usually ignored. `.craterignore` and `package_files.exclude` still do.
- Vendored dependencies go into the archive at their vendor folder paths, relative to the root of the archive.

### What goes into the package

Everything in the package folder except `.git/`, `.github/`, `.vs/`, `.vscode/`, `.idea/`, `node_modules/`, `*.zip`, `crater.lock`, `crater.settings.json`, the installed package folders (vendored packages go in from `crater.lock`, see [Vendored dependencies](#vendored-dependencies)), whatever your `.gitignore` and `.craterignore` files ignore, and the patterns in `exclude`. Archives use fixed timestamps, so the same files always give the same sha256.

Docs and changelogs (every `.md` file, `README` and `CHANGELOG`) must be written in **English or Russian**. Code blocks, inline code and links are not checked, so examples and names in any language are fine. If the text is in another language, `pack` and `publish` stop and name the file, and the registry check rejects such a version too.

Every other file type goes into the package as it is: data files, `.gpp`, `.cpp`, images, anything that is not a program. Programs of every system are left out automatically, and `pack` and `publish` list what they skipped:

- **Programs** (never allowed): Windows (`.exe`, `.dll`, `.msi`, `.scr`...), Linux (`.so`, `.AppImage`, `.deb`, `.rpm`...), macOS (`.dylib`, `.app` bundles, `.pkg`, `.dmg`), `.jar`, `.apk`, `.wasm`, and any file whose content is a Windows, Linux or macOS program, even renamed to `.gpp` or `.txt`. Archives count as programs too, because they can hide one: zip, 7z, rar, tar, gzip, xz, bzip2, zstd and cab are recognized by their content, whatever the file is called. The name does not matter: crater reads the first bytes of every file.
- **Scripts** (allowed on request): `.sh`, `.bat`, `.cmd`, `.ps1`, `.vbs`, `.command` and files without an extension that start with `#!`. To ship one on purpose, list it in `crater.json`:

```json
"package_files": { "allow": ["scripts/setup.sh", "tools/*.bat"] }
```

A script that is actually a program inside (binary content) is still left out. The registry check reads `package_files.allow` from the package too: allowed scripts get a warning for the reviewer, any other script or program blocks the pull request, even if the list names it. Before sending, crater runs the same scan on your machine.

`.gitignore` and `.craterignore` follow git's rules: `*`, `**`, `?`, `[...]`, a leading `/` to anchor to the file's folder, a trailing `/` for folders only, `!` to bring a file back and `#` for comments. Files in subfolders apply to that subfolder. `.craterignore` is read after `.gitignore` in the same folder, so it can add rules just for packages or bring back something git ignores:

```
# .craterignore
tests/
*.story.luau
!build/types.d.luau
```

As in git, a file inside an ignored folder cannot be brought back; un-ignore the folder first. Neither file goes into the package. Run `crater pack` to see the exact list of files.


### Local folder registries

If `registry` in `crater.json` is a local folder (for example `"../my-registry"`), `crater publish` writes the files straight into that folder. This is for testing and private setups; GitHub registries always go through review.

---

## The package website

The website of the crater registry runs on Cloudflare at `https://registry.crater-dev.workers.dev`. Its frontend (the HTML, styles and scripts) and its backend (the stats API) live in a private repository; crater itself only builds the data the site shows:

```bash
crater registry site . --output public --frontend <site folder>
```

This writes `data/` (the catalog, every package page, popular packages, the latest releases, the Ember package list and package icons), `feed.xml` and, with `--frontend`, the files of the site folder with `{{NAME}}`, `{{DESCRIPTION}}`, `{{REPO_URL}}`, `{{CRATER_REPO}}`, `{{YEAR}}` and `{{ASSET_VERSION}}` filled in. Without `--frontend` you get only the data, for example to build your own site on top of it. `--serve --port 8080` previews the result.

What the site offers:

- **Home:** one "Popular packages" list from every registry (this one, Wally, pesde and Forest), each package shown once with the registry it comes from: packages of this registry that others use first, then the most downloaded ones. Packages that Forest only mirrors from Wally are shown as Wally packages. Below it, all packages of this registry with sorting (recent, most downloaded, most used, A-Z).
- **One search for everything:** packages of this registry, Wally and pesde searched live from their own servers as you type, Forest and Ember from lists saved when the site is built. Every result shows where it comes from, with that registry's avatar. Packages marked as originals come first.
- **Every registry crater knows, without site changes:** `crater registry site` writes `data/registries.json` with each registry crater can install from (name, `prefix#`, icon, homepage, package link) and, for registries that can list all their packages, a catalog in `data/sources/<name>.json`. The site builds its search and package pages from these files, so a registry added to crater, like LuaRocks, shows up on the next site build: it is searched, its packages get a page with the install command and a link to the registry, and dependencies with its prefix link to that page.
- **New:** the latest 50 releases of this registry, grouped by day, with new packages marked. The same list is published as an RSS feed, `feed.xml`, so anyone can follow the registry in an RSS reader or post new packages to Discord with an RSS bot.
- **Package pages:** README, Changelog and Files tabs (Files shows the file tree and the content of every file of the version you look at, read from the package archive; the open tab and file stay when you switch versions), install snippets with copy buttons, owners, dependencies, "used by", versions, downloads, views and a like button. Interfaces list their implementations, implementations list their interfaces, monorepositories list their packages. Packages from other registries get pages too, with `wally#` / `pesde#` / `forest#` / `ember#` install snippets:
  - **Wally:** versions and dependencies from the Wally index, README, changelog and files from the package archive, read live.
  - **pesde:** versions, dependencies, description and README from the pesde registry, files from the package archive, read live.
  - **Forest:** README, versions, dependencies, downloads and likes of the popular packages, saved when the site is built (Forest does not let other sites read it live).
  - **Ember:** versions and dependencies from the Ember index, README, changelog and files from the package archive, read live (the archive comes through the site's backend, because Ember's file server does not allow other sites).
- **Originals:** many popular packages have forks under other names. List the real ones in `originals.json` in the registry root and the site marks them with an "Original" badge and shows them first in search:

  ```json
  { "packages": ["wally#evaera/promise", "wally#sleitnick/knit", "theexedev/signal"] }
  ```

  `scope/name` marks the package in every registry, `wally#`, `pesde#`, `forest#`, `ember#` or `crater#` only in one. `crater registry init` creates the file with a few well-known Roblox packages; the registry check rejects entries that are not package names, and only maintainers can change it.
- Nothing from Wally, pesde, Forest or Ember is copied into the registry repository. The Forest and Ember lists are fetched when the site is built; set `CRATER_SITE_NO_EXTERNAL=1` to leave them out.

The site is rebuilt when the registry changes (the registry asks the private repository to deploy) and once a day for the lists of the other registries.

### Downloads, views and likes

With a stats server, the site shows downloads (all time and the last 7 days), views and likes for packages of this registry, adds a "Most downloaded" sorting and a like button on every package page. `crater install` reports each package archive it downloads from the registry. Nothing else is sent: no names, no projects, only `POST <stats_url>/download/<scope>/<name>/<version>`. Visitors and installs are counted once per day per IP address, and the server stores only a salted hash of the address. Set `CRATER_NO_STATS=1` to turn reporting off; private registries are never reported.

The stats API of this registry is part of its website backend, at `https://registry.crater-dev.workers.dev/api`. A registry turns stats on with the address in `registry.json`, and the site picks it up on the next build:

```json
"stats_url": "https://registry.example.workers.dev/api"
```

Any server that answers these requests works, so another registry can run its own:

| Request | Answer |
|---|---|
| `GET /stats` | `{ "packages": { "<scope>/<name>": { "downloads", "weekly_downloads", "views", "likes" } } }` for every package. |
| `GET /stats/<scope>/<name>` | `{ "downloads", "weekly_downloads", "views", "likes", "liked" }`, where `liked` says whether this visitor liked it. |
| `POST /view/<scope>/<name>` | Count a view from the site. |
| `POST /download/<scope>/<name>/<version>` | Count a download, sent by crater with `User-Agent: crater/<version>`. |
| `POST` / `DELETE /like/<scope>/<name>` | Like or unlike, answers `{ "liked", "likes" }`. |

The site calls it from the browser, so it has to allow CORS from the site's origin.

### Highlighting and links

Code in READMEs and changelogs is highlighted (Luau, bash, JSON, TOML, TypeScript) in the colors of the site. Every README gets the matching `crater add` command (with `wally#`, `pesde#` or `forest#` when needed): under its "Installation" heading, otherwise right before its first install example (`wally.toml`, `npm install` and the like), otherwise at the top.

Links inside READMEs keep working: links to sections scroll to them, links to files of a Wally package open the file from its archive on the site, links in packages of this registry go to their `source/` folder on GitHub, and links to files the site cannot reach become plain text instead of broken links. Images with relative paths are loaded the same way.

README files are rendered with marked and sanitized with DOMPurify; all other data, including everything from other registries, is inserted as text.

---

## Releasing crater

The crater repository has two workflows:

- `build.yml` builds on every push and pull request (warnings are errors).
- `release.yml` runs on a `v*` tag, builds single-file executables for Windows, Linux and macOS (x64 and arm64) and creates a GitHub release with `crater-<platform>` assets.

Two MSBuild properties in `Crater.csproj` are baked into every build: `CraterDefaultRegistry` (`https://raw.githubusercontent.com/TheExeDEV/crater-registry/main`) and `CraterUpdateRepo` (`TheExeDEV/crater`, used by `self-update`). The release workflow sets `CraterUpdateRepo` to the repository it runs in, so a copy of the repository under another account updates from itself.

Versions count from `0.0.1` to `0.0.9`, then `0.1.0` to `0.1.9`, then `0.2.0` and so on: the last number never goes above 9.

```bash
git tag v0.1.1
```

```bash
git push origin v0.1.1
```

The same properties work for local builds:

```bash
dotnet publish src/Crater -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:CraterDefaultRegistry=https://raw.githubusercontent.com/TheExeDEV/crater-registry/main
```

---

## Command reference

| Command | Description |
|---|---|
| `init [--name scope/name] [--template game\|library\|plugin\|skid]` | Create `crater.json` (name from your GitHub login, registry filled in) and `crater.settings.json`, optionally a whole project, see [Quick start](#quick-start). |
| `import [wally.toml\|pesde.toml] [--force]` | Convert a Wally or pesde project. |
| `install [--workspace] [--locked]` (`i`) | Install, respecting `crater.lock`. `--locked` fails if the lock is out of date. |
| `add <spec...> [--client\|--server\|--dev]` | Add or replace dependencies and install. Restores `crater.json` if the install fails. |
| `add --packages-list [search]` | Search all registries and pick a package and version with the arrow keys. |
| `remove <name...> [--client\|--server\|--dev]` (`rm`) | Remove by `scope/name` or alias. |
| `update [name...] [-i] [--workspace]` (`up`) | Update all or the given packages. `-i` to pick. |
| `outdated [--all] [--json]` | Show newer versions and what changed in them. |
| `list` (`ls`) `[--json]` | Installed tree. |
| `why <scope/name>` | Why a package is installed. |
| `bisect --good <commit\|lock file> [--script test] [-- command]` | Find the package update that broke your test, see [Finding the update that broke something](#finding-the-update-that-broke-something). |
| `graph [-o file.md] [--client\|--server\|--dev] [--depth n]` | Mermaid diagram of the installed tree. |
| `search [query] [package\|interface\|tool] [--tag t] [--implements a/b] [--sort name\|updated] [--json]` | Search the registry catalog, only interfaces, only packages, or the tools you can pin. Filter by tags or by the interface a package implements. |
| `tags [word]` | Tags packages use, the most used first. |
| `find-interface <author/name>` | Packages that implement an interface, see [Interfaces](#interfaces). |
| `info <scope/name> [--json]` | Package details. |
| `changelog <scope/name> [version]` | Release notes of every version, or of one. A dependency alias like `Promise` works too. |
| `versions <scope/name>` | Published versions. |
| `build [--release] [--workspace] [-p name]` | Build a [SkidLang project](#skidlang-projects), or run the `build` script of a Luau project. |
| `run [script] [-- args]` | Run a script. |
| `doctor` | Check the project. |
| `pack [-o file.zip]` | Build the archive. |
| `login [--force]` | Sign in with GitHub (needed for `publish`). |
| `logout` | Sign out. |
| `whoami` | Show the signed-in GitHub account. |
| `publish [--dry-run] [--workspace] [--allow-breaking]` | Send the package to the registry for review. Stops a minor or patch release that breaks the API, see [Breaking changes](#breaking-changes). See [Publishing](#publishing). |
| `deprecate <scope/name>[@version] [message] [--undo]` | Mark a package or a version as deprecated, see [Deprecating](#deprecating). |
| `owner add\|remove\|list <scope/name> [login...]` | Let other GitHub accounts publish a package, see [Co-owners](#co-owners). |
| `history [scope/name] [--limit n]` | Who published, deprecated or changed what, see [History](#history). |
| `registry init <folder> --repo Owner/Repo` | Create a registry repository from the template. |
| `registry check [folder] [--base ref] [--author login]` | Validate a registry and pull request changes. |
| `registry catalog [folder]` | Regenerate `packages.json`. |
| `registry scan <package.zip\|folder>` | Look for suspicious code in a package. |
| `registry site [folder] [-o out] [--serve] [--port n]` | Build (and preview) the website. |
| `self-update [--check]` | Update crater. |
| `bump [patch|minor|major]` | Raise the version in `crater.json` or `<name>.crater`. |
| `cache [clean]` | Show or clear the download cache. |
| `patch [name] [--remove]` | Keep your edits to an installed package, see [Patching packages](#patching-packages). |
| `tool add|known|list|remove|install|run` | Pinned tools, see [Tools](#tools). |
| `unused` | Dependencies your code never requires, see [Package reports](#package-reports). |
| `audit [--strict]` | Deprecated and risky packages, licenses, suspicious code and updates, see [Package reports](#package-reports). |
| `dev [--no-serve] [-- rojo args]` | Rojo or Azul plus reinstall on save, see [Live development](#live-development). |
| `push` | Send the package folders into Studio through Azul, see [Azul](#azul). |
| `completion [install\|powershell\|bash\|zsh\|fish]` | Turn on Tab completion, see [Tab completion](#tab-completion). |
| `size`, `licenses` | See [Package reports](#package-reports). |
| `version`, `--help` | Version and help. |

`-y` / `--yes` skips confirmations. crater finds `crater.json` or `<name>.crater` in the current folder or any parent. Exit codes: `0` success, `1` error, `2` internal error.

---

## Environment variables

| Variable | Description |
|---|---|
| `CRATER_CACHE` | Download cache. Default `%LOCALAPPDATA%\crater\cache`. Archives are stored by sha256 and verified on read, git checkouts live in `git/`. |
| `CRATER_REGISTRY_TOKEN` | Bearer token sent only to non-GitHub HTTP registries. |
| `CRATER_GITHUB_TOKEN` | GitHub token, used before the `crater login` sign-in (also `GITHUB_TOKEN`, `GH_TOKEN`). Handy in CI. |
| `CRATER_CONFIG_DIR` | Where `credentials.json` from `crater login` is kept. |
| `CRATER_UPDATE_REPO` | Overrides the repository used by `self-update`. |
| `NO_COLOR` | No colors and no animations. |
| `CI` | No animations. |
| `CRATER_DEBUG` | Full stack traces for internal errors. |
| `CRATER_NO_UPDATE_CHECK` | Do not check once a day whether a newer crater is out. |
| `CRATER_OFFLINE` | Same as `--offline`: use only the cache. |
| `CRATER_HOME` | Where tools and launchers live. Default `%LOCALAPPDATA%\crater` or `~/.crater`. |
| `CRATER_NO_STATS` | Do not report downloads to the registry's [stats server](#downloads-views-and-likes). |

---

## Limitations

- One version per package per folder. Incompatible requirements need an override (Wally would install two copies).
- The resolver takes the highest matching version and does not backtrack. Rarely an older version would make everything fit; pin it with `=`.
- A client package and a server package are separate copies, because the folders live in different places in Roblox.
- Type re-exports come only from the main module.
- Publishing goes through git (a pull request or a local folder); there is no HTTP upload.
- `import` does not convert pesde git dependencies or Wally version ranges with an upper bound.
- From pesde only Roblox builds are installed (`roblox` and `roblox_server` targets).

---

## Source layout

```
src/Crater/
  Program.cs          entry point and command dispatch
  Cli/                argument parsing and help
  Commands/           one file per command group
  Core/               resolver, installer, folder builder, links, type re-exports, workspace
  Models/             crater.json, <name>.crater, crater.settings.json, crater.lock, realms
  Registry/           local, HTTP, source and git registries, catalog, registry checks
  Site/               website builder and local server
  Integrations/       .luaurc and VS Code settings
  Versioning/         versions, requirements, dependency specs
  Util/               output, colors, spinner, progress bar, selection, JSON, TOML, shell
  Templates/          registry repository and website templates (embedded)
tests/Crater.Tests/   unit tests and end to end tests (`dotnet test tests/Crater.Tests`)
.github/workflows/    build and release of crater itself
installers/           install and uninstall scripts for Windows, Linux and macOS
```

The code follows `.editorconfig`: tabs, explicit types, braces everywhere, no comments.

---

## License

crater is released under the [MIT License](LICENSE).
