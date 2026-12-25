import importlib.util,pathlib,subprocess,time,sys,json,os,hashlib,re
from PIL import Image
repo=pathlib.Path(sys.argv[1]);out=pathlib.Path(sys.argv[2]);exe=pathlib.Path(sys.argv[3]);case=sys.argv[4]
profile=pathlib.Path(json.loads((out/'fixtures.json').read_text())[case]);proof=out/case;proof.mkdir(exist_ok=True)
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
source=old();settings=profile/'AppData'/'Settings.json'
p=subprocess.Popen([str(exe),'--capture-test','--page','legacy-migration-proof'],cwd=exe.parent,env=env,creationflags=0x08000000)
def snap(h,name,preview=True):
 path=proof/(name+'.png');m.snapshot(h,p.pid,path);im=Image.open(path).convert('RGB')
 if name.startswith('frame-') or name.startswith('celebration-'):
  with (proof/'frame-timestamps.txt').open('a') as timefile:timefile.write(name+' '+str(round(time.monotonic()*1000))+'\n')
 if preview:
  copy=im.copy();copy.thumbnail((1010,800));copy.save(proof/(name+'-preview.png'))
 return im
def button(im):
 w,h=im.size;best=(0,0,[])
 for y in range(h//2,h*9//10):
  xs=[x for x in range(w//5,w*4//5,3) if (lambda c:c[0]<175 and c[1]>140 and c[2]>180 and c[2]-c[0]>60)(im.getpixel((x,y)))]
  if len(xs)>best[0]:best=(len(xs),y,xs)
 n,y,xs=best
 if n<45:raise AssertionError('No native accent button')
 return int((min(xs)+max(xs))/2),y+6
def wait(want,limit=45):
 end=time.monotonic()+limit
 while time.monotonic()<end:
  if want in states():return True
  time.sleep(.05)
 return False
def modal_records():
 rec=[]
 for line in states().splitlines():
  match=re.search(r'modal-stage:([^:]+):same=(True|False):t=(\d+):bounds=([\d.,-]+)',line)
  if match:rec.append((match[1],match[2]=='True',int(match[3]),match[4]))
 return rec
try:
 for _ in range(80):
  wins=m.visible(p.pid,'Neo BP System')
  if wins:break
  time.sleep(.10)
 h=wins[0];time.sleep(1.2);prompt=snap(h,'ask')
 check(old()==source and not settings.exists(),'initial native modal detects only existence')
 check(wait('modal-stage:Ask',4),'actual modal panel identity observed before action')
 px,py=button(prompt)
 if case=='decline':
  for i in range(5):snap(h,'breathe-%02d'%i,preview=False);time.sleep(.18)
  w,hh=prompt.size;m.click(h,p.pid,w-px,py);check(wait('entered-main'),'same native host Skip exits to backend')
  check((profile/'AppData'/'LegacyMigrationDecision.v1.txt').exists() and not settings.exists(),'decline remembers decision without migration')
 else:
  m.click(h,p.pid,px,py);check(wait('migration-started',4),'native primary action starts real migration while dialog stays open')
  check(wait('modal-stage:Working',4),'same panel enters real working state')
  # capture the visible native sequence; use footer coordinates from the original two-button panel
  if case=='cancel':
   time.sleep(.03);w,hh=prompt.size;m.click(h,p.pid,w-px,py)
   check(wait('migration-cancelled',15),'native same-modal Cancel rolls back transaction')
   check(wait('modal-stage:Failed',5),'same modal transitions into retry state')
   time.sleep(.4);failed=snap(h,'failed')
   check(old()==source and not settings.exists(),'cancel leaves original and target state protected')
   x,y=button(failed);m.click(h,p.pid,x,y)
  for i in range(25):
   snap(h,'frame-%02d'%i,preview=False)
   if 'migration-completed' in states():break
   time.sleep(.1)
  check(wait('migration-completed',45),'real migration reaches completion')
  check(wait('modal-stage:Welcome',5),'same modal renders Welcome stage')
  for i in range(6):
   snap(h,'celebration-%02d'%i,preview=False);time.sleep(.10)
  welcome=snap(h,'welcome')
  records=modal_records();print('MODALS',records,flush=True)
  check(all(same for _,same,_,_ in records),'all visible states preserve the actual same modal Element instance')
  check(all('logos=True' in line for line in states().splitlines() if line.startswith('modal-stage:')),'old and new logo native elements persist across every stage')
  settled=re.search(r'modal-settled:Ask:same=True:t=\d+:bounds=([\d.,-]+)',states())
  check(settled is not None,'native initial entrance scale settles before actual confirmation')
  check(len(set([settled[1]]+[rec[3] for rec in records if rec[0]!='Ask']))==1,'actual modal settled geometry stays constant through all transitions')
  work=[t for s,_,t,_ in records if s=='Working'][-1];done=[t for s,_,t,_ in records if s=='Welcome'][-1]
  check(done-work>=2000,f'working stage actual visible at least 2s ({done-work} ms)')
  check(old()==source and settings.exists(),'old data unchanged and new real Settings present')
  x,y=button(welcome);m.click(h,p.pid,x,y);check(wait('entered-main',5),'native Start Using closes same dialog and enters actual backend')
finally:
 if p.poll() is None:p.terminate();p.wait(timeout=10)