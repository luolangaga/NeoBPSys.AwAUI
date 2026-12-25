using neo_bpsys_wpf.Core.Models;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>Original timestamped match JSON save/import flow, without WPF dialogs.</summary>
public sealed class PortableMatchArchiveService(PortableSharedDataService shared)
{
    public string? GetReusableSaveDirectory()
    {
        var settings=shared.Settings;
        return settings.IsGameStateSaveDirectoryPromptSuppressed &&
            !string.IsNullOrWhiteSpace(settings.GameStateSaveDirectory) &&
            Directory.Exists(settings.GameStateSaveDirectory)
            ? settings.GameStateSaveDirectory : null;
    }
    public void ConfigureSaveDirectory(string directory,bool suppressPrompt)
    {
        shared.Settings.GameStateSaveDirectory=Path.GetFullPath(directory);
        shared.Settings.IsGameStateSaveDirectoryPromptSuppressed=suppressPrompt;
    }
    public async Task<string> SaveGameInfoAsync(string directory,CancellationToken token=default)
    {
        var game=shared.CurrentGame;
        var json=GameJson.WriteGame(game);
        Directory.CreateDirectory(directory);
        string target=Path.Combine(directory,$"{game.StartTime:yyyy-MM-dd-HH-mm-ss}.json");
        string temporary=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { await File.WriteAllTextAsync(temporary,json,token); File.Move(temporary,target,true); return target; }
        finally { if(File.Exists(temporary)) File.Delete(temporary); }
    }
    public Task ImportGameInfoAsync(string filePath)=>shared.ImportGameAsync(filePath);
    public IReadOnlyList<string> EnumerateGameFiles(string directory)=> Directory.Exists(directory)
        ?Directory.EnumerateFiles(directory,"*.json",SearchOption.TopDirectoryOnly).OrderByDescending(Path.GetFileName,StringComparer.Ordinal).ToArray()
        : [];
}