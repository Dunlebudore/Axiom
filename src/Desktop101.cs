using Forms=System.Windows.Forms;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
static class Desktop101 {
 [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint pid);
 internal const string LabSuffix=".Lab163";
 internal static int Run(string[] args){
  bool probe=args is ["--wake-check"],hidden=args is ["--tray"]||probe;

  string suffix=Hub.IsLab?LabSuffix:"";
  using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\MailBot35-Show"+suffix);
  using var single=new Mutex(true,@"Local\AI-Assistant-163-Once-Brief-Clean-v1"+suffix,out bool first);

  const string pidName=@"Local\SmartButler-WindowOwner-v1";
  if(!first){
   if(probe)return 7;
   try{
    using var page=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(pidName+suffix,System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read);
    using var pid=page.CreateViewAccessor(0,4,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
    uint owner=pid.ReadUInt32(0);
    if(owner>0&&owner<int.MaxValue)AllowSetForegroundWindow(owner);
   }catch(IOException){}catch(UnauthorizedAccessException){}
   signal.Set();return 0;
  }
  using var ownerPage=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateOrOpen(pidName+suffix,4);
  using var ownerId=ownerPage.CreateViewAccessor(0,4);
  ownerId.Write(0,Environment.ProcessId);
  try{
   Layout.Init();
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   bool safe=args is ["--safe-start"] or ["--arm-163-once"]||probe;
   var h=new Hub(probe,safe);
   var notify=h.Reserve(h.Save);
   var window=new Window09(h);
   bool quit=false;
   using var menu=new Forms.ContextMenuStrip();
   using var trayIcon=Brand.LoadDrawingIcon();
   void Show(){
    window.Show();window.WindowState=WindowState.Normal;window.ShowInTaskbar=true;
    window.Topmost=true;window.Activate();window.Topmost=false;window.Focus();
   }
   using var tray=new NativeTrayHost(trayIcon,menu,Show){Text=$"源节点 AXIOM {Brand.SemVer}"+(safe?" · 安全":"")};
   window.AttachSystemNotifier(tray.ShowInfoToast,Show);
   void Stop(){quit=true;window.ReleaseSystemResources();tray.Visible=false;Lifetime.Stop(h.Save);}
   app.SessionEnding+=(_,_)=>Stop();
   app.Exit+=(_,_)=>Stop();
   AppDomain.CurrentDomain.ProcessExit+=(_,_)=>{window.ReleaseSystemResources();Lifetime.Stop(h.Save);};
   void Exit(int code){
    Stop();app.Shutdown(code);
   }
   void UpdateTrayText(bool sleepOn){
    var msg=sleepOn?I18n.T(h,"tray.tipSleep",Brand.SemVer):I18n.T(h,"tray.tipRunning",Brand.SemVer);
    tray.Text=msg.Length>63?msg[..63]:msg;
    tray.Visible=true;
   }
   var openMenuItem=new Forms.ToolStripMenuItem(I18n.T(h,"tray.open"));
   openMenuItem.Click+=(_,_)=>Show();
   menu.Items.Add(openMenuItem);
   var sleepMenuItem=new Forms.ToolStripMenuItem(I18n.T(h,"tray.sleepOff"));
   sleepMenuItem.Click+=(_,_)=>{
    bool on=window.TogglePreventSleepFromTray();
    sleepMenuItem.Checked=on;
    sleepMenuItem.Text=on?I18n.T(h,"tray.sleepOn"):I18n.T(h,"tray.sleepOff");
    UpdateTrayText(on);
   };
   menu.Items.Add(sleepMenuItem);
   var exitMenuItem=new Forms.ToolStripMenuItem(I18n.T(h,"tray.exit"));
   exitMenuItem.Click+=(_,_)=>Exit(0);
   menu.Items.Add(exitMenuItem);
   window.LanguageChanged+=_=>{
    openMenuItem.Text=I18n.T(h,"tray.open");
    sleepMenuItem.Text=sleepMenuItem.Checked?I18n.T(h,"tray.sleepOn"):I18n.T(h,"tray.sleepOff");
    exitMenuItem.Text=I18n.T(h,"tray.exit");
    UpdateTrayText(sleepMenuItem.Checked);
   };
   window.StateChanged+=(_,_)=>{if(window.WindowState==WindowState.Minimized)tray.Visible=true;};
   window.Closing+=(_,e)=>{if(!quit){e.Cancel=true;window.Hide();tray.Visible=true;}};
   if(probe){
    window.ShowInTaskbar=false;window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=-6000;window.ShowActivated=false;
    tray.Text="源节点 · 隔离唤醒检查";tray.Visible=true;window.Show();window.Close();
    if(window.IsVisible||!tray.Visible)return 10;
   }else tray.Visible=true;
   if(!hidden)Show();
   if(notify>0&&!probe)tray.ShowInfoToast("源节点",$"有 {notify} 封新邮件待判断",false);
   var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
   var clock=Stopwatch.StartNew();Process? child=null;
   tick.Tick+=(_,_)=>{
    if(probe&&clock.Elapsed.TotalSeconds>15){Exit(9);return;}
    if(signal.WaitOne(0)){
     Show();
     if(probe){
      bool verified=tray.Visible&&window.IsVisible&&window.WindowState==WindowState.Normal&&!window.Topmost&&child!=null&&child.WaitForExit(4000)&&child.ExitCode==0;
      child?.Dispose();Exit(verified?0:8);
     }
    }
   };
   tick.Start();
   if(probe)child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--safe-start"){UseShellExecute=false,CreateNoWindow=true});
   var result=app.Run();tick.Stop();return result;
  }catch{Warn.Note("startup");return 5;}
 }
}
partial class Hub {
 internal int Reserve(Action commit){
  if(History is not {} history)return 0;
  var known=S.NoticeKeys;int count=0;int before=known.Count;
  known.UnionWith(history.Seen.Keys);
  foreach(var (id,row) in history.Rows){
   if(known.Add(id)&&S.Baseline&&row.Tag=="待我判断"&&!row.Assigned&&!row.Closed&&!S.Read.Contains(id))count++;
  }
  if(!S.Baseline||before!=known.Count){
   S.Baseline=true;commit();
  }
  return history.Enabled&&!Safe&&On("localMailNotice")?count:0;
 }
}









