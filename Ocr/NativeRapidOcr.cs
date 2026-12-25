using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
namespace NeoBPSys.AwAUI.Ocr;
/// <summary>NativeAOT RapidOCR sidecar using only selected verified model profile and owned pixels.
/// Model process and OCR cache are session-scoped. No desktop, network, or library probing.</summary>
public sealed class NativeRapidOcr : ILocalOcr
{
    readonly string[] files;readonly string host;readonly SemaphoreSlim gate=new(1,1);
    Process? process;Task<string>? stderr;bool disposed;OcrTextBlockResult? cached;byte[]? lastHash;int lastW,lastH;
    public string Provider{get;}
    public NativeRapidOcr(RapidModelProfile profile,string? selectedModelDir=null,string? helper=null)
    {files=RapidNativeModelCatalog.Verify(profile,selectedModelDir);host=helper??Path.Combine(AppContext.BaseDirectory,"OcrRuntime","rapid","NeoBPSys.Ocr.RapidProbe.exe");if(!File.Exists(host))throw new FileNotFoundException("Native RapidOCR helper not installed",host);Provider="RapidOCR 4.2 · "+profile.Label;}
    static async Task<int> I32(Stream stream,CancellationToken token){byte[] b=new byte[4];await stream.ReadExactlyAsync(b,token);return BinaryPrimitives.ReadInt32LittleEndian(b);}
    static async Task<double> F64(Stream stream,CancellationToken token){byte[] b=new byte[8];await stream.ReadExactlyAsync(b,token);return BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(b));}
    static async Task<string> Text(Stream stream,CancellationToken token){int length=await I32(stream,token);if(length<0||length>16384)throw new InvalidDataException("RapidOCR line too long");byte[] b=new byte[length];await stream.ReadExactlyAsync(b,token);return Encoding.UTF8.GetString(b);}
    async Task<Process> Start(CancellationToken token)
    {
      if(process is {} p&&!p.HasExited)return p;
      if(process!=null)throw new InvalidOperationException("RapidOCR session has stopped.");
      var psi=new ProcessStartInfo(host){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};psi.ArgumentList.Add("--serve");foreach(var file in files)psi.ArgumentList.Add(file);
      process=Process.Start(psi)??throw new InvalidOperationException("RapidOCR process unavailable");stderr=process.StandardError.ReadToEndAsync();
      if(await I32(process.StandardOutput.BaseStream,token)!=0x52415044)throw new InvalidDataException("Invalid native RapidOCR protocol");
      return process;
    }
    public async Task<OcrTextBlockResult> RecognizeAsync(OcrFrame frame,int pageSegMode=11,bool words=false,CancellationToken cancellationToken=default)
    {
       await gate.WaitAsync(cancellationToken);using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(18));
       try{
         ObjectDisposedException.ThrowIf(disposed,this);
         var hash=SHA256.HashData(frame.Gray);if(lastHash!=null&&cached!=null&&lastHash.AsSpan().SequenceEqual(hash)&&lastW==frame.Width&&lastH==frame.Height)return cached;
         var p=await Start(deadline.Token);var input=p.StandardInput.BaseStream;byte[] header=new byte[8];
         BinaryPrimitives.WriteInt32LittleEndian(header,frame.Width);BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4),frame.Height);
         await input.WriteAsync(header,deadline.Token);await input.WriteAsync(frame.Gray,deadline.Token);await input.FlushAsync(deadline.Token);
         var stream=p.StandardOutput.BaseStream;int count=await I32(stream,deadline.Token);if(count<0||count>4096)throw new InvalidDataException("Invalid RapidOCR line count");
         var lines=new List<OcrTextLine>();
         for(int i=0;i<count;i++){string text=await Text(stream,deadline.Token);double confidence=await F64(stream,deadline.Token);int x=await I32(stream,deadline.Token),y=await I32(stream,deadline.Token),w=await I32(stream,deadline.Token),h=await I32(stream,deadline.Token);
             if(x<0||y<0||w<=0||h<=0||(long)x+w>frame.Width||(long)y+h>frame.Height||!double.IsFinite(confidence))throw new InvalidDataException("Invalid RapidOCR geometry");
             lines.Add(new(text,Math.Clamp(confidence,0,1),new(x,y,w,h),x+w*.5,y+h*.5,Provider));}
         lastW=frame.Width;lastH=frame.Height;lastHash=hash;cached=new(lines,string.Join("\n",lines.Select(l=>l.Text)),Provider);return cached;
       }catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested){Stop();throw new TimeoutException("RapidOCR timed out");}
       catch(EndOfStreamException){var message=stderr is {IsCompletedSuccessfully:true}?stderr.Result:"native provider stopped";Stop();throw new InvalidOperationException("RapidOCR: "+message);}
       catch{Stop();throw;}finally{gate.Release();}
    }
    void Stop(){if(process is {} p){try{p.StandardInput.Close();if(!p.HasExited&&!p.WaitForExit(300))p.Kill();}catch(InvalidOperationException){}}}
    public void Dispose(){if(disposed)return;disposed=true;Stop();process?.Dispose();gate.Dispose();}
}
