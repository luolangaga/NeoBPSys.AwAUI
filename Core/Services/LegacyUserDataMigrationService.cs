/* GPL-3.0 migration adapter for PLFJY/neo-bpsys-wpf at 27d200c. */
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
namespace neo_bpsys_wpf.Core.Services;
public sealed record LegacyUserDataDetection(bool HasLegacyData,bool Completed,IReadOnlyList<string> Categories);
public enum LegacyUserDataMigrationPhase { Scanning,Copying,Converting,Committing,RollingBack,Completed }
public enum LegacyUserDataMigrationStatus { NoData,Declined,AlreadyCompleted,Completed,Cancelled,Failed }
public sealed record LegacyUserDataMigrationProgress(LegacyUserDataMigrationPhase Phase,int FilesCompleted,int FilesTotal,long BytesCompleted,long BytesTotal,string? RelativePath=null);
public sealed record LegacyUserDataMigrationResult(LegacyUserDataMigrationStatus Status,bool SettingsApplied,int FilesCopied,IReadOnlyList<string> Conflicts,string? ReportPath,string? Error=null);
internal sealed record LegacyMigrationEntry(string Root,string Relative,string Sha256,long Length,int Index,bool Prepared);
internal sealed record LegacyMigrationJournal(string Id,List<LegacyMigrationEntry> Entries);
internal sealed record LegacyMigrationReport(string Id,DateTimeOffset CompletedUtc,bool SettingsApplied,int FilesCopied,List<string> Conflicts,List<string> Notes);
[JsonSourceGenerationOptions(WriteIndented=true,GenerationMode=JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(LegacyMigrationJournal))]
[JsonSerializable(typeof(LegacyMigrationReport))]
internal partial class LegacyUserMigrationJsonContext:JsonSerializerContext {}
public sealed class LegacyUserDataMigrationService
{
 public const string ControlDirectory="LegacyUserMigration",CompletedFileName="completed.json";
 const int MaxFiles=20000;const long MaxTotalBytes=8L*1024*1024*1024,MaxFileBytes=1024L*1024*1024,MaxJsonBytes=16L*1024*1024;
 readonly string oldData,oldOut,newData,newOut,control,marker,journalPath;
 readonly StringComparison cmp=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
 readonly StringComparer comparer=OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
 public Action<string>? ValidateFrontedPackage{get;set;}
 public Action<string>? ValidateOcrProfile{get;set;}
 public string? TemplateDirectory{get;set;}
 public LegacyUserDataMigrationService(string oldAppData,string oldOutput,string newAppData,string newOutput){
  oldData=Normalize(oldAppData);oldOut=Normalize(oldOutput);newData=Normalize(newAppData);newOut=Normalize(newOutput);
  foreach(var old in new[]{oldData,oldOut})foreach(var dest in new[]{newData,newOut})
   if(Within(old,dest)||Within(dest,old))throw new ArgumentException("Source/destination roots must be separate.");
  if(Within(newData,newOut)||Within(newOut,newData))throw new ArgumentException("New roots must be separate.");
  control=Safe(newData,ControlDirectory);marker=Safe(control,CompletedFileName);journalPath=Safe(control,"journal.json");
 }
 public static LegacyUserDataMigrationService ForCurrentUser()=>new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),AppConstants.AppName),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),AppConstants.AppName),AppConstants.AppDataPath,AppConstants.AppOutputPath);
 // Detection intentionally performs existence tests only, not old file content reads.
 public LegacyUserDataDetection Detect(){
  List<string> categories=[];
  if(File.Exists(Path.Combine(oldData,"Config.json")))categories.Add("应用设置");
  if(Directory.Exists(Path.Combine(oldData,"FrontedLayouts"))||Directory.Exists(Path.Combine(oldData,"FrontedLayoutPackages")))categories.Add("前台布局及资源");
  if(Directory.Exists(Path.Combine(oldData,"SmartBp")))categories.Add("智慧 BP 配置");
  if(File.Exists(Path.Combine(oldData,"PluginStatus.json"))||Directory.Exists(Path.Combine(oldData,"PluginConfigs")))categories.Add("插件配置");
  if(File.Exists(Path.Combine(oldData,"TutorialState.json")))categories.Add("产品导览完成状态");
  if(Directory.Exists(Path.Combine(oldData,"Plugins","3DViewerIDV")))categories.Add("3DViewerIDV 场景与模型设置");
  if(Directory.Exists(oldData)&&categories.Count==0)categories.Add("旧版应用数据");
  if(Directory.Exists(oldOut))categories.Add("比赛档案、队伍文件和导出资源");
  return new(categories.Count>0,File.Exists(marker),categories);
 }
 sealed record Source(string Kind,string Relative,string Path,long Length);
 sealed record Planned(string Kind,string Relative,string Source);
 public Task<LegacyUserDataMigrationResult> MigrateAsync(bool confirmed,IProgress<LegacyUserDataMigrationProgress>? progress=null,CancellationToken cancellationToken=default)=>
  !confirmed?Task.FromResult(new LegacyUserDataMigrationResult(LegacyUserDataMigrationStatus.Declined,false,0,[],null)):Task.Run(()=>RunAsync(progress,cancellationToken),CancellationToken.None);
 async Task<LegacyUserDataMigrationResult> RunAsync(IProgress<LegacyUserDataMigrationProgress>? progress,CancellationToken token)
 {
  List<string> notes=[],conflicts=[];string id=Guid.NewGuid().ToString("N");string scratch=Safe(control,"stage-"+id);
  LegacyMigrationJournal? transaction=null;bool settingsApplied=false;int copied=0;FileStream? heldLock=null;
  try{
   token.ThrowIfCancellationRequested();var detection=Detect();
   if(!detection.HasLegacyData&&!File.Exists(journalPath)&&!detection.Completed)return new(LegacyUserDataMigrationStatus.NoData,false,0,[],null);
   Guard(newData);Guard(newOut);Directory.CreateDirectory(control);Guard(control);
   string lockPath=Safe(control,"migration.lock");Guard(lockPath);heldLock=new FileStream(lockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
   if(File.Exists(marker)){
    Guard(marker);var previous=JsonSerializer.Deserialize(await File.ReadAllTextAsync(marker,token),LegacyUserMigrationJsonContext.Default.LegacyMigrationReport)??throw new InvalidDataException("Invalid completion marker.");
    try{if(File.Exists(journalPath)){var j=ReadJournal(false);if(j.Id==previous.Id){CleanupStages(j.Id);File.Delete(journalPath);}}}catch(Exception cleanup)when(cleanup is IOException or UnauthorizedAccessException or InvalidDataException){}
    return new(LegacyUserDataMigrationStatus.AlreadyCompleted,previous.SettingsApplied,previous.FilesCopied,previous.Conflicts,marker);
   }
   if(File.Exists(journalPath)){
    progress?.Report(new(LegacyUserDataMigrationPhase.RollingBack,0,0,0,0));
    var previous=ReadJournal();Rollback(previous,notes);CleanupStages(previous.Id);File.Delete(journalPath);
   }
   Guard(oldData);Guard(oldOut);progress?.Report(new(LegacyUserDataMigrationPhase.Scanning,0,0,0,0));
   var sources=Scan(notes,token);if(sources.Count==0)return new(LegacyUserDataMigrationStatus.NoData,false,0,[],null);
   Directory.CreateDirectory(scratch);transaction=new(id,[]);WriteJournal(transaction);var raw=Safe(scratch,"raw");Directory.CreateDirectory(raw);
   long total=sources.Sum(s=>s.Length),processed=0,lastCopyReport=System.Diagnostics.Stopwatch.GetTimestamp();int count=0;
   foreach(var item in sources){
    token.ThrowIfCancellationRequested();string dest=Safe(raw,item.Kind+"/"+item.Relative);
    await CopyAsync(item.Path,dest,item.Length,n=>{processed+=n;if(System.Diagnostics.Stopwatch.GetElapsedTime(lastCopyReport)>=TimeSpan.FromMilliseconds(50)){lastCopyReport=System.Diagnostics.Stopwatch.GetTimestamp();progress?.Report(new(LegacyUserDataMigrationPhase.Copying,count,sources.Count,processed,total,item.Kind+"/"+item.Relative));}},token);
    count++;progress?.Report(new(LegacyUserDataMigrationPhase.Copying,count,sources.Count,processed,total,item.Kind+"/"+item.Relative));
   }
   progress?.Report(new(LegacyUserDataMigrationPhase.Converting,count,sources.Count,processed,total));
   var planned=await PrepareTargets(raw,scratch,id,sources,notes,token);
   List<LegacyMigrationEntry> entries=transaction.Entries;var reserved=new HashSet<string>(comparer);
   foreach(var plan in planned){
    token.ThrowIfCancellationRequested();Guard(plan.Source);
    string root=plan.Kind=="Data"?newData:newOut,relative=plan.Relative,destination=Safe(root,relative);Guard(destination);
    string sha=Hash(plan.Source);long length=new FileInfo(plan.Source).Length;
    if(File.Exists(destination)&&Hash(destination)==sha){notes.Add("Identical existing file: "+plan.Kind+"/"+relative);continue;}
    if(File.Exists(destination)||Directory.Exists(destination)||!reserved.Add(plan.Kind+"/"+relative)){
     conflicts.Add(plan.Kind+"/"+relative);relative=ControlDirectory+"/Conflicts/"+id+"/"+plan.Kind+"/"+relative;root=newData;destination=Safe(root,relative);Guard(destination);
     if(File.Exists(destination)||Directory.Exists(destination)||!reserved.Add("Data/"+relative))throw new IOException("Conflict destination exists.");
    }
    entries.Add(new(root==newData?"Data":"Output",relative,sha,length,entries.Count,false));
    await CopyAsync(plan.Source,Temp(root,id,entries.Count-1),length,null,token);
   }
   transaction=new(id,entries);WriteJournal(transaction);
   long committedBytes=0,totalCommit=entries.Sum(x=>x.Length);
   for(int k=0;k<entries.Count;k++){
    token.ThrowIfCancellationRequested();var entry=entries[k];var root=entry.Root=="Data"?newData:newOut;
    var destination=Safe(root,entry.Relative);var temp=Temp(root,id,entry.Index);
    Guard(destination);Guard(temp);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("Destination changed during migration.");
    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);Guard(destination);entries[k]=entry with {Prepared=true};WriteJournal(transaction);
    File.Move(temp,destination,false);copied++;committedBytes+=entry.Length;
    if(entry.Root=="Data"&&entry.Relative.Equals("Settings.json",cmp))settingsApplied=true;
    progress?.Report(new(LegacyUserDataMigrationPhase.Committing,copied,entries.Count,committedBytes,totalCommit,entry.Root+"/"+entry.Relative));
   }
   token.ThrowIfCancellationRequested();
   var report=new LegacyMigrationReport(id,DateTimeOffset.UtcNow,settingsApplied,copied,conflicts,notes);
   WriteAtomic(marker,JsonSerializer.Serialize(report,LegacyUserMigrationJsonContext.Default.LegacyMigrationReport),false);
   try{CleanupStages(id);if(File.Exists(journalPath))File.Delete(journalPath);}catch(Exception cleanup)when(cleanup is IOException or UnauthorizedAccessException or InvalidDataException){}
   progress?.Report(new(LegacyUserDataMigrationPhase.Completed,copied,copied,totalCommit,totalCommit));
   return new(LegacyUserDataMigrationStatus.Completed,settingsApplied,copied,conflicts,marker);
  }catch(Exception ex){
   if(!File.Exists(marker)&&heldLock is not null){
    try{if(transaction is not null){progress?.Report(new(LegacyUserDataMigrationPhase.RollingBack,0,transaction.Entries.Count,0,0));Rollback(transaction,notes);}
     CleanupStages(id);if(transaction is not null&&File.Exists(journalPath))File.Delete(journalPath);}
    catch(Exception rollback){return new(LegacyUserDataMigrationStatus.Failed,false,0,conflicts,journalPath,ex.Message+"; "+rollback.Message);}
   }
   return new(ex is OperationCanceledException?LegacyUserDataMigrationStatus.Cancelled:LegacyUserDataMigrationStatus.Failed,false,0,conflicts,null,ex.Message);
  }finally{heldLock?.Dispose();}
 }
 List<Source> Scan(List<string> notes,CancellationToken token){
  List<Source> list=[];long bytes=0;
  void Add(string kind,string root,string path){
   token.ThrowIfCancellationRequested();Guard(path);var length=new FileInfo(path).Length;
   if(length>MaxFileBytes||bytes>MaxTotalBytes-length||list.Count>=MaxFiles)throw new InvalidDataException("Migration file/byte limit.");
   if(Path.GetExtension(path).Equals(".json",cmp)&&length>MaxJsonBytes){notes.Add("Oversized JSON retained at source: "+kind+"/"+Rel(root,path));return;}
   bytes+=length;list.Add(new(kind,Rel(root,path),path,length));
  }
  void Walk(string kind,string root,string folder,Func<string,bool>? whitelist=null){
   if(!Directory.Exists(folder))return;
   if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0){notes.Add("Skipped link: "+kind+"/"+Rel(root,folder));return;}
   Guard(folder);var stack=new Stack<string>();stack.Push(folder);
   while(stack.Count>0){
    token.ThrowIfCancellationRequested();
    foreach(var path in Directory.EnumerateFileSystemEntries(stack.Pop()).OrderBy(p=>p,comparer)){
     token.ThrowIfCancellationRequested();var attr=File.GetAttributes(path);
     if((attr&FileAttributes.ReparsePoint)!=0){notes.Add("Skipped link: "+kind+"/"+Rel(root,path));continue;}
     if((attr&FileAttributes.Directory)!=0){stack.Push(path);continue;}
     if(whitelist?.Invoke(Rel(root,path))??Passive(path))Add(kind,root,path);else notes.Add("Skipped executable/unknown data: "+kind+"/"+Rel(root,path));
    }
   }
  }
  if(Directory.Exists(oldData)){
   foreach(var file in Directory.EnumerateFiles(oldData)){
    string n=Path.GetFileName(file);
    if(n.Equals("Config.json",cmp)||n.Equals("PluginStatus.json",cmp)||n.Equals("TutorialState.json",cmp)||n.Contains("Config-",cmp)&&n.EndsWith(".json",cmp)){
     if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0){notes.Add("Skipped link: Data/"+n);continue;}Add("Data",oldData,file);}
   }
   foreach(var folder in new[]{"FrontedLayouts","FrontedLayoutPackages","SmartBp","PluginConfigs"})Walk("Data",oldData,Safe(oldData,folder));
   if(Directory.Exists(Safe(oldData,"Plugins")))notes.Add("Dynamic plugin DLLs excluded.");
   var plugins=Safe(oldData,"Plugins");
   var viewer=Safe(oldData,"Plugins/3DViewerIDV");
   if(Directory.Exists(plugins)&&(File.GetAttributes(plugins)&FileAttributes.ReparsePoint)!=0)notes.Add("Skipped plugin root link.");
   else if(Directory.Exists(viewer)){
    if((File.GetAttributes(viewer)&FileAttributes.ReparsePoint)!=0)notes.Add("Skipped 3DViewer link.");
    else{
     var oldPort=Path.Combine(viewer,"Settings.json");
     if(File.Exists(oldPort)&&(File.GetAttributes(oldPort)&FileAttributes.ReparsePoint)==0)Add("Data",oldData,oldPort);
     var web=Path.Combine(viewer,"wwwroot");
     if(Directory.Exists(web)){
      if((File.GetAttributes(web)&FileAttributes.ReparsePoint)!=0)notes.Add("Skipped 3DViewer wwwroot link.");
      else{
       foreach(var name in new[]{"viewer_settings.json","keyframe_animations.json","theatre_state.json","custom_scales.json"}){
        var file=Path.Combine(web,name);if(File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReparsePoint)==0)Add("Data",oldData,file);
       }
       var scene=Path.Combine(web,"assets","scene.glb");
       if(File.Exists(scene)&&(File.GetAttributes(scene)&FileAttributes.ReparsePoint)==0&&(File.GetAttributes(Path.GetDirectoryName(scene)!)&FileAttributes.ReparsePoint)==0)Add("Data",oldData,scene);
       foreach(var folder in new[]{"hunters","survivors","scenes"})Walk("Data",oldData,Path.Combine(web,folder),Viewer3DLegacyMigration.IsAllowed);
      }
     }
    }
   }
  }
  Walk("Output",oldOut,oldOut);return list;
 }
 static bool Passive(string p)=>Path.GetExtension(p).ToLowerInvariant() is ".json" or ".bpui" or ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".ico" or ".tif" or ".tiff" or ".svg" or ".ttf" or ".otf" or ".woff" or ".woff2" or ".onnx" or ".traineddata" or ".txt" or ".csv" or ".zip" or ".7z" or ".mp4" or ".webm" or ".wav" or ".ogg" or ".mp3";
 async Task<List<Planned>> PrepareTargets(string raw,string scratch,string id,List<Source> sources,List<string> notes,CancellationToken token){
  List<Planned> plan=[];var viewerPlans=new Dictionary<string,(int Priority,Planned Plan)>(comparer);string rawData=Safe(raw,"Data");
  foreach(var item in sources){
   var src=Safe(raw,item.Kind+"/"+item.Relative);
   if(item.Kind=="Output"){plan.Add(new("Output",item.Relative,src));continue;}
   plan.Add(new("Data",ControlDirectory+"/Originals/"+item.Relative,src));
   string rel=item.Relative.Replace('\\','/');
   if(Viewer3DLegacyMigration.TryGetTarget(rel,out var viewerTarget)){
    try{
     if(Viewer3DLegacyMigration.Validate(src,rel)){
      // Prefer valid current scene1 over valid default alias, then legacy mirror.
      int priority=rel.Contains("/scenes/scene1/",StringComparison.OrdinalIgnoreCase)?3:rel.Contains("/scenes/default/",StringComparison.OrdinalIgnoreCase)?2:1;
      if(!viewerPlans.TryGetValue(viewerTarget,out var previous)||priority>previous.Priority){
       if(previous.Plan is not null)notes.Add("Earlier 3DViewer mirror retained as original: "+previous.Plan.Source);
       viewerPlans[viewerTarget]=(priority,new("Data",viewerTarget,src));
      }else notes.Add("Earlier 3DViewer mirror retained as original: "+rel);
     }
    }catch(Exception ex)when(ex is InvalidDataException or JsonException or IOException or ArgumentException or OverflowException){notes.Add("3DViewer retained as original, not activated: "+rel+" ("+ex.Message+")");}
   }
   if(rel.Equals("TutorialState.json",cmp))
   {
    try{
     if(new FileInfo(src).Length>1024*1024)throw new InvalidDataException("Tour state too large.");
     var state=JsonSerializer.Deserialize(await File.ReadAllTextAsync(src,token),PortableTourJsonContext.Default.PortableTourState)??throw new JsonException("Empty tour state.");
     if(state.SchemaVersion is <0 or >1)throw new InvalidDataException("Unsupported tour schema.");
     state.SchemaVersion=1;
     var normalized=Safe(scratch,"generated-tour-state.json");await File.WriteAllTextAsync(normalized,JsonSerializer.Serialize(state,PortableTourJsonContext.Default.PortableTourState),token);plan.Add(new("Data","TutorialState.json",normalized));
    }catch(Exception ex)when(ex is JsonException or InvalidDataException){notes.Add("Tour state retained as original: "+ex.Message);}
   }
   if(rel.Equals("SmartBp/RecognitionSettings.json",cmp))notes.Add("旧OCR引擎细项配置保留原始副本，未盲目应用不等价的运行参数。");
   if(rel.StartsWith("PluginConfigs/",StringComparison.OrdinalIgnoreCase)&&!rel.Equals("PluginConfigs/neo_bpsys_wpf.GameStopwatch/Settings.json",cmp))notes.Add("未启用或不兼容插件的配置保留原始副本："+rel);
   if(rel.Equals("PluginConfigs/neo_bpsys_wpf.GameStopwatch/Settings.json",cmp))plan.Add(new("Data","PluginConfigs/neo_bpsys_wpf.GameStopwatch/Settings.json",src));
   if(rel.Equals("SmartBp/BpRecognitionLayoutProfile.json",cmp)){
    try{using var profile=JsonDocument.Parse(await File.ReadAllTextAsync(src,token));
     if(profile.RootElement.TryGetProperty("regions",out var rr)||profile.RootElement.TryGetProperty("Regions",out rr))
      if(rr.ValueKind==JsonValueKind.Object&&rr.EnumerateObject().Any()){ValidateOcrProfile?.Invoke(src);plan.Add(new("Data","SmartBP/DefaultRegionProfile.json",src));}
    }catch(Exception ex)when(ex is JsonException or InvalidDataException or IOException or ArgumentException){notes.Add("Invalid old OCR region profile retained as original.");}
   }
  }
  plan.AddRange(viewerPlans.Values.Select(x=>x.Plan));
  string config=Safe(rawData,"Config.json");bool legacyV2=false;
  if(File.Exists(config))try{
   var json=await File.ReadAllTextAsync(config,token);var v=SettingsConfigVersionHelper.InspectJson(json);
   if(v.IsLegacy||v.Version==2||v.Version==3){
    legacyV2=v.IsLegacy||v.Version==2;
    var settings=GameJson.ReadSettings(json);settings.Version=3;settings.ReleaseAssetGhProxyMirror??=settings.GhProxyMirror;
    if(!string.IsNullOrWhiteSpace(settings.GameStateSaveDirectory)){
     string path=Environment.ExpandEnvironmentVariables(settings.GameStateSaveDirectory);
     try{path=Normalize(path);if(!Within(path,oldOut))notes.Add("旧自定义存档目录不在默认旧输出目录内；只保留原设置副本，新版使用独立输出路径。");settings.GameStateSaveDirectory=Within(path,oldOut)?(path.Equals(oldOut,cmp)?newOut:Safe(newOut,Rel(oldOut,path))):newOut;}
     catch(ArgumentException){settings.GameStateSaveDirectory=newOut;}
     settings.IsGameStateSaveDirectoryPromptSuppressed=false;
    }
    var result=JsonNode.Parse(GameJson.WriteSettings(settings))!.AsObject();
    var statusFile=Safe(rawData,"PluginStatus.json");
    if(File.Exists(statusFile))try{
     using var status=JsonDocument.Parse(await File.ReadAllTextAsync(statusFile,token));
     if(status.RootElement.TryGetProperty("PluginEnabledStatus",out var flags)&&flags.ValueKind==JsonValueKind.Object){
      foreach(var pair in new[]{("top.plfjy.bpsys.TeamJsonMaker","ExtensionTeamJsonMakerEnabled"),("neo_bpsys_wpf.GameStopwatch","ExtensionGameStopwatchEnabled"),("top.plfjy.bpsys.WebRenderer","ExtensionWebRendererEnabled"),("3DViewerIDV","ExtensionViewer3DEnabled")})
       if(flags.TryGetProperty(pair.Item1,out var value)&&value.ValueKind is JsonValueKind.True or JsonValueKind.False)result[pair.Item2]=value.GetBoolean();
     }
    }catch(JsonException){notes.Add("Invalid plugin-status JSON retained as original.");}
    var generated=Safe(scratch,"generated-settings.json");await File.WriteAllTextAsync(generated,result.ToJsonString(),token);plan.Add(new("Data","Settings.json",generated));
   }else notes.Add("Unsupported old settings version retained as original.");
  }catch(Exception ex)when(ex is JsonException or InvalidDataException or InvalidOperationException){notes.Add("Settings could not convert; original retained: "+ex.Message);}
  string packages=Safe(rawData,"FrontedLayoutPackages");string? activeId=null;
  string active=Safe(packages,"active-package.json");
  if(File.Exists(active))try{using var a=JsonDocument.Parse(await File.ReadAllTextAsync(active,token));activeId=a.RootElement.GetProperty("PackageId").GetString();}
  catch(Exception ex)when(ex is JsonException or KeyNotFoundException or InvalidOperationException){notes.Add("Invalid active package pointer retained as original.");}
  string? activatePath=null;
  if(Directory.Exists(packages))foreach(var dir in Directory.EnumerateDirectories(packages).OrderBy(x=>x,comparer)){
   token.ThrowIfCancellationRequested();
   if(Path.GetFileName(dir).Equals("local",cmp)||!File.Exists(Safe(dir,"manifest.json")))continue;
   try{
    string packageId=ValidatePackage(dir);
    var outer="FrontedPackages/legacy-"+id+"-"+ShortHash(Encoding.UTF8.GetBytes(Path.GetFileName(dir)))+"/layout";AddPackage(plan,dir,outer);
    if(packageId.Equals(activeId,cmp)||Path.GetFileName(dir).Equals(activeId,cmp)){if(RequiresPlugins(dir))notes.Add("Old active package declares external plugin dependencies; imported but not automatically activated.");else activatePath=Safe(newData,outer);}
   }catch(Exception ex) when(ex is InvalidDataException or JsonException or IOException or ArgumentException or InvalidOperationException or KeyNotFoundException){notes.Add("Old layout package retained but not activated: "+Path.GetFileName(dir)+" ("+ex.Message+")");}
  }
  var layouts=Safe(rawData,"FrontedLayouts");
  if(Directory.Exists(layouts))try{
   var candidate=Safe(scratch,"local-layout");
   if(await CreateLocalPackage(layouts,Safe(packages,"local"),candidate,id,token)){
    ValidatePackage(candidate);var outer="FrontedPackages/legacy-local-"+id+"/layout";AddPackage(plan,candidate,outer);
    if(string.IsNullOrWhiteSpace(activeId)||activeId.Equals("builtin",cmp)){if(RequiresPlugins(candidate))notes.Add("Old local layout declares plugin dependencies; imported without automatic activation.");else activatePath??=Safe(newData,outer);}
   }
  }catch(Exception ex)when(ex is InvalidDataException or JsonException or IOException or ArgumentException or InvalidOperationException or KeyNotFoundException){notes.Add("Standalone original layouts retained: "+ex.Message);}
  if(legacyV2&&File.Exists(config))try{
   string templates=TemplateDirectory??Path.Combine(AppConstants.ResourcesPath,"FrontedLayouts");
   if(!Directory.Exists(templates))throw new InvalidDataException("Missing built-in templates.");
   var selected=sources.Where(s=>s.Kind=="Data"&&!s.Relative.Contains('/')&&s.Relative.Contains("Config-",cmp)).Select(s=>Safe(rawData,s.Relative)).ToArray();
   var converter=new PortableLegacyFrontedConverter(templates);
   var converted=await new PortableLegacyV2MigrationService().MigrateAsync(config,selected,Safe(scratch,"v2"),converter.ConvertAsync,cancellationToken:token);
   var candidate=Safe(converted.OutputDirectory,"FrontedLayouts");ValidatePackage(candidate);
   var outer="FrontedPackages/legacy-v2-"+id+"/layout";AddPackage(plan,candidate,outer);activatePath??=Safe(newData,outer);
  }catch(Exception ex)when(ex is InvalidDataException or JsonException or IOException or ArgumentException or InvalidOperationException or KeyNotFoundException){notes.Add("V2 conversion unavailable; copied originals: "+ex.Message);}
  if(activatePath!=null){var pointer=Safe(scratch,"active-pointer.txt");await File.WriteAllTextAsync(pointer,activatePath,token);plan.Add(new("Data","ActiveFrontPackage.txt",pointer));}
  return plan;
 }
 string ValidatePackage(string root){
  using var manifest=JsonDocument.Parse(File.ReadAllText(Safe(root,"manifest.json")));var m=manifest.RootElement;
  if(m.GetProperty("Format").GetString()!="neo-bpsys-bpui"||m.GetProperty("FormatVersion").GetInt32()!=3||m.GetProperty("LayoutModel").GetString()!="WindowCentric"||m.GetProperty("LayoutSchemaVersion").GetInt32()!=3)throw new InvalidDataException("Unsupported BPUI schema.");
  string id=m.GetProperty("PackageId").GetString()??throw new InvalidDataException("Missing package ID.");
  if(id.Length is <1 or >200||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not '.' and not '-' and not '_'))throw new InvalidDataException("Invalid package ID.");
  var content=m.GetProperty("Content");var windows=new HashSet<string>(comparer);
  foreach(var property in new[]{"Layouts","CustomWindows"})
   if(content.TryGetProperty(property,out var entries))foreach(var e in entries.EnumerateArray()){
    var key=e.GetProperty("Window").GetString()??"";var path=e.GetProperty("Path").GetString()??"";
    if(key.Length==0||!windows.Add(key)||!path.StartsWith("FrontedLayouts/",StringComparison.Ordinal)||!path.EndsWith(".json",cmp))throw new InvalidDataException("Invalid layout path.");
    using var layout=JsonDocument.Parse(File.ReadAllText(Safe(root,path)));CheckLayout(layout.RootElement);
   }
  if(windows.Count is <1 or >256)throw new InvalidDataException("No valid layouts.");
  if(content.TryGetProperty("Resources",out var resources))foreach(var item in resources.EnumerateArray()){
   var path=item.GetProperty("Path").GetString()??"";
   if(!path.StartsWith("resources/",StringComparison.Ordinal)||!Passive(path))throw new InvalidDataException("Unsafe resource path.");
   string file=Safe(root,path);Guard(file);
   if(!File.Exists(file))throw new InvalidDataException("Missing resource file.");
   if(item.TryGetProperty("Sha256",out var hash)&&hash.GetString() is {Length:>0} expected&&!Hash(file).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Resource checksum mismatch.");
  }
  ValidateFrontedPackage?.Invoke(root);return id;
 }
 static void CheckLayout(JsonElement layout){
  if(layout.ValueKind!=JsonValueKind.Object||!layout.TryGetProperty("Version",out var v)||v.GetInt32()!=3||
     !layout.TryGetProperty("WindowSettings",out var w)||w.ValueKind!=JsonValueKind.Object||
     !layout.TryGetProperty("CanvasSettings",out var c)||c.ValueKind!=JsonValueKind.Object||
     !layout.TryGetProperty("ControlLayout",out var l)||l.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Unsupported V3 layout.");
 }
 bool RequiresPlugins(string root)
 {
  bool Contains(JsonElement node){
   if(node.ValueKind==JsonValueKind.Object){foreach(var p in node.EnumerateObject()){if(p.Name.Equals("RequiredPlugins",StringComparison.OrdinalIgnoreCase)&&p.Value.ValueKind==JsonValueKind.Array&&p.Value.GetArrayLength()>0)return true;if(Contains(p.Value))return true;}}
   else if(node.ValueKind==JsonValueKind.Array){foreach(var item in node.EnumerateArray())if(Contains(item))return true;}
   return false;
  }
  foreach(var path in Directory.EnumerateFiles(root,"*.json",SearchOption.AllDirectories))
  {if(Rel(root,path).StartsWith("resources/",StringComparison.Ordinal))continue;using var doc=JsonDocument.Parse(File.ReadAllText(path));if(Contains(doc.RootElement))return true;}
  return false;
 }
 void AddPackage(List<Planned> plan,string root,string outer){
  foreach(var file in Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)){
   Guard(file);var rel=Rel(root,file);
   if(rel=="manifest.json"||rel.StartsWith("FrontedLayouts/",StringComparison.Ordinal)||rel.StartsWith("FrontedBehaviors/",StringComparison.Ordinal)||rel.StartsWith("resources/",StringComparison.Ordinal))
    plan.Add(new("Data",outer+"/"+rel,file));
  }
 }
 async Task<bool> CreateLocalPackage(string source,string local,string target,string id,CancellationToken token){
  var packageId="legacy-local-"+id;var items=new JsonArray();var resources=new JsonArray();
  var allowed=new HashSet<string>(StringComparer.Ordinal){"BpWindow","BpOverviewWindow","CutSceneWindow","GameDataWindow","MapV2Window","ScoreGlobalWindow","ScoreHunWindow","ScoreSurWindow"};
  foreach(var path in Directory.EnumerateFiles(source,"*.json",SearchOption.TopDirectoryOnly)){
   token.ThrowIfCancellationRequested();var window=Path.GetFileNameWithoutExtension(path);if(!allowed.Contains(window))continue;
   string json=await File.ReadAllTextAsync(path,token);using(var parsed=JsonDocument.Parse(json))CheckLayout(parsed.RootElement);
   string rel="FrontedLayouts/"+window+".json";var dst=Safe(target,rel);Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
   await File.WriteAllTextAsync(dst,json.Replace("bpui://local/","bpui://"+packageId+"/",StringComparison.OrdinalIgnoreCase),token);
   items.Add((JsonNode)new JsonObject{["Window"]=window,["Path"]=rel});
  }
  if(items.Count==0)return false;
  var resourceRoot=Safe(local,"resources");
  if(Directory.Exists(resourceRoot))foreach(var src in Directory.EnumerateFiles(resourceRoot,"*",SearchOption.AllDirectories)){
   token.ThrowIfCancellationRequested();var ext=Path.GetExtension(src).ToLowerInvariant();
   string kind=ext is ".ttf" or ".otf" or ".woff" or ".woff2"?"Font":"Image";
   if(kind=="Image"&&ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".ico" or ".svg" or ".tif" or ".tiff"))continue;
   string rel="resources/"+Rel(resourceRoot,src);var dest=Safe(target,rel);Directory.CreateDirectory(Path.GetDirectoryName(dest)!);File.Copy(src,dest,false);
   resources.Add((JsonNode)new JsonObject{["Id"]=ShortHash(Encoding.UTF8.GetBytes(rel)),["Kind"]=kind,["Path"]=rel,["Uri"]="bpui://"+packageId+"/"+rel,["Sha256"]=Hash(dest)});
  }
  var manifest=new JsonObject{["Format"]="neo-bpsys-bpui",["FormatVersion"]=3,["LayoutModel"]="WindowCentric",["LayoutSchemaVersion"]=3,["PackageId"]=packageId,["Name"]="Migrated user layouts",["Content"]=new JsonObject{["Layouts"]=items,["CustomWindows"]=new JsonArray(),["Resources"]=resources}};
  await File.WriteAllTextAsync(Safe(target,"manifest.json"),manifest.ToJsonString(),token);return true;
 }
 void WriteJournal(LegacyMigrationJournal journal)=>WriteAtomic(journalPath,JsonSerializer.Serialize(journal,LegacyUserMigrationJsonContext.Default.LegacyMigrationJournal),true);
 LegacyMigrationJournal ReadJournal(bool requireStage=true){
  Guard(journalPath);if(new FileInfo(journalPath).Length>16*1024*1024)throw new InvalidDataException("Migration journal too large.");var j=JsonSerializer.Deserialize(File.ReadAllText(journalPath),LegacyUserMigrationJsonContext.Default.LegacyMigrationJournal)??throw new InvalidDataException("Missing journal.");
  if(!Guid.TryParseExact(j.Id,"N",out _)||j.Entries.Count>MaxFiles*3)throw new InvalidDataException("Invalid migration journal.");
  if(requireStage&&j.Entries.Any(e=>e.Prepared)&&!Directory.Exists(Safe(control,"stage-"+j.Id)))throw new InvalidDataException("Migration journal has no matching owned stage; refusing unsafe rollback.");
  for(int k=0;k<j.Entries.Count;k++){
   var e=j.Entries[k];if(e.Index!=k||e.Root is not ("Data" or "Output")||e.Length<0||e.Sha256.Length!=64||!e.Sha256.All(Uri.IsHexDigit))throw new InvalidDataException("Invalid journal entry.");
   _=Safe(e.Root=="Data"?newData:newOut,e.Relative);
  }return j;
 }
 void Rollback(LegacyMigrationJournal journal,List<string> notes){
  foreach(var e in journal.Entries.AsEnumerable().Reverse()){
   if(!e.Prepared)continue;
   var root=e.Root=="Data"?newData:newOut;var dest=Safe(root,e.Relative);var temp=Temp(root,journal.Id,e.Index);
   Guard(dest);Guard(temp);
   // Prepared journal + moved same-volume temp; only remove our exact untouched file.
   if(!File.Exists(temp)&&File.Exists(dest)){
    if(Hash(dest).Equals(e.Sha256,StringComparison.OrdinalIgnoreCase))File.Delete(dest);
    else notes.Add("Post-migration modified file retained: "+e.Root+"/"+e.Relative);
   }
  }
 }
 string Temp(string root,string id,int i)=>Safe(root==newData?Safe(control,"stage-"+id):Safe(newOut,".legacy-stage-"+id),"commit/"+i+".tmp");
 void CleanupStages(string id){
  if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException("Invalid stage identity.");
  DeleteOwnedTree(Safe(control,"stage-"+id));DeleteOwnedTree(Safe(newOut,".legacy-stage-"+id));
 }
 void DeleteOwnedTree(string path){
  if(!Directory.Exists(path))return;Guard(path);
  foreach(var entry in Directory.EnumerateFileSystemEntries(path)){Guard(entry);if(Directory.Exists(entry))DeleteOwnedTree(entry);else File.Delete(entry);}
  Directory.Delete(path,false);
 }
 static string Normalize(string p)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
 bool Within(string candidate,string root)=>candidate.Equals(root,cmp)||candidate.StartsWith(Path.EndsInDirectorySeparator(root)?root:root+Path.DirectorySeparatorChar,cmp);
 string Rel(string root,string path){
  if(!Within(Normalize(path),Normalize(root)))throw new InvalidDataException("Path escaped source root.");
  return Path.GetRelativePath(root,path).Replace('\\','/');
 }
 string Safe(string root,string relative){
  if(string.IsNullOrEmpty(relative)||Path.IsPathRooted(relative)||relative.Contains(':')||relative.Contains((char)0))throw new InvalidDataException("Unsafe relative path.");
  relative=relative.Replace('\\','/');
  foreach(var s in relative.Split('/')){
   if(s.Length==0||s is "." or ".."||s.EndsWith('.')||s.EndsWith(' ')||s.Any(c=>char.IsControl(c)||c is '<' or '>' or ':' or '"' or '|' or '?' or '*'))throw new InvalidDataException("Unsafe path component.");
   string stem=s.Split('.')[0].ToUpperInvariant();
   if(stem is "CON" or "NUL" or "PRN" or "AUX"||stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&stem[3]>='1'&&stem[3]<='9')throw new InvalidDataException("Reserved device path.");
  }
  var result=Path.GetFullPath(Path.Combine(root,relative));
  if(!Within(result,root)||result.Equals(root,cmp))throw new InvalidDataException("Path escapes root.");return result;
 }
 static void Guard(string path){
  for(string? current=Path.GetFullPath(path);current is not null;current=Path.GetDirectoryName(current)){
   try{if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Reparse links not followed.");}
   catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
  }
 }
 static string Hash(string path){Guard(path);using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);return Convert.ToHexString(SHA256.HashData(input));}
 static string ShortHash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant();
 static async Task CopyAsync(string src,string dst,long length,Action<int>? progress,CancellationToken token){
  Guard(src);Guard(dst);Directory.CreateDirectory(Path.GetDirectoryName(dst)!);Guard(dst);
  await using var input=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
  if(input.Length!=length)throw new IOException("Source file changed during migration.");
  await using var output=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous);
  byte[] buffer=new byte[65536];long total=0;int n;
  while((n=await input.ReadAsync(buffer,token))>0){if(total>length-n)throw new IOException("Source length changed.");await output.WriteAsync(buffer.AsMemory(0,n),token);total+=n;progress?.Invoke(n);}
  if(total!=length)throw new IOException("Source length changed.");await output.FlushAsync(token);
 }
 static void WriteAtomic(string dst,string json,bool overwrite){
  Guard(dst);string tmp=dst+"."+Guid.NewGuid().ToString("N")+".tmp";Guard(tmp);
  try{using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] bytes=Encoding.UTF8.GetBytes(json);file.Write(bytes);file.Flush(true);}File.Move(tmp,dst,overwrite);}
  finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
}
