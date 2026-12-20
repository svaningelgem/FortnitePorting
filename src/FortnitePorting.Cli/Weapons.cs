using System.Collections.Concurrent;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse_Conversion.Options;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Exporting;

namespace FortnitePorting.Cli;

public static class Weapons
{
    public const string SEARCH_DESCRIPTION = "Only the weapons whose id or name contains this";
    public const string LIST_DESCRIPTION = "Each weapon's path, name and stats row (DataTable:Row), for dump";
    public const string EXPORT_DESCRIPTION = "Export weapons: their meshes with their materials, and their icons in an AssetsFolder export";
    public const string PATH_DESCRIPTION = "The weapon's path, as list weapons prints it, e.g. /TurtlePecanWeaponGameplay/Gameplay/FastAR/WID_TurtlePecan_FastAR_SR";
    public const string PATHS_DESCRIPTION = "One or more weapon paths, as list weapons prints them, e.g. /TurtlePecanWeaponGameplay/Gameplay/FastAR/WID_TurtlePecan_FastAR_SR";

    private static readonly RegistryFilter Filter = new(
        ClassNames: ["FortWeaponRangedItemDefinition", "FortWeaponMeleeItemDefinition", "FortWeaponMeleeDualWieldItemDefinition",
            "FortCreativeWeaponRangedItemDefinition", "FortCreativeWeaponMeleeItemDefinition", "AthenaGadgetItemDefinition"],
        AllowNames: [],
        HideNames: [],
        DisallowedNames: ["_Harvest", "Weapon_Pickaxe_", "Weapons_Pickaxe_", "Dev_WID"],
        LoadHiddenAssets: true);

    public static async Task<List<string>> ListAsync(GameFiles files, string? search, CancellationToken cancellationToken)
    {
        var weapons = new ConcurrentBag<(UObject Asset, string Name)>();
        await Parallel.ForEachAsync(Filter.Apply(files.AssetRegistry),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2), CancellationToken = cancellationToken },
            async (entry, _) =>
            {
                if (await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath) is { } asset)
                    weapons.Add((asset, Outfits.DisplayName(asset)));
            });

        return weapons
            .Where(weapon => search is null || weapon.Asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || weapon.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(weapon => weapon.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(weapon => weapon.Asset.Name, StringComparer.OrdinalIgnoreCase)
            .Select(weapon => $"{weapon.Asset.GetPathName()}\t{weapon.Name}\t{StatsRow(weapon.Asset)}")
            .ToList();
    }

    public static async Task<string> ExportAsync(CliSettings settings, GameFiles files, string path, ExportTarget target, EMeshFormat? format, FileInfo? jsonFile, CancellationToken cancellationToken)
    {
        var asset = (await Assets.LoadAsync(files, path)).FirstOrDefault(export => Filter.ClassNames.Contains(export.ExportType))
                    ?? throw new ArgumentException($"{path} holds no weapon: see list weapons");
        return await Export.RunAsync(settings, files, asset, EExportType.Item, [], target, format, jsonFile, cancellationToken);
    }

    private static string StatsRow(UObject weapon) =>
        weapon.TryGetValue(out FStructFallback handle, "WeaponStatHandle")
        && handle.TryGetValue(out FPackageIndex table, "DataTable")
        && handle.TryGetValue(out FName row, "RowName")
            ? $"{table.ResolvedObject?.GetPathName() ?? table.Name}:{row.Text}"
            : "";
}
