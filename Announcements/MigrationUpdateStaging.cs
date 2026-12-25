using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
namespace neo_bpsys_wpf.Services;

/// <summary>A verified own-product manifest offer with an independent local pin.</summary>
public sealed class MigrationUpdatePackage
{
    internal MigrationUpdatePackage(string version,Uri url,string digest,long bytes)
    {Version=version;Url=url;Sha256=digest;Bytes=bytes;}
    public string Version{get;}
    public Uri Url{get;}
    public string Sha256{get;}
    public long Bytes{get;}
}

/// <summary>Never extracts or launches packages. Only stages pinned bytes, using generated local names.</summary>
public sealed class MigrationUpdateStaging(Func<HttpClient> clientFactory,string directory)
{
    public const long MaxPackageBytes=1024L*1024*1024;
    readonly SemaphoreSlim mutex=new(1,1);
    public sealed record Result(string Status,long Bytes,string? Path=null);
    string Root=>Path.GetFullPath(directory);
    string Part(MigrationUpdatePackage p)=>Path.Combine(Root,p.Sha256+".partial");
    string Final(MigrationUpdatePackage p)=>Path.Combine(Root,p.Sha256+".verified-package");

    static void RefuseLinks(string path)
    {
        for(string? current=Path.GetFullPath(path);current!=null;current=Path.GetDirectoryName(current))
        {
            try{if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked update paths are not permitted.");}
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
        }
    }
    static async Task<bool> VerifyAsync(string path,MigrationUpdatePackage package,CancellationToken token)
    {
        RefuseLinks(path);
        await using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        if(input.Length!=package.Bytes)return false;
        return CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(input,token),Convert.FromHexString(package.Sha256));
    }
    public async Task<Result> DownloadAsync(MigrationUpdatePackage package,IProgress<long>? progress=null,CancellationToken token=default)
    {
        await mutex.WaitAsync(token);
        long received=0;
        string part=Part(package),final=Final(package);
        try
        {
            RefuseLinks(Root);Directory.CreateDirectory(Root);RefuseLinks(part);RefuseLinks(final);
            if(File.Exists(final))
            {
                if(await VerifyAsync(final,package,token)){progress?.Report(package.Bytes);return new("verified",package.Bytes,final);}
                File.Delete(final);
            }
            if(File.Exists(part))
            {
                received=new FileInfo(part).Length;
                if(received>package.Bytes){File.Delete(part);received=0;}
            }
            if(received<package.Bytes)
            {
                using var client=clientFactory();
                using var request=new HttpRequestMessage(HttpMethod.Get,package.Url);
                request.Headers.AcceptEncoding.ParseAdd("identity");
                if(received>0)request.Headers.Range=new RangeHeaderValue(received,null);
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
                if(response.RequestMessage?.RequestUri!=package.Url||response.Content.Headers.ContentEncoding.Count!=0)
                    return new("rejected",received);
                if(response.StatusCode==HttpStatusCode.OK)received=0;
                else if(response.StatusCode==HttpStatusCode.PartialContent)
                {
                    var range=response.Content.Headers.ContentRange;
                    if(received==0||range?.Unit!="bytes"||range.From!=received||range.To!=package.Bytes-1||range.Length!=package.Bytes)
                        return new("rejected",received);
                }
                else return new("unavailable",received);
                if(response.Content.Headers.ContentLength is long length && length!=package.Bytes-received)
                    return new("rejected",received);
                RefuseLinks(part);
                await using(var output=new FileStream(part,received==0?FileMode.Create:FileMode.Open,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous|FileOptions.SequentialScan))
                {
                    if(received>0 && output.Length!=received)return new("rejected",received);
                    output.Position=received;
                    await using var input=await response.Content.ReadAsStreamAsync(token);
                    byte[] buffer=new byte[65536];
                    long last=Environment.TickCount64-250;
                    progress?.Report(received);
                    while(true)
                    {
                        int count=await input.ReadAsync(buffer,token);
                        if(count==0)break;
                        if(count>package.Bytes-received){output.SetLength(0);return new("rejected",0);}
                        await output.WriteAsync(buffer.AsMemory(0,count),token);
                        received+=count;
                        if(Environment.TickCount64-last>=200){progress?.Report(received);last=Environment.TickCount64;}
                    }
                    await output.FlushAsync(token);
                }
            }
            if(received!=package.Bytes)return new("incomplete",received);
            if(!await VerifyAsync(part,package,token)){File.Delete(part);return new("checksum-failed",0);}
            RefuseLinks(final);File.Move(part,final,overwrite:false);
            progress?.Report(package.Bytes);
            return new("verified",package.Bytes,final);
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){return new("paused",received);}
        catch(Exception ex)when(ex is IOException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException){return new("unavailable",received);}
        finally{mutex.Release();}
    }
    public async Task CancelAsync(MigrationUpdatePackage package)
    {
        await mutex.WaitAsync();
        try{RefuseLinks(Root);RefuseLinks(Part(package));File.Delete(Part(package));}
        finally{mutex.Release();}
    }
}
