using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace NeoBPSys.WebStream;

/// <summary>Original Web Renderer protocol v8, with validated in-process snapshot publication.</summary>
public sealed class WebState
{
    public const int ProtocolVersion=8;
    private readonly object _gate=new();
    private JsonObject? _bootstrap, _runtime, _localization, _authority;
    private long _generation, _sequence, _localizationRevision;
    private readonly List<Channel<string>> _clients=[];
    private readonly Dictionary<Channel<string>,HashSet<string>> _catchup=new();
    public event Action<string,string>? TransitionAcknowledged;
    public event Action<int>? ClientCountChanged;
    public int ClientCount { get { lock(_gate)return _clients.Count; } }
    private static string Text(JsonNode? n)=>n?.GetValue<string>()??"";
    private static long Number(JsonNode? n)=> n is JsonValue v ? (v.TryGetValue<long>(out var l)?l:v.TryGetValue<int>(out var i)?i:0) : 0;
    public JsonObject Health(int port,string clientBuildId)
    {
        lock(_gate)return new() {
            ["protocolVersion"]=ProtocolVersion,["status"]=_bootstrap is null?"Bootstrapping":"Ready",
            ["ipcStatus"]="connected",["generation"]=_generation,["localizationRevision"]=_localizationRevision,
            ["errorCode"]=null,["errorMessage"]=null,["hostVersion"]="AwAUI native",["pluginVersion"]="0.1.0.0",
            ["clientBuildId"]=clientBuildId,["activePackageId"]=_bootstrap?["ActivePackageId"]?.DeepClone(),
            ["windowCount"]=(_bootstrap?["Windows"] as JsonArray)?.Count??0,["listenAddress"]="127.0.0.1",["port"]=port
        };
    }
    public void ReplaceBootstrap(JsonObject payload)
    {
        if(Number(payload["ProtocolVersion"])!=ProtocolVersion||Number(payload["SchemaVersion"])!=1)
            throw new InvalidDataException("Unsupported bootstrap protocol/schema.");
        long generation=Number(payload["Generation"]);
        if(generation<=0||string.IsNullOrWhiteSpace(Text(payload["ActivePackageId"]))||payload["Windows"] is not JsonArray windows||
            payload["Assets"] is not JsonObject assets || windows.Count>512||assets.Count>20000)throw new InvalidDataException("Invalid bootstrap.");
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in windows){
            if(item is not JsonObject w || !names.Add(Text(w["FullWindowType"]))||Text(w["FullWindowType"]).Length==0)throw new InvalidDataException("Invalid window.");
            if(w["Layout"] is JsonObject l && (l["WindowSettings"] is not JsonObject||l["CanvasSettings"] is not JsonObject||l["ControlLayout"] is not JsonObject))
                throw new InvalidDataException("Invalid layout structure.");
            if(w["Resources"] is not JsonObject||w["Diagnostics"] is not JsonArray)throw new InvalidDataException("Missing resource/diagnostic mapping.");
        }
        foreach(var asset in assets) {
            if(!IsToken(asset.Key,48)||asset.Value is not JsonObject a||a["Data"] is not JsonValue)
                throw new InvalidDataException("Only inline, host-selected assets are accepted. File paths are not served.");
            string ct=Text(a["ContentType"]);
            if(!IsAssetMime(ct))throw new InvalidDataException("Unsupported resource type.");
            if(Text(a["Data"]).Length>32*1024*1024)throw new InvalidDataException("Oversized resource.");
        }
        lock(_gate){
            if(generation<=_generation)throw new InvalidDataException("Stale generation.");
            _bootstrap=(JsonObject)payload.DeepClone();_generation=generation;_sequence=0;_runtime=null;_authority=null;_catchup.Clear();
            if(payload["Localization"] is JsonObject loc) {
                ValidateLocalization(loc);
                _localization=(JsonObject)loc.DeepClone();_localizationRevision=Number(loc["Revision"]);
            }
            BroadcastLocked("bootstrap.replace",_bootstrap);
        }
    }
    private static void ValidateLocalization(JsonObject loc)
    {
        if(Number(loc["SchemaVersion"])!=1||Number(loc["Revision"])<=0||Text(loc["Culture"]).Length==0||loc["StaticTexts"] is not JsonObject||loc["MapV2Texts"] is not JsonObject)
            throw new InvalidDataException("Invalid localization.");
    }
    public void ReplaceLocalization(JsonObject payload)
    {
        ValidateLocalization(payload);
        lock(_gate){
            if(Number(payload["Revision"])<=_localizationRevision)throw new InvalidDataException("Stale localization.");
            _localization=(JsonObject)payload.DeepClone();_localizationRevision=Number(payload["Revision"]);
            if(_bootstrap is not null)_bootstrap["Localization"]=_localization.DeepClone();
            BroadcastLocked("localization.replace",payload);
        }
    }
    public void PublishRuntime(JsonObject payload,bool patch=false)
    {
        if(Number(payload["SchemaVersion"])!=2 || payload["Values"] is not JsonObject values) throw new InvalidDataException("Invalid runtime schema.");
        lock(_gate){
            if(_bootstrap is null||Number(payload["Generation"])!=_generation||Number(payload["Sequence"])<=_sequence)
                throw new InvalidDataException("Stale/mismatched runtime generation.");
            if(Number(payload["LocalizationRevision"])!=_localizationRevision)throw new InvalidDataException("Runtime/localization mismatch.");
            if(!patch) _runtime=(JsonObject)payload.DeepClone();
            else {
                if(_runtime is null)throw new InvalidDataException("Patch requires a full runtime snapshot.");
                foreach(var pair in values)((JsonObject)_runtime["Values"]!)[pair.Key]=pair.Value?.DeepClone();
                _runtime["Sequence"]=payload["Sequence"]?.DeepClone();
            }
            _sequence=Number(payload["Sequence"]);
            BroadcastRuntimeLocked(patch?"bindingPatch":"snapshot",payload);
        }
    }
    /// <summary>Authoritative reconnect state, independent of in-flight retained presentation.</summary>
    public void ReplaceAuthority(JsonObject payload)
    {
        if(Number(payload["SchemaVersion"])!=2||payload["Values"] is not JsonObject)throw new InvalidDataException("Invalid authoritative runtime.");
        lock(_gate){
            if(_bootstrap is null||Number(payload["Generation"])!=_generation||Number(payload["LocalizationRevision"])!=_localizationRevision)
                throw new InvalidDataException("Authoritative runtime generation mismatch.");
            _authority=(JsonObject)payload.DeepClone();
        }
    }
    void BroadcastRuntimeLocked(string type,JsonObject payload)
    {
        var regular=BuildMessage(type,payload);
        for(int index=_clients.Count-1;index>=0;index--)
        {
            var client=_clients[index];string message=regular;
            if(_catchup.TryGetValue(client,out var pending)&&pending.Count>0&&payload["Values"] is JsonObject values&&_authority?["Values"] is JsonObject authoritative)
            {
                var filtered=(JsonObject)payload.DeepClone();var output=(JsonObject)filtered["Values"]!;
                foreach(var path in pending.ToArray())
                {
                    if(!values.TryGetPropertyValue(path,out var current))continue;
                    if(JsonNode.DeepEquals(current,authoritative[path])){pending.Remove(path);continue;}
                    if(type=="snapshot")output[path]=authoritative[path]?.DeepClone();
                    else output.Remove(path);
                }
                message=BuildMessage(type,filtered);
                if(pending.Count==0)_catchup.Remove(client);
            }
            if(!client.Writer.TryWrite(message)){client.Writer.TryComplete();_clients.RemoveAt(index);_catchup.Remove(client);ClientCountChanged?.Invoke(_clients.Count);}
        }
    }
    public void BroadcastEvent(string type,JsonObject payload)
    {
        if(type is not ("behavior.event" or "behavior.stopAllLoops" or "transition.prepare" or "transition.committed" or "transition.cancel"))throw new InvalidDataException("Unsupported event.");
        lock(_gate)BroadcastLocked(type,payload);
    }
    static string BuildMessage(string type,JsonNode? payload)=>new JsonObject{["type"]=type,["payload"]=payload?.DeepClone()}.ToJsonString();
    private void BroadcastLocked(string type,JsonNode payload)
    {
        var message=BuildMessage(type,payload);
        // Disconnect lagging clients rather than silently dropping ordered state.
        for(int i=_clients.Count-1;i>=0;i--){if(type.StartsWith("transition.",StringComparison.Ordinal)&&_catchup.ContainsKey(_clients[i]))continue;if(!_clients[i].Writer.TryWrite(message)){_clients[i].Writer.TryComplete();_catchup.Remove(_clients[i]);_clients.RemoveAt(i);ClientCountChanged?.Invoke(_clients.Count);}}
    }
    public Channel<string> Attach(int port,string clientBuildId)
    {
        lock(_gate) {
            var c=Channel.CreateBounded<string>(new BoundedChannelOptions(64){SingleReader=true,SingleWriter=false,FullMode=BoundedChannelFullMode.Wait});
            c.Writer.TryWrite(BuildMessage("serverStatus",Health(port,clientBuildId)));
            if(_bootstrap is not null)c.Writer.TryWrite(BuildMessage("bootstrap.replace",_bootstrap));
            if(_localization is not null)c.Writer.TryWrite(BuildMessage("localization.replace",_localization));
            if(_runtime is not null)
            {
                var snapshot=_authority is null?(JsonObject)_runtime.DeepClone():(JsonObject)_authority.DeepClone();
                snapshot["Sequence"]=_sequence;
                if(_authority?["Values"] is JsonObject authoritative&&_runtime["Values"] is JsonObject live)
                {
                    var pending=authoritative.Where(pair=>!JsonNode.DeepEquals(pair.Value,live[pair.Key])).Select(pair=>pair.Key).ToHashSet(StringComparer.Ordinal);
                    if(pending.Count>0)_catchup[c]=pending;
                }
                c.Writer.TryWrite(BuildMessage("snapshot",snapshot));
            }
            _clients.Add(c);ClientCountChanged?.Invoke(_clients.Count);
            return c;
        }
    }
    public void Detach(Channel<string> channel){lock(_gate){_catchup.Remove(channel);if(_clients.Remove(channel))ClientCountChanged?.Invoke(_clients.Count);channel.Writer.TryComplete();}}
    public void ReceiveClient(string message){
        if(JsonNode.Parse(message) is not JsonObject json)return;
        var type=Text(json["type"]);var id=Text(json["correlationId"]);
        if(type is ("transition.exitCompleted" or "transition.enterCompleted")&&id.Length is >0 and <256)TransitionAcknowledged?.Invoke(type,id);
    }
    public JsonArray? Windows()
    {
        lock(_gate){
            if(_bootstrap is null)return null;
            var result=new JsonArray();
            foreach(var w in (JsonArray)_bootstrap["Windows"]!)result.Add((JsonNode)new JsonObject{
                ["fullWindowType"]=w!["FullWindowType"]?.DeepClone(),["displayName"]=w["DisplayName"]?.DeepClone(),["available"]=w["Layout"] is not null,
                ["diagnostics"]=w["Diagnostics"]?.DeepClone()
            });
            return result;
        }
    }
    public JsonObject? GetWindow(string encoded)
    {
        if(encoded.Length>1024||!TryDecode(encoded,out var name))return null;
        lock(_gate){
            if(_bootstrap?["Windows"] is not JsonArray windows)return null;
            foreach(var w in windows)
                if(Text(w?["FullWindowType"])==name){
                    var result=(JsonObject)w!.DeepClone();
                    if(_localization is not null) result["Localization"]=_localization.DeepClone();
                    return result;
                }
            return null;
        }
    }
    public (byte[] Data,string Mime)? GetAsset(string token)
    {
        if(!IsToken(token,48))return null;
        lock(_gate){
            if(_bootstrap?["Assets"]?[token] is not JsonObject asset)return null;
            var mime=Text(asset["ContentType"]);if(!IsAssetMime(mime))return null;
            try{return(Convert.FromBase64String(Text(asset["Data"])),mime);}catch(FormatException){return null;}
        }
    }
    internal static bool IsAssetMime(string mime)=>mime is "image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/bmp" or "font/ttf" or "font/otf" or "font/woff2";
    internal static bool IsToken(string token,int length)=>token.Length==length&&token.All(Uri.IsHexDigit);
    public static string EncodeName(string name)=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(name)).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static bool TryDecode(string encoded,out string name)
    {
        try{var s=encoded.Replace('-','+').Replace('_','/');name=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'=')));return true;}
        catch{ name="";return false;}
    }
}

