import pathlib,re,json
root=pathlib.Path(r"C:\Users\luolan\Documents\NeoBPSys.AwAUI")
ref=root/"reference/neo-bpsys-wpf.Core/Services/FrontedLayout/FrontedLayoutPackageLegacyConverter.Blueprints.cs"
data=ref.read_text(encoding="utf-8-sig")
templates=root/"reference/neo-bpsys-wpf/Resources/FrontedLayouts"
pattern=r'AddBlueprints\(result, "([^"]+)", "([^"]+)",\s*\[(.*?)\]\);'
def splitargs(s):
    args=[];start=0;depth=0;inquote=False;escape=False
    for i,c in enumerate(s):
        if inquote:
            if escape:escape=False
            elif c=='\\':escape=True
            elif c=='"':inquote=False
        elif c=='"':inquote=True
        elif c in '([{':depth+=1
        elif c in ')]}':depth-=1
        elif c==',' and depth==0:args.append(s[start:i].strip());start=i+1
    args.append(s[start:].strip());return args
def target(w,c):return w if c=="BaseCanvas" else {"BpOverViewCanvas":"BpOverviewWindow","MapV2Canvas":"MapV2Window","MapBpCanvas":None}[c]
def string(x):return json.loads(x) if x.startswith('"') else None
entries=[]
for w,c,group in re.findall(pattern,data,re.S):
    dest=target(w,c); actual= json.loads((templates/(dest+'.json')).read_text(encoding='utf-8-sig'))["ControlLayout"]["Controls"] if dest else {}
    unmatched=[]
    for line in group.splitlines():
        line=line.strip()
        if not line or line.startswith("//"):continue
        m=re.match(r'(\w+)\((.*)\),?$',line)
        if not m:
            print("UNPARSED",line[:120]);continue
        kind,args=m[1],splitargs(m[2]);name=string(args[0]);targetname=name;style=None;geometry=[];binding=None;typ=None
        if kind=="Text":typ=string(args[1]);binding=string(args[2]);style=string(args[3]);geometry=args[4:8]
        elif kind=="Image":typ=string(args[1]);binding=string(args[2]);geometry=args[3:7]
        elif kind=="Header":typ="Text";style=string(args[5]) if len(args)>5 else "GameDataWindow.SurDataHeader";geometry=args[2:5]
        elif kind=="Data":typ="Text";binding=string(args[1]);style=string(args[2]);geometry=args[3:5]
        elif kind=="Rectangle":typ="Rectangle";geometry=args[2:6]
        elif kind=="Talent":typ="TalentTraitDisplay";geometry=args[3:7]
        elif kind=="ScoreRow":typ="GlobalScoreRow";style=string(args[2])
        elif kind=="MapV2":typ="MapV2Display";geometry=[args[2]]
        elif kind=="Folded":targetname=string(args[1])
        for arg in args:
            if arg.startswith("targetName:"):targetname=string(arg.split(":",1)[1].strip())
        if kind not in ("Folded","Removed","Unsupported") and targetname not in actual:unmatched.append((kind,name,targetname))
        # Only positional geometric literals; named params will not be treated as geometry.
        geo=[]
        for v in geometry:
            try:geo.append(float(v.rstrip("Dd")))
            except:geo.append(None)
        entries.append(dict(window=dest or "MapBpV1",legacy=name,target=targetname,kind=kind,controlType=typ,style=style,binding=binding,geometry=geo,args=args))
    print(dest, "missing from actual:", unmatched)
print("entries",len(entries))
(root/"Core/LegacyBlueprintTable.json").write_text(json.dumps(entries,ensure_ascii=False,indent=2),encoding="utf-8")
