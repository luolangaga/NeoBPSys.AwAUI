import pathlib,tempfile,uuid,json,shutil,sys
from PIL import Image
repo=pathlib.Path(sys.argv[1]);out=pathlib.Path(sys.argv[2]);cases=json.loads((out/'fixtures.json').read_text())
root=pathlib.Path(tempfile.gettempdir())/('NeoBPSys.AwAUI-LegacyProof-'+uuid.uuid4().hex);root.mkdir();(root/'synthetic-fixture.marker').write_text('isolated synthetic cancellation fixture')
old=root/'LegacyAppData';old.mkdir();docs=root/'LegacyOutput';docs.mkdir();(old/'Config.json').write_text('{"Version":3,"IsRecordGlobalBan":false}',encoding='utf-8')
folder=docs/'SyntheticAssets';folder.mkdir()
Image.new('RGB',(640,640),(32,64,96)).save(folder/'asset-000.bmp')
for i in range(1,180):shutil.copy2(folder/'asset-000.bmp',folder/('asset-%03d.bmp'%i))
cases['cancel2']=str(root);(out/'fixtures.json').write_text(json.dumps(cases,indent=2));print(root)