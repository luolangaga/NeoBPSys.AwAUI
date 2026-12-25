using System.Text.Json;
using System.Text.Json.Nodes;

namespace neo_bpsys_wpf.Services;
/// <summary>Metadata-only updates for the migrated product; never executes or downloads installer files.</summary>
public sealed class MigrationUpdateService(Func<HttpClient> clientFactory,string configPath)
{
    public const string ProductId="NeoBPSys.AwAUI";
    public sealed record Result(string Status,string? Current=null,string? Latest=null,Uri? Notes=null);
    public async Task<Result> CheckAsync(CancellationToken cancellationToken=default)
    {
        try
        {
            if(!File.Exists(configPath))return new("unpublished");
            if(new FileInfo(configPath).Length>32768)return new("invalid");
            var config=JsonNode.Parse(await File.ReadAllTextAsync(configPath,cancellationToken))?.AsObject();
            if(config?["schemaVersion"]?.GetValue<int>()!=1||config["product"]?.GetValue<string>()!=ProductId||
                !Version.TryParse(config["currentVersion"]?.GetValue<string>(),out var current)||!SafeHttps(config["manifestUrl"]?.GetValue<string>(),out var manifestUri))
                return new("invalid");
            using var client=clientFactory();
            using var response=await client.GetAsync(manifestUri,HttpCompletionOption.ResponseHeadersRead,cancellationToken);
            response.EnsureSuccessStatusCode();
            if(response.RequestMessage?.RequestUri is {} requested&&requested!=manifestUri)return new("invalid");
            if(response.Content.Headers.ContentLength>65536)return new("invalid");
            await using var input=await response.Content.ReadAsStreamAsync(cancellationToken);
            using var output=new MemoryStream();var buffer=new byte[4096];
            while(true){int count=await input.ReadAsync(buffer,cancellationToken);if(count==0)break;if(output.Length+count>65536)return new("invalid");output.Write(buffer,0,count);}
            var manifest=JsonNode.Parse(output.ToArray())?.AsObject();
            if(manifest?["schemaVersion"]?.GetValue<int>()!=1||manifest["product"]?.GetValue<string>()!=ProductId||
                !Version.TryParse(manifest["version"]?.GetValue<string>(),out var latest))return new("invalid");
            Uri? notes=null;
            if(SafeHttps(manifest["releaseNotesUrl"]?.GetValue<string>(),out var candidate)&&candidate.Host.Equals(manifestUri.Host,StringComparison.OrdinalIgnoreCase)&&candidate.Port==manifestUri.Port)notes=candidate;
            return new(latest>current?"available":"current",current.ToString(),latest.ToString(),notes);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or FormatException){return new("unavailable");}
    }
    static bool SafeHttps(string? value,out Uri uri)
    {
        uri=null!;
        return value!=null&&Uri.TryCreate(value,UriKind.Absolute,out uri!)&&uri.Scheme=="https"&&string.IsNullOrEmpty(uri.UserInfo)&&!uri.IsLoopback&&!uri.IsFile;
    }
}
