using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NeoBPSys.WebStream;

/// <summary>Portable snapshot adapter for original v3 layouts and local resources.</summary>
public static class WebSnapshotBuilder
{
    public sealed record Window(string Type,string DisplayName,JsonObject? Layout,JsonObject? Behavior=null);
    public static JsonObject Build(IEnumerable<Window> windows,string packageId,long generation,Func<string,string?> resolveResource,string approvedResourceDirectory,string culture="zh-CN",IEnumerable<string>? additionalRoots=null)
    {
        if(generation<=0 || string.IsNullOrWhiteSpace(packageId))throw new ArgumentException("Invalid layout generation/package.");
        var roots=new[]{approvedResourceDirectory}.Concat(additionalRoots??Array.Empty<string>()).Select(x=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(x))+Path.DirectorySeparatorChar).ToArray();
        var output=new JsonArray();var assets=new JsonObject();long totalBytes=0;var staticTexts=new JsonObject();
        foreach(var item in windows)
        {
            var resources=new JsonObject();
            var references=FindReferences(item.Layout).Concat(FindReferences(item.Behavior)).Append("Resources/pickingBorder.png").Append("Resources/surIcon.png").Append("Resources/hunIcon.png").Append("Resources/surIcon_black.png").Append("Resources/hunIcon_black.png").Distinct(StringComparer.Ordinal);
            var diagnostics=new JsonArray();
            foreach(var reference in references){
                if(reference.StartsWith("http",StringComparison.OrdinalIgnoreCase)){diagnostics.Add((JsonNode?)("RemoteAssetUnavailable:"+reference));continue;}
                var path=resolveResource(reference);
                if(string.IsNullOrEmpty(path))continue;
                path=Path.GetFullPath(path);
                if(!roots.Any(root=>path.StartsWith(root,StringComparison.OrdinalIgnoreCase))||!File.Exists(path))continue;
                var parent=new FileInfo(path).Directory;
                bool link=(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
                while(parent is not null){if((parent.Attributes&FileAttributes.ReparsePoint)!=0){link=true;break;}parent=parent.Parent;}
                if(link)continue;
                string? mime=Path.GetExtension(path).ToLowerInvariant() switch{".png"=>"image/png",".jpg" or ".jpeg"=>"image/jpeg",".webp"=>"image/webp",".gif"=>"image/gif",".bmp"=>"image/bmp",".ttf"=>"font/ttf",".otf"=>"font/otf",".woff2"=>"font/woff2",_=>null};
                if(mime is null)continue;
                var file=new FileInfo(path);
                if(file.Length>16*1024*1024||totalBytes+file.Length>40*1024*1024){diagnostics.Add((JsonNode?)("ResourceLimit:"+reference));continue;}
                var data=File.ReadAllBytes(path);var token=Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()[..48];
                if(!assets.ContainsKey(token)){assets[token]=new JsonObject{["ContentType"]=mime,["Data"]=Convert.ToBase64String(data)};totalBytes+=data.Length;}
                resources[reference]="/bpui-assets/"+token;
            }
            staticTexts["window:"+item.Type]=item.DisplayName;
            foreach(var pair in item.Layout is null?Enumerable.Empty<KeyValuePair<string,string>>():FindControlText(item.Type,item.Layout)) staticTexts[pair.Key]=pair.Value;
            output.Add((JsonNode)new JsonObject{["FullWindowType"]=item.Type,["DisplayName"]=item.DisplayName,["Layout"]=item.Layout?.DeepClone(),
                ["BehaviorDocument"]=item.Behavior?.DeepClone(),["Resources"]=resources,["Diagnostics"]=diagnostics,
                ["DefaultPickingBorderResourceUrl"]=resources["Resources/pickingBorder.png"]?.DeepClone()});
        }
        return new JsonObject{["ProtocolVersion"]=8,["SchemaVersion"]=1,["Generation"]=generation,["ActivePackageId"]=packageId,
            ["Windows"]=output,["Assets"]=assets,["Localization"]=new JsonObject{["SchemaVersion"]=1,["Revision"]=generation,["Culture"]=culture,
            ["StaticTexts"]=staticTexts,["MapV2Texts"]=new JsonObject()}};
    }
    private static IEnumerable<KeyValuePair<string,string>> FindControlText(string window,JsonObject layout){
        if(layout["ControlLayout"]?["Controls"] is JsonObject controls)
            foreach(var c in controls)
                if(c.Value is JsonObject o && o["Text"] is JsonValue val && val.TryGetValue<string>(out var text))
                    yield return new KeyValuePair<string,string>("control:"+window+":"+c.Key,text??"");
    }
    private static IEnumerable<string> FindReferences(JsonNode? node)
    {
        if(node is JsonObject obj){foreach(var pair in obj){
            if(pair.Key is "BackgroundImage" or "ImagePath" or "LockImagePath" or "PickingBorderImagePath" or "FontFamily" or "CampNameFontFamily" or "MapNameFontFamily" or "TeamNameFontFamily" or "BanLockImagePath" &&
                pair.Value is JsonValue val && val.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s))yield return s;
            else foreach(var nested in FindReferences(pair.Value))yield return nested;
        }}else if(node is JsonArray array){foreach(var item in array)foreach(var nested in FindReferences(item))yield return nested;}
    }
    public static JsonObject Runtime(long generation,long sequence,long localizationRevision,IEnumerable<KeyValuePair<string,JsonNode?>> values)
    {
        var result=new JsonObject();
        foreach(var (key,value) in values){
            string kind = value switch{null=>"null",JsonValue v when v.TryGetValue<string>(out _)=>"string",JsonValue v when v.TryGetValue<bool>(out _)=>"boolean",JsonValue=>"number",_=>"null"};
            result[key]=new JsonObject{["Kind"]=kind,["State"]=kind=="null"?"null":"resolved",["Value"]=kind=="null"?null:value?.DeepClone()};
        }
        return new JsonObject{["SchemaVersion"]=2,["Generation"]=generation,["Sequence"]=sequence,["LocalizationRevision"]=localizationRevision,["Values"]=result};
    }
}

/// <summary>NativeAOT-friendly local process client, no reflection or dynamic plugin load.</summary>
public sealed class WebStreamClient : IAsyncDisposable
{
    private readonly SemaphoreSlim _write=new(1);
    private NamedPipeServerStream? _pipe;
    private StreamWriter? _output;
    private StreamReader? _input;
    private Process? _process;
    private CancellationTokenSource? _cancel;
    private long _sequence;
    private Task? _readTask;
    public event Action<JsonObject>? MessageReceived;
    public bool IsRunning=>_process is {HasExited:false} && _pipe?.IsConnected==true;
    public Uri? BrowserAddress {get;private set;}
    public async Task StartAsync(string knownHostExecutable,int port=19527,CancellationToken ct=default)
    {
        if(_process is not null)throw new InvalidOperationException("Already started.");
        var full=Path.GetFullPath(knownHostExecutable);
        var expectedName=OperatingSystem.IsWindows()?"NeoBPSys.WebStream.exe":"NeoBPSys.WebStream";
        if(!File.Exists(full)||!string.Equals(Path.GetFileName(full),expectedName,StringComparison.Ordinal))throw new FileNotFoundException("Known WebRenderer executable not found.",full);
        var pipeName="NeoBPSys-Web-"+Guid.NewGuid().ToString("N");
        _pipe=new NamedPipeServerStream(pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        _cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);_cancel.CancelAfter(TimeSpan.FromSeconds(15));
        var config=new ProcessStartInfo(full){WorkingDirectory=Path.GetDirectoryName(full)!,UseShellExecute=false,CreateNoWindow=true};
        using var current=Process.GetCurrentProcess();
        foreach(var arg in new[]{"--pipe",pipeName,"--parent-pid",current.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--parent-start-ticks",current.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),"--address","127.0.0.1","--port",port.ToString(System.Globalization.CultureInfo.InvariantCulture)})
            config.ArgumentList.Add(arg);
        try{
            _process=Process.Start(config)??throw new InvalidOperationException("Failed to launch WebRenderer.");
            await _pipe.WaitForConnectionAsync(_cancel.Token);
            _input=new StreamReader(_pipe,new UTF8Encoding(false),false,4096,true);
            _output=new StreamWriter(_pipe,new UTF8Encoding(false),4096,true){AutoFlush=true};
            var line=await _input.ReadLineAsync(_cancel.Token);
            var ready=line is null?null:JsonNode.Parse(line) as JsonObject;
            if(ready?["type"]?.GetValue<string>()!="sidecar.ready")throw new InvalidDataException("Web host did not return ready.");
            BrowserAddress=new Uri($"http://127.0.0.1:{ready["payload"]!["port"]!.GetValue<int>()}/");
            _cancel.CancelAfter(Timeout.InfiniteTimeSpan);
            _readTask=ReadMessagesAsync(_cancel.Token);
            await SendAsync("host.hello",new JsonObject(),ct);
        }catch{await DisposeAsync();throw;}
    }
    private async Task ReadMessagesAsync(CancellationToken ct)
    {
        try{while(_input is not null && !ct.IsCancellationRequested){var line=await _input.ReadLineAsync(ct);if(line is null)break;
            var payload=JsonNode.Parse(line) as JsonObject;if(payload is not null)MessageReceived?.Invoke(payload);
        }}catch(OperationCanceledException){}catch(IOException){}
    }
    public async Task SendAsync(string type,JsonObject payload,CancellationToken ct=default)
    {
        await _write.WaitAsync(ct);try{
            if(_output is null)throw new InvalidOperationException("Web host disconnected.");
            await _output.WriteLineAsync(new JsonObject{["protocolVersion"]=8,["sequence"]=++_sequence,["type"]=type,["payload"]=payload.DeepClone()}.ToJsonString().AsMemory(),ct);
        }finally{_write.Release();}
    }
    public async ValueTask DisposeAsync(){
        if(_output is not null){try{using var notify=new CancellationTokenSource(500);await SendAsync("shutdown",new JsonObject(),notify.Token);}catch{}}
        _cancel?.Cancel();_pipe?.Dispose();
        if(_readTask is not null){try{await _readTask;}catch(IOException){}catch(ObjectDisposedException){}}
        _input?.Dispose();try{_output?.Dispose();}catch(IOException){}catch(ObjectDisposedException){}
        if(_process is not null){
            try{using var exit=new CancellationTokenSource(2000);await _process.WaitForExitAsync(exit.Token);}catch(OperationCanceledException){if(!_process.HasExited)_process.Kill();}
            _process.Dispose();
        }
        _cancel?.Dispose();_process=null;_input=null;_output=null;_pipe=null;BrowserAddress=null;
    }
}

