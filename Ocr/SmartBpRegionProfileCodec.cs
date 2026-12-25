using System.Text.Json;
namespace NeoBPSys.AwAUI.Ocr;
public static class SmartBpRegionProfileCodec
{
    static readonly string[] Required=Enum.GetValues<SmartBpRecognitionRegion>().Select(SmartBpOcrBpRecognitionService.ToRegionId).ToArray();
    public static void Validate(SmartBpRecognitionLayoutProfile p)
    {
        if(p.SchemaVersion!=1||string.IsNullOrWhiteSpace(p.Id)||p.Id.Length>128||string.IsNullOrWhiteSpace(p.BaseAspectRatio)||p.BaseAspectRatio.Length>32||p.Regions.Count!=Required.Length||Required.Any(k=>!p.Regions.ContainsKey(k)))
            throw new InvalidDataException("Invalid profile schema or missing region.");
        foreach(var r in p.Regions.Values)if(!double.IsFinite(r.X+r.Y+r.Width+r.Height)||r.X<0||r.Y<0||r.Width<.005||r.Height<.005||r.X+r.Width>1.000001||r.Y+r.Height>1.000001)
            throw new InvalidDataException("Region must stay within the image (minimum 0.5% size).");
    }
    public static SmartBpRecognitionLayoutProfile Read(Stream source)
    {
        using var doc=JsonDocument.Parse(source,new JsonDocumentOptions{MaxDepth=8});var v=doc.RootElement;
        var p=new SmartBpRecognitionLayoutProfile{SchemaVersion=v.GetProperty("SchemaVersion").GetInt32(),Id=v.GetProperty("Id").GetString()!,BaseAspectRatio=v.GetProperty("BaseAspectRatio").GetString()!};
        foreach(var item in v.GetProperty("Regions").EnumerateObject()){var q=item.Value;p.Regions.Add(item.Name,new(){X=q.GetProperty("X").GetDouble(),Y=q.GetProperty("Y").GetDouble(),Width=q.GetProperty("Width").GetDouble(),Height=q.GetProperty("Height").GetDouble()});}
        Validate(p);return p;
    }
    public static SmartBpRecognitionLayoutProfile ReadFile(string file)
    {var i=new FileInfo(file);if(!i.Exists||i.Length>64*1024)throw new InvalidDataException("Profile missing or exceeds 64KB.");using var input=i.OpenRead();return Read(input);}
    public static SmartBpRecognitionLayoutProfile Clone(SmartBpRecognitionLayoutProfile p)
    {Validate(p);return new(){SchemaVersion=p.SchemaVersion,Id=p.Id,BaseAspectRatio=p.BaseAspectRatio,Regions=p.Regions.ToDictionary(k=>k.Key,v=>new SmartBpRecognitionRegionRect{X=v.Value.X,Y=v.Value.Y,Width=v.Value.Width,Height=v.Value.Height})};}
    public static SmartBpRecognitionRegionRect Edit(SmartBpRecognitionRegionRect old,double x,double y,double width,double height)
    {
        if(!double.IsFinite(x+y+width+height))throw new InvalidDataException("Non-finite region.");
        width=Math.Clamp(width,.005,1);height=Math.Clamp(height,.005,1);
        return new(){X=Math.Clamp(x,0,1-width),Y=Math.Clamp(y,0,1-height),Width=width,Height=height};
    }
    public static void SaveNew(string file,SmartBpRecognitionLayoutProfile p)
    {
      Validate(p);using var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
      using var writer=new Utf8JsonWriter(stream,new JsonWriterOptions{Indented=true});writer.WriteStartObject();writer.WriteNumber("SchemaVersion",1);writer.WriteString("Id",p.Id);writer.WriteString("BaseAspectRatio",p.BaseAspectRatio);writer.WriteStartObject("Regions");
      foreach(var k in Required){var r=p.Regions[k];writer.WriteStartObject(k);writer.WriteNumber("X",r.X);writer.WriteNumber("Y",r.Y);writer.WriteNumber("Width",r.Width);writer.WriteNumber("Height",r.Height);writer.WriteEndObject();}
      writer.WriteEndObject();writer.WriteEndObject();writer.Flush();
    }
    public static string Id(SmartBpRecognitionRegion region)=>SmartBpOcrBpRecognitionService.ToRegionId(region);
}
