# FortnitePorting.Cli

`FortnitePorting.Cli` lists and exports Fortnite Porting's outfits without the GUI, from scripts or as an MCP server for AI assistants. It can also list and export weapons, and dump any game asset, data table row or curve table row as JSON, e.g. to read a weapon's stats. It uses the installation and export settings set up in Fortnite Porting, so set those up in the app first. It supports Latest (Installed) and Custom installations, not On-Demand ones.

Download it from this fork's [releases](https://github.com/svaningelgem/FortnitePorting/releases). `FortnitePorting.Cli.exe` needs the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0); `FortnitePorting.Cli.SelfContained.exe` brings its own.

## Command Line

```sh
FortnitePorting.Cli list outfits --search korra
FortnitePorting.Cli export Character_PlantStand --style Progressive=Stage2 --to Blender
FortnitePorting.Cli export Character_PlantStand --json korra.json
FortnitePorting.Cli list weapons --search "stampede"
FortnitePorting.Cli export-weapon /TurtlePecanWeaponGameplay/Gameplay/FastAR/WID_TurtlePecan_FastAR_SR --to AssetsFolder --format Gltf2
FortnitePorting.Cli find ArmoryWeaponStats
FortnitePorting.Cli dump /TurtlePecanWeaponGameplay/DataTables/TurtlePecanRangedWeapons_B --row SMG_TurtlePecan_HammerDown_SR_Ore_T03
FortnitePorting.Cli dump /TurtlePecanWeaponGameplay/DataTables/TurtlePecanWeaponGameplayGameData --row TurtlePecan.FirstStrike.Dmg
```

`list outfits` prints each outfit's id, name and styles as `Channel=Style`. `export` exports one outfit per run to `Blender`, `Unreal` or `AssetsFolder`, with the styles given; as in the app, a channel left out gets its first style, or all of them for `AssetsFolder`, where it lists the files it wrote and the outfit's icon. `--json` writes the data the plugin would get to a file instead.

`list weapons` prints each weapon's path, name and stats row (`DataTable:Row`), tab-separated; `--search` matches the id or the name. `export-weapon` exports one or more weapons, by the paths `list weapons` prints, with the game files loaded once: their meshes and materials, as the app does, to `Blender`, `Unreal` or `AssetsFolder`. An `AssetsFolder` export also writes the weapon's icon and lists the files it wrote: each mesh, its materials' textures by parameter name, and the icon. `--format` picks its mesh format (`UEFormat`, `ActorX`, `Gltf2` or `USD`) over the one set in the app, e.g. `Gltf2` for an editor that imports glTF. `find` prints the game file paths that contain a text (at most 200, `--limit` changes that). `dump` prints an asset's exports as JSON, or with `--row` one row of a data table or curve table, such as the stats row `list weapons` names. It takes a path as `find` prints it or an object path.

## MCP Server

`FortnitePorting.Cli` is also an [MCP](https://modelcontextprotocol.io) server, so AI assistants such as Claude Code, Codex, Gemini CLI or opencode can look up outfits and export them for you, e.g. "export Korra's second progressive style to Blender", or read game data such as a weapon's damage and recoil.

Start it and leave its window open:

```sh
FortnitePorting.Cli mcp
```

It loads the game files right away and serves them at `http://localhost:24680/mcp` (`--port` picks another port) until you press Ctrl+C. On start it also prints the commands below. Only programs on your PC can reach it, and web pages can't. Point your assistant at it once:

| Assistant | Command |
| --- | --- |
| Claude Code | `claude mcp add --transport http fortnite-porting http://localhost:24680/mcp` |
| Codex | `codex mcp add fortnite-porting --url http://localhost:24680/mcp` |
| Gemini CLI | `gemini mcp add --transport http fortnite-porting http://localhost:24680/mcp` |
| opencode | `opencode mcp add fortnite-porting --url http://localhost:24680/mcp` |

With `--stdio`, `mcp` talks over stdin and stdout instead, so the assistant starts it whenever it needs it (and loads the game files again each time), e.g. `claude mcp add fortnite-porting -- C:\Tools\FortnitePorting.Cli.exe mcp --stdio`; `codex mcp add` and `opencode mcp add` take the same `-- <command>`. Clients configured in JSON take:

```json
{
  "mcpServers": {
    "fortnite-porting": { "command": "C:\\Tools\\FortnitePorting.Cli.exe", "args": ["mcp", "--stdio"] }
  }
}
```

`--settings <file>` uses another settings file and `--verbose` logs more, in both modes. The server offers these tools:

| Tool | Arguments | Does |
| --- | --- | --- |
| `list_outfits` | `search` (optional) | Lists each outfit's id, name and styles as `Channel=Style` |
| `export_outfit` | `id`; `styles` (optional, e.g. `["Progressive=Stage2"]`); `to`: `Blender` (default), `Unreal` or `AssetsFolder` | Exports the outfit and says where it went |
| `list_weapons` | `search` (optional) | Lists each weapon's path, name and stats row (`DataTable:Row`) |
| `export_weapon` | `path`; `to`: `Blender` (default), `Unreal` or `AssetsFolder`; `format` (optional, `AssetsFolder` only): `UEFormat`, `ActorX`, `Gltf2` or `USD` | Exports the weapon; to the assets folder it lists the files it wrote |
| `find_assets` | `search`; `limit` (optional, default 200) | Lists the game file paths that contain the text |
| `dump_asset` | `path`; `row` (optional) | Returns an asset's exports, or one data table or curve table row, as JSON |

Exports run one at a time. To export to Blender or Unreal, it must be running with the Fortnite Porting plugin.

## Building from Source

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), clone this fork with its submodules and publish from the repository root:

```sh
git clone https://github.com/svaningelgem/FortnitePorting --recursive
cd FortnitePorting
dotnet publish src/FortnitePorting.Cli -c Release --self-contained -r win-x64 -o "./Release" -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:IncludeNativeLibrariesForSelfExtract=true
```
