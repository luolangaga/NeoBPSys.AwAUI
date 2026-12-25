using System.Security.Cryptography;
using System.Text.Json;
using SkiaSharp;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services.FrontedLayout;

namespace neo_bpsys_wpf.Core.Services;

public sealed record PreparedTeamImage(string FilePath, FrontedImageValidationResult Validation, FrontedImageCompressionResult? Compression,string? ThumbnailPath=null);
public sealed record InspectedTeamImage(string FilePath,string Sha256,FrontedImageValidationResult Validation,int Width,int Height);

/// <summary>TeamInfo import workflow: prepare separately, then commit on the host UI thread.</summary>
public sealed class PortableTeamMediaService(string? storageDirectory=null)
{
    readonly string root=Path.GetFullPath(storageDirectory??Path.Combine(AppConstants.AppDataPath,"TeamMedia"));
    readonly FrontedImageSafetyService safety=new();
    readonly FrontedImageCompressionService compression=new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> knownThumbnails=new(StringComparer.OrdinalIgnoreCase);
    const long MaxTeamJsonBytes=2*1024*1024;
    const long MaxSelectedImageBytes=50*1024*1024;

    static string ValidateLocalImageSource(string selectedFile)
    {
        var src=Path.GetFullPath(selectedFile);
        if(new Uri(src).IsUnc||!File.Exists(src)||(File.GetAttributes(src)&FileAttributes.ReparsePoint)!=0)throw new IOException("Image must be an existing local regular file.");
        string ext=Path.GetExtension(src).ToLowerInvariant();
        if(ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".ico"))throw new InvalidDataException("UnsupportedImageFormat");
        var bytes=new FileInfo(src).Length;
        if(bytes<=0||bytes>MaxSelectedImageBytes)throw new InvalidDataException("ImageTooLarge");
        return src;
    }
    /// <summary>Read-only inspection, before any compression or managed copy. No output directory is created.</summary>
    public async Task<InspectedTeamImage> InspectSelectedImageAsync(string selectedFile,FrontedImagePurpose purpose=FrontedImagePurpose.UiElement,CancellationToken token=default)
    {
        string src=ValidateLocalImageSource(selectedFile);
        var validation=safety.ValidateFile(src,purpose);
        int width=validation.PixelWidth,height=validation.PixelHeight;
        if(!validation.IsValid&&validation.ErrorCode is ("ImageTooLarge" or "ImageTooManyPixels"))
        {
            using var stream=File.OpenRead(src);using var codec=SKCodec.Create(stream);
            if(codec is null)throw new InvalidDataException("UnsupportedImageFormat");
            width=codec.Info.Width;height=codec.Info.Height;
            if(width<=0||height<=0||width>16384||height>16384||(long)width*height>64L*1024*1024)
                throw new InvalidDataException("ImageDecodeLimitExceeded");
        }
        await using var input=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true);
        var digest=Convert.ToHexString(await SHA256.HashDataAsync(input,token));
        return new(src,digest,validation,width,height);
    }

    string ThumbnailPath(string imagePath)=>imagePath+".thumbnail.png";
    public string? ThumbnailOrOriginal(string? imagePath)
    {
        if(string.IsNullOrEmpty(imagePath))return imagePath;
        try
        {
            string full=Path.GetFullPath(imagePath);
            if(!string.Equals(Path.GetDirectoryName(full),root,StringComparison.OrdinalIgnoreCase))return imagePath;
            string thumb=knownThumbnails.GetOrAdd(full,path=>{
                string thumb=ThumbnailPath(path);
                return File.Exists(thumb)&&(File.GetAttributes(thumb)&FileAttributes.ReparsePoint)==0&&
                    safety.ValidateFile(thumb,FrontedImagePurpose.PreviewThumbnail).IsValid?thumb:string.Empty;
            });
            if(thumb.Length>0)return thumb;
        }catch{}
        return imagePath;
    }
    string? EnsureThumbnail(string source,FrontedImageValidationResult validation,CancellationToken token)
    {
        if(!validation.IsValid||validation.PixelWidth<1||validation.PixelHeight<1||(long)validation.PixelWidth*validation.PixelHeight>4L*1024*1024)return null;
        string dest=ThumbnailPath(source);
        if(File.Exists(dest))
            return (File.GetAttributes(dest)&FileAttributes.ReparsePoint)==0&&safety.ValidateFile(dest,FrontedImagePurpose.PreviewThumbnail).IsValid?dest:null;
        string tmp=Path.Combine(root,Guid.NewGuid().ToString("N")+".thumbnail.png");
        try
        {
            token.ThrowIfCancellationRequested();
            using var bitmap=SKBitmap.Decode(source);
            if(bitmap is null)return null;
            double scale=Math.Min(1,256d/Math.Max(bitmap.Width,bitmap.Height));
            int w=Math.Max(1,(int)Math.Round(bitmap.Width*scale)),h=Math.Max(1,(int)Math.Round(bitmap.Height*scale));
            using var thumbnail=new SKBitmap(new SKImageInfo(w,h,bitmap.ColorType,bitmap.AlphaType,bitmap.ColorSpace));
            if(!bitmap.ScalePixels(thumbnail,new SKSamplingOptions(SKCubicResampler.Mitchell)))return null;
            using var image=SKImage.FromBitmap(thumbnail);using var data=image.Encode(SKEncodedImageFormat.Png,100);
            if(data is null)return null;
            token.ThrowIfCancellationRequested();
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))data.SaveTo(output);
            if(!safety.ValidateFile(tmp,FrontedImagePurpose.PreviewThumbnail).IsValid)return null;
            try{File.Move(tmp,dest);}catch(IOException) when(File.Exists(dest)){}
            return File.Exists(dest)&&(File.GetAttributes(dest)&FileAttributes.ReparsePoint)==0&&
                safety.ValidateFile(dest,FrontedImagePurpose.PreviewThumbnail).IsValid?dest:null;
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }

    /// <summary>Only the explicitly chosen local image is copied. Original file never changes. The returned path stays valid after restart.</summary>
    public async Task<PreparedTeamImage> PrepareImageAsync(string selectedFile,FrontedImagePurpose purpose=FrontedImagePurpose.UiElement,bool allowCompression=true,CancellationToken cancellationToken=default,InspectedTeamImage? expected=null)
    {
        var src=ValidateLocalImageSource(selectedFile);
        Directory.CreateDirectory(root);
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new IOException("TeamMedia directory cannot be a link.");
        var extension=Path.GetExtension(src).ToLowerInvariant();
        if(extension is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".ico"))throw new InvalidDataException("UnsupportedImageFormat");
        var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+extension);
        try
        {
            await using(var input=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true))
            {
                if(input.Length<=0||input.Length>MaxSelectedImageBytes)throw new InvalidDataException("ImageTooLarge");
                await using var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
                await input.CopyToAsync(output,cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if(expected is not null)
            {
                await using var inspected=File.OpenRead(temp);
                var actual=Convert.ToHexString(await SHA256.HashDataAsync(inspected,cancellationToken));
                if(!string.Equals(expected.FilePath,src,StringComparison.OrdinalIgnoreCase)||actual!=expected.Sha256)
                    throw new IOException("Image changed after the inspection.");
            }
            var validation=safety.ValidateFile(temp,purpose);
            FrontedImageCompressionResult? result=null;
            if(!validation.IsValid&&allowCompression&&validation.ErrorCode is "ImageTooLarge" or "ImageTooManyPixels")
            {
                result=await Task.Run(()=>compression.CompressIfNeeded(temp,purpose),cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                validation=safety.ValidateFile(temp,purpose);
            }
            if(!validation.IsValid)throw new InvalidDataException(validation.ErrorCode+": "+validation.ErrorMessage);
            byte[] hash;
            await using(var stream=File.OpenRead(temp))hash=await SHA256.HashDataAsync(stream,cancellationToken);
            var outputPath=Path.Combine(root,Convert.ToHexString(hash)+extension);
            if(File.Exists(outputPath))
            {
                if((File.GetAttributes(outputPath)&FileAttributes.ReparsePoint)!=0)throw new IOException("Image destination is a link.");
                await using var stream=File.OpenRead(outputPath);
                var existingHash=await SHA256.HashDataAsync(stream,cancellationToken); if(!hash.AsSpan().SequenceEqual(existingHash))throw new IOException("Existing image checksum mismatch.");
            }
            else File.Move(temp,outputPath);
            // Always use the app-owned directory, not the parent of the user-selected file.
            ImageHelper.AddTrustedImageRoot(root);
            string? thumbnail=null;try{thumbnail=await Task.Run(()=>EnsureThumbnail(outputPath,validation,cancellationToken),cancellationToken);}catch(Exception) when(!cancellationToken.IsCancellationRequested){}
            knownThumbnails[outputPath]=thumbnail??string.Empty;
            return new PreparedTeamImage(outputPath,validation,result,thumbnail);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    /// <summary>Reads only the explicitly chosen JSON, validates all roster/camp/count invariants, preserves target team identity and colors.</summary>
    public async Task<Team> PrepareImportAsync(string selectedJson,Team target,CancellationToken cancellationToken=default)
    {
        string json;
        await using(var file=new FileStream(Path.GetFullPath(selectedJson),FileMode.Open,FileAccess.Read,FileShare.Read,81920,true))
        {
            if(file.Length<=0||file.Length>MaxTeamJsonBytes)throw new InvalidDataException("Team JSON is empty or too large.");
            using var reader=new StreamReader(file,System.Text.Encoding.UTF8,true,4096,true);json=await reader.ReadToEndAsync(cancellationToken);
        }
        using var document=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=32});
        if(document.RootElement.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Team JSON must be an object.");
        var imported=GameJson.ReadTeam(json);
        var color=document.RootElement.EnumerateObject().FirstOrDefault(p=>p.Name.Equals(nameof(Team.ColorHex),StringComparison.OrdinalIgnoreCase));
        if(color.Value.ValueKind!=JsonValueKind.String||!ColorHelper.TryNormalizeHex(color.Value.GetString(),out _))
            imported.ColorHex=target.TeamType==TeamType.AwayTeam?Team.DefaultAwayColorHex:Team.DefaultHomeColorHex;
        if(imported.SurMemberList.Count is <4 or >256||imported.HunMemberList.Count is <1 or >256||
           imported.SurMemberList.Any(m=>m is null||m.Camp!=Camp.Sur)||imported.HunMemberList.Any(m=>m is null||m.Camp!=Camp.Hun)||
           imported.SurMemberList.Count(m=>m.IsOnField)>4||imported.HunMemberList.Count(m=>m.IsOnField)>1||
           imported.GlobalBannedSurList.Count!=AppConstants.GlobalBanSurCount||imported.GlobalBannedHunList.Count!=AppConstants.GlobalBanHunCount)
            throw new InvalidDataException("Invalid roster counts, camp, active-player limits or global-ban counts.");
        imported.Camp=target.Camp;
        // Imported URI fields are retained for portable round-trip, but no directory is implicitly trusted, and remote loading is opt-in.
        return imported;
    }
    public static void ApplyImportedTeam(Team target,Team validatedImport)=>target.ImportTeamInfo(validatedImport);
}
