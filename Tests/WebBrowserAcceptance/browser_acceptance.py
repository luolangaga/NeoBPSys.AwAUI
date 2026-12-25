import json, subprocess, tempfile, pathlib, base64, time, sys, os
from playwright.sync_api import sync_playwright, expect
from PIL import Image
base=pathlib.Path(__file__).resolve().parents[2]
root=base/'reference'/'neo-bpsys-wpf'/'Resources'
exe=base/'Plugins'/'WebRenderer'/'artifacts'/'publish'/'NeoBPSys.WebStream.exe'
runner=pathlib.Path(__file__).resolve().parent/'artifacts/publish/WebBrowserAcceptance.exe'
review=pathlib.Path(__file__).resolve().parent/'artifacts/browser-captures'
review.mkdir(parents=True,exist_ok=True)
checks=0
def check(ok,label):
 global checks
 if not ok: raise AssertionError(label)
 checks+=1; print("PASS",label,flush=True)
def encoded(key):return base64.urlsafe_b64encode(key.encode()).decode().rstrip('=')
with tempfile.TemporaryDirectory(prefix='NeoBP-BrowserFixture-') as fixture:
  child=subprocess.Popen([str(runner),str(root),str(exe),fixture],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,encoding='utf-8',creationflags=subprocess.CREATE_NO_WINDOW)
  def line():
    msg=child.stdout.readline()
    if not msg: raise RuntimeError(child.stderr.read())
    return json.loads(msg)
  def action(cmd):
    child.stdin.write(cmd+'\n');child.stdin.flush();r=line()
    if 'error' in r: raise RuntimeError(r['error'])
    return r
  try:
    cfg=line(); address=cfg['address']; print("fixture address",address,flush=True)
    with sync_playwright() as p:
      browser=p.chromium.launch(headless=True,args=['--disable-background-networking','--no-first-run'])
      context=browser.new_context(viewport={'width':1440,'height':810},device_scale_factor=1)
      errors=[]
      def new_page():
        page=context.new_page();page.on('pageerror',lambda e:errors.append(str(e)));page.on('requestfailed',lambda r:errors.append('network '+str(r.failure)+' '+r.url));return page
      page=new_page();page.goto(address);expect(page.locator('main.window-index a')).to_have_count(8,timeout=15000)
      check(True,'actual browser index has 8 original window routes')
      report={}
      for key in cfg['windows']:
        original=json.loads((root/'FrontedLayouts'/f'{key}.json').read_text(encoding='utf-8-sig'))
        n=len(original['ControlLayout']['Controls'])
        page.goto(address+'render/'+encoded(key))
        expect(page.locator('.canvas')).to_be_visible(timeout=20000)
        expect(page.locator('.canvas [data-control-root]')).to_have_count(n,timeout=10000)
        bg=page.locator('.background-layer').evaluate("""async el=>{const src=getComputedStyle(el).backgroundImage; if(src==='none')return null;let img=new Image();img.src=src.slice(5,-2);await img.decode();return {uri:img.src,width:img.naturalWidth,height:img.naturalHeight}}""")
        check(bg is not None and bg['width']>0 and bg['height']>0,key+' actual HTML background decoded')
        check(page.locator('[data-unsupported-control]').count()==0,key+' every original control renderer represented')
        if key=='CutSceneWindow':
          expect(page.locator('[data-talent-trait-display] img')).to_have_count(2,timeout=10000)
          check(True,'real talent icons rendered in actual CutScene')
        if key=='ScoreGlobalWindow':
          check(page.locator('[data-global-score-row] [data-score-cell]').count()>0,'actual global score cells rendered')
        page.screenshot(path=str(review/f'{key}.png'),animations='disabled',omit_background=True)
        canvas=page.locator('.canvas').bounding_box()
        check(abs(canvas['x'])<1 and abs(canvas['y'])<1 and abs(canvas['width']-1440)<1 and abs(canvas['height']-810)<1,key+' Fill canvas fits centered viewport exactly')
        check(page.locator('body').evaluate("el=>getComputedStyle(el).backgroundColor")=='rgba(0, 0, 0, 0)',key+' transparent compositing background')
        report[key]={'controls':n,'background':bg['width:'] if 'width:' in bg else [bg['width'],bg['height']],'canvas':canvas,'screenshot':f'{key}.png'}
      a=new_page();b=new_page()
      a.goto(address+'render/'+encoded('BpWindow'));b.goto(address+'render/'+encoded('ScoreGlobalWindow'))
      expect(a.locator('[data-control-name="SurTeamName"]')).to_contain_text('Fixture Home',timeout=20000)
      expect(b.locator('[data-control-name="HomeTeamName"]')).to_contain_text('Fixture Home',timeout=20000)
      initial_image=a.locator('[data-control-name="SurPick0"] img[data-image-element]').get_attribute('src',timeout=15000)
      check(initial_image.startswith('data:image/'),'BP real selected character image decoded from source material')
      action('pick')
      expect(a.locator('[data-control-name="SurPick0"] img[data-image-element]')).not_to_have_attribute('src',initial_image,timeout=15000)
      selected_image=a.locator('[data-control-name="SurPick0"] img[data-image-element]').get_attribute('src')
      check(selected_image.startswith('data:image/') and selected_image!=initial_image,'actual browser pick updates immediately by websocket')
      action('score');expect(b.locator('[data-control-name="HomeScoreTotal"]')).to_contain_text('5',timeout=15000)
      check(True,'other independent browser output receives actual score 5')
      action('swap');expect(a.locator('[data-control-name="SurTeamName"]')).to_contain_text('Fixture Away',timeout=15000);expect(b.locator('[data-control-name="HomeScoreTotal"]')).to_contain_text('8',timeout=15000);expect(b.locator('[data-control-name="AwayScoreTotal"]')).to_contain_text('1',timeout=15000)
      expect(b.locator('[data-control-name="HomeGlobalScoreRow"] [data-score-cell="Game1FirstHalf"] span')).to_have_text('5',timeout=15000)
      expect(b.locator('[data-control-name="HomeGlobalScoreRow"] [data-score-cell="Game1SecondHalf"] span')).to_have_text('3',timeout=15000)
      check(True,'two output routes simultaneously update after camp swap and 8:1 settlement, actual global score cells 5 and 3')
      action('save');action('mutate');expect(a.locator('[data-control-name="SurTeamName"]')).to_contain_text('Temporary',timeout=15000)
      action('reopen');expect(a.locator('[data-control-name="SurTeamName"]')).to_contain_text('Fixture Away',timeout=15000);expect(b.locator('[data-control-name="HomeScoreTotal"]')).to_contain_text('8',timeout=15000)
      check(True,'real archive save/mutate/reopen reflected on both browsers')
      # Close/reopen one actual browser route while independent score remains connected.
      a.close();time.sleep(.3);c=new_page();c.goto(address+'render/'+encoded('BpWindow'))
      expect(c.locator('[data-control-name="SurTeamName"]')).to_contain_text('Fixture Away',timeout=15000)
      expect(b.locator('[data-control-name="HomeScoreTotal"]')).to_contain_text('8')
      check(True,'real browser reconnect receives current authority while independent output continues')
      c.screenshot(path=str(review/'BpWindow-reconnected.png'),animations='disabled')
      b.screenshot(path=str(review/'ScoreGlobalWindow-settled.png'),animations='disabled')
      report['browser']={'version':browser.version,'checks':checks,'errors':errors}
      (review/'verification.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
      check(not any('TypeError' in x or 'ReferenceError' in x for x in errors),'no browser script crashes in real route workflow')
      print(f"PASS {checks}/{checks} actual browser checks",flush=True)
      context.close();browser.close()
  finally:
    try:child.stdin.write('quit\n');child.stdin.flush();child.wait(timeout=10)
    except Exception:child.terminate();child.wait(timeout=5)
