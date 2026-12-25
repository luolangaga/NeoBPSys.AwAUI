using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using neo_bpsys_wpf.WebRenderer.Host;

namespace NeoBPSys.WebStream;

public sealed class LocalWebHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly VerifiedStaticClient _client;
    public WebState State {get;}
    public Uri Address {get;}
    private LocalWebHost(WebApplication app,VerifiedStaticClient client,WebState state,Uri address)
    { _app=app;_client=client;State=state;Address=address;}
    public static async Task<LocalWebHost> StartAsync(string root, WebState state,int port=19527,CancellationToken ct=default)
    {
        if(port<0||port>65535)throw new ArgumentOutOfRangeException(nameof(port));
        var client=StaticClientVerifier.Verify(root);
        root=Path.GetFullPath(root);
        var builder=WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options=> {options.Listen(IPAddress.Loopback,port);options.AddServerHeader=false;});
        builder.Logging.ClearProviders();
        var app=builder.Build();
        app.UseWebSockets();
        app.Run(async context=>{
            // Same-origin only, no script execution from uploaded layouts.
            context.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self' data:; worker-src 'self'; connect-src 'self' ws:; object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            context.Response.Headers["X-Content-Type-Options"]="nosniff";context.Response.Headers["X-Frame-Options"]="DENY";context.Response.Headers["Cache-Control"]="no-store";
            var actualPort=context.Connection.LocalPort;
            if(!IPAddress.IsLoopback(context.Connection.RemoteIpAddress??IPAddress.None)||!context.Request.Host.Host.Equals("127.0.0.1",StringComparison.OrdinalIgnoreCase)&&!context.Request.Host.Host.Equals("localhost",StringComparison.OrdinalIgnoreCase))
            { context.Response.StatusCode=403;return; }
            if(!HttpMethods.IsGet(context.Request.Method)){context.Response.StatusCode=405;return;}
            var path=context.Request.Path.Value??"/";
            async Task Json(JsonNode json,int status=200){context.Response.StatusCode=status;context.Response.ContentType="application/json; charset=utf-8";await context.Response.WriteAsync(json.ToJsonString(),context.RequestAborted);}
            async Task FileAsync(string file,string mime){context.Response.ContentType=mime;await using var f=File.OpenRead(file);context.Response.ContentLength=f.Length;await f.CopyToAsync(context.Response.Body,context.RequestAborted);}
            if(path=="/health"){await Json(state.Health(actualPort,client.BuildId));return;}
            if(path=="/api/windows"){var list=state.Windows();if(list is null){await Json(new JsonObject{["error"]="BootstrapPending"},503);return;}await Json(list);return;}
            if(path.StartsWith("/api/bootstrap/",StringComparison.Ordinal)){var w=state.GetWindow(path["/api/bootstrap/".Length..]);if(w is null){await Json(new JsonObject{["error"]="UnknownWindow"},404);return;}await Json(w);return;}
            if(path.StartsWith("/render/",StringComparison.Ordinal)){
                var w=state.GetWindow(path["/render/".Length..]);
                if(w is null){await Json(new JsonObject{["error"]="UnknownWindow"},404);return;}
                if(w["Layout"] is null){await Json(new JsonObject{["error"]="LayoutUnavailable"},409);return;}
                await FileAsync(client.IndexPath,"text/html; charset=utf-8");return;
            }
            if(path.StartsWith("/bpui-assets/",StringComparison.Ordinal)){
                var a=state.GetAsset(path["/bpui-assets/".Length..]);if(a is null){context.Response.StatusCode=404;return;}
                context.Response.ContentType=a.Value.Mime;context.Response.ContentLength=a.Value.Data.Length;
                await context.Response.Body.WriteAsync(a.Value.Data,context.RequestAborted);return;
            }
            if(path=="/ws"){
                if(!context.WebSockets.IsWebSocketRequest){context.Response.StatusCode=400;return;}
                var origin=context.Request.Headers.Origin.ToString();
                if(origin.Length>0&&(!Uri.TryCreate(origin,UriKind.Absolute,out var uri)||uri.Scheme!="http"||uri.Port!=actualPort||(uri.Host!="127.0.0.1"&&uri.Host!="localhost"))){context.Response.StatusCode=403;return;}
                using var socket=await context.WebSockets.AcceptWebSocketAsync();
                var channel=state.Attach(actualPort,client.BuildId);
                using var cancel=CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
                var writer=Task.Run(async()=>{
                    await foreach(var message in channel.Reader.ReadAllAsync(cancel.Token))
                        await socket.SendAsync(Encoding.UTF8.GetBytes(message),WebSocketMessageType.Text,true,cancel.Token);
                    cancel.Cancel();
                });
                try{
                    var buffer=new byte[4096];using var message=new MemoryStream();
                    while(!cancel.IsCancellationRequested){
                        var incoming=await socket.ReceiveAsync(buffer,cancel.Token);
                        if(incoming.MessageType==WebSocketMessageType.Close)break;
                        if(incoming.MessageType!=WebSocketMessageType.Text||message.Length+incoming.Count>65536)break;
                        message.Write(buffer,0,incoming.Count);
                        if(incoming.EndOfMessage){try{state.ReceiveClient(Encoding.UTF8.GetString(message.ToArray()));}catch(JsonException){}message.SetLength(0);}
                    }
                }catch(OperationCanceledException){}catch(WebSocketException){}
                finally{cancel.Cancel();state.Detach(channel);try{await writer;}catch(OperationCanceledException){}catch(WebSocketException){}}
                return;
            }
            if(path=="/"){await FileAsync(client.IndexPath,"text/html; charset=utf-8");return;}
            if(path.StartsWith("/assets/",StringComparison.Ordinal)){
                var relative=path.TrimStart('/');
                if(relative.Contains('\\')||relative.Contains('%')||relative.Split('/').Any(x=>x is "" or "." or "..")){context.Response.StatusCode=404;return;}
                var file=Path.GetFullPath(Path.Combine(root,relative));
                if(!file.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(file)){context.Response.StatusCode=404;return;}
                var mime=Path.GetExtension(file).ToLowerInvariant() switch{".js"=>"text/javascript",".css"=>"text/css",".png"=>"image/png",".webp"=>"image/webp",".woff2"=>"font/woff2",".svg"=>"image/svg+xml",_=>null};
                if(mime is null){context.Response.StatusCode=404;return;}
                await FileAsync(file,mime);return;
            }
            context.Response.StatusCode=404;
        });
        try{await app.StartAsync(ct);var addresses=app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
            var address=addresses?.Single()??throw new InvalidOperationException("Listener address unavailable.");
            return new LocalWebHost(app,client,state,new Uri(address));}
        catch{await app.DisposeAsync();throw;}
    }
    public async ValueTask DisposeAsync(){using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(3));try{await _app.StopAsync(cts.Token);}finally{await _app.DisposeAsync();}}
}

