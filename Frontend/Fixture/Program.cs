using NeoBPSys.AwAUI.Frontend;
using System.Text.Json.Nodes;
using System.IO.Compression;
var resource=args[0];int count=0;
void check(bool match,string msg){if(!match)throw new Exception(msg);count++;Console.WriteLine("PASS "+msg);}
var all=Directory.GetFiles(Path.Combine(resource,"FrontedLayouts"),"*.json").Order().ToArray();
check(all.Length==8,"eight upstream windows");
foreach(var f in all){
 var layout=FrontedLayout.Load(f); check(layout.Controls.Count>0,Path.GetFileName(f)+" controls "+layout.Controls.Count);
 check(layout.Controls.Select(c=>c.ZIndex).SequenceEqual(layout.Controls.Select(c=>c.ZIndex).Order()),"z-order "+Path.GetFileName(f));
 if(layout.BackgroundImage!=null)check(new FrontedResourceResolver(resource).Resolve(layout.BackgroundImage)!=null,"background "+layout.BackgroundImage);
 var vp=FrontedViewport.Fit(layout,layout.CanvasWidth/2,layout.CanvasHeight/2);check(Math.Abs(vp.ScaleX-.5)<.001&&Math.Abs(vp.ScaleY-.5)<.001,"viewport "+Path.GetFileName(f));
}
var score=FrontedLayout.Load(Path.Combine(resource,"FrontedLayouts","ScoreGlobalWindow.json"));
var bo3=score.WithBoMode(true);check(score.BackgroundImage!=bo3.BackgroundImage&&!bo3.Bo3Fallback,"real BO3 alternate");
var bindings=new FrontedDictionarySource();bindings.Set("HomeTeam.Name","Fixture Team");
var control=score.Controls.First(x=>x.Name=="HomeTeamName");check(FrontedText.Resolve(control.Raw,bindings)=="Fixture Team","upstream expression");
var doc=new FrontedDesignerDocument(score);var orig=control.X;doc.Move(control.Name,orig+12,control.Y);check(doc.Layout.Controls.First(x=>x.Name==control.Name).X==orig+12,"designer geometry");doc.Undo();check(doc.Layout.Controls.First(x=>x.Name==control.Name).X==orig,"undo");doc.Redo();check(doc.Layout.Controls.First(x=>x.Name==control.Name).X==orig+12,"redo");
check(new FrontedResourceResolver(resource).Resolve("Resources/../../../../Windows/win.ini")==null,"reject traversal");
var temp=Path.Combine(Path.GetTempPath(),"NeoBP-FrontendFixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
var zipPath=Path.Combine(temp,"fixture.bpui");
using(var z=ZipFile.Open(zipPath,ZipArchiveMode.Create)){
 using(var w=new StreamWriter(z.CreateEntry("manifest.json").Open()))w.Write("{\"Format\":\"neo-bpsys-bpui\",\"FormatVersion\":3,\"LayoutModel\":\"WindowCentric\",\"LayoutSchemaVersion\":3,\"PackageId\":\"fixture\",\"Content\":{\"Layouts\":[{\"Window\":\"ScoreGlobalWindow\",\"Path\":\"FrontedLayouts/ScoreGlobalWindow.json\"}]}}");
 z.CreateEntryFromFile(Path.Combine(resource,"FrontedLayouts","ScoreGlobalWindow.json"),"FrontedLayouts/ScoreGlobalWindow.json");
}
var pkg=FrontedPackage.Extract(zipPath,Path.Combine(temp,"unpacked"));check(pkg.OpenLayout("ScoreGlobalWindow",true).BackgroundImage==bo3.BackgroundImage,"BPUI archive round trip");
var evil=Path.Combine(temp,"invalid.bpui");using(var z=ZipFile.Open(evil,ZipArchiveMode.Create))z.CreateEntry("../escape.txt");
try{FrontedPackage.Extract(evil,Path.Combine(temp,"invalid"));throw new Exception("unsafe archive accepted");}catch(InvalidDataException){check(!Directory.Exists(Path.Combine(temp,"invalid")),"archive traversal rejected before extraction");}
Console.WriteLine("Total passed: "+count);

