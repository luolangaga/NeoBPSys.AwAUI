from pathlib import Path
import re,json,xml.etree.ElementTree as ET
root=Path(r"C:\Users\luolan\Documents\NeoBPSys.AwAUI");ref=root/"reference"
host=ref/"neo-bpsys-wpf";module=ref/"neo-bpsys-wpf.SmartBp.Module";tour=ref/"neo-bpsys-wpf.ProductTour"
defs=(host/"Tutorial/NeoBpsysTutorialIds.cs").read_text(encoding="utf-8-sig")
ids=dict(re.findall(r'public const string (\w+)\s*=\s*"([^"]+)"',defs))
packages=[];owners={}; unresolved=[]
files=sorted((host/"Views").rglob("*.Tutorials.cs"))+sorted((module/"Views").rglob("*.Tutorials.cs"))
for path in files:
 s=path.read_text(encoding="utf-8-sig")
 owner=path.name.split(".")[0];local=dict(ids);local.update(dict(re.findall(r'public const string (\w+)\s*=\s*"([^"]+)"',s)))
 refs={}
 for key,value in re.findall(r'TutorialPackageRef\s+(\w+)\s*=\s*new\(([^)]+)\)',s):
  value=value.strip(); refs[key]=value.strip('"') if value.startswith('"') else local.get(value.split('.')[-1],value)
 owners[owner]=refs
 page=re.search(r'TutorialPageKey\s*=\s*([^;]+)',s)
 page=page[1].strip() if page else owner
 page=page.strip('"') if page.startswith('"') else local.get(page.split('.')[-1],page)
 chunks=list(re.finditer(r'\.Package\(Tours\.(\w+)\)',s))
 for i,m in enumerate(chunks):
  body=s[m.end():chunks[i+1].start() if i+1<len(chunks) else len(s)]
  pid=refs[m[1]]
  events=list(re.finditer(r'\.StepKey\("([^"]+)"\)|\.Dialogue\(new DialogueFlowItem\s*\{(.*?)\}\)',body,re.S))
  steps=[]
  for j,event in enumerate(events):
   b=body[event.end():events[j+1].start() if j+1<len(events) else len(body)]
   if event[2]:
    k=re.search(r'LinesKey\s*=\s*"([^"]+)"',event[2]); sp=re.search(r'Speaker\s*=\s*"([^"]*)"',event[2])
    if k:steps.append({"kind":"dialogue","titleKey":"","textKey":k[1],"speaker":sp[1] if sp else "","target":"","targetKind":"None","interaction":"BlockAll","waitFor":[],"source":event[0]})
   else:
    detail=re.search(r'\.TextKey\("([^"]+)"\)',b)
    target=re.search(r'\.TargetName\(nameof\(([^)]+)\)\)|\.TargetNavigation<(\w+)>\(\)|\.TargetTag\("([^"]+)"\)|\.NoTarget\(\)',b)
    targetname=next((v for v in target.groups() if v), "") if target else ""
    targetkind="Navigation" if target and target[2] else "Name" if targetname else "None"
    interaction=re.search(r'\.Interaction\(ProductTourInteractionMode\.(\w+)\)',b)
    signals=[local.get(k.split('.')[-1],k) for k in re.findall(r'\.WaitFor\(([^,)]+)',b)]
    steps.append({"kind":"step","titleKey":event[1],"textKey":detail[1] if detail else "","target":targetname,"targetKind":targetkind,"interaction":interaction[1] if interaction else "BlockAll","waitFor":signals,"source":b[:b.find(".Build()")] if ".Build()" in b else b})
  version=re.search(r'\.Version\((\d+)\)',body[:events[0].start()] if events else body)
  packages.append({"id":pid,"owner":owner,"page":page,"version":int(version[1]) if version else 1,"steps":steps,"sourceFile":path.relative_to(ref).as_posix()})
# App flow exact ordered package refs + dialogues. Activation callbacks are retained as metadata, not live game operations.
flowtext=(host/"App.Tour.xaml.cs").read_text(encoding="utf-8-sig")
flow=[]
for event in re.finditer(r'\.Step\((?:new DialogueFlowItem\s*\{(.*?)\}|(\w+)\.Tours\.(\w+)|(CreateMainWindowActivateAction\(\)))\)',flowtext,re.S):
 if event[1]:
  k=re.search(r'LinesKey\s*=\s*"([^"]+)"',event[1]);flow.append({"kind":"dialogue","id":k[1]})
 elif event[2]:
  owner="MainWindow" if event[2]=="MainWindowType" else event[2]
  flow.append({"kind":"package","id":owners.get(owner,{}).get(event[3],owner+"."+event[3])})
 else:flow.append({"kind":"action","id":"ActivateMainWindow"})
texts={}
for lang,suffix in [("zh-CN",""),("en-US",".en-us"),("ja-JP",".ja-jp")]:
 d={}
 for p in [host/"Locales"/("TourContent"+suffix+".resx"),tour/"Locales"/("Tour"+suffix+".resx"),module/"Locales"/("SmartBp"+suffix+".resx")]:
  if not p.exists():continue
  for data in ET.parse(p).getroot().findall("data"):
   value=data.findtext("value")
   if value is not None:d[data.attrib["name"]]=value
 texts[lang]=d
ids_registered={p["id"] for p in packages}
missing=[f for f in flow if f["kind"]=="package" and f["id"] not in ids_registered]
keys={s[k] for p in packages for s in p["steps"] for k in ("titleKey","textKey") if s[k]}|{f["id"] for f in flow if f["kind"]=="dialogue"}
print("packages",len(packages),"steps",sum(len(p["steps"]) for p in packages),"flow",len(flow),"unresolved flow",missing)
for lang,d in texts.items():print(lang,"keys",len(d),"missing",sorted(keys-d.keys())[:20],len(keys-d.keys()))
catalog={"packages":packages,"flowId":"Flow.FirstRun.StandardBp","flowVersion":1,"flow":flow,"texts":texts}
(root/"Core/ProductTourCatalog.json").write_text(json.dumps(catalog,ensure_ascii=False,indent=2),encoding="utf-8")
