using System.Security.Cryptography;
namespace neo_bpsys_wpf.Core.Services.Archives;

/// <summary>Official bundled 7-Zip 26.02 x64, locked by upstream third_party/7zip/7zip.lock.json.</summary>
public sealed class SevenZipToolLocator(string? toolDirectory=null)
{
    public const string ToolVersion="26.02";
    private static readonly Dictionary<string,string> LockedHashes=new(StringComparer.OrdinalIgnoreCase){
        ["7z.exe"]="83967F1B02B43C4EFEDA302795722C809E0E81B8307DE73558D10484D5676A7D",
        ["7z.dll"]="69FD4DF057985C40E510E2FAC182881C7F85E90AA13EC703F763A8FDB2CE61F8"};
    private readonly string _directory=Path.GetFullPath(toolDirectory??Path.Combine(AppContext.BaseDirectory,"Tools","7Zip"));
    public string GetExecutablePath()
    {
        foreach(var (name,hash) in LockedHashes)
        {
            string p=Path.Combine(_directory,name);
            if(!File.Exists(p))throw new FileNotFoundException("Official bundled 7-Zip is missing.",p);
            RejectReparsePoint(p);
            using var stream=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Official 7-Zip hash mismatch: "+name);
        }
        return Path.Combine(_directory,"7z.exe");
    }
    public string GetToolDirectory()=>_directory;
    internal static void RejectReparsePoint(string path)
    {
        for(string? current=Path.GetFullPath(path);current is not null;current=Path.GetDirectoryName(current))
            if((Directory.Exists(current)||File.Exists(current))&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Reparse points are forbidden in archive paths.");
    }
}