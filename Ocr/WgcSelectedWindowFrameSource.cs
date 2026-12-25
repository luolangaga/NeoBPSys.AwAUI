using System.Buffers.Binary;
using System.Diagnostics;
namespace NeoBPSys.AwAUI.Ocr;
/// <summary>One native WGC process per explicitly selected session. Sequential requests reuse the capture
/// session and preserve the operating system indicator. No desktop capture or fallback.</summary>
public sealed class NoFreshWgcFrameException : Exception {public NoFreshWgcFrameException():base("No changed WGC frame yet."){}}
public sealed class WgcSelectedWindowFrameSource(WindowCaptureTarget target,string? helperPath=null) : ISelectedFrameSource, IDisposable
{
    readonly SemaphoreSlim gate=new(1,1);Process? process;Task<string>? stderr;bool disposed;
    public string SourceDisplayName=>target.DisplayName;
    Process EnsureProcess()
    {
       if(process is {} p&&!p.HasExited)return p;
       if(process!=null)throw new InvalidOperationException("Selected-window WGC session ended; explicitly restart capture.");
       string helper=helperPath??Path.Combine(AppContext.BaseDirectory,"OcrRuntime","wgc","NeoBPSys.WgcHost.exe");
       if(!OperatingSystem.IsWindows()||!File.Exists(helper))throw new InvalidOperationException("Windows WGC capture helper not available in this build.");
       var psi=new ProcessStartInfo(helper){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
       psi.ArgumentList.Add(((long)target.Handle).ToString(System.Globalization.CultureInfo.InvariantCulture));
       psi.ArgumentList.Add(target.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
       psi.ArgumentList.Add(target.ThreadId.ToString(System.Globalization.CultureInfo.InvariantCulture));
       psi.ArgumentList.Add(target.Title);psi.ArgumentList.Add("--stream");
       process=Process.Start(psi)??throw new InvalidOperationException("Cannot start selected-window capture process.");
       stderr=process.StandardError.ReadToEndAsync();
       return process;
    }
    public async Task<OcrFrame> CaptureSelectedAsync(CancellationToken cancellationToken=default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(6));
        try{
            ObjectDisposedException.ThrowIf(disposed,this);
            var p=EnsureProcess();await p.StandardInput.BaseStream.WriteAsync(new byte[]{1},deadline.Token).ConfigureAwait(false);
            await p.StandardInput.BaseStream.FlushAsync(deadline.Token).ConfigureAwait(false);
            var stream=p.StandardOutput.BaseStream;byte[] header=new byte[8];
            try{await stream.ReadExactlyAsync(header,deadline.Token).ConfigureAwait(false);}
            catch(EndOfStreamException){await p.WaitForExitAsync(deadline.Token);throw new InvalidOperationException("WGC capture failed: "+await stderr!);}
            int w=BinaryPrimitives.ReadInt32LittleEndian(header),h=BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));if(w==0&&h==0)throw new NoFreshWgcFrameException();OcrFrame.ValidateSize(w,h);
            byte[] pixels=new byte[checked(w*h)];await stream.ReadExactlyAsync(pixels,deadline.Token).ConfigureAwait(false);
            return new(w,h,pixels);
        }
        catch(NoFreshWgcFrameException){throw;}
        catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested){StopProcess();throw new TimeoutException("Selected window WGC capture timed out.");}
        catch{StopProcess();throw;}
        finally{gate.Release();}
    }
    void StopProcess()
    {
       if(process is not {} p)return;try{p.StandardInput.Close();if(!p.HasExited&&!p.WaitForExit(350))p.Kill();}catch(InvalidOperationException){}
    }
    public void Dispose()
    {
       if(disposed)return;disposed=true;StopProcess();process?.Dispose();gate.Dispose();
    }
}
