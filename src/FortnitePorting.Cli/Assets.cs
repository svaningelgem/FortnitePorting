using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using FortnitePorting.CUE4Parse.Extensions;
using Newtonsoft.Json;

namespace FortnitePorting.Cli;

public static class Assets
{
    public const string FIND_DESCRIPTION = "Game file paths that contain the search text, e.g. WID_Shotgun or GameFeatures/TreelightChain";
    public const string SEARCH_DESCRIPTION = "Text the path must contain (case-insensitive)";
    public const string LIMIT_DESCRIPTION = "At most this many paths";
    public const string DUMP_DESCRIPTION = "An asset's exports, or one row of a data table or curve table, as JSON";
    public const string PATH_DESCRIPTION = "The asset's path, as find returns it or as an object path, e.g. /FlipperGameplay/Items/Weapons/CorePistol/WID_Pistol_CorePistol_Athena_SR";
    public const string ROW_DESCRIPTION = "Only this row, for a data table or curve table";
    public const int DefaultLimit = 200;

    public static List<string> Find(GameFiles files, string search, int limit) =>
        files.Provider.Files.Keys
            .Where(path => path.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".umap", StringComparison.OrdinalIgnoreCase))
            .Where(path => path.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(path => path[..path.LastIndexOf('.')])
            .ToList();

    public static async Task<string> DumpAsync(GameFiles files, string path, string? row)
    {
        var exports = await LoadAsync(files, path);
        if (row is null)
            return JsonConvert.SerializeObject(exports, Formatting.Indented);

        // Curve tables hold values that weapon mechanics read, e.g. a gameplay effect's magnitude.
        var rows = exports.OfType<UDataTable>().FirstOrDefault()?.RowMap
                   ?? exports.OfType<UCurveTable>().FirstOrDefault()?.RowMap
                   ?? throw new ArgumentException($"{path} is not a data table or curve table");
        var match = rows.FirstOrDefault(pair => pair.Key.Text.Equals(row, StringComparison.OrdinalIgnoreCase));
        if (match.Value is null)
            throw new ArgumentException($"{path} has no row {row}");

        return JsonConvert.SerializeObject(match.Value, Formatting.Indented);
    }

    // Every export of the package at path, as find prints it or as an object path.
    internal static async Task<List<UObject>> LoadAsync(GameFiles files, string path)
    {
        path = path.Trim();
        try
        {
            return (await files.Provider.LoadAllObjectsAsync(PackagePath(path))).ToList();
        }
        catch (KeyNotFoundException)
        {
            throw new ArgumentException($"No game file {path}: see find");
        }
    }

    // object paths end in .ObjectName, package paths don't
    private static string PackagePath(string path)
    {
        var dot = path.IndexOf('.', path.LastIndexOf('/') + 1);
        return dot < 0 ? path : path[..dot];
    }
}
