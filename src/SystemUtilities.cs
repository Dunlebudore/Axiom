using System.Runtime.InteropServices;
using System.Windows.Interop;

internal sealed class GlobalHotkeyManager {
 internal const int WmHotkey=0x0312;
 internal const uint ModAlt=0x0001;
 internal const uint ModNoRepeat=0x4000;
 internal const uint VkSpace=0x20;
 internal const int DefaultHotkeyId=0x5A18;

 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hWnd,int id,uint fsModifiers,uint vk);
 [DllImport("user32.dll",SetLastError=true)]static extern bool UnregisterHotKey(IntPtr hWnd,int id);

 readonly Func<IntPtr,int,uint,uint,bool> registerFn;
 readonly Func<IntPtr,int,bool> unregisterFn;
 readonly Action onActivated;
 HwndSource? source;
 IntPtr boundHwnd;
 bool registered;

 internal bool IsRegistered=>registered;
 internal bool IsConflict{get;private set;}
 internal string StatusText{get;private set;}="全局热键 Alt+Space · 未挂载";

 internal GlobalHotkeyManager(
  Action onActivated,
  Func<IntPtr,int,uint,uint,bool>? registerFn=null,
  Func<IntPtr,int,bool>? unregisterFn=null){
  this.onActivated=onActivated;
  this.registerFn=registerFn??RegisterHotKey;
  this.unregisterFn=unregisterFn??UnregisterHotKey;
 }

 internal bool TryRegister(Window window){
  try{
   var hwnd=new WindowInteropHelper(window).Handle;
   if(hwnd==IntPtr.Zero){
    StatusText="全局热键 · 窗口句柄未就绪";
    return false;
   }
   Unregister();
   source=HwndSource.FromHwnd(hwnd);
   source?.AddHook(WndProc);
   return TryRegisterRaw(hwnd);
  }catch{
   IsConflict=true;
   registered=false;
   StatusText="Alt+Space 注册异常，已静默降级";
   return false;
  }
 }

 internal bool TryRegisterRaw(IntPtr hwnd){
  boundHwnd=hwnd;
  try{
   bool ok=registerFn(hwnd,DefaultHotkeyId,ModAlt|ModNoRepeat,VkSpace);
   registered=ok;
   IsConflict=!ok;
   StatusText=ok
    ?"全局热键 Alt+Space · 已就绪"
    :"Alt+Space 已被其他程序占用，已静默降级";
   return ok;
  }catch{
   registered=false;
   IsConflict=true;
   StatusText="Alt+Space 已被其他程序占用，已静默降级";
   return false;
  }
 }

 IntPtr WndProc(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){
  if(msg==WmHotkey&&wParam.ToInt32()==DefaultHotkeyId){
   onActivated();
   handled=true;
  }
  return IntPtr.Zero;
 }

 internal void Unregister(){
  try{
   if(registered&&boundHwnd!=IntPtr.Zero){
    _=unregisterFn(boundHwnd,DefaultHotkeyId);
   }
  }catch{}
  try{
   source?.RemoveHook(WndProc);
  }catch{}
  source=null;
  registered=false;
  boundHwnd=IntPtr.Zero;
 }
}

internal sealed class SleepInhibitor {
 internal const uint EsContinuous=0x80000000;
 internal const uint EsSystemRequired=0x00000001;
 internal const uint EsDisplayRequired=0x00000002;

 [DllImport("kernel32.dll")]static extern uint SetThreadExecutionState(uint esFlags);

 readonly Func<uint,uint> applyState;
 bool active;

 internal bool IsActive=>active;

 internal SleepInhibitor(Func<uint,uint>? applyState=null){
  this.applyState=applyState??SetThreadExecutionState;
 }

 internal bool Enable(){
  try{
   _=applyState(EsContinuous|EsSystemRequired|EsDisplayRequired);
   active=true;
   return true;
  }catch{
   active=false;
   return false;
  }
 }

 internal void Disable(){
  if(!active)return;
  try{_=applyState(EsContinuous);}catch{}
  active=false;
 }

 internal bool Toggle(){
  if(active){Disable();return false;}
  return Enable();
 }

 internal void Release()=>Disable();
}
