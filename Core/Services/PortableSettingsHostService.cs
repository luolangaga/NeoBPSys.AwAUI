using System.ComponentModel;
using System.Text.Json;
using neo_bpsys_wpf.Core.Events;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>Portable settings host. Uses only the new app's isolated config; invalid files are never overwritten automatically.</summary>
public sealed class PortableSettingsHostService : IDisposable
{
    private readonly string _configPath;
    private readonly SemaphoreSlim _gate=new(1,1);
    private Settings _settings=new();
    public PortableSettingsHostService(string? configPath=null)
    {
        _configPath=Path.GetFullPath(configPath ?? AppConstants.ConfigFilePath);
        _settings.PropertyChanged+=OnSettingsPropertyChanged;
    }
    public Settings Settings
    {
        get=>_settings;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if(ReferenceEquals(_settings,value)) return;
            var oldCulture=_settings.CultureInfo;
            _settings.PropertyChanged-=OnSettingsPropertyChanged;
            _settings=value;
            _settings.PropertyChanged+=OnSettingsPropertyChanged;
            SettingsChanged?.Invoke(this,value);
            if(!Equals(oldCulture,value.CultureInfo)) LanguageSettingChanged?.Invoke(this,new(value.CultureInfo));
        }
    }
    public event EventHandler<Settings>? SettingsChanged;
    public event EventHandler<LanguageChangedEventArgs>? LanguageSettingChanged;
    private void OnSettingsPropertyChanged(object? sender,PropertyChangedEventArgs args)
    {
        if(string.IsNullOrEmpty(args.PropertyName) || args.PropertyName==nameof(Settings.CultureInfo))
            LanguageSettingChanged?.Invoke(this,new(Settings.CultureInfo));
    }
    public async Task SaveConfigAsync(CancellationToken token=default)
    {
        await _gate.WaitAsync(token);
        string? temporary=null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
            var json=GameJson.WriteSettings(Settings);
            var appDataPath=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData).Replace(((char)92).ToString(),new string((char)92,2));
            if(!string.IsNullOrEmpty(appDataPath)) json=json.Replace(appDataPath,"%APPDATA%",StringComparison.OrdinalIgnoreCase);
            temporary=_configPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            await File.WriteAllTextAsync(temporary,json,token);
            File.Move(temporary,_configPath,true);
        }
        finally
        {
            if(temporary is not null && File.Exists(temporary)) File.Delete(temporary);
            _gate.Release();
        }
    }
    public async Task LoadConfig(CancellationToken token=default)
    {
        if(!File.Exists(_configPath)) { await ResetConfigAsync(token); return; }
        var json=await File.ReadAllTextAsync(_configPath,token);
        var version=SettingsConfigVersionHelper.InspectJson(json);
        if(version.IsLegacy)
            throw new InvalidDataException("Legacy configuration requires explicit migration. Original file has not been modified.");
        if(version.Version!=SettingsConfigVersionHelper.CurrentSettingsVersion)
            throw new InvalidDataException("Unsupported settings version. Original file has not been modified.");
        var settings=GameJson.ReadSettings(json);
        bool mirrorMissing=settings.ReleaseAssetGhProxyMirror is null;
        settings.ReleaseAssetGhProxyMirror ??=settings.GhProxyMirror;
        if(settings.GameStateSaveDirectory?.StartsWith("%APPDATA%",StringComparison.OrdinalIgnoreCase)==true) settings.GameStateSaveDirectory=Environment.ExpandEnvironmentVariables(settings.GameStateSaveDirectory);
        Settings=settings;
        if(mirrorMissing) await SaveConfigAsync(token);
    }
    public async Task ResetConfigAsync(CancellationToken token=default)
    {
        Settings=new Settings();
        Settings.ReleaseAssetGhProxyMirror=Settings.GhProxyMirror;
        await SaveConfigAsync(token);
    }
    public void Dispose()
    {
        _settings.PropertyChanged-=OnSettingsPropertyChanged;
        _gate.Dispose();
    }
}