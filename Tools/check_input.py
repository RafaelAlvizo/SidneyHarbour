"""Drive the visible game window with real Win32 mouse/keyboard input at 1280x720."""
import ctypes as c,ctypes.wintypes as w,subprocess,pathlib,time,json,sys
root=pathlib.Path(__file__).resolve().parents[1];report=root/'Reports'/'InputCheck';report.mkdir(exist_ok=True)
u=c.windll.user32;u.SetProcessDPIAware();u.GetForegroundWindow.restype=w.HWND
previous=u.GetForegroundWindow();cursor=w.POINT();u.GetCursorPos(c.byref(cursor))
status=report/'input-status.json'
if status.exists():status.rename(report/('previous-'+str(int(time.time()))+'.json'))
startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=1
p=subprocess.Popen([str(root/'Builds/Windows/SidneyHarbor.exe'),'-harborInputTest','-harborReportDir',str(report),'-screen-width','1280','-screen-height','720','-screen-fullscreen','0','-logFile',str(report/'player.log')],startupinfo=startup)
hwnd=None
def find_window(handle,_):
 global hwnd
 pid=w.DWORD();u.GetWindowThreadProcessId(handle,c.byref(pid))
 if pid.value==p.pid and u.IsWindowVisible(handle):hwnd=handle
 return True
callback=c.WINFUNCTYPE(w.BOOL,w.HWND,w.LPARAM)(find_window)
for _ in range(100):
 u.EnumWindows(callback,0)
 if hwnd:break
 time.sleep(.1)
if not hwnd:raise RuntimeError('Player window did not appear')
u.ShowWindow(hwnd,9);u.SetForegroundWindow(hwnd)
def focus():
 if u.GetForegroundWindow()!=hwnd:
  u.keybd_event(0x12,0,0,0);u.SetForegroundWindow(hwnd);u.keybd_event(0x12,0,2,0);time.sleep(.2)
 if u.GetForegroundWindow()!=hwnd:raise RuntimeError('Game is not foreground; refusing to send input to another application')
def key(code):
 focus();u.keybd_event(code,0,0,0);time.sleep(.07);u.keybd_event(code,0,2,0);time.sleep(.10)
def click(x,y,move=True):
 focus()
 if move:
  rect=w.RECT();u.GetClientRect(hwnd,c.byref(rect));point=w.POINT(int(x/1600*rect.right),int(y/900*rect.bottom));u.ClientToScreen(hwnd,c.byref(point));u.SetCursorPos(point.x,point.y);time.sleep(.07)
 u.mouse_event(2,0,0,0,0);time.sleep(.10);u.mouse_event(4,0,0,0,0);time.sleep(.18)
def capture(name):
 from PIL import ImageGrab
 focus();rect=w.RECT();u.GetClientRect(hwnd,c.byref(rect));point=w.POINT();u.ClientToScreen(hwnd,c.byref(point));ImageGrab.grab(bbox=(point.x,point.y,point.x+rect.right,point.y+rect.bottom)).save(report/name)
def wait_for(predicate,timeout=1.8):
 end=time.time()+timeout
 while time.time()<end:
  try:
   if predicate(json.loads(status.read_text())):return True
  except (ValueError,OSError):pass
  time.sleep(.05)
 return False
def verified_click(x,y,predicate):
 for attempt in range(3):
  click(x,y)
  if wait_for(predicate):return
  print('INPUT_RETRY',x,y,attempt+1,flush=True)
 capture('unregistered-click.png');raise RuntimeError('Mouse input did not register at '+str((x,y)))
last=None;deadline=time.time()+330;stitch_at=0;pattern_at=0
try:
 while time.time()<deadline:
  try:data=json.loads(status.read_text())
  except (OSError,ValueError):time.sleep(.08);continue
  stage=data['stage']
  if stage=='failed':raise RuntimeError(data.get('error'))
  if stage=='done':print(json.dumps(data,indent=2),flush=True);break
  if stage=='patterns':
   if time.time()-pattern_at>.55:click(477+216*data['activityAnswer'],584);pattern_at=time.time()
  elif stage=='stitch':
   if .45<data['needle']<.55 and time.time()-stitch_at>.5:key(0x20);stitch_at=time.time()
  elif stage!=last:
   print('INPUT_STAGE',stage,flush=True);time.sleep(.4);focus();capture('stage-'+stage+'-before.png')
   if stage=='begin':
    from PIL import ImageGrab
    rect=w.RECT();u.GetClientRect(hwnd,c.byref(rect));point=w.POINT();u.ClientToScreen(hwnd,c.byref(point));print('GAME_RECT',point.x,point.y,rect.right,rect.bottom,flush=True)
    ImageGrab.grab(bbox=(point.x,point.y,point.x+rect.right,point.y+rect.bottom)).save(report/'before-input.png');click(250,725)
   elif stage=='walk':u.keybd_event(0x57,0,0,0);time.sleep(.7);u.keybd_event(0x57,0,2,0)
   elif stage in ('thirdperson','firstperson'):key(0x56)
   elif stage=='journal':key(9)
   elif stage=='map':key(27);key(0x4D)
   elif stage=='inventory':key(27);key(0x49)
   elif stage=='pause':key(27);key(27)
   elif stage=='settings':verified_click(525,425,lambda s:s['page']=='settings')
   elif stage=='quality':click(525,645)
   elif stage=='wardrobe':key(0x43)
   elif stage=='stylepreset':click(734,491)
   elif stage=='styleoutfit':click(986,585)
   elif stage=='styleskin':click(823,678)
   elif stage=='stylename':
    click(890,348)
    u.keybd_event(0x11,0,0,0);key(0x41);u.keybd_event(0x11,0,2,0)
    for letter in 'ROWAN':key(ord(letter))
    click(1100,746)
   elif stage=='emotes':key(0x42)
   elif stage=='wave':click(422,588)
   elif stage in ('talk','club'):key(0x45)
   elif stage=='chat':
    click(706,605)
    for letter in 'COFFEE':key(ord(letter))
    click(1214,605)
   elif stage=='gift':click(922,663)
   elif stage=='giftbread':click(1140,358)
   elif stage=='townalbum':key(27);key(0x4A)
   elif stage=='patternselect':click(451,637)
   elif stage=='patternbegin':click(800,744)
   elif stage=='activityresult':click(1050,738)
   elif stage in ('mail','table','placed'):key(0x45)
   elif stage=='letter':click(1117,750)
   elif stage=='patchwork':
    for color in range(4):
     verified_click(1140,375+color*61,lambda s:s['selectedFabric']==color)
     for y in range(5):
      for x in range(5):
       if (abs(x-2)+abs(y-2))%4==color:verified_click(679+x*68,365+y*68,lambda s:s['quilt'][y*5+x]==color)
    verified_click(1140,744,lambda s:s['stage']!='patchwork')
    time.sleep(.3);capture('after-patchwork-input.png')
   elif stage=='result':click(1120,745)
   elif stage=='catalogue':key(0x48)
   elif stage=='place':click(449,487)
   elif stage=='ghost':time.sleep(.5);click(800,450,False)
   elif stage=='store':click(515,518)
   time.sleep(.2)
   try:capture('stage-'+stage+'-after.png')
   except RuntimeError:pass
   last=stage
  time.sleep(.035)
 else:raise TimeoutError('Input check timed out')
 p.wait(timeout=10)
 if p.returncode:raise RuntimeError('Player failed with exit '+str(p.returncode))
finally:
 for code in [0x57,0x20,0x45]:u.keybd_event(code,0,2,0)
 u.SetCursorPos(cursor.x,cursor.y)
 if previous:u.SetForegroundWindow(previous)
