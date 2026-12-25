sealed class WorkModeBus {
 public event Action<string,string>? Changed;
 public void Publish(string previousMode,string newMode){
  if(string.Equals(previousMode,newMode,StringComparison.Ordinal))return;
  Changed?.Invoke(previousMode,newMode);
 }
}

sealed class WallpaperConnector:IConnector {
 readonly Hub h;
 readonly Func<bool> isRunning;
 readonly Func<string,string[],CancellationToken,Task<bool>> runner;
 readonly Func<DateTimeOffset> clock;
 readonly int timeoutMs;
 int active;
 bool paused;
 int failures;
 DateTimeOffset resumeAt;
 string statusText="未启用";

 public string Id=>"wallpaper";
 public bool IsEnabled=>!h.Safe&&h.On("wallpaperEnabled")&&!string.IsNullOrWhiteSpace(h.Get("wallpaperExe"));
 public bool IsPaused=>paused;
 public int Failures=>failures;
 public long LastDurationMs{get;private set;}
 public string LastReason{get;private set;}="未触发";
 public bool PathValid{get;private set;}
 public string GetHealthStatus()=>!IsEnabled?"未启用":statusText;

 public WallpaperConnector(
  Hub h,
  Func<bool>? isRunning=null,
  Func<string,string[],CancellationToken,Task<bool>>? runner=null,
  Func<DateTimeOffset>? clock=null,
  int timeoutMs=3500){
  this.h=h;
  this.isRunning=isRunning??DefaultRunning;
  this.runner=runner??DefaultRunAsync;
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
  this.timeoutMs=timeoutMs;
  this.h.ModeBus.Changed+=OnModeChanged;
 }

 void OnModeChanged(string previousMode,string newMode){
  _=ApplyModeAsync(newMode,Lifetime.Token);
 }

 static bool DefaultRunning(){
  try{
   return Process.GetProcessesByName("wallpaper64").Length>0||Process.GetProcessesByName("wallpaper32").Length>0;
  }catch{return false;}
 }

 static async Task<bool> DefaultRunAsync(string exePath,string[] args,CancellationToken ct){
  var psi=new ProcessStartInfo(exePath){
   UseShellExecute=false,
   CreateNoWindow=true,
   WindowStyle=ProcessWindowStyle.Hidden
  };
  psi.ArgumentList.Add("-control");
  foreach(var a in args)psi.ArgumentList.Add(a);
  using var proc=Process.Start(psi);
  if(proc==null)return false;
  try{
   await proc.WaitForExitAsync(ct);
   return proc.ExitCode==0;
  }catch{
   try{if(!proc.HasExited)proc.Kill(true);}catch{}
   throw;
  }
 }

 internal bool ShouldPause(string mode)=>
  (mode=="游戏"&&h.On("wallpaperPauseInGame"))||
  (mode is "游戏" or "跑 AI"&&h.On("pauseGPU"));

 public Task RefreshAsync(CancellationToken ct)=>ApplyModeAsync(h.Mode,ct);

 public async Task ApplyModeAsync(string mode,CancellationToken ct){
  if(!IsEnabled){
   statusText="未启用";
   LastReason="未启用";
   PathValid=false;
   return;
  }
  if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
  if(Interlocked.Exchange(ref active,1)!=0)return;
  var sw=Stopwatch.StartNew();
  try{
   if(clock()<resumeAt){
    statusText="熔断冷却中";
    LastReason="熔断冷却";
    return;
   }
   string exe;
   try{
    exe=h.PathOK(h.Get("wallpaperExe"));
    var name=Path.GetFileName(exe);
    if(!name.Equals("wallpaper64.exe",StringComparison.OrdinalIgnoreCase)&&!name.Equals("wallpaper32.exe",StringComparison.OrdinalIgnoreCase)){
     statusText="路径无效（已安静降级）";
     LastReason="路径文件名无效";
     PathValid=false;
     return;
    }
    PathValid=true;
   }catch{
    statusText="未配置有效路径（已安静降级）";
    LastReason="路径校验失败";
    PathValid=false;
    return;
   }
   bool running;
   try{running=isRunning();}catch{running=false;}
   if(!running){
    statusText="未运行（已安静降级）";
    LastReason="进程未运行";
    return;
   }
   async Task<bool> Dispatch(params string[] args){
    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
    deadline.CancelAfter(timeoutMs);
    return await runner(exe,args,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
   }
   try{
    if(ShouldPause(mode)){
     if(!paused){
      if(!await Dispatch("pause").ConfigureAwait(false))throw new IOException();
      paused=true;
     }
     failures=0;
     resumeAt=default;
     statusText="已暂停（游戏模式）";
     LastReason="已发送暂停指令";
     return;
    }
    if(paused){
     if(!await Dispatch("play").ConfigureAwait(false))throw new IOException();
     paused=false;
    }
    if(!h.Demo){
     var target=h.Get("wallpaper."+mode);
     if(target=="")target=h.Get("wallpaper."+h.Now);
     if(target.StartsWith("playlist:")&&Regex.IsMatch(target[9..],@"^[\w .-]{1,80}$")){
      if(!await Dispatch("openPlaylist","-playlist",target[9..]).ConfigureAwait(false))throw new IOException();
     }else if(target!=""){
      string wallFile;
      try{wallFile=h.PathOK(target);}catch{wallFile="";}
      if(wallFile!=""){
       if(!await Dispatch("openWallpaper","-file",wallFile).ConfigureAwait(false))throw new IOException();
      }
     }
    }
    failures=0;
    resumeAt=default;
    statusText="运行中";
    LastReason="正常";
   }catch{
    if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
    var fail=FailurePolicy.Next(failures,clock());
    failures=fail.n;
    resumeAt=fail.resume;
    statusText=failures>=3?"熔断冷却中":"通信失败（已安静降级）";
    LastReason=failures>=3?"熔断冷却":"通信失败";
    Warn.Note("wallpaper");
   }
  }catch(OperationCanceledException){}
  finally{sw.Stop();LastDurationMs=sw.ElapsedMilliseconds;Volatile.Write(ref active,0);}
 }
}
