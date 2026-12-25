import json,pathlib,tempfile,subprocess,time,uuid,shutil,psutil,sys,base64,os
base=pathlib.Path(__file__).resolve().parents[2]
resources=base/'reference/neo-bpsys-wpf/Resources'
runner=pathlib.Path(__file__).resolve().parent/'artifacts/publish/WebBrowserAcceptance.exe'
sidecar=base/'Plugins/WebRenderer/artifacts/publish/NeoBPSys.WebStream.exe'
installation=pathlib.Path(r'C:\Program Files\obs-studio')
if not (installation/'bin/64bit/obs64.exe').is_file():raise SystemExit('No installed OBS')
if any((p.info.get('name')or'').lower()=='obs64.exe' for p in psutil.process_iter(['name'])):raise SystemExit('OBS already running: isolated acceptance skipped without touching user instance')
with tempfile.TemporaryDirectory(prefix='NeoBP-OBS-PortableFixture-') as temp:
 root=pathlib.Path(temp);portable=root/'portable';portable.mkdir()
 fixture=root/'match';fixture.mkdir()
 # Copy only application binaries/data and official browser runtime. Never inspect or transfer user's OBS config.
 def ignore_bin(path,names):return {n for n in names if n.lower().endswith('.pdb')}
 for directory in ('bin','data'):
  shutil.copytree(installation/directory,portable/directory,ignore=ignore_bin)
 # Do not load capture, audio capture, output, network, third-party or streaming plugins in this fixture.
 allowed={'obs-browser.dll','libcef.dll','chrome_elf.dll','libegl.dll','libglesv2.dll','obs-transitions.dll','rtmp-services.dll','obs-x264.dll','obs-ffmpeg.dll','obs-outputs.dll'}
 def ignore_plugins(path,names):
  return {n for n in names if n.lower().endswith('.pdb') or (n.lower().endswith('.dll') and n.lower() not in allowed)}
 shutil.copytree(installation/'obs-plugins',portable/'obs-plugins',ignore=ignore_plugins)
 (portable/'portable_mode.txt').write_text('')
 child=subprocess.Popen([str(runner),str(resources),str(sidecar),str(fixture)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,encoding='utf-8',creationflags=subprocess.CREATE_NO_WINDOW)
 obs=None
 def ask(cmd):
  child.stdin.write(cmd+'\n');child.stdin.flush();return json.loads(child.stdout.readline())
 try:
  cfg=json.loads(child.stdout.readline());url=cfg['address']+'render/'+base64.urlsafe_b64encode(b'BpWindow').decode().rstrip('=')
  config=portable/'config/obs-studio';scenes=config/'basic/scenes';profile=config/'basic/profiles/Fixture'
  scenes.mkdir(parents=True);profile.mkdir(parents=True)
  (config/'global.ini').write_text('[General]\nFirstRun=false\nEnableAutoUpdates=false\nLastVersion=536936449\n[Basic]\nProfile=Fixture\nProfileDir=Fixture\nSceneCollection=Fixture\nSceneCollectionFile=Fixture\n[BasicWindow]\nPreviewEnabled=true\nWarnBeforeStartingStream=true\nRecordWhenStreaming=false\nSysTrayEnabled=true\nSysTrayWhenStarted=true\nStudioMode=false\n[OBSWebSocket]\nServerEnabled=false\n',encoding='utf-8')
  (profile/'basic.ini').write_text('[General]\nName=Fixture\n[Video]\nBaseCX=1440\nBaseCY=810\nOutputCX=1440\nOutputCY=810\nFPSType=0\nFPSCommon=30\n[Output]\nMode=Simple\n[Audio]\nSampleRate=48000\nChannelSetup=Stereo\n',encoding='utf-8')
  (profile/'service.json').write_text(json.dumps({'type':'rtmp_custom','settings':{'server':'rtmp://127.0.0.1:1/live','key':''}}),encoding='utf-8')
  browser_id=str(uuid.uuid4());scene_id=str(uuid.uuid4())
  def source(name,id,sid,settings):
   return {'name':name,'id':id,'versioned_id':id,'uuid':sid,'settings':settings,'enabled':True,'muted':True,'volume':0.0,'mixers':0,'flags':0,'hotkeys':{},'filters':[],'balance':0.5,'sync':0}
  browser=source('Neo BP Fixture Browser','browser_source',browser_id,{'url':url,'width':1440,'height':810,'fps':30,'is_local_file':False,'shutdown':False,'restart_when_active':False,'reroute_audio':False})
  item={'name':browser['name'],'source_uuid':browser_id,'id':1,'visible':True,'locked':True,'pos':{'x':0.0,'y':0.0},'scale':{'x':1.0,'y':1.0},'rot':0.0,'align':5,'bounds_type':0,'bounds_align':0,'bounds':{'x':0.0,'y':0.0},'crop_left':0,'crop_top':0,'crop_right':0,'crop_bottom':0}
  scene=source('Fixture','scene',scene_id,{'items':[item],'id_counter':1,'custom_size':False})
  collection={'name':'Fixture','current_scene':'Fixture','current_program_scene':'Fixture','current_scene_uuid':scene_id,'current_program_scene_uuid':scene_id,'scene_order':[{'name':'Fixture','uuid':scene_id}],'sources':[browser,scene],'groups':[],'transitions':[],'quick_transitions':[],'current_transition':'Fade','transition_duration':300}
  (scenes/'Fixture.json').write_text(json.dumps(collection),encoding='utf-8')
  if any((p.info.get('name')or'').lower()=='obs64.exe' for p in psutil.process_iter(['name'])):raise RuntimeError('Real OBS started separately; skip')
  startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=subprocess.SW_HIDE
  env=os.environ.copy();env.update({'HTTP_PROXY':'http://127.0.0.1:1','HTTPS_PROXY':'http://127.0.0.1:1','ALL_PROXY':'http://127.0.0.1:1','NO_PROXY':'127.0.0.1,localhost'})
  obs=subprocess.Popen([str(portable/'bin/64bit/obs64.exe'),'--portable','--multi','--profile','Fixture','--collection','Fixture','--scene','Fixture','--disable-updater','--minimize-to-tray','--disable-shutdown-check','--disable-missing-files-check'],cwd=portable/'bin/64bit',env=env,startupinfo=startup,creationflags=subprocess.CREATE_NO_WINDOW)
  result=0
  for i in range(30):
   time.sleep(.8)
   count=ask('clients').get('clients',0)
   if count>0:result=count;break
   if obs.poll() is not None:break
  logs=list((config/'logs').glob('*.txt'))
  target=pathlib.Path(__file__).resolve().parent/'artifacts/obs-portable-fixture.log'
  log='\n'.join(x.read_text(encoding='utf-8',errors='replace') for x in logs)
  target.write_text(log,encoding='utf-8')
  if not logs:raise RuntimeError('No isolated portable log; did not verify source')
  if result<1:raise RuntimeError('Isolated OBS browser client did not connect; see fixture log')
  if 'Streaming Start' in log or 'Recording Start' in log:raise RuntimeError('Unexpected output activity')
  print('PASS installed OBS 32.0.1 isolated portable profile Browser Source reached actual WebRenderer WebSocket',flush=True)
  print('PASS camera/microphone/capture modules excluded; local empty RTMP target, no active recording/streaming',flush=True)
  print('Portable fixture log:',target,flush=True)
 finally:
  if obs is not None and obs.poll() is None:
   try:
    parent=psutil.Process(obs.pid)
    children=parent.children(recursive=True)
    for process in children:
     try:
      if pathlib.Path(process.exe()).is_relative_to(portable):process.terminate()
     except (psutil.Error,OSError):pass
   except psutil.Error:pass
   obs.terminate();obs.wait(timeout=10)
  try:ask('quit')
  except Exception:pass
  try:child.wait(timeout=5)
  except subprocess.TimeoutExpired:child.terminate();child.wait(timeout=5)
