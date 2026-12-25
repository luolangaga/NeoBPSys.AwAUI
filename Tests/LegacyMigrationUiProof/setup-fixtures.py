import pathlib,tempfile,uuid,json,shutil,sys
repo=pathlib.Path(sys.argv[1]);out=pathlib.Path(sys.argv[2])
def setup(which):
 root=pathlib.Path(tempfile.gettempdir())/('NeoBPSys.AwAUI-LegacyProof-'+uuid.uuid4().hex)
 root.mkdir();(root/'synthetic-fixture.marker').write_text('isolated synthetic test only')
 old=root/'LegacyAppData';old.mkdir();docs=root/'LegacyOutput';docs.mkdir()
 (old/'Config.json').write_text(json.dumps({'Version':3,'IsClassicMode':False,'IsRecordGlobalBan':False,'IsPageTransitionAnimationEnabled':False,'ShowAfterUpdateTip':False}),encoding='utf-8')
 team={'Name':'Synthetic Migration Team','ColorHex':'#FF4477AA','SurMemberList':[{'Name':'Fixture Sur '+str(i),'Camp':'Sur','ImageUri':None} for i in range(4)],'HunMemberList':[{'Name':'Fixture Hun','Camp':'Hun','ImageUri':None}],'ImageUri':'','IsActive':False}
 (docs/'FixtureTeam.json').write_text(json.dumps(team),encoding='utf-8')
 layout=old/'FrontedLayouts';layout.mkdir();src=repo/'reference/neo-bpsys-wpf/Resources/FrontedLayouts/BpWindow.json';shutil.copy2(src,layout/'BpWindow.json')
 if which=='conflict':
  target=root/'AppData';target.mkdir();(target/'Settings.json').write_text(json.dumps({'Version':3,'IsClassicMode':False,'IsRecordGlobalBan':True}),encoding='utf-8')
 return str(root)
cases={k:setup(k) for k in ['accept','decline','conflict','cancel']}
from PIL import Image
for which in ('accept','cancel'):
 folder=pathlib.Path(cases[which])/'LegacyOutput'/'SyntheticAssets';folder.mkdir()
 Image.new('RGB',(4096,4096),(32,64,96)).save(folder/'synthetic-export.bmp')
 shutil.copy2(folder/'synthetic-export.bmp',folder/'synthetic-export-copy.bmp')
 if which=='cancel':shutil.copy2(folder/'synthetic-export.bmp',folder/'synthetic-export-cancel.bmp')
(out/'fixtures.json').write_text(json.dumps(cases,indent=2),encoding='utf-8');print(json.dumps(cases))