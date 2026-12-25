/*
 * Static AwAUI port of Built-inPlugins/neo-bpsys-wpf.TeamJsonMaker (GPL-3.0),
 * upstream 27d200c337f938e8930b343eb35ee2c12aa6bc7f, author Zero PLFJY.
 * Original JSON model and minimum roster rules retained; file/JSON services are Native AOT.
 */
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;

namespace neo_bpsys_wpf.TeamJsonMaker;

public sealed class TeamJsonMakerMember
{
    public TeamJsonMakerMember(Camp camp)
    {
        if(!Enum.IsDefined(camp)) throw new ArgumentOutOfRangeException(nameof(camp));
        Camp=camp;
    }
    public string Name {get;set;}="";
    public Camp Camp {get;set;}
    public string? ImageUri {get;set;}
}

public sealed class TeamJsonMakerDocument
{
    public const string DefaultColor="#FF337FB9";
    public const int MinimumSurvivors=4,MinimumHunters=1,MaximumMembersPerCamp=256;
    public TeamJsonMakerDocument()
    {
        for(int i=0;i<MinimumSurvivors;i++)SurMemberList.Add(new(Camp.Sur));
        HunMemberList.Add(new(Camp.Hun));
    }
    public string Name {get;set;}="";
    private string colorHex=DefaultColor;
    public string ColorHex {get=>colorHex;set=>TrySetColor(value);}
    public List<TeamJsonMakerMember> SurMemberList{get;}=[];
    public List<TeamJsonMakerMember> HunMemberList{get;}=[];
    public string ImageUri{get;set;}="";
    public bool TrySetColor(string? value)
    {
        if(!ColorHelper.TryNormalizeHex(value,out var normalized))return false;
        colorHex=normalized;return true;
    }
    public IReadOnlyList<TeamJsonMakerMember> Members(Camp camp)=>Roster(camp);
    private List<TeamJsonMakerMember> Roster(Camp camp)=>camp switch{Camp.Sur=>SurMemberList,Camp.Hun=>HunMemberList,_=>throw new ArgumentOutOfRangeException(nameof(camp))};
    private static int Minimum(Camp camp)=>camp==Camp.Sur?MinimumSurvivors:MinimumHunters;
    public bool CanAdd(Camp camp)=>Roster(camp).Count<MaximumMembersPerCamp;
    public bool CanRemove(TeamJsonMakerMember member)=>Roster(member.Camp).Count>Minimum(member.Camp)&&Roster(member.Camp).Contains(member);
    public bool Add(Camp camp){if(!CanAdd(camp))return false;Roster(camp).Add(new(camp));return true;}
    public bool Remove(TeamJsonMakerMember member)=>CanRemove(member)&&Roster(member.Camp).Remove(member);
    internal void ReplaceMembers(Camp camp,List<TeamJsonMakerMember>? source)
    {
        if(source?.Count>MaximumMembersPerCamp)throw new JsonException("Roster exceeds supported size.");
        var target=Roster(camp);target.Clear();
        foreach(var member in source??[])
        {
            if(member is null)throw new JsonException("Invalid empty roster member.");
            member.Camp=camp;member.Name??="";target.Add(member);
        }
        while(target.Count<Minimum(camp))target.Add(new(camp));
    }
}

public sealed class TeamJsonMakerImported
{
    public string? Name{get;set;}
    public string? ColorHex{get;set;}
    public string? ImageUri{get;set;}
    public List<TeamJsonMakerMember>? SurMemberList{get;set;}
    public List<TeamJsonMakerMember>? HunMemberList{get;set;}
}

[JsonSourceGenerationOptions(WriteIndented=true,UseStringEnumConverter=true,GenerationMode=JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(TeamJsonMakerDocument))]
[JsonSerializable(typeof(TeamJsonMakerImported))]
internal partial class TeamJsonMakerJsonContext:JsonSerializerContext {}

public static class TeamJsonMakerFiles
{
    public const int MaximumBytes=2*1024*1024;
    public static TeamJsonMakerDocument Parse(string json)
    {
        if(string.IsNullOrWhiteSpace(json)||Encoding.UTF8.GetByteCount(json)>MaximumBytes)throw new JsonException("Empty or oversized team JSON.");
        var data=JsonSerializer.Deserialize(json,TeamJsonMakerJsonContext.Default.TeamJsonMakerImported)??throw new JsonException("Team JSON is null.");
        var document=new TeamJsonMakerDocument{Name=data.Name??"",ImageUri=data.ImageUri??"",ColorHex=ColorHelper.NormalizeHexOrDefault(data.ColorHex,TeamJsonMakerDocument.DefaultColor)};
        document.ReplaceMembers(Camp.Sur,data.SurMemberList);
        document.ReplaceMembers(Camp.Hun,data.HunMemberList);
        return document;
    }
    public static string Serialize(TeamJsonMakerDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        // Direct model access is retained for form binding; validate if another caller modified its roster.
        if(document.SurMemberList.Count<TeamJsonMakerDocument.MinimumSurvivors||document.SurMemberList.Count>TeamJsonMakerDocument.MaximumMembersPerCamp||
           document.HunMemberList.Count<TeamJsonMakerDocument.MinimumHunters||document.HunMemberList.Count>TeamJsonMakerDocument.MaximumMembersPerCamp||
           document.SurMemberList.Any(m=>m is null||m.Camp!=Camp.Sur)||document.HunMemberList.Any(m=>m is null||m.Camp!=Camp.Hun))
            throw new InvalidDataException("Invalid team roster.");
        string json=JsonSerializer.Serialize(document,TeamJsonMakerJsonContext.Default.TeamJsonMakerDocument);
        if(Encoding.UTF8.GetByteCount(json)>MaximumBytes)throw new InvalidDataException("Team JSON exceeds supported size.");
        return json;
    }
    public static async Task<TeamJsonMakerDocument> ImportFileAsync(string path,CancellationToken cancellationToken=default)
    {
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,FileOptions.Asynchronous|FileOptions.SequentialScan);
        if(stream.Length>MaximumBytes)throw new InvalidDataException("Team JSON exceeds supported size.");
        using var reader=new StreamReader(stream,Encoding.UTF8,true);
        return Parse(await reader.ReadToEndAsync(cancellationToken));
    }
    public static async Task ExportFileAsync(string path,string json,bool overwriteConfirmed,CancellationToken cancellationToken=default)
    {
        // Verify the selected document, but never dereference its logo or portrait URI.
        Parse(json);
        path=Path.GetFullPath(path);var folder=Path.GetDirectoryName(path)??throw new ArgumentException("Invalid path.",nameof(path));
        if(File.Exists(path)&&!overwriteConfirmed)throw new IOException("Target already exists: confirmation is required.");
        string temp=Path.Combine(folder,$".team-json-{Guid.NewGuid():N}.tmp");
        bool ownsTemp=false;
        try
        {
            await using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.Asynchronous))
            {
                ownsTemp=true;var bytes=Encoding.UTF8.GetBytes(json);await file.WriteAsync(bytes,cancellationToken);await file.FlushAsync(cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp,path,overwriteConfirmed);ownsTemp=false;
        }
        finally{if(ownsTemp&&File.Exists(temp))File.Delete(temp);}
    }
}
