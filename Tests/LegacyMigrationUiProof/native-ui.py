import importlib.util,pathlib,subprocess,time,sys,json,os,hashlib
from PIL import Image
repo=pathlib.Path(sys.argv[1]);out=pathlib.Path(sys.argv[2]);exe=pathlib.Path(sys.argv[3]);fixtures=json.loads((out/'fixtures.json').read_text());case=sys.argv[4];profile=pathlib.Path(fixtures[case]);proof=out/case;proof.mkdir(exist_ok=True)
spec=importlib.util.spec_from_file_location('owned_probe',repo/'design/R9FinalEntryProof/r9_front_entry_proof.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
env=dict(os.environ,NEOBP_LEGACY_UI_PROFILE_ROOT=str(profile),NEOBP_LEGACY_UI_FIXTURE_ROOT=str(proof))
def states():
 try:return (proof/'ui-states.txt').read_text(encoding='utf-8')
 except FileNotFoundError:return ''
def check(ok,label):
 if not ok:raise AssertionError(label)
 print('PASS '+label,flush=True)
 with (proof/'proof.txt').open('a',encoding='utf-8') as f:f.write('PASS '+label+'\n')
def digest(p):
 with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def old():return {str(p.relative_to(profile)):digest(p) for d in ('LegacyAppData','LegacyOutput') for p in (profile/d).rglob('*') if p.is_file()}
source=old(); settings=profile/'AppData'/'Settings.json'; prior=digest(settings) if settings.exists() else None
def start():
 p=subprocess.Popen([str(exe),'--capture-test','--page','legacy-migration-proof'],cwd=exe.parent,env=env,creationflags=0x08000000)
 for i in range(80):
  wins=m.visible(p.pid,'Neo BP System')
  if wins:break
  time.sleep(.1)
 return p,wins[0]
def snap(h,p,name):
 path=proof/(name+'.png');m.snapshot(h,p.pid,path);return Image.open(path).convert('RGB')
def preview(im,name):
 im=im.copy();im.thumbnail((1010,800));im.save(proof/(name+'-preview.png'))
def wait_state(want,tries=160):
 for i in range(tries):
  if want in states():return True
  if 'migration-error:' in states() or 'migration-failed:' in states():break
  time.sleep(.1)
 return False
def accent_button(im):
 w,h=im.size; best=(0,0,[])
 for y in range(h//2,h*4//5):
  xs=[x for x in range(w//4,w*3//4,3) if (lambda c:c[0]<180 and c[1]>140 and c[2]>180 and c[2]-c[0]>60)(im.getpixel((x,y)))]
  if len(xs)>best[0]:best=(len(xs),y,xs)
 n,y,xs=best
 if n<35:raise AssertionError('No actual accent button detected')
 return int((min(xs)+max(xs))/2),y+6
p,h=start()
try:
 time.sleep(1.3)
 prompt=snap(h,p,'prompt');preview(prompt,'prompt')
 check('detected' in states(),'detect prompts without old data modification')
 check(old()==source and (prior==digest(settings) if settings.exists() else prior is None),'no old file or existing new setting changed before consent')
 if case=='decline':
  m.click(h,p.pid,1256,970);check(wait_state('entered-main'),'actual native skip enters main')
  check((profile/'AppData'/'LegacyMigrationDecision.v1.txt').exists(),'decline marker exists')
  check(not (profile/'AppData'/'LegacyUserMigration'/'completed.json').exists(),'skip never executes migration')
 elif case in ('accept','conflict'):
  m.click(h,p.pid,768,970)
  for i in range(45):
   time.sleep(.08);ss=states()
   if 'migration-completed' in ss or 'migration-failed:' in ss or 'migration-error:' in ss:break
   if i<8:
    img=snap(h,p,'progress-%02d'%i);preview(img,'progress-%02d'%i)
  check(wait_state('migration-completed'),'actual native confirmation completed core')
  time.sleep(.45);welcome=snap(h,p,'welcome');preview(welcome,'welcome')
  check(old()==source,'old file hashes unchanged')
  check(settings.exists(),'target host Settings exists')
  if case=='accept':
   new=json.loads(settings.read_text(encoding='utf-8-sig'));check(new['IsRecordGlobalBan']==False and new['IsPageTransitionAnimationEnabled']==False,'real old settings properties converted without loss')
   check((profile/'Output'/'FixtureTeam.json').exists() and digest(profile/'Output'/'FixtureTeam.json')==digest(profile/'LegacyOutput'/'FixtureTeam.json'),'real compatible Team JSON copied')
   pointer=(profile/'AppData'/'ActiveFrontPackage.txt').read_text(encoding='utf-8-sig');check(pathlib.Path(pointer).is_dir() and (pathlib.Path(pointer)/'manifest.json').exists(),'real active layout points at valid managed package')
  else:check(prior==digest(settings),'new Settings conflicted but remained hash-identical')
  x,y=accent_button(welcome);m.click(h,p.pid,x,y);check(wait_state('entered-main'),'actual welcome Start Using button enters real backend')
 elif case in ('cancel','cancel2'):
  m.click(h,p.pid,768,970)
  check(wait_state('migration-started'),'actual native consent starts cancellable migration')
  time.sleep(.28);img=snap(h,p,'before-cancel');preview(img,'before-cancel');m.click(h,p.pid,1010,1124)
  check(wait_state('migration-cancelled'),'actual UI Cancel safely rolls back migration')
  time.sleep(.45);failed=snap(h,p,'cancelled');preview(failed,'cancelled')
  check(old()==source and not settings.exists(),'cancel retains all old files and rolls back new Settings')
  check(not (profile/'AppData'/'LegacyUserMigration'/'completed.json').exists(),'cancel never marks migration completed')
  x,y=accent_button(failed);m.click(h,p.pid,x,y)
  check(wait_state('migration-completed'),'actual native retry completes from unchanged source')
  time.sleep(.4);welcome=snap(h,p,'welcome');preview(welcome,'welcome')
  x,y=accent_button(welcome);m.click(h,p.pid,x,y);check(wait_state('entered-main'),'retry success Welcome button enters backend')
 else:raise RuntimeError('unknown case')
finally:
 if p.poll() is None:p.terminate();p.wait(timeout=10)
before=states();p,h=start()
try:
 time.sleep(1.3);snap(h,p,'restart')
 ss=states()[len(before):]
 if case=='decline':check('decision-skipped' in ss and 'detected' not in ss,'process restart honors declined decision')
 else:check('already-complete' in ss and 'detected' not in ss,'process restart is idempotent and no repeated prompt')
 check(old()==source,'source still unchanged after process restart')
finally:
 if p.poll() is None:p.terminate();p.wait(timeout=10)