using System.Diagnostics;
using System.Text;
namespace neo_bpsys_wpf.Core.Services.Archives;

/// <summary>Official tool subprocess adapter; never invokes a shell or lets 7z create filesystem paths.</summary>
internal sealed class SevenZipProcessRunner(SevenZipToolLocator locator)
{
    private const int MaxListChars=8*1024*1024,MaxErrorChars=1024*1024;
    internal sealed record ListResult(string Output,string Error,int ExitCode);
    private Process Start(IEnumerable<string> args)
    {
        var start=new ProcessStartInfo(locator.GetExecutablePath()){
            WorkingDirectory=locator.GetToolDirectory(),UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        foreach(var argument in args)start.ArgumentList.Add(argument);
        var p=Process.Start(start)??throw new IOException("Failed to launch official 7-Zip.");
        p.StandardInput.Close();return p;
    }
    internal async Task<ListResult> ListAsync(string archive,CancellationToken cancellationToken)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using var process=Start(["l","-slt","-sccUTF-8","--",archive]);using var cancel=timeout.Token.Register(()=>Kill(process));
        try{
            var output=ReadBoundedAsync(process.StandardOutput,MaxListChars,process,timeout.Token);
            var error=ReadBoundedAsync(process.StandardError,MaxErrorChars,process,timeout.Token);
            await Task.WhenAll(output,error,process.WaitForExitAsync(timeout.Token));
            return new(await output,await error,process.ExitCode);
        }finally{Kill(process);}
    }
    internal async Task<ListResult> ExtractEntryAsync(string archive,string entry,Stream destination,long size,CancellationToken cancellationToken)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);timeout.CancelAfter(TimeSpan.FromMinutes(2));
        // Extract exactly one literal path, sending all bytes to stdout; no -o/external path interpretation.
        using var process=Start(["x","-so","-spd","-y","-bso0","-bse2","-bsp0","--",archive,entry]);using var cancel=timeout.Token.Register(()=>Kill(process));
        try{
            var output=CopyExactAsync(process.StandardOutput.BaseStream,destination,size,process,timeout.Token);
            var err=ReadBoundedAsync(process.StandardError,MaxErrorChars,process,timeout.Token);
            await Task.WhenAll(output,err,process.WaitForExitAsync(timeout.Token));
            return new("",await err,process.ExitCode);
        }finally{Kill(process);}
    }
    private static async Task<string> ReadBoundedAsync(StreamReader reader,int maximum,Process process,CancellationToken token)
    {
        try{
            var buf=new char[4096];var result=new StringBuilder();
            while(true){int n=await reader.ReadAsync(buf.AsMemory(),token);if(n==0)break;
                if(result.Length>maximum-n)throw new InvalidDataException("7-Zip output exceeds bound.");
                result.Append(buf,0,n);}
            return result.ToString();
        }catch{Kill(process);throw;}
    }
    private static async Task CopyExactAsync(Stream source,Stream destination,long expected,Process process,CancellationToken token)
    {
        try{
            var buffer=new byte[64*1024];long length=0;
            while(true){int n=await source.ReadAsync(buffer.AsMemory(),token);if(n==0)break;
                if(length>expected-n)throw new InvalidDataException("Archive entry exceeds declared size.");
                await destination.WriteAsync(buffer.AsMemory(0,n),token);length+=n;}
            if(length!=expected)throw new InvalidDataException("Archive entry is shorter than declared size.");
        }catch{Kill(process);throw;}
    }
    private static void Kill(Process p){try{if(!p.HasExited)p.Kill(entireProcessTree:true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
}