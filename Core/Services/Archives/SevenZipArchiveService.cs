using System.Globalization;
using System.IO.Compression;
using System.Text;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.Core.Exceptions;
using neo_bpsys_wpf.Core.Models.Archives;

namespace neo_bpsys_wpf.Core.Services.Archives;

/// <summary>Portable ZIP and official 7z archive import. First snapshot and complete listing validation, then
/// write only validated relative files into a new private staging directory. No archive content is executed.</summary>
public sealed class SevenZipArchiveService : IArchiveService
{
    public const int MaxEntries=4096;
    public const long MaxEntryBytes=64L*1024*1024,MaxTotalBytes=512L*1024*1024,MaxArchiveBytes=512L*1024*1024;
    private readonly SevenZipProcessRunner _runner;
    private readonly SevenZipToolLocator _locator;
    public SevenZipArchiveService():this(new SevenZipToolLocator()){}
    public SevenZipArchiveService(SevenZipToolLocator locator){_locator=locator;_runner=new(locator);}

    private sealed record Entry(string RawPath,string RelativePath,bool Directory,long Length);
    public async Task<ArchiveFormat> DetectFormatAsync(string archivePath,CancellationToken cancellationToken=default)
    {
        archivePath=Path.GetFullPath(archivePath);SevenZipToolLocator.RejectReparsePoint(archivePath);
        await using var stream=new FileStream(archivePath,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length>MaxArchiveBytes)throw new InvalidDataException("Archive exceeds size limit.");
        byte[] signature=new byte[6];int bytes=await stream.ReadAsync(signature,cancellationToken);
        if(bytes>=6&&signature.AsSpan().SequenceEqual(new byte[]{0x37,0x7A,0xBC,0xAF,0x27,0x1C}))return ArchiveFormat.SevenZip;
        if(bytes>=4&&signature[0]==0x50&&signature[1]==0x4B&&((signature[2]==3&&signature[3]==4)||(signature[2]==5&&signature[3]==6)))return ArchiveFormat.Zip;
        throw new InvalidDataException("Unsupported file signature (expected ZIP or 7z).");
    }
    public Task<ArchiveFormat> ExtractToDirectoryAsync(string archivePath,string destinationDirectory,CancellationToken cancellationToken=default)
        =>ExtractToDirectoryAsync(archivePath,destinationDirectory,null,cancellationToken);
    public async Task<ArchiveFormat> ExtractToDirectoryAsync(string archivePath,string destinationDirectory,IProgress<ArchiveProgress>? progress,CancellationToken cancellationToken=default)
    {
        archivePath=Path.GetFullPath(archivePath);destinationDirectory=Path.GetFullPath(destinationDirectory);
        SevenZipToolLocator.RejectReparsePoint(archivePath);SevenZipToolLocator.RejectReparsePoint(destinationDirectory);
        if(Directory.Exists(destinationDirectory)||File.Exists(destinationDirectory))throw new IOException("Extraction destination must be new.");
        var parent=Path.GetDirectoryName(destinationDirectory)??throw new IOException("Destination parent missing.");
        Directory.CreateDirectory(parent);
        SevenZipToolLocator.RejectReparsePoint(parent);
        var stage=Path.Combine(parent,".neo-archive-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try{
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromMinutes(15));
            var token=deadline.Token;
            // Snapshot once under FileShare.Read: ensure the reviewed bytes cannot change between listing and extraction.
            var snapshot=Path.Combine(stage,"source.archive");
            await using(var input=new FileStream(archivePath,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true))
            await using(var output=new FileStream(snapshot,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
            {
                if(input.Length>MaxArchiveBytes)throw new InvalidDataException("Archive exceeds size limit.");
                await CopyBoundedAsync(input,output,input.Length,token);
            }
            var format=await DetectFormatAsync(snapshot,token);
            var extract=Path.Combine(stage,"content");
            Directory.CreateDirectory(extract);
            if(format==ArchiveFormat.Zip)await ExtractZipAsync(snapshot,extract,progress,token);
            else await ExtractSevenZipAsync(snapshot,extract,progress,token);
            token.ThrowIfCancellationRequested();
            SevenZipToolLocator.RejectReparsePoint(destinationDirectory);
            Directory.Move(extract,destinationDirectory);
            progress?.Report(new(100,null));return format;
        }finally{TryDeleteOwnedStage(stage,parent);}
    }

    /// <summary>Normalize selected ZIP/7z into a newly-created ZIP. Feed this ZIP to FrontedPackage.Extract
    /// for full BPUI schema, resource hash and manifest validation. Source and existing outputs remain untouched.</summary>
    public async Task<string> NormalizeToZipAsync(string archivePath,string destinationZip,IProgress<ArchiveProgress>? progress=null,CancellationToken token=default)
    {
        destinationZip=Path.GetFullPath(destinationZip);SevenZipToolLocator.RejectReparsePoint(destinationZip);
        if(File.Exists(destinationZip)||Directory.Exists(destinationZip))throw new IOException("ZIP destination must be new.");
        var parent=Path.GetDirectoryName(destinationZip)??throw new IOException("Destination parent missing.");
        Directory.CreateDirectory(parent);SevenZipToolLocator.RejectReparsePoint(parent);
        var stage=Path.Combine(parent,".neo-normalize-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
        try{
            var extracted=Path.Combine(stage,"content");
            await ExtractToDirectoryAsync(archivePath,extracted,progress,token);
            var zipPath=Path.Combine(stage,"verified.zip");
            await using(var stream=new FileStream(zipPath,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,leaveOpen:true))
            {
                foreach(var file in Directory.EnumerateFiles(extracted,"*",SearchOption.AllDirectories))
                {
                    token.ThrowIfCancellationRequested();SevenZipToolLocator.RejectReparsePoint(file);
                    string name=Path.GetRelativePath(extracted,file).Replace((char)92,'/');
                    zip.CreateEntryFromFile(file,name,CompressionLevel.Optimal);
                }
            }
            token.ThrowIfCancellationRequested();File.Move(zipPath,destinationZip,false);return destinationZip;
        }finally{TryDeleteOwnedStage(stage,parent);}
    }

    private async Task ExtractZipAsync(string snapshot,string root,IProgress<ArchiveProgress>? progress,CancellationToken token)
    {
        using var stream=File.OpenRead(snapshot);using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        if(zip.Entries.Count>MaxEntries)throw new InvalidDataException("Too many ZIP entries.");
        var entries=new List<Entry>();
        foreach(var item in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            uint attributes=(uint)item.ExternalAttributes;
            uint posixMode=(attributes>>16)&0xF000;
            if((attributes&(uint)FileAttributes.ReparsePoint)!=0||posixMode is not (0 or 0x4000 or 0x8000))
                throw new InvalidDataException("ZIP link/device/special file rejected.");
            var directory=item.FullName.EndsWith('/')||item.FullName.EndsWith((char)92)||posixMode==0x4000||
                (attributes&(uint)FileAttributes.Directory)!=0;
            if(directory&&item.Length!=0)throw new InvalidDataException("ZIP directory has data.");
            entries.Add(new(item.FullName,ValidatePath(item.FullName,directory),directory,item.Length));
        }
        ValidateEntries(entries);
        long total=entries.Sum(e=>e.Length),done=0;int i=0;
        foreach(var item in zip.Entries)
        {
            token.ThrowIfCancellationRequested();var entry=entries[i++];
            var path=Target(root,entry.RelativePath);
            if(entry.Directory){Directory.CreateDirectory(path);continue;}
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);SevenZipToolLocator.RejectReparsePoint(path);
            await using var input=item.Open();await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
            await CopyBoundedAsync(input,output,entry.Length,token);done+=entry.Length;
            progress?.Report(new(total>0?(int)(done*100/total):100,entry.RelativePath));
        }
    }

    private async Task ExtractSevenZipAsync(string snapshot,string root,IProgress<ArchiveProgress>? progress,CancellationToken token)
    {
        var list=await _runner.ListAsync(snapshot,token);
        if(list.ExitCode!=0)throw new SevenZipException("7-Zip listing failed.","list",list.ExitCode,snapshot,standardError:list.Error,sevenZipVersion:SevenZipToolLocator.ToolVersion);
        // This rejects malformed line/field injection, encrypted archives, duplicate names and unknown size.
        var entries=ParseSevenZipEntries(list.Output);ValidateEntries(entries);
        long total=entries.Sum(e=>e.Length),done=0;
        foreach(var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            var target=Target(root,entry.RelativePath);
            if(entry.Directory){Directory.CreateDirectory(target);continue;}
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            SevenZipToolLocator.RejectReparsePoint(target);
            // -so streams exact file bytes; controlled managed FileMode.CreateNew means 7z never writes paths.
            await using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
            {
                var result=await _runner.ExtractEntryAsync(snapshot,entry.RawPath,output,entry.Length,token);
                if(result.ExitCode!=0)throw new SevenZipException("7-Zip entry extraction failed.","extract",result.ExitCode,snapshot,target,result.Error,SevenZipToolLocator.ToolVersion,_locator.GetExecutablePath());
            }
            done+=entry.Length;
            progress?.Report(new(total>0?(int)(done*100/total):100,entry.RelativePath));
        }
    }

    private static List<Entry> ParseSevenZipEntries(string text)
    {
        var lines=text.Replace("\r\n","\n").Split('\n');
        int start=Array.FindIndex(lines,line=>line=="----------");
        if(start<0 || !lines.Take(start).Any(line=>line=="Type = 7z"))throw new InvalidDataException("Missing 7z technical listing.");
        var entries=new List<Entry>();var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        void Flush()
        {
            if(fields.Count==0)return;
            if(!fields.TryGetValue("Path",out var raw)||!fields.TryGetValue("Size",out var size)||
               !long.TryParse(size,NumberStyles.None,CultureInfo.InvariantCulture,out var length)||length<0)
               throw new InvalidDataException("Unparseable 7z entry.");
            if(fields.TryGetValue("Encrypted",out var encrypted)&&encrypted!="-")throw new InvalidDataException("Encrypted archive unsupported.");
            var attributes=fields.GetValueOrDefault("Attributes","");var folder=fields.GetValueOrDefault("Folder","");
            if(attributes.Contains('L')||attributes.Contains("lrwx",StringComparison.OrdinalIgnoreCase)||
               attributes.Contains("SymLink",StringComparison.OrdinalIgnoreCase)||attributes.Contains("ReparsePoint",StringComparison.OrdinalIgnoreCase)||
               fields.Keys.Any(k=>k.Contains("Symbolic Link",StringComparison.OrdinalIgnoreCase)||k.Contains("Hard Link",StringComparison.OrdinalIgnoreCase)||
                   k.Contains("Reparse",StringComparison.OrdinalIgnoreCase)||k.Contains("Alternate Stream",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("7z link, reparse, stream entry rejected.");
            bool directory=folder=="+"||attributes.StartsWith('D');
            if(directory&&length!=0)throw new InvalidDataException("7z directory has data.");
            entries.Add(new(raw,ValidatePath(raw,directory),directory,length));
            if(entries.Count>MaxEntries)throw new InvalidDataException("Too many archive entries.");
            fields.Clear();
        }
        foreach(var line in lines.Skip(start+1))
        {
            if(line.Length==0){Flush();continue;}
            int separator=line.IndexOf(" = ",StringComparison.Ordinal);
            if(separator<=0)throw new InvalidDataException("Malformed 7z technical listing.");
            var key=line[..separator];var value=line[(separator+3)..];
            if(key.Length>50||key.Any(ch=>char.IsControl(ch))||!fields.TryAdd(key,value))throw new InvalidDataException("Ambiguous 7z entry fields.");
        }
        Flush();return entries;
    }

    private static void ValidateEntries(IReadOnlyList<Entry> entries)
    {
        if(entries.Count>MaxEntries)throw new InvalidDataException("Too many archive entries.");
        long total=0;var map=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in entries)
        {
            if(entry.Length<0||entry.Length>MaxEntryBytes||total>MaxTotalBytes-entry.Length)throw new InvalidDataException("Archive uncompressed size exceeds bounds.");
            total+=entry.Length;
            if(!map.TryAdd(entry.RelativePath.Normalize(NormalizationForm.FormC),entry))throw new InvalidDataException("Duplicate archive path.");
        }
        foreach(var entry in entries)
        {
            var parent=entry.RelativePath;
            while(parent.LastIndexOf('/') is int index&&index>=0)
            {
                parent=parent[..index];
                if(map.TryGetValue(parent.Normalize(NormalizationForm.FormC),out var p)&&!p.Directory)throw new InvalidDataException("Archive file/directory conflict.");
            }
        }
    }
    private static string ValidatePath(string raw,bool directory)
    {
        if(string.IsNullOrWhiteSpace(raw)||raw.Length>900||raw.Any(char.IsControl))throw new InvalidDataException("Invalid archive entry name.");
        string normalized=raw.Replace((char)92,'/');
        if(directory)normalized=normalized.TrimEnd('/');
        if(normalized.StartsWith('/')||Path.IsPathRooted(normalized)||normalized.Contains(':')||normalized.Length==0)
            throw new InvalidDataException("Absolute or alternate-stream archive path rejected.");
        foreach(string segment in normalized.Split('/'))
        {
            if(segment is "." or ".." or ""||segment.Length>240||segment.EndsWith('.')||segment.EndsWith(' ')||
                segment.IndexOfAny(['<','>','"','|','?','*'])>=0)throw new InvalidDataException("Unsafe archive path segment.");
            string baseName=segment.Split('.')[0].ToUpperInvariant();
            if(baseName is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"||
                (baseName.StartsWith("COM",StringComparison.Ordinal)||baseName.StartsWith("LPT",StringComparison.Ordinal))&&
                baseName.Length==4&&(baseName[3] is >= '1' and <= '9' or '¹' or '²' or '³'))
                throw new InvalidDataException("Reserved Windows device name rejected.");
        }
        return normalized;
    }
    private static string Target(string root,string relative)
    {
        string path=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
        if(!path.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Archive entry escapes destination.");
        return path;
    }
    private static async Task CopyBoundedAsync(Stream source,Stream target,long expected,CancellationToken token)
    {
        var buffer=new byte[65536];long total=0;
        while(true){int n=await source.ReadAsync(buffer.AsMemory(),token);if(n==0)break;
            if(total>expected-n)throw new InvalidDataException("Archive stream exceeds declared size.");
            await target.WriteAsync(buffer.AsMemory(0,n),token);total+=n;}
        if(total!=expected)throw new InvalidDataException("Archive stream shorter than declared size.");
    }
    private static void TryDeleteOwnedStage(string stage,string parent)
    {
        // Cleanup is only for fresh GUID-created owned directory; refuse links and never follow them.
        try{
            string real=Path.GetFullPath(stage);
            if(!real.StartsWith(Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                !Path.GetFileName(real).StartsWith(".neo-",StringComparison.Ordinal)||!Directory.Exists(real))return;
            DeleteTree(real);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private static void DeleteTree(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0){Directory.Delete(path,false);return;}
        foreach(var entry in Directory.EnumerateFileSystemEntries(path))
        {
            var attrs=File.GetAttributes(entry);
            if((attrs&FileAttributes.Directory)!=0)DeleteTree(entry);else File.Delete(entry);
        }
        Directory.Delete(path,false);
    }
}