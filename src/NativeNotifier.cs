using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

internal sealed class NativeTrayHost : Forms.NativeWindow, IDisposable {
 internal const uint WmAppCallback=0x8000+0x42; // WM_APP + 0x42
 internal const int WmLButtonUp=0x0202;
 internal const int WmLButtonDblClk=0x0203;
 internal const int WmRButtonUp=0x0205;
 internal const int WmContextMenu=0x007B;
 internal const int NinBalloonUserClick=0x0405;

 internal const uint NimAdd=0x00000000;
 internal const uint NimModify=0x00000001;
 internal const uint NimDelete=0x00000002;

 internal const uint NifMessage=0x00000001;
 internal const uint NifIcon=0x00000002;
 internal const uint NifTip=0x00000004;
 internal const uint NifInfo=0x00000010;

 internal const uint NiifInfo=0x00000001;
 internal const uint NiifWarning=0x00000002;

 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 internal struct NotifyIconDataW {
  public uint cbSize;
  public IntPtr hWnd;
  public uint uID;
  public uint uFlags;
  public uint uCallbackMessage;
  public IntPtr hIcon;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string szTip;
  public uint dwState;
  public uint dwStateMask;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string szInfo;
  public uint uTimeoutOrVersion;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string szInfoTitle;
  public uint dwInfoFlags;
  public Guid guidItem;
  public IntPtr hBalloonIcon;
 }

 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
 static extern bool Shell_NotifyIconW(uint dwMessage,ref NotifyIconDataW lpData);

 [DllImport("user32.dll")]
 static extern bool SetForegroundWindow(IntPtr hWnd);

 const uint TrayId=1;
 readonly System.Drawing.Icon icon;
 readonly Forms.ContextMenuStrip? contextMenu;
 readonly Action onActivate;
 bool visible;
 bool disposed;
 string tip="";

 internal NativeTrayHost(System.Drawing.Icon icon,Forms.ContextMenuStrip? contextMenu,Action onActivate){
  this.icon=icon;
  this.contextMenu=contextMenu;
  this.onActivate=onActivate;
  CreateHandle(new Forms.CreateParams{Caption="SourceNodeAxiomTrayMsgWnd"});
 }

 static string Trunc(string? s,int max){
  if(string.IsNullOrEmpty(s))return "";
  var clean=Regex.Replace(s,@"[\r\n\t]+"," ").Trim();
  return clean.Length>max?clean[..max]:clean;
 }

 internal static NotifyIconDataW BuildInfoPacket(IntPtr hwnd,uint uid,string title,string body,bool warning)=>
  new(){
   cbSize=(uint)Marshal.SizeOf<NotifyIconDataW>(),
   hWnd=hwnd,
   uID=uid,
   uFlags=NifInfo,
   szTip="",
   szInfoTitle=Trunc(title,63),
   szInfo=Trunc(body,255),
   dwInfoFlags=warning?NiifWarning:NiifInfo,
   uTimeoutOrVersion=5000
  };

 internal bool Visible{
  get=>visible;
  set{
   if(disposed||visible==value)return;
   if(value){
    var nid=new NotifyIconDataW{
     cbSize=(uint)Marshal.SizeOf<NotifyIconDataW>(),
     hWnd=Handle,
     uID=TrayId,
     uFlags=NifMessage|NifIcon|NifTip,
     uCallbackMessage=WmAppCallback,
     hIcon=icon.Handle,
     szTip=Trunc(tip,127),
     szInfo="",
     szInfoTitle=""
    };
    visible=Shell_NotifyIconW(NimAdd,ref nid);
   }else{
    var nid=new NotifyIconDataW{
     cbSize=(uint)Marshal.SizeOf<NotifyIconDataW>(),
     hWnd=Handle,
     uID=TrayId,
     szTip="",
     szInfo="",
     szInfoTitle=""
    };
    Shell_NotifyIconW(NimDelete,ref nid);
    visible=false;
   }
  }
 }

 internal string Text{
  get=>tip;
  set{
   tip=Trunc(value,127);
   if(disposed||!visible)return;
   var nid=new NotifyIconDataW{
    cbSize=(uint)Marshal.SizeOf<NotifyIconDataW>(),
    hWnd=Handle,
    uID=TrayId,
    uFlags=NifTip,
    szTip=tip,
    szInfo="",
    szInfoTitle=""
   };
   Shell_NotifyIconW(NimModify,ref nid);
  }
 }

 internal bool ShowInfoToast(string title,string body,bool warning=false){
  if(disposed)return false;
  if(!visible)Visible=true;
  if(!visible)return false;
  var nid=BuildInfoPacket(Handle,TrayId,title,body,warning);
  return Shell_NotifyIconW(NimModify,ref nid);
 }

 protected override void WndProc(ref Forms.Message m){
  if(m.Msg==(int)WmAppCallback){
   int ev=(int)(m.LParam.ToInt64()&0xFFFF);
   if(ev is WmLButtonUp or WmLButtonDblClk or NinBalloonUserClick){
    onActivate();
    return;
   }
   if(ev is WmRButtonUp or WmContextMenu){
    if(contextMenu!=null){
     SetForegroundWindow(Handle);
     contextMenu.Show(Forms.Cursor.Position);
    }
    return;
   }
  }
  base.WndProc(ref m);
 }

 public void Dispose(){
  if(disposed)return;
  Visible=false;
  disposed=true;
  try{if(Handle!=IntPtr.Zero)DestroyHandle();}catch{}
 }
}

internal sealed class SystemNotificationService {
 readonly object gate=new();
 readonly Dictionary<string,DateTimeOffset> lastSent=new(StringComparer.OrdinalIgnoreCase);
 readonly Func<DateTimeOffset> clock;
 Func<string,string,bool,bool>? sink;
 Action? onActivate;

 internal long SentCount{get;private set;}
 internal string LastTitle{get;private set;}="";
 internal string LastBody{get;private set;}="";

 internal SystemNotificationService(Func<DateTimeOffset>? clock=null){
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
 }

 internal void Attach(Func<string,string,bool,bool>? notificationSink,Action? activateCallback=null){
  lock(gate){
   sink=notificationSink;
   onActivate=activateCallback;
  }
 }

 internal bool TryNotify(string eventKey,string title,string body,bool isWarning=false,TimeSpan? throttle=null){
  if(string.IsNullOrWhiteSpace(eventKey)||string.IsNullOrWhiteSpace(body))return false;
  var now=clock();
  var window=throttle??TimeSpan.FromMinutes(10);
  Func<string,string,bool,bool>? target;
  lock(gate){
   if(lastSent.TryGetValue(eventKey,out var prev)&&now-prev<window)return false;
   lastSent[eventKey]=now;
   LastTitle=title.Trim();
   LastBody=body.Trim();
   SentCount++;
   target=sink;
  }
  if(target==null)return true;
  try{return target(LastTitle,LastBody,isWarning);}catch{return false;}
 }

 internal void HandleToastClick(){
  Action? cb;
  lock(gate)cb=onActivate;
  cb?.Invoke();
 }
}
