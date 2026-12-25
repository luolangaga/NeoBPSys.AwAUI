using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
namespace neo_bpsys_wpf.Core.Services;
/// <summary>Versioned same-user BPUI activation queue for the independent AwAUI host.
/// File requests are delivered to the existing UI for confirmation, never executed or imported here.</summary>
public sealed class PortableBpuiActivationRelay : IAsyncDisposable
{
    const int MaxPathBytes=4096;
    readonly string _pipeName;
    readonly CancellationTokenSource _stop=new();
    Task? _listen;
    public PortableBpuiActivationRelay(string instanceIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceIdentity);
        _pipeName=PipeName(instanceIdentity);
    }
    static string PipeName(string identity)=>"NeoBPSys.AwAUI.bpui."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToUpperInvariant())))[..24];
    static bool Valid(string path)=>!string.IsNullOrWhiteSpace(path)&&Path.GetExtension(path).Equals(".bpui",StringComparison.OrdinalIgnoreCase)&&File.Exists(path)&&Encoding.UTF8.GetByteCount(path)<=MaxPathBytes;
    public static async Task<bool> TryForwardAsync(string identity,string path,CancellationToken token=default)
    {
        if(!Valid(path))return false;
        try{using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
          using var pipe=new NamedPipeClientStream(".",PipeName(identity),PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
          await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);var bytes=Encoding.UTF8.GetBytes(Path.GetFullPath(path));if(bytes.Length>MaxPathBytes)return false;
          var header=new byte[4];BinaryPrimitives.WriteInt32LittleEndian(header,bytes.Length);await pipe.WriteAsync(header,timeout.Token).ConfigureAwait(false);await pipe.WriteAsync(bytes,timeout.Token).ConfigureAwait(false);await pipe.FlushAsync(timeout.Token).ConfigureAwait(false);
          byte[] ack=new byte[1];await pipe.ReadExactlyAsync(ack,timeout.Token).ConfigureAwait(false);return ack[0]==1;
        }catch(Exception ex)when(ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException){return false;}
    }
    public void Start(Action<string> onPath)
    {
        ArgumentNullException.ThrowIfNull(onPath);if(_listen is not null)return;_listen=Task.Run(()=>ListenAsync(onPath,_stop.Token));
    }
    async Task ListenAsync(Action<string> onPath,CancellationToken token)
    {
        while(!token.IsCancellationRequested)
        {
          try{
            using var server=new NamedPipeServerStream(_pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            await server.WaitForConnectionAsync(token).ConfigureAwait(false);
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(2));byte[] header=new byte[4];await server.ReadExactlyAsync(header,deadline.Token).ConfigureAwait(false);
            int size=BinaryPrimitives.ReadInt32LittleEndian(header);if(size<1||size>MaxPathBytes)continue;
            byte[] content=new byte[size];await server.ReadExactlyAsync(content,deadline.Token).ConfigureAwait(false);string path=new UTF8Encoding(false,true).GetString(content);
            if(!Valid(path))continue;onPath(path);await server.WriteAsync(new byte[]{1},deadline.Token).ConfigureAwait(false);
          }catch(OperationCanceledException)when(token.IsCancellationRequested){break;}
           catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or OperationCanceledException or DecoderFallbackException or ArgumentException){if(token.IsCancellationRequested)break;await Task.Delay(50,token).ConfigureAwait(false);}
        }
    }
    public async ValueTask DisposeAsync(){_stop.Cancel();if(_listen is not null)try{await _listen.ConfigureAwait(false);}catch(OperationCanceledException){}_stop.Dispose();}
}

