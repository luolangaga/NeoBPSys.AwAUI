import pathlib,tempfile,uuid,json,shutil,sys
from PIL import Image
out=pathlib.Path(sys.argv[1]);cases={}
for case in ('fast','cancel','decline'):
 root=pathlib.Path(tempfile.gettempdir())/('NeoBPSys.AwAUI-LegacyProof-'+uuid.uuid4().hex)
 root.mkdir();(root/'synthetic-fixture.marker').write_text('isolated test')
 old=root/'LegacyAppData';old.mkdir();(old/'Config.json').write_text('{"Version":3,"IsRecordGlobalBan":false}',encoding='utf-8');docs=root/'LegacyOutput';docs.mkdir()
 if case=='cancel':
  folder=docs/'SyntheticAssets';folder.mkdir();Image.new('RGB',(640,640),(32,64,96)).save(folder/'asset-000.bmp')
  for i in range(1,180):shutil.copy2(folder/'asset-000.bmp',folder/('asset-%03d.bmp'%i))
 cases[case]=str(root)
(out/'fixtures.json').write_text(json.dumps(cases,indent=2));print(cases)