using SunCode.Desktop.Infrastructure;

namespace SunCode.Desktop.Models;

internal static class ChangePath
{
    // Always include the parent. Keep extending matching suffixes toward the project root.
    internal static string Display(string path, IEnumerable<string> paths)
    {
        var slash = path.LastIndexOf('/');
        while (slash > 0 && (slash = path.LastIndexOf('/', slash - 1)) >= 0)
        {
            var suffix = path[slash..];
            var label = suffix[1..];
            if (!paths.Any(other => other != path &&
                (other == label || other.EndsWith(suffix, StringComparison.Ordinal)))) return label;
        }
        return path;
    }

    internal static string FileCount(int count) => count == 1
        ? LocalizationService.GetString("LocDiffFileCountOne", "1 file")
        : string.Format(LocalizationService.GetString("LocDiffFileCount", "{0} files"), count);
}
