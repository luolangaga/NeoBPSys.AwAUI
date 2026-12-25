using neo_bpsys_wpf.Core.Enums;

namespace neo_bpsys_wpf.Core.Helpers;

/// <summary>Resolve original Resources categories without any WPF objects or image decoding.</summary>
public static class ImageHelper
{
    /// <summary>Optional installed asset directory. Set before creating match models.</summary>
    public static string ResourceRoot { get; set; } = AppConstants.ResourcesPath;

    /// <summary>Allow explicit remote logos/player photos from an imported team file. Default off.</summary>
    public static bool AllowRemoteImages { get; set; }

    /// <summary>Host scheduling adapter for model changes caused by remote image completion.</summary>
    public static Action<Action>? DispatchToUi { get; set; }

    private static readonly HashSet<string> ExtraRoots = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Permit a directory explicitly selected by the user, not inferred from an imported JSON.</summary>
    public static void AddTrustedImageRoot(string path)
    {
        var full = Path.GetFullPath(path);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException(full);
        lock(ExtraRoots) ExtraRoots.Add(full);
    }

    public static AssetImage? GetUiImageSource(string key) => GetImageSourceFromName(ImageSourceKey.bpui, key);

    public static AssetImage? GetImageSourceFromFileName(ImageSourceKey key, string? fileName) =>
        GetImageSourceFromFileName(key.ToString(), fileName);

    public static AssetImage? GetImageSourceFromFileName(string key, string? fileName) =>
        fileName is not null && TryResolveResourcePath(key, fileName, out var file) && File.Exists(file)
            ? new AssetImage(file) : null;

    public static AssetImage? GetImageSourceFromName(ImageSourceKey key, string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : GetImageSourceFromFileName(key, name + ".png");

    public static AssetImage? GetTalentImageSource(Camp camp, string? name, bool isBlackVerEnable) =>
        string.IsNullOrWhiteSpace(name) ? null :
            GetImageSourceFromFileName(Path.Combine(nameof(ImageSourceKey.talent), camp.ToString().ToLowerInvariant(), isBlackVerEnable ? "black" : "white"), name + ".png");

    public static AssetImage? GetTraitImageSource(TraitType? trait, bool isBlackTalentAndTraitEnable) =>
        trait is null ? null : GetImageSourceFromFileName(
            Path.Combine(nameof(ImageSourceKey.trait), isBlackTalentAndTraitEnable ? "black" : "white"), trait + ".png");

    public static bool TryResolveResourcePath(string relativeRoot, string relativeFile, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(relativeRoot) || string.IsNullOrWhiteSpace(relativeFile))
            return false;
        static string Normalize(string value) => value.Replace('\\', Path.DirectorySeparatorChar).Replace('/',Path.DirectorySeparatorChar);
        var root = Normalize(relativeRoot);
        var file = Normalize(relativeFile);
        if(Path.IsPathRooted(root) || Path.IsPathRooted(file) || root.Contains(':') || file.Contains(':') ||
           root.Split(Path.DirectorySeparatorChar).Any(s => s is ".." or ".") ||
           file.Split(Path.DirectorySeparatorChar).Any(s => s is ".." or "."))
            return false;
        try
        {
            var candidate = Path.GetFullPath(Path.Combine(ResourceRoot, root, file));
            if (!UnderRoot(candidate,ResourceRoot)) return false;
            fullPath = candidate;
            return true;
        }
        catch (Exception) { return false; }
    }

    public static bool TryLoadTrustedLocalImage(string? source, out AssetImage? image)
    {
        image = null;
        if (string.IsNullOrWhiteSpace(source)) return false;
        try
        {
            string? localPath = null;
            if (Path.IsPathFullyQualified(source)) localPath = source;
            else if(Uri.TryCreate(source,UriKind.Absolute,out var uri) && uri.IsFile && !uri.IsUnc)
                localPath = uri.LocalPath;
            if (localPath is null || localPath.StartsWith("\\\\",StringComparison.Ordinal)) return false;
            var full = Path.GetFullPath(localPath);
            string[] extra;
            lock(ExtraRoots) extra = ExtraRoots.ToArray();
            var roots = new[] { ResourceRoot, AppConstants.AppDataPath, AppConstants.AppOutputPath, AppContext.BaseDirectory };
            if (!roots.Concat(extra).Any(root=>UnderRoot(full,root)) || !File.Exists(full)) return false;
            if (new FileInfo(full).Length > 20L*1024*1024) return false;
            image = new AssetImage(full);
            return true;
        }
        catch (Exception) { return false; }
    }

    public static AssetImage? GetImageFromUriStr(string? uriStr) =>
        TryLoadTrustedLocalImage(uriStr,out var image) ? image : null;

    public static AssetImage? GetUiImageFromSetting(string? uriStr,string defaultKey) =>
        string.IsNullOrEmpty(uriStr) ? GetUiImageSource(defaultKey) : GetImageFromUriStr(uriStr);

    private static bool UnderRoot(string candidate,string root)
    {
        try
        {
            var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!candidate.StartsWith(fullRoot + Path.DirectorySeparatorChar,comparison)) return false;
            // Refuse links that could escape a trusted root.
            var current = candidate;
            while (!string.Equals(current,fullRoot,comparison))
            {
                if ((File.Exists(current)||Directory.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                current = Path.GetDirectoryName(current) ?? string.Empty;
                if(current.Length == 0) return false;
            }
            return true;
        }
        catch (Exception) { return false; }
    }
}
