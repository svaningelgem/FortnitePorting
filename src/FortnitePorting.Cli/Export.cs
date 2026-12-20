using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion.Options;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Context;
using FortnitePorting.Exporting.Models;
using FortnitePorting.Exporting.Styles;
using FortnitePorting.Exporting.Types;
using FortnitePorting.Models.Export;
using FortnitePorting.Services;
using Newtonsoft.Json;
using Serilog;

namespace FortnitePorting.Cli;

public enum ExportTarget
{
    Blender = EExportLocation.Blender,
    Unreal = EExportLocation.Unreal,
    AssetsFolder = EExportLocation.AssetsFolder
}

// Runs one export the way the app does: to Blender or Unreal through their plugin, or into the assets folder.
internal static class Export
{
    public const string TARGET_DESCRIPTION = "Blender, Unreal or AssetsFolder";
    public const string FORMAT_DESCRIPTION = "Mesh format of an AssetsFolder export: UEFormat, ActorX, Gltf2 or USD; by default the one set in Fortnite Porting";
    public const string JSON_DESCRIPTION = "Write the data the plugin would get to this file instead of sending it";

    public static async Task<string> RunAsync(CliSettings settings, GameFiles files, UObject asset, EExportType type, ExportStyleBase[] styles,
        ExportTarget target, EMeshFormat? format, FileInfo? jsonFile, CancellationToken cancellationToken)
    {
        var location = (EExportLocation) target;
        var exportSettings = settings.CreateExportSettings(location);
        if (format is { } meshFormat)
        {
            if (!location.IsFolder)
                throw new ArgumentException($"--format applies to AssetsFolder exports only: the {location} plugin reads UEFormat");
            if (meshFormat is EMeshFormat.Alembic)
                throw new ArgumentException("Alembic is an animation format: use UEFormat, ActorX, Gltf2 or USD for meshes");
            exportSettings.MeshFormat = meshFormat;
        }

        using var client = location.IsFolder || jsonFile is not null ? null : new ExportClient(location.ServerType);
        if (client is not null && !await client.IsRunning())
            throw new InvalidOperationException($"The {location} plugin isn't listening on port {(int) location.ServerType}: start {location} with the Fortnite Porting plugin first.");

        using var meta = new ExportDataMeta
        {
            Version = Program.Version,
            ExportLocation = location,
            AssetsRoot = settings.AssetsRoot,
            Settings = exportSettings,
            Provider = files
        };
        await using var _ = cancellationToken.Register(meta.Cancel);

        var session = new ExportSession(meta);
        ExportData data;
        try
        {
            data = await session.RunAsync([session.CreateExport(Outfits.DisplayName(asset), asset, type, styles)]);
        }
        catch (NullReferenceException e)
        {
            Log.Debug(e, "Export of {Id} failed", asset.Name);
            throw new InvalidOperationException($"Fortnite Porting's exporter failed on {asset.Name}, most likely on a part it couldn't load: with texture streaming off or a Custom installation, some assets can't be exported");
        }
        meta.CancellationToken.ThrowIfCancellationRequested();

        if (jsonFile is not null)
        {
            await File.WriteAllTextAsync(jsonFile.FullName, JsonConvert.SerializeObject(data.ToPluginPayload(settings.PluginSettings(location))), cancellationToken);
            return jsonFile.FullName;
        }

        if (client is null)
        {
            var summary = FolderSummary(meta.AssetsRoot, data);
            return Icon(asset) is { } icon
                ? $"{summary}{Environment.NewLine}icon {await new ExportContext(meta).ExportAsync(icon, returnRealPath: true, synchronousExport: true)}"
                : summary;
        }

        await client.SendDataAsync(data.ToPluginPayload(settings.PluginSettings(location)), EExportCommandType.Data);
        return $"Sent {asset.Name} to {location}";
    }

    // The item's icon, as the app shows it.
    private static UTexture2D? Icon(UObject asset) =>
        asset.GetDataListItem<UTexture2D>("LargeIcon", "Icon")
        ?? asset.GetAnyOrDefault<UTexture2D?>("LargePreviewImage", "LargeIcon", "Icon", "SmallPreviewImage");

    // The files an assets folder export holds: each mesh, then its materials' textures by parameter name.
    private static string FolderSummary(string assetsRoot, ExportData data)
    {
        var lines = new List<string>();
        foreach (var export in data.Exports.OfType<MeshExport>())
        {
            foreach (var mesh in export.Meshes)
                AddMesh(lines, assetsRoot, mesh, "");
            foreach (var mesh in export.OverrideMeshes)
                AddMesh(lines, assetsRoot, mesh, "");
        }

        return lines.Count == 0 ? assetsRoot : string.Join(Environment.NewLine, lines);
    }

    private static void AddMesh(List<string> lines, string assetsRoot, ExportMesh mesh, string indent)
    {
        if (mesh.IsEmpty || mesh.Path.Length == 0)
            return;

        lines.Add($"{indent}mesh {FileOf(assetsRoot, mesh.Path, texture: false)}");
        foreach (var (material, kind) in mesh.Materials.Select(material => (material, "material"))
                     .Concat(mesh.OverrideMaterials.Select(material => (material, "override material"))))
        {
            var textures = material.Textures.Select(parameter => $"{parameter.Name}={FileOf(assetsRoot, parameter.Texture.Path, texture: true)}");
            lines.Add($"{indent}  {kind} {material.Slot} {material.Name}: {string.Join(", ", textures)}");
        }

        foreach (var child in mesh.Children)
            AddMesh(lines, assetsRoot, child, indent + "  ");
    }

    // The exporter writes an asset to <assets root>/<package path>.<extension>; find it whatever the extension.
    private static string FileOf(string assetsRoot, string objectPath, bool texture)
    {
        var package = objectPath.TrimStart('/');
        var dot = package.IndexOf('.', package.LastIndexOf('/') + 1);
        if (dot >= 0)
            package = package[..dot];

        var basePath = Path.Combine(assetsRoot, package);
        var directory = Path.GetDirectoryName(basePath)!;
        var name = Path.GetFileName(basePath);
        var found = Directory.Exists(directory)
            ? Directory.GetFiles(directory, name + ".*").Where(file => texture == IsImage(file)).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            : null;
        return found ?? basePath + (texture ? ".png" : "");
    }

    private static bool IsImage(string file) => Path.GetExtension(file).ToLowerInvariant() is ".png" or ".tga";
}
