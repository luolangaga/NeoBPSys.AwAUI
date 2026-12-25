using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>The converter receives copies only; its output must stay under the isolated destination.</summary>
public sealed record LegacyV2MigrationInput(string PackageId, string CopiedConfigPath,
    string CopiedSourceDirectory, string FrontedOutputDirectory);
public sealed record LegacyV2MigrationManifest(int SchemaVersion, string SourceConfigSha256,
    Dictionary<string,string> LegacyLayoutSha256, string PackageId, string ConfigSha256,
    bool FrontedConverted, string? FrontedManifestRelativePath);
public sealed record LegacyV2MigrationResult(bool Success, string PackageId, string OutputDirectory,
    string ConfigPath, string OriginalConfigBackupPath, string ManifestPath,
    bool FrontedConverted, bool ReusedExistingPackage);

[JsonSourceGenerationOptions(WriteIndented=true,PropertyNameCaseInsensitive=true)]
[JsonSerializable(typeof(LegacyV2MigrationManifest))]
internal partial class LegacyV2MigrationJsonContext : JsonSerializerContext { }

/// <summary>Explicit, non-destructive counterpart of upstream LegacyV2StartupMigrationService.</summary>
public sealed class PortableLegacyV2MigrationService
{
    private const int SchemaVersion=2;
    private const long MaxFileBytes=16*1024*1024;
    private static readonly string[] LegacyFrontendKeys=
        ["BpWindowSettings","CutSceneWindowSettings","ScoreWindowSettings","GameDataWindowSettings","WidgetsWindowSettings"];
    public static bool IsLegacyV2Config(string json)
    {
        var info=SettingsConfigVersionHelper.InspectJson(json);
        return info.IsLegacy || info.Version==2;
    }

    /// <summary>Only reads configPath and the explicitly selected layout paths. Never installs/activates a package.</summary>
    public async Task<LegacyV2MigrationResult> MigrateAsync(string configPath,IEnumerable<string>? selectedLayoutPaths=null,
        string? outputRoot=null,Func<LegacyV2MigrationInput,CancellationToken,Task<string?>>? convertFrontend=null,
        CancellationToken cancellationToken=default,IEnumerable<string>? selectedResourcePaths=null)
    {
        configPath=Path.GetFullPath(configPath);
        outputRoot=Path.GetFullPath(outputRoot??Path.Combine(AppConstants.AppDataPath,"Migrations"));
        EnsureNoReparsePoint(configPath);
        EnsureNoReparsePoint(outputRoot);
        var sources=new List<(string Name,string Path,byte[] Bytes)>();
        var original=await ReadBoundedAsync(configPath,cancellationToken);
        var json=DecodeJson(original);
        if(!IsLegacyV2Config(json)) throw new InvalidDataException("Selected source is not a legacy v2 config.");
        var configDirectory=Path.GetDirectoryName(configPath)!;
        if(IsWithin(outputRoot,configDirectory) || IsWithin(configDirectory,outputRoot))
            throw new InvalidOperationException("Migration output must be separate from the selected source directory.");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var selected in selectedLayoutPaths??[])
        {
            var path=Path.GetFullPath(selected);
            if(IsWithin(path,outputRoot)) throw new InvalidOperationException("A legacy source cannot be inside the output directory.");
            EnsureNoReparsePoint(path);
            var name=Path.GetFileName(path);
            if(!name.EndsWith(".json",StringComparison.OrdinalIgnoreCase) ||
                !name.Contains("Config-",StringComparison.OrdinalIgnoreCase) || !names.Add(name))
                throw new InvalidDataException("Duplicate or unsupported legacy layout filename.");
            var bytes=await ReadBoundedAsync(path,cancellationToken);
            using(var doc=JsonDocument.Parse(DecodeJson(bytes)))
                if(doc.RootElement.ValueKind!=JsonValueKind.Object) throw new InvalidDataException("Legacy layout root must be an object.");
            sources.Add((name,path,bytes));
        }
        foreach(var selected in selectedResourcePaths??[])
        {
            var path=Path.GetFullPath(selected);
            EnsureNoReparsePoint(path);
            if(IsWithin(path,outputRoot)) throw new InvalidOperationException("A legacy resource cannot be inside migration output.");
            var extension=Path.GetExtension(path).ToLowerInvariant();
            if(extension is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".ico" or ".tif" or ".tiff" or ".svg"))
                throw new InvalidDataException("Unsupported selected resource extension.");
            var name="resources/"+Path.GetFileName(path);
            if(!names.Add(name)) throw new InvalidDataException("Duplicate resource filename.");
            sources.Add((name,path,await ReadBoundedAsync(path,cancellationToken)));
        }
        // Original upstream hash scheme: original config JSON, sorted layout SHA256, migration schema.
        var hashes=sources.OrderBy(s=>s.Name,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(s=>s.Name,s=>Hash(s.Bytes),StringComparer.OrdinalIgnoreCase);
        var builder=new StringBuilder(json);
        foreach(var item in hashes) builder.Append('\n').Append(item.Key).Append('=').Append(item.Value);
        builder.Append('\n').Append(SchemaVersion);
        var packageId="converted-v2-"+Hash(Encoding.UTF8.GetBytes(builder.ToString()))[..16].ToLowerInvariant();
        var finalRoot=Path.Combine(outputRoot,packageId);
        EnsureNoReparsePoint(finalRoot);
        var settings=GameJson.ReadSettings(json);
        settings.Version=SettingsConfigVersionHelper.CurrentSettingsVersion;
        settings.ReleaseAssetGhProxyMirror??=settings.GhProxyMirror;
        var migrated=Encoding.UTF8.GetBytes(GameJson.WriteSettings(settings));
        using(var doc=JsonDocument.Parse(migrated))
            foreach(var key in LegacyFrontendKeys)
                if(doc.RootElement.TryGetProperty(key,out _)) throw new InvalidDataException("Legacy frontend key leaked into v3 settings.");
        var migratedHash=Hash(migrated);
        // Reuse only a fully validated output, never overwrite an existing or tampered package.
        if(Directory.Exists(finalRoot))
        {
            var existing=ReadExisting(finalRoot,packageId,Hash(original),hashes,migratedHash);
            if(existing.FrontedConverted || convertFrontend is null) return MakeResult(finalRoot,existing,true);
            throw new InvalidOperationException("An unconverted migration already exists. Supply another isolated output directory for frontend conversion.");
        }
        Directory.CreateDirectory(outputRoot);
        var stage=Path.Combine(outputRoot,".stage-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var backup=Path.Combine(stage,"legacy-input");
            Directory.CreateDirectory(backup);
            var copiedConfig=Path.Combine(backup,"Config.json");
            await File.WriteAllBytesAsync(copiedConfig,original,cancellationToken);
            foreach(var file in sources){ var target=Path.Combine(backup,file.Name); Directory.CreateDirectory(Path.GetDirectoryName(target)!); await File.WriteAllBytesAsync(target,file.Bytes,cancellationToken); }
            await File.WriteAllBytesAsync(Path.Combine(stage,"Config.json"),migrated,cancellationToken);
            string? relativeFrontendManifest=null;
            if(convertFrontend is not null)
            {
                var frontendRoot=Path.Combine(stage,"FrontedLayouts"); Directory.CreateDirectory(frontendRoot);
                var frontendManifest=await convertFrontend(new(packageId,copiedConfig,backup,frontendRoot),cancellationToken);
                if(string.IsNullOrWhiteSpace(frontendManifest)) throw new InvalidDataException("Frontend converter did not produce a manifest.");
                frontendManifest=Path.GetFullPath(frontendManifest);
                EnsureNoReparsePoint(frontendManifest);
                if(!IsWithin(frontendManifest,frontendRoot)||!File.Exists(frontendManifest))
                    throw new InvalidDataException("Frontend converter manifest must exist inside its isolated output.");
                relativeFrontendManifest=Path.GetRelativePath(stage,frontendManifest);
            }
            cancellationToken.ThrowIfCancellationRequested();
            var manifest=new LegacyV2MigrationManifest(SchemaVersion,Hash(original),hashes,packageId,
                migratedHash,relativeFrontendManifest is not null,relativeFrontendManifest);
            await File.WriteAllTextAsync(Path.Combine(stage,"migration-state.json"),
                JsonSerializer.Serialize(manifest,LegacyV2MigrationJsonContext.Default.LegacyV2MigrationManifest),
                cancellationToken);
            Directory.Move(stage,finalRoot);
            return MakeResult(finalRoot,manifest,false);
        }
        finally
        {
            // Remove only the freshly-created uniquely named staging directory.
            if(Directory.Exists(stage)&&IsWithin(stage,outputRoot)) Directory.Delete(stage,true);
        }
    }

    private static LegacyV2MigrationResult MakeResult(string root,LegacyV2MigrationManifest manifest,bool reused)=>
        new(true,manifest.PackageId,root,Path.Combine(root,"Config.json"),Path.Combine(root,"legacy-input","Config.json"),
            Path.Combine(root,"migration-state.json"),manifest.FrontedConverted,reused);

    private static LegacyV2MigrationManifest ReadExisting(string root,string id,string sourceHash,
        Dictionary<string,string> hashes,string configHash)
    {
        EnsureNoReparsePoint(root);
        string manifestPath=Path.Combine(root,"migration-state.json"), configPath=Path.Combine(root,"Config.json"),
            originalPath=Path.Combine(root,"legacy-input","Config.json");
        foreach(var file in new[]{manifestPath,configPath,originalPath}) EnsureNoReparsePoint(file);
        var manifest=JsonSerializer.Deserialize(File.ReadAllText(manifestPath),LegacyV2MigrationJsonContext.Default.LegacyV2MigrationManifest);
        if(manifest is null || manifest.SchemaVersion!=SchemaVersion || manifest.PackageId!=id ||
            manifest.SourceConfigSha256!=sourceHash || manifest.ConfigSha256!=configHash ||
            Hash(File.ReadAllBytes(configPath))!=configHash || Hash(File.ReadAllBytes(originalPath))!=sourceHash ||
            manifest.LegacyLayoutSha256.Count!=hashes.Count ||
            !hashes.All(p=>manifest.LegacyLayoutSha256.TryGetValue(p.Key,out var h)&&h==p.Value))
            throw new InvalidDataException("Existing migration output does not match source.");
        foreach(var item in hashes)
        {
            var file=Path.Combine(root,"legacy-input",item.Key); EnsureNoReparsePoint(file);
            if(Hash(File.ReadAllBytes(file))!=item.Value) throw new InvalidDataException("Existing source backup was modified.");
        }
        if(manifest.FrontedConverted)
        {
            if(string.IsNullOrWhiteSpace(manifest.FrontedManifestRelativePath)) throw new InvalidDataException("Missing frontend manifest.");
            var file=Path.GetFullPath(Path.Combine(root,manifest.FrontedManifestRelativePath));
            EnsureNoReparsePoint(file);
            if(!IsWithin(file,Path.Combine(root,"FrontedLayouts"))||!File.Exists(file)) throw new InvalidDataException("Invalid frontend manifest.");
        }
        return manifest;
    }
    private static async Task<byte[]> ReadBoundedAsync(string path,CancellationToken token)
    {
        var info=new FileInfo(path);
        if(!info.Exists) throw new FileNotFoundException("Selected migration input missing.",path);
        if(info.Length>MaxFileBytes) throw new InvalidDataException("Selected migration input too large.");
        var bytes=await File.ReadAllBytesAsync(path,token);
        if(bytes.LongLength>MaxFileBytes) throw new InvalidDataException("Selected migration input too large.");
        return bytes;
    }
    private static string DecodeJson(byte[] bytes)
    {
        using var reader=new StreamReader(new MemoryStream(bytes),new UTF8Encoding(false,true),detectEncodingFromByteOrderMarks:true);
        return reader.ReadToEnd();
    }
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    private static bool IsWithin(string file,string root)
    {
        var relative=Path.GetRelativePath(root,file);
        return relative=="."||(!Path.IsPathRooted(relative)&&relative!=".."&&!relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal));
    }
    private static void EnsureNoReparsePoint(string path)
    {
        for(string? current=Path.GetFullPath(path);current is not null;current=Path.GetDirectoryName(current))
            if((Directory.Exists(current)||File.Exists(current))&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Migration paths cannot contain reparse points.");
    }
}