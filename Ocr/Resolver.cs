using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NeoBPSys.AwAUI.Ocr;

public interface ISmartBpOcrTextResolver
{
    SmartBpNormalizedCharacter ResolveCharacterFromLine(string text, Camp camp, int slotIndex, string? provider = null);
}

/// <summary>Portable camp-scoped name matching, migrated from the upstream CharacterSelectionService.</summary>
public sealed partial class SmartBpOcrTextResolver : ISmartBpOcrTextResolver
{
    private readonly (string Name, Camp Camp, string Normalized)[] _catalog;
    public SmartBpOcrTextResolver(IEnumerable<(string Name, Camp Camp)> characters)
    {
        ArgumentNullException.ThrowIfNull(characters);
        _catalog = characters.Where(x=>!string.IsNullOrWhiteSpace(x.Name)).Distinct()
          .Select(x=>(x.Name,x.Camp,NormalizeForMatch(x.Name))).Where(x=>x.Item3.Length>0).ToArray();
    }
    public static SmartBpOcrTextResolver FromEmbeddedCatalog()
    {
        using var stream=typeof(SmartBpOcrTextResolver).Assembly.GetManifestResourceStream("NeoBPSys.Ocr.Assets.CharacterList.json")
           ?? throw new InvalidOperationException("Original character catalog missing.");
        using var d=JsonDocument.Parse(stream);
        var catalog=new List<(string,Camp)>();
        foreach(var item in d.RootElement.EnumerateObject())
            if(item.Value.TryGetProperty("Camp",out var camp) && Enum.TryParse<Camp>(camp.GetString(),out var c))
                catalog.Add((item.Name,c));
        return new(catalog);
    }
    public SmartBpNormalizedCharacter ResolveCharacterFromLine(string text, Camp camp, int slotIndex, string? provider = null)
    {
        var raw=text??string.Empty;
        var normalized=NormalizeForMatch(raw);
        SmartBpNormalizedCharacter Unresolved(double score,string mode,string reason)=>
          new(raw,null,camp,slotIndex,score,[reason],mode,false,reason);
        SmartBpNormalizedCharacter Resolved(string name,double score,string mode,bool safe,string reason)=>
          new(raw,name,camp,slotIndex,score,[reason],mode,safe,reason);

        if(SmartBpBusinessStateParser.IsUnselected(raw)) return Unresolved(1,"unselected","unselected slot");
        string[] markers=["等待中","屏蔽求生者","屏蔽监管者","禁用求生者","禁用监管者","选择求生者","选择监管者","求生者选择角色中","选择天赋中","天赋已锁定"];
        if(markers.Any(m=>normalized.Contains(NormalizeForMatch(m),StringComparison.Ordinal))) return Unresolved(0,"filtered-status","status or phase text");
        if(normalized.Length==0) return Unresolved(0,"unresolved","empty text");
        var cs=_catalog.Where(x=>x.Camp==camp).ToArray();
        var exact=cs.Where(c=>c.Name==raw.Trim()).ToArray();
        if(exact.Length==1) return Resolved(exact[0].Name,1,"exact",true,"exact camp-scoped match");
        if(exact.Length>1) return Unresolved(.89,"exact","ambiguous exact");
        exact=cs.Where(c=>c.Normalized==normalized).ToArray();
        if(exact.Length==1) return Resolved(exact[0].Name,1,"normalized-exact",true,"normalized exact camp-scoped match");
        if(exact.Length>1) return Unresolved(.89,"normalized-exact","ambiguous normalized");
        if(_catalog.Any(x=>x.Camp!=camp && x.Name==raw.Trim()))
            return Unresolved(1,"opposite-camp-exact-veto","opposite camp canonical match");
        var contains=cs.Where(c=>normalized.Length>=2&&c.Normalized.Length>=2&&
          (normalized.Contains(c.Normalized,StringComparison.Ordinal)||c.Normalized.Contains(normalized,StringComparison.Ordinal))).ToArray();
        if(contains.Length==1) return Resolved(contains[0].Name,.95,"contains",true,"unique contains camp-scoped match");
        if(contains.Length>1) return Unresolved(.89,"ambiguous","ambiguous contains");
        var shortCorrection=normalized.Length is >=2 and <=3 && normalized.All(IsCjk)
          ?cs.Where(c=>c.Normalized.Length==normalized.Length && c.Normalized.All(IsCjk) &&
             c.Normalized.Zip(normalized).Count(p=>p.First!=p.Second)==1).ToArray():[];
        if(shortCorrection.Length==1) return Resolved(shortCorrection[0].Name,.92,"short-name-correction",true,"unique short Chinese OCR correction");
        if(shortCorrection.Length>1) return Unresolved(.89,"ambiguous","ambiguous short correction");
        var scores=cs.Select(c=>(c.Name,Score:JaroWinkler(c.Normalized,normalized)))
            .OrderByDescending(x=>x.Score).ThenBy(x=>x.Name,StringComparer.Ordinal).ToArray();
        if(scores.Length==0) return Unresolved(0,"unresolved","empty camp");
        var best=scores[0]; var gap=best.Score-(scores.Length>1?scores[1].Score:0);
        if(best.Score>=.70 && gap>=.08) return Resolved(best.Name,best.Score,"jaro-winkler",best.Score>=.88,$"best {best.Score:0.00}; gap {gap:0.00}");
        return Unresolved(Math.Min(.89,best.Score),"unresolved","no unique candidate above threshold");
    }
    static double JaroWinkler(string a,string b)
    {
        if(a==b)return 1;
        if(a.Length==0||b.Length==0)return 0;
        int distance=Math.Max(0,Math.Max(a.Length,b.Length)/2-1);
        var am=new bool[a.Length];var bm=new bool[b.Length];int m=0;
        for(var i=0;i<a.Length;i++)
            for(var j=Math.Max(0,i-distance);j<Math.Min(i+distance+1,b.Length);j++)
                if(!bm[j] && a[i]==b[j]){am[i]=bm[j]=true;m++;break;}
        if(m==0)return 0;
        int k=0,t=0;
        for(int i=0;i<a.Length;i++)if(am[i]){while(!bm[k])k++;if(a[i]!=b[k++])t++;}
        var jaro=((double)m/a.Length+(double)m/b.Length+(m-t/2d)/m)/3;
        int prefix=0;while(prefix<Math.Min(4,Math.Min(a.Length,b.Length))&&a[prefix]==b[prefix])prefix++;
        return jaro>.7 ? jaro+Math.Min(.1,1d/Math.Max(a.Length,b.Length))*prefix*(1-jaro) : jaro;
    }
    static bool IsCjk(char x)=>x is >= '\u3400' and <= '\u9fff';
    public static string NormalizeText(string? value)=>string.IsNullOrWhiteSpace(value)?string.Empty:value.Normalize(NormalizationForm.FormKC).Trim();
    public static string NormalizeForMatch(string? value)=>NonWordRegex().Replace(NormalizeText(value),"").ToUpperInvariant();
    [GeneratedRegex(@"[\s\p{P}\p{S}]+",RegexOptions.CultureInvariant)]
    private static partial Regex NonWordRegex();
}

internal static class SmartBpBusinessStateParser
{
    public static bool IsUnselected(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var s=value.Trim();
        return s=="未选择"||s.Equals("unknown",StringComparison.OrdinalIgnoreCase)||s.Equals("null",StringComparison.OrdinalIgnoreCase);
    }
}
internal static class SmartBpOcrBpRecognitionService
{
    public static string ToRegionId(SmartBpRecognitionRegion region)=>region switch
    {
      SmartBpRecognitionRegion.PhaseTop=>"phase_top",SmartBpRecognitionRegion.TopCenterStatus=>"top_center_status",
      SmartBpRecognitionRegion.TopLeftStatus=>"top_left_status",SmartBpRecognitionRegion.LeftTop=>"left_top",
      SmartBpRecognitionRegion.RightTop=>"right_top",SmartBpRecognitionRegion.LeftBottom=>"left_bottom",
      SmartBpRecognitionRegion.RightBottom=>"right_bottom",_=>throw new ArgumentOutOfRangeException(nameof(region))
    };
}
