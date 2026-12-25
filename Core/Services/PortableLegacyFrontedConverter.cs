using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>Portable v2 frontend geometry/style conversion using the upstream explicit legacy blueprints
/// and actual v3 window-centric default layouts. Never resolves arbitrary old absolute image paths.</summary>
public sealed class PortableLegacyFrontedConverter(string templateDirectory)
{
    private readonly string _templates=Path.GetFullPath(templateDirectory);
    private static readonly Dictionary<string,string?> FileMap=new(StringComparer.OrdinalIgnoreCase)
    {
        ["BpWindowConfig-BaseCanvas.json"]="BpWindow",["CutSceneWindowConfig-BaseCanvas.json"]="CutSceneWindow",
        ["GameDataWindowConfig-BaseCanvas.json"]="GameDataWindow",["ScoreSurWindowConfig-BaseCanvas.json"]="ScoreSurWindow",
        ["ScoreHunWindowConfig-BaseCanvas.json"]="ScoreHunWindow",["ScoreGlobalWindowConfig-BaseCanvas.json"]="ScoreGlobalWindow",
        ["WidgetsWindowConfig-BpOverViewCanvas.json"]="BpOverviewWindow",["WidgetsWindowConfig-MapV2Canvas.json"]="MapV2Window",
        ["WidgetsWindowConfig-MapBpCanvas.json"]=null
    };
    private static readonly Dictionary<string,(double W,double H,string Section,string? Size,string Background,string? Color,string? Transparency)> WindowMap=new()
    {
        ["BpWindow"]=(1440,810,"BpWindowSettings","WindowSize","BgImageUri","BackgroundColor","AllowsWindowTransparency"),
        ["CutSceneWindow"]=(1440,810,"CutSceneWindowSettings","WindowSize","BgUri",null,null),
        ["GameDataWindow"]=(1440,810,"GameDataWindowSettings","WindowSize","BgImageUri",null,null),
        ["ScoreSurWindow"]=(480,152,"ScoreWindowSettings","ScoreInGameWindowSize","SurScoreBgImageUri",null,null),
        ["ScoreHunWindow"]=(480,152,"ScoreWindowSettings","ScoreInGameWindowSize","HunScoreBgImageUri",null,null),
        ["ScoreGlobalWindow"]=(1440,195,"ScoreWindowSettings","ScoreGlobalWindowSize","GlobalScoreBgImageUri","ScoreGlobalWindowBackgroundColor","AllowsScoreGlobalWindowTransparency"),
        ["BpOverviewWindow"]=(1132,182,"WidgetsWindowSettings",null,"BpOverviewBgUri","BackgroundColor","AllowsWindowTransparency"),
        ["MapV2Window"]=(1440,160,"WidgetsWindowSettings",null,"MapBpV2BgUri","BackgroundColor","AllowsWindowTransparency")
    };
    private static JsonArray LoadBlueprints()
    {
        using var stream=typeof(PortableLegacyFrontedConverter).Assembly.GetManifestResourceStream("NeoBPSys.LegacyBlueprintTable.json")
            ??throw new InvalidDataException("Missing original blueprint mapping.");
        return JsonNode.Parse(stream)!.AsArray();
    }
    private sealed record Blueprint(string Legacy,string Target,string Kind,string? Type,string? Style,string? Binding,JsonArray Geometry,JsonArray Args);
    private static Blueprint BlueprintFrom(JsonNode value)=>new(
        Text(value["legacy"])!,Text(value["target"])!,Text(value["kind"])!,Text(value["controlType"]),Text(value["style"]),Text(value["binding"]),
        value["geometry"]!.AsArray(),value["args"]!.AsArray());

    public async Task<string?> ConvertAsync(LegacyV2MigrationInput input,CancellationToken token=default)
    {
        var layouts=new JsonArray();var resources=new JsonArray();var diagnostics=new JsonArray();
        var config=JsonNode.Parse(await File.ReadAllTextAsync(input.CopiedConfigPath,token))!.AsObject();
        var blueprintTable=LoadBlueprints();
        var source=input.CopiedSourceDirectory;
        var output=input.FrontedOutputDirectory;
        var layoutDir=Path.Combine(output,"FrontedLayouts");Directory.CreateDirectory(layoutDir);
        var resourceDir=Path.Combine(output,"resources");Directory.CreateDirectory(resourceDir);
        var resourceCache=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var selectedResources=Directory.Exists(Path.Combine(source,"resources"))
            ?Directory.EnumerateFiles(Path.Combine(source,"resources"),"*",SearchOption.TopDirectoryOnly).ToDictionary(p=>Path.GetFileName(p)!,p=>p,StringComparer.OrdinalIgnoreCase)
            :new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        string? ResolveResource(string? value,string kind)
        {
            if(string.IsNullOrWhiteSpace(value)) return null;
            var cleaned=value.Replace((char)92,'/');
            var resourceMarker=cleaned.IndexOf("Resources/",StringComparison.OrdinalIgnoreCase);
            if(resourceMarker>=0)
            {
                var rel=cleaned[resourceMarker..];
                if(!rel.Split('/').Any(part=>part is "." or ".." or "")) return rel;
            }
            var baseName=cleaned.Split('/').LastOrDefault();
            if(baseName is null||!selectedResources.TryGetValue(baseName,out var selected))
            { diagnostics.Add((JsonNode?)JsonValue.Create("Unselected/missing legacy image retained only in source backup: "+value));return null; }
            if(resourceCache.TryGetValue(selected,out var stored)) return stored;
            var hash=System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(selected)));
            var relative="resources/"+hash[..20].ToLowerInvariant()+Path.GetExtension(baseName).ToLowerInvariant();
            File.Copy(selected,Path.Combine(output,relative),true);
            var uri="bpui://"+input.PackageId+"/"+relative;
            resources.Add((JsonNode)new JsonObject{["Id"]=hash[..20],["Kind"]=kind,["Path"]=relative,["Uri"]=uri,["Sha256"]=hash});
            resourceCache[selected]=uri;return uri;
        }
        foreach(var file in Directory.EnumerateFiles(source,"*Config-*.json",SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            var fileName=Path.GetFileName(file);
            if(!FileMap.TryGetValue(fileName,out var window))
            {diagnostics.Add((JsonNode?)JsonValue.Create("Unknown legacy layout not converted: "+fileName));continue;}
            if(window is null){diagnostics.Add((JsonNode?)JsonValue.Create("MapBpV1 removed in original v3 converter; preserved source only."));continue;}
            var selected=JsonNode.Parse(await File.ReadAllTextAsync(file,token))!.AsObject();
            var template=JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(_templates,window+".json"),token))!.AsObject();
            var win=template["WindowSettings"]!.AsObject();var canvas=template["CanvasSettings"]!.AsObject();
            var controlLayout=template["ControlLayout"]!.AsObject();
            var originalControls=controlLayout["Controls"]!.AsObject();
            var controls=new JsonObject();
            var blueprints=blueprintTable.Where(n=>Text(n?["window"])==window).Select(n=>BlueprintFrom(n!)).ToArray();
            foreach(var bp in blueprints.Where(b=>b.Kind is not ("Folded" or "Removed" or "Unsupported")))
            {
                var node=originalControls[bp.Target]?.DeepClone()?.AsObject()??CreateMissingControl(window,bp,originalControls);
                for(int i=0;i<Math.Min(4,bp.Geometry.Count);i++)
                    node[new[]{"Left","Top","Width","Height"}[i]]=bp.Geometry[i]?.DeepClone();
                // Original controls must use the original legacy blueprint binding, not the newer default template binding.
                if(bp.Binding is not null)
                {
                    if(bp.Type=="Text") node["TextBinding"]=new JsonObject{["Sources"]=new JsonArray(new JsonObject{["Path"]=bp.Binding}),["JoinSeparator"]="",["NullText"]="",["FallbackText"]=""};
                    else node["BindingPath"]=bp.Binding;
                }
                foreach(var arg in bp.Args.Select(Text).Where(a=>a is not null)) ApplyNamedArgument(node,arg!);
                node["Visibility"]="Visible";
                if(bp.Style is not null) ApplyTextStyle(node,GetStyle(config,bp.Style),"",diagnostics,bp.Style);
                if(bp.Kind=="MapV2")
                {
                    ApplyTextStyle(node,GetStyle(config,"WidgetsWindow.MapBpV2_MapName"),"MapName",diagnostics,bp.Legacy);
                    ApplyTextStyle(node,GetStyle(config,"WidgetsWindow.MapBpV2_TeamName"),"TeamName",diagnostics,bp.Legacy);
                    ApplyTextStyle(node,GetStyle(config,"WidgetsWindow.MapBpV2_CampWords"),"CampName",diagnostics,bp.Legacy);
                }
                controls[bp.Target]=node;
            }
            var consumed=new HashSet<string>(StringComparer.Ordinal);
            if(window=="ScoreGlobalWindow") ApplyScoreCells(controls,selected,consumed,diagnostics);
            foreach(var (name,value) in selected)
            {
                if(consumed.Contains(name))continue;
                var matches=blueprints.Where(b=>b.Legacy==name).ToArray();
                if(matches.Length==0)
                {
                    var normalized=NormalizeName(name);
                    matches=blueprints.Where(b=>NormalizeName(b.Legacy)==normalized).ToArray();
                    if(matches.Length==1)diagnostics.Add((JsonNode?)JsonValue.Create("Normalized legacy control alias: "+name+" -> "+matches[0].Legacy));
                }
                if(matches.Length==0){diagnostics.Add((JsonNode?)JsonValue.Create("Unmapped legacy control retained in backup: "+window+"/"+name));continue;}
                foreach(var bp in matches)
                {
                    if(bp.Kind=="Folded"){diagnostics.Add((JsonNode?)JsonValue.Create("Folded lock/picking overlay: "+name+" -> "+bp.Target+"; independent geometry not representable by upstream v3."));continue;}
                    if(bp.Kind is "Removed" or "Unsupported")continue;
                    if(controls[bp.Target] is JsonObject control && value is JsonObject geometry)ApplyGeometry(control,geometry);
                }
            }
            var dimensions=WindowMap[window];var settings=GetObject(config,dimensions.Section);
            win["WindowWidth"]=dimensions.W;win["WindowHeight"]=dimensions.H;win["AllowsTransparency"]=true;win["BackgroundColor"]="#00000000";win["Topmost"]=false;win["ViewboxStretch"]="Fill";
            canvas["CanvasWidth"]=dimensions.W;canvas["CanvasHeight"]=dimensions.H;canvas["EnableBoModeStates"]=false;canvas["BoModeStates"]=new JsonObject();
            if(dimensions.Size is not null&&GetObject(settings,dimensions.Size) is JsonObject size)
            {
                if(Number(size["Width"]) is double width&&width>0&&width<=16384)win["WindowWidth"]=width;
                if(Number(size["Height"]) is double height&&height>0&&height<=16384)win["WindowHeight"]=height;
            }
            if(dimensions.Transparency is not null&&GetValue(settings,dimensions.Transparency) is JsonValue tr&&tr.TryGetValue<bool>(out var transparent))
            { win["AllowsTransparency"]=transparent;if(!transparent)win["BackgroundColor"]="#FF000000"; }
            if(dimensions.Color is not null&&ValidColor(Text(GetValue(settings,dimensions.Color))) is string bgColor)win["BackgroundColor"]=bgColor;
            if(ResolveResource(Text(GetValue(settings,dimensions.Background)),"Background") is string bg)canvas["BackgroundImage"]=bg;
            foreach(var (name,raw) in controls)
            {
                if(raw is not JsonObject control)continue;
                var lockAvailable=control["Lockable"] is JsonValue lockFlag&&lockFlag.TryGetValue<bool>(out var lockOn)&&lockOn;
                var borderAvailable=control["PickingBorderAvailable"] is JsonValue borderFlag&&borderFlag.TryGetValue<bool>(out var borderOn)&&borderOn;
                if(lockAvailable&&ResolveResource(Text(GetValue(settings,name.Contains("GlobalBan",StringComparison.Ordinal)?"GlobalBanLockImageUri":"CurrentBanLockImageUri")),"UiElement") is string lockUri)control["LockImagePath"]=lockUri;
                if(borderAvailable&&ResolveResource(Text(GetValue(settings,"PickingBorderImageUri")),"UiElement") is string borderUri)control["PickingBorderImagePath"]=borderUri;
                if(window=="MapV2Window"&&ResolveResource(Text(GetValue(settings,"MapBpV2PickingBorderImageUri")),"UiElement") is string mapBorderUri)control["PickingBorderImagePath"]=mapBorderUri;
                if(window=="CutSceneWindow"&&Text(control["ControlType"])=="TalentTraitDisplay"&&GetValue(settings,"IsBlackTalentAndTraitEnable") is JsonValue black&&black.TryGetValue<bool>(out var b)&&b)control["Color"]="#FF000000";
                if(window=="ScoreGlobalWindow"&&Text(control["ControlType"])=="GlobalScoreRow"&&GetValue(settings,"IsCampIconBlackVerEnabled") is JsonValue icon&&icon.TryGetValue<bool>(out var blackIcon)&&blackIcon)control["CampIconColor"]="Black";
            }
            controlLayout["Controls"]=controls;controlLayout["RequiredPlugins"]=new JsonArray();
            if(window=="ScoreGlobalWindow"&&ResolveResource(Text(GetValue(settings,"GlobalScoreBgImageUriBo3")),"Background") is string bo3Background)
            {
                canvas["EnableBoModeStates"]=true;
                canvas["BoModeStates"]=new JsonObject{["Bo3"]=new JsonObject{["BackgroundImage"]=bo3Background,["Controls"]=controls.DeepClone(),["RequiredPlugins"]=new JsonArray()}};
            }
            var path=Path.Combine(layoutDir,window+".json");
            await File.WriteAllTextAsync(path,template.ToJsonString(),token);
            layouts.Add((JsonNode)new JsonObject{["Window"]=window,["Path"]="FrontedLayouts/"+window+".json"});
        }
        if(layouts.Count==0)throw new InvalidDataException("No supported selected v2 fronted layouts.");
        var manifest=new JsonObject{["Format"]="neo-bpsys-bpui",["FormatVersion"]=3,["LayoutModel"]="WindowCentric",["LayoutSchemaVersion"]=3,
            ["PackageId"]=input.PackageId,["Name"]="Converted v2 layout",["Description"]="Converted from explicitly selected legacy source copies.",
            ["Content"]=new JsonObject{["Layouts"]=layouts,["CustomWindows"]=new JsonArray(),["Resources"]=resources}};
        var manifestPath=Path.Combine(output,"manifest.json");await File.WriteAllTextAsync(manifestPath,manifest.ToJsonString(),token);
        await File.WriteAllTextAsync(Path.Combine(output,"conversion-diagnostics.json"),diagnostics.ToJsonString(),token);
        using(var stream=File.Create(Path.Combine(output,"converted.bpui")))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(manifestPath,"manifest.json",CompressionLevel.Optimal);
            foreach(var file in Directory.EnumerateFiles(layoutDir))zip.CreateEntryFromFile(file,"FrontedLayouts/"+Path.GetFileName(file),CompressionLevel.Optimal);
            foreach(var file in Directory.EnumerateFiles(resourceDir))zip.CreateEntryFromFile(file,"resources/"+Path.GetFileName(file),CompressionLevel.Optimal);
        }
        return manifestPath;
    }

    private static JsonObject CreateMissingControl(string window,Blueprint bp,JsonObject templates)
    {
        if(window!="CutSceneWindow")throw new InvalidDataException("Missing mapped control "+window+"/"+bp.Target);
        if(bp.Target=="HunTeamMajorPoint")return templates["SurTeamMajorPoint"]!.DeepClone().AsObject();
        if(bp.Target=="MapMask")return new JsonObject{["ControlType"]="Rectangle",["FillColor"]="#FF000000",["Color"]="#FF000000",["ZIndex"]=0};
        if(bp.Target=="GameProgress")return new JsonObject{["ControlType"]="GameProgressText",["FontFamily"]="pack://application:,,,/Assets/Fonts/#Noto Sans",["FontSize"]=22,["FontWeight"]="Normal",["Color"]="#FFFFFFFF",["HorizontalAlignment"]="Center",["VerticalAlignment"]="Center",["TextAlignment"]="Center",["ZIndex"]=1};
        throw new InvalidDataException("Missing mapped control "+bp.Target);
    }
    private static void ApplyNamedArgument(JsonObject node,string argument)
    {
        var separator=argument.IndexOf(':');if(separator<0)return;
        string key=argument[..separator].Trim(), value=argument[(separator+1)..].Trim();
        if(key=="targetName"||key=="specialProperties")return;
        if(key=="staticText"){if(value.StartsWith('"'))node["Text"]=JsonNode.Parse(value);return;}
        if(key=="sizingMode"){node["SizingMode"]=value.Split('.').Last();return;}
        var property=char.ToUpperInvariant(key[0])+key[1..];
        if(key is "zIndex" or "contentMarginLeft" or "contentMarginTop" or "contentMarginRight" or "contentMarginBottom" or "cornerRadius" or "clipToBounds" or "horizontalAlignment" or "verticalAlignment" or "textAlignment" or "textWrapping" or "stretch")
            try{node[property]=JsonNode.Parse(value);}catch(JsonException){}
    }
    private static JsonObject? GetStyle(JsonObject root,string key)
    {
        var parts=key.Split('.',2);if(parts.Length!=2)return null;
        return GetObject(GetObject(GetObject(root,parts[0]+"Settings"),"TextSettings"),parts[1]);
    }
    private static void ApplyTextStyle(JsonObject target,JsonObject? style,string prefix,JsonArray diagnostics,string key)
    {
        if(style is null)return;
        var family=Text(GetValue(style,"FontFamilySite"));
        if(!string.IsNullOrWhiteSpace(family))
        {
            if(family.StartsWith("./#",StringComparison.Ordinal))family="pack://application:,,,/Assets/Fonts/#"+family[3..];
            else if(family.StartsWith('#'))family="pack://application:,,,/Assets/Fonts/"+family;
            else if(family=="Noto Sans")family="pack://application:,,,/Assets/Fonts/#Noto Sans";
            target[prefix+"FontFamily"]=family;
        }
        if(Number(GetValue(style,"FontSize")) is double size&&size>0&&size<=1000)target[prefix+"FontSize"]=size;
        if(ValidColor(Text(GetValue(style,"Color"))) is string color)target[prefix+"Color"]=color;
        var weight=GetValue(style,"FontWeight");
        var weightText=Text(weight);
        if(weightText is null&&Number(weight) is double numeric)weightText=numeric switch{<=100=>"Thin",<=200=>"ExtraLight",<=300=>"Light",<=400=>"Normal",<=500=>"Medium",<=600=>"SemiBold",<=700=>"Bold",<=800=>"ExtraBold",_=>"Black"};
        if(weightText is "Thin" or "ExtraLight" or "Light" or "Normal" or "Medium" or "SemiBold" or "Bold" or "ExtraBold" or "Black" or "ExtraBlack")target[prefix+"FontWeight"]=weightText;
        else if(weight is not null)diagnostics.Add((JsonNode?)JsonValue.Create("Unsupported font weight: "+key));
    }
    private static void ApplyGeometry(JsonObject node,JsonObject geometry)
    {
        foreach(var name in new[]{"Left","Top","Width","Height"})
            if(Number(GetValue(geometry,name)) is double value&&Math.Abs(value)<=65536&&(name is "Left" or "Top"||value>=0))node[name]=Math.Round(value,2,MidpointRounding.AwayFromZero);
    }
    private static void ApplyScoreCells(JsonObject controls,JsonObject positions,HashSet<string> consumed,JsonArray diagnostics)
    {
        foreach(var team in new[]{"Home","Away"})
        {
            var row=controls[team+"GlobalScoreRow"]?.AsObject();if(row is null)continue;
            var matches=new List<(int Game,bool Extra,string Half,JsonObject Geometry)>();
            foreach(var (name,value) in positions)
            {
                var match=Regex.Match(name,@"^(HomeTeam|AwayTeam|MainTeam|Away)Game([1-5])(Overtime|Extra)?(FirstHalf|SecondHalf)$",RegexOptions.CultureInvariant);
                if(!match.Success||value is not JsonObject geometry)continue;
                var camp=match.Groups[1].Value.StartsWith("Away",StringComparison.Ordinal)?"Away":"Home";
                if(camp!=team)continue;
                consumed.Add(name);
                matches.Add((int.Parse(match.Groups[2].Value),match.Groups[3].Success,match.Groups[4].Value,geometry));
            }
            if(matches.Count==0)continue;
            var first=matches.FirstOrDefault(m=>m.Game==1&&!m.Extra&&m.Half=="FirstHalf");
            var left=Number(first.Geometry?["Left"])??matches.Select(m=>Number(m.Geometry["Left"])).Where(v=>v.HasValue).DefaultIfEmpty(Number(row["Left"])??0).Min()!.Value;
            var tops=matches.Select(m=>Number(m.Geometry["Top"])).Where(v=>v.HasValue).Select(v=>v!.Value).OrderBy(v=>v).ToArray();
            var top=Number(first.Geometry?["Top"])??(tops.Length>0?tops[tops.Length/2]:Number(row["Top"])??0);
            row["Left"]=left;row["Top"]=top;
            var old=row["Cells"]?.AsArray()??new JsonArray();var cells=new JsonArray();
            double overallWidth=Number(row["Width"])??0,overallHeight=Number(row["Height"])??0;
            foreach(var m in matches.OrderBy(m=>m.Game).ThenBy(m=>m.Extra).ThenBy(m=>m.Half))
            {
                var id="Game"+m.Game+(m.Extra?"Overtime":"")+m.Half;
                var cell=old.FirstOrDefault(n=>Text(n?["Id"])==id)?.DeepClone()?.AsObject()??
                    new JsonObject{["Id"]=id,["GameNumber"]=m.Game,["GameKind"]=m.Extra?"Overtime":"Normal",["HalfKind"]=m.Half,["Width"]=75,["Height"]=32,["Visibility"]="Visible"};
                if(Number(m.Geometry["Left"]) is double x)cell["X"]=x-left;
                if(Number(m.Geometry["Top"]) is double y)cell["Y"]=y-top;
                if(Number(m.Geometry["Width"]) is double width&&width>=0)cell["Width"]=width;
                if(Number(m.Geometry["Height"]) is double height&&height>=0)cell["Height"]=height;
                overallWidth=Math.Max(overallWidth,(Number(cell["X"])??0)+(Number(cell["Width"])??0));
                overallHeight=Math.Max(overallHeight,(Number(cell["Y"])??0)+(Number(cell["Height"])??0));
                cells.Add((JsonNode)cell);
            }
            row["Cells"]=cells;row["Width"]=overallWidth;row["Height"]=overallHeight;
            diagnostics.Add((JsonNode?)JsonValue.Create("Aggregated legacy half-score geometry: "+team+" -> "+team+"GlobalScoreRow"));
        }
    }
    private static string NormalizeName(string name)=>string.Concat(name.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
    private static string? Text(JsonNode? node)=>node is JsonValue v&&v.TryGetValue<string>(out var text)?text:null;
    private static double? Number(JsonNode? node)=>node is JsonValue v&&v.TryGetValue<double>(out var number)&&double.IsFinite(number)?number:null;
    private static JsonNode? GetValue(JsonObject? obj,string? key)=>obj is null||key is null?null:obj.FirstOrDefault(p=>p.Key.Equals(key,StringComparison.OrdinalIgnoreCase)).Value;
    private static JsonObject? GetObject(JsonObject? obj,string? key)=>GetValue(obj,key) as JsonObject;
    private static string? ValidColor(string? color)=>color is not null&&(color.Length==7||color.Length==9)&&color[0]=='#'&&color[1..].All(Uri.IsHexDigit)?(color.Length==7?"#FF"+color[1..]:color):null;
}