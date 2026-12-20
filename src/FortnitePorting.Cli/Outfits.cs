using System.Collections.Concurrent;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Objects.Core.i18N;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Models;
using FortnitePorting.Exporting.Styles;

namespace FortnitePorting.Cli;

public static class Outfits
{
    public const string SEARCH_DESCRIPTION = "Only the outfits whose id or name contains this";
    public const string LIST_DESCRIPTION = "Each outfit's id, name and styles (Channel=Style)";
    public const string ID_DESCRIPTION = "The outfit's id, e.g. Character_PlantStand";
    public const string STYLES_DESCRIPTION = "Styles as Channel=Style, e.g. Progressive=Stage2; a channel left out gets its first style, or all of them for AssetsFolder";
    public const string TARGET_DESCRIPTION = Export.TARGET_DESCRIPTION;

    public static async Task<List<string>> ListAsync(GameFiles files, string? search, CancellationToken cancellationToken)
    {
        var outfits = new ConcurrentBag<(UObject Asset, string Name)>();
        await Parallel.ForEachAsync(RegistryFilter.Outfits.Apply(files.AssetRegistry),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2), CancellationToken = cancellationToken },
            async (entry, _) =>
            {
                if (await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath) is { } asset)
                    outfits.Add((asset, DisplayName(asset)));
            });

        return outfits
            .Where(outfit => search is null || outfit.Asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || outfit.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(outfit => outfit.Asset.Name, StringComparer.OrdinalIgnoreCase)
            .Select(outfit =>
            {
                var channels = CosmeticVariants.Channels(outfit.Asset)
                    .Select(channel => $"{channel.Key()}={string.Join("|", channel.Styles.Select(style => $"{style.Key()} ({style.Name})"))}");
                return $"{outfit.Asset.Name}\t{outfit.Name}\t{string.Join("; ", channels)}";
            })
            .ToList();
    }

    public static Dictionary<string, string> ParseStyles(IEnumerable<string?> styleArguments)
    {
        var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var style in styleArguments)
        {
            if (style?.Split('=', 2, StringSplitOptions.TrimEntries) is not [{ Length: > 0 } channel, { Length: > 0 } name])
                throw new ArgumentException($"A style is Channel=Style, not \"{style}\"");

            if (!styles.TryAdd(channel, name))
                throw new ArgumentException($"Style channel {channel} is given twice");
        }

        return styles;
    }

    public static async Task<string> ExportAsync(CliSettings settings, GameFiles files, string id, IReadOnlyDictionary<string, string> chosenStyles, ExportTarget target, FileInfo? jsonFile, CancellationToken cancellationToken)
    {
        var location = (EExportLocation) target;
        var entry = RegistryFilter.Outfits.Apply(files.AssetRegistry).FirstOrDefault(data => data.AssetName.Text.Equals(id, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"No outfit {id}: see list outfits");
        var asset = await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath)
                    ?? throw new InvalidOperationException($"Failed to load {entry.ObjectPath}");
        var styles = Styles.Select(CosmeticVariants.Channels(asset).ToList(), chosenStyles, location.IsFolder);
        return await Export.RunAsync(settings, files, asset, EExportType.Outfit, styles, target, null, jsonFile, cancellationToken);
    }

    internal static string DisplayName(UObject asset) =>
        asset.GetAnyOrDefault<FText?>("DisplayName", "ItemName")?.Text is { Length: > 0 } name ? name : asset.Name;
}
