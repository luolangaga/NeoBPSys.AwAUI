using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Models.RemoteAnnouncements;
namespace neo_bpsys_wpf.Services;
[JsonSourceGenerationOptions(PropertyNamingPolicy=JsonKnownNamingPolicy.CamelCase,PropertyNameCaseInsensitive=true,WriteIndented=true,UseStringEnumConverter=true)]
[JsonSerializable(typeof(RemoteAnnouncementManifest))]
[JsonSerializable(typeof(RemoteAnnouncement))]
[JsonSerializable(typeof(RemoteAnnouncementState))]
public partial class AnnouncementJson:JsonSerializerContext {}
public sealed class AnnouncementLog(Action<string>? log=null)
{
    public void LogWarning(string text,params object?[] args)=>log?.Invoke(text);
    public void LogWarning(Exception ex,string text,params object?[] args)=>log?.Invoke(text);
    public void LogInformation(string text,params object?[] args)=>log?.Invoke(text);
}
