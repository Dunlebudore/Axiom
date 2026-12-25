using System.IO.Pipes;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Runtime.InteropServices;
using System.Text;
static class PipeLink {
 public static NamedPipeServerStream Listen(string id){
  var sid=WindowsIdentity.GetCurrent().User??throw new UnauthorizedAccessException();
  var acl=new PipeSecurity();acl.SetAccessRuleProtection(true,false);acl.SetOwner(sid);
  acl.AddAccessRule(new PipeAccessRule(sid,PipeAccessRights.ReadWrite,AccessControlType.Allow));
  return NamedPipeServerStreamAcl.Create("HubSensors-"+id,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.FirstPipeInstance,4096,0,acl);
 }
 public static bool IsPrivate(NamedPipeServerStream s){
  var a=s.GetAccessControl();var rules=a.GetAccessRules(true,true,typeof(SecurityIdentifier));
  return !s.CanWrite&&s.CanRead&&a.AreAccessRulesProtected&&rules.Count==1&&rules[0] is PipeAccessRule r&&r.AccessControlType==AccessControlType.Allow&&r.IdentityReference.Equals(WindowsIdentity.GetCurrent().User);
 }
 public static async Task Read(bool elevated,Action<Frame> accept,CancellationToken stop,Action<string>? onCleanupError=null){
  stop.ThrowIfCancellationRequested();
  var id=Guid.NewGuid().ToString("N");
  using var server=Listen(id);
  if(!IsPrivate(server))throw new UnauthorizedAccessException();
  string file=Path.Combine(Layout.App,"helper","Sensors.exe");Layout.Check(file);
  var start=new ProcessStartInfo(file,id+" "+Environment.ProcessId){
   UseShellExecute=elevated,WorkingDirectory=Path.GetDirectoryName(file)!,WindowStyle=ProcessWindowStyle.Hidden,CreateNoWindow=true};
  if(elevated)start.Verb="runas";
  stop.ThrowIfCancellationRequested();
  using var child=Process.Start(start)??throw new IOException();
  try{
   using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
   timeout.CancelAfter(30000);
   await server.WaitForConnectionAsync(timeout.Token);
   if(!Frame.GetNamedPipeClientProcessId(server.SafePipeHandle,out uint pid)||pid!=child.Id)throw new IOException();
   var bytes=new byte[8192];int pos=0;
   while(!stop.IsCancellationRequested){
    int size=await server.ReadAsync(bytes.AsMemory(pos),timeout.Token);if(size==0)return;
    pos+=size;int nl;
    while((nl=Array.IndexOf(bytes,(byte)10,0,pos))>=0){
     var frame=JsonSerializer.Deserialize<Frame>(bytes.AsSpan(0,nl))??throw new InvalidDataException();
     if(!frame.Fresh(Environment.TickCount64)||frame.Elevated!=elevated)throw new InvalidDataException();
     accept(frame);timeout.CancelAfter(30000);
     Buffer.BlockCopy(bytes,nl+1,bytes,0,pos-nl-1);pos-=nl+1;
    }
    if(pos==bytes.Length)throw new InvalidDataException();
   }
  }finally{
   try{
    if(!child.HasExited){
     child.Kill(true);
     if(!child.WaitForExit(1000)){Warn.Note("stop");onCleanupError?.Invoke("辅助进程未在超时内退出");}
    }
   }catch{Warn.Note("stop");onCleanupError?.Invoke("终止辅助进程失败");}
  }
 }
}
sealed class Sampler {
 public static bool AdminRequested;
 static int prompt;
 readonly Func<bool,Action<Frame>,CancellationToken,Action<string>?,Task> readerFn;
 readonly object gate=new();
 long generation;
 Frame? latest;
 CancellationTokenSource? cancel;
 Task? reader;
 Task? pendingStopTask;
 CancellationTokenSource? pendingStopCts;
 sealed class StopState {
  public string? CleanupError;
  public bool LoggedTimeout;
  public int ActiveCancels;
  public bool ShouldDispose,Disposed;
  public CancellationTokenSource? Cts;
 }
 internal readonly record struct StopResult(bool Clean,string Error);

 // Called under gate. The caller disposes the returned source outside the lock.
 static CancellationTokenSource? TakeForDispose(StopState? state){
  if(state==null||!state.ShouldDispose||state.ActiveCancels!=0||state.Disposed)return null;
  state.Disposed=true;
  var c=state.Cts;
  state.Cts=null;
  return c;
 }

 CancellationTokenSource? FinishPending(Task task,StopState? state){
  if(!ReferenceEquals(pendingStopTask,task))return null;
  pendingStopTask=null;
  var c=pendingStopCts;
  pendingStopCts=null;
  pendingStopState=null;
  if(state==null)return c;
  state.ShouldDispose=true;
  return TakeForDispose(state);
 }
 StopState? readerState,pendingStopState,lastTrackedState;
 long next;
 string[] cache=["unavailable"];
 public Sampler(Func<bool,Action<Frame>,CancellationToken,Action<string>?,Task>? readerFn=null){
  this.readerFn=readerFn??PipeLink.Read;
 }
 internal long Generation{get{lock(gate)return generation;}}
 public bool LastStopClean{get;private set;}=true;
 public string LastStopError{get;private set;}="";
 public Frame? Current{get{lock(gate)return latest is {} f&&f.Fresh(Environment.TickCount64)?f:null;}}
 public static int Period(Hub h)=>Frame.Seconds;
 public static int PeriodMs(Hub h)=>Frame.SampleIntervalMs;
 internal void AcceptFrame(long expectedGen,Frame frame){
  lock(gate){if(generation==expectedGen)latest=frame;}
 }
 public Task<string[]> Sample(bool enabled,int seconds,Func<string[]>? fake=null,CancellationToken ct=default,Func<bool>? allowStart=null)=>
  SampleMs(enabled,seconds*1000,fake,ct,allowStart);
 public async Task<string[]> SampleMs(bool enabled,int intervalMs,Func<string[]>? fake=null,CancellationToken ct=default,Func<bool>? allowStart=null){
  if(!enabled){await Stop();return ["unavailable"];}
  if(fake!=null){
   if(Environment.TickCount64<next)return cache;next=Environment.TickCount64+intervalMs;
   try{return cache=fake();}catch{return ["unavailable"];}
  }
  long myGen;
  lock(gate){
   if(pendingStopTask!=null)return ["unavailable"];
   myGen=generation;
   if(reader==null){
    if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested||(allowStart!=null&&!allowStart()))return ["unavailable"];
    var state=new StopState();
    readerState=state;
    lastTrackedState=state;
    LastStopClean=true;
    LastStopError="";
    cancel=CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
    state.Cts=cancel;
    var token=cancel.Token;bool elevated=AdminRequested&&Interlocked.Exchange(ref prompt,1)==0;
    reader=Task.Run(async()=>{
     if(token.IsCancellationRequested)return;
     try{await readerFn(elevated,f=>{if(!token.IsCancellationRequested)AcceptFrame(myGen,f);},token,err=>{lock(gate)state.CleanupError=err;});}
     catch(OperationCanceledException){}catch{Warn.Note("sensor");}
    });
   }
  }
  lock(gate){
   if(generation!=myGen)return ["unavailable"];
   return latest is {} f&&f.Fresh(Environment.TickCount64)?[f.Cpu??"unavailable",f.Gpu??"unavailable"]:[latest==null?"unavailable":"stale"];
  }
 }
 public async Task<bool> StopConfirmedAsync(int timeoutMs=1500)=>(await StopConfirmedWithResultAsync(timeoutMs).ConfigureAwait(false)).Clean;
 internal async Task<StopResult> StopConfirmedWithResultAsync(int timeoutMs=1500){
  CancellationTokenSource? ctsToCancel=null;
  bool registeredCancel=false;
  Task? task;
  StopState? state;
  lock(gate){
   generation++;
   latest=null;
   cache=["unavailable"];
   next=0;
   if(reader!=null){
    var rTask=reader;
    var rCts=cancel;
    var rState=readerState;
    readerState=null;
    pendingStopState=rState;
    reader=null;
    cancel=null;
    pendingStopTask=rTask;
    pendingStopCts=rCts;
    _=rTask.ContinueWith(_=>{
     CancellationTokenSource? toDispose;
     lock(gate){
      if(!ReferenceEquals(pendingStopTask,rTask))return;
      toDispose=FinishPending(rTask,rState);
      if(ReferenceEquals(lastTrackedState,rState)){
       LastStopError=rState?.CleanupError??"";
       LastStopClean=LastStopError.Length==0;
      }
     }
     try{toDispose?.Dispose();}catch{}
    },TaskScheduler.Default);
   }
   task=pendingStopTask;
   state=pendingStopState;
   if(task==null)return new StopResult(LastStopClean,LastStopError);
   if(state==null)ctsToCancel=pendingStopCts;
   else if(!state.Disposed&&!state.ShouldDispose){
    state.ActiveCancels++;
    registeredCancel=true;
    ctsToCancel=state.Cts;
   }
  }
  try{ctsToCancel?.Cancel();}catch{}finally{
   CancellationTokenSource? toDispose=null;
   if(registeredCancel&&state!=null)lock(gate){
    state.ActiveCancels--;
    toDispose=TakeForDispose(state);
   }
   try{toDispose?.Dispose();}catch{}
  }
  var finished=await Task.WhenAny(task,Task.Delay(timeoutMs)).ConfigureAwait(false);
  bool taskFinished=ReferenceEquals(finished,task);
  StopResult result;
  CancellationTokenSource? completedCts=null;
  bool shouldLogStop=false;
  lock(gate){
   if(taskFinished||task.IsCompleted){
    completedCts=FinishPending(task,state);
    var err=state?.CleanupError;
    result=string.IsNullOrEmpty(err)?new StopResult(true,""):new StopResult(false,err);
   }else{
    result=new StopResult(false,"采样停止超时");
    if(state==null)shouldLogStop=true;
    else if(!state.LoggedTimeout){
     state.LoggedTimeout=true;
     shouldLogStop=true;
    }
   }
   if(ReferenceEquals(lastTrackedState,state)){
    LastStopClean=result.Clean;
    LastStopError=result.Error;
   }
  }
  try{completedCts?.Dispose();}catch{}
  if(shouldLogStop)Warn.Note("stop");
  return result;
 }
 public async Task Stop()=>_=await StopConfirmedAsync().ConfigureAwait(false);
 public async Task<Frame?> Probe(){
  await Sample(true,10);
  var clock=Stopwatch.StartNew();long? first=null;
  while(clock.Elapsed.TotalSeconds<65){
   if(Current is {} f){if(first.HasValue&&f.Tick>first)return f;first=f.Tick;}
   if(reader!.IsCompleted)break;await Task.Delay(150);
  }
  return Current;
 }
}
static class LocalMetrics {
 [StructLayout(LayoutKind.Sequential)]struct Memory {public uint size,load;public ulong total,avail,page,free,virt,vfree,extended;}
 [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Memory memory);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern uint GetDriveTypeW(string root);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool GetDiskFreeSpaceExW(string root,out ulong free,out ulong total,out ulong allFree);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern uint QueryDosDeviceW(string name,StringBuilder value,int max);
 public static IEnumerable<string> Roots(string blocked)=>new[]{"C","D"}.Except(blocked.Split(';',StringSplitOptions.TrimEntries),StringComparer.OrdinalIgnoreCase).Select(x=>x+@":\");
 public static (string ram,string disks) Read(string blocked){
  var m=new Memory{size=(uint)Marshal.SizeOf<Memory>()};var parts=new List<string>();
  foreach(var path in Roots(blocked)){
   var dev=new StringBuilder(1024);
   if(QueryDosDeviceW(path[..2],dev,1024)==0||!Regex.IsMatch(dev.ToString(),@"^\\Device\\HarddiskVolume\d+$",RegexOptions.IgnoreCase))continue;
   if(GetDriveTypeW(path)==3&&GetDiskFreeSpaceExW(path,out var free,out var total,out _))parts.Add($"{path[0]}  {free/1073741824d:0} GB");
  }
  return(GlobalMemoryStatusEx(ref m)?$"{(m.total-m.avail)/1073741824d:0.0} / {m.total/1073741824d:0} GB  ·  {m.load}%":"unavailable",string.Join("   ",parts));
 }
}
static class Bench {
 public static int Run(bool admin){
  if(Frame.Admin)return 7;
  Sampler.AdminRequested=admin;
  var sampler=new Sampler();var sample=sampler.Probe().GetAwaiter().GetResult();
  var report=new {hubElevated=Frame.Admin,requested=admin,frame=sample};
  Atomic.Text(Path.Combine(Layout.Evidence,admin?"admin.json":"standard.json"),JsonSerializer.Serialize(report));
  sampler.Stop().GetAwaiter().GetResult();return sample==null?8:0;
 }
}
