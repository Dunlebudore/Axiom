sealed class HardwareConnector:IConnector {
 readonly Hub h;
 readonly Sampler sampler;
 readonly int stopTimeoutMs;
 readonly Func<CancellationToken,Task<(string[] readings,(string ram,string disks) metrics,Battery[] batteries)>>? probe;
 readonly Func<DateTimeOffset> clock;
 readonly object runGate=new();
 CancellationTokenSource? activeCts;
 long epoch;
 int active;
 int failures;
 DateTimeOffset resumeAt;
 DateTimeOffset nextPeripheralPollAt=DateTimeOffset.MinValue;
 volatile bool forcePeripheralPoll;
 int peripheralPollCount;

 internal int PeripheralPollCountForCheck=>Volatile.Read(ref peripheralPollCount);
 internal void RequestImmediatePeripheralRefresh(){forcePeripheralPoll=true;}
 internal bool ShouldPollPeripheralBattery(DateTimeOffset now)=>forcePeripheralPoll||now>=nextPeripheralPollAt;
 internal void MarkPeripheralPolled(DateTimeOffset now){
  forcePeripheralPoll=false;
  nextPeripheralPollAt=now.AddMilliseconds(PeripheralBatteryService.PeripheralBatteryPollMs);
  Interlocked.Increment(ref peripheralPollCount);
 }

 string ConsentState()=>h.GetEffectiveHardwareConsent(clock());
 internal Sampler SamplerInstance=>sampler;
 internal long Epoch=>Volatile.Read(ref epoch);
 public bool LastStopClean{get;private set;}=true;
 public Frame? CurrentFrame=>sampler.Current;
 public bool MonitorRunning{get;private set;}
 public string Id=>"hardware";
 public bool IsEnabled=>h.On("hardware")&&ConsentState() is "allow" or "session";
 public string[] Readings{get;private set;}=["unavailable"];
 public (string ram,string disks) Metrics{get;private set;}=("","");
 public Battery[] Batteries{get;private set;}=[];
 public int Failures=>failures;
 public bool Degraded{get;private set;}
 public int TimeoutMs=>Math.Clamp(h.Num("hardwareTimeoutMs",5000),1000,15000);
 public long LastDurationMs{get;private set;}
 public string LastReason{get;private set;}="未采样";

 public HardwareConnector(
  Hub h,
  Sampler? sampler=null,
  Func<CancellationToken,Task<(string[] readings,(string ram,string disks) metrics,Battery[] batteries)>>? probe=null,
  Func<DateTimeOffset>? clock=null,
  int stopTimeoutMs=1500){
  this.h=h;
  this.sampler=sampler??new Sampler();
  this.probe=probe;
  this.stopTimeoutMs=stopTimeoutMs;
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
  h.HardwareConsentChanged+=state=>{if(state is not ("allow" or "session"))CancelAndClear();};
 }

 async Task<(bool clean,long stopEpoch)> BeginStopAndClearAsync(){
  long stopEpoch;
  CancellationTokenSource? cts;
  lock(runGate){
   stopEpoch=Interlocked.Increment(ref epoch);
   cts=activeCts;
   Readings=["unavailable"];
   Metrics=("","");
   Batteries=[];
   MonitorRunning=false;
  }
  try{cts?.Cancel();}catch{}
  var result=await sampler.StopConfirmedWithResultAsync(stopTimeoutMs).ConfigureAwait(false);
  lock(runGate){
   if(Volatile.Read(ref epoch)==stopEpoch){
    bool wasUnclean=!LastStopClean;
    LastStopClean=result.Clean;
    if(!result.Clean)LastReason=string.IsNullOrEmpty(result.Error)?"停止采样超时":result.Error;
    else if(wasUnclean)LastReason=!h.On("hardware")?"配置未启用":ConsentState() is not ("allow" or "session")?RevokedReason(ConsentState()):"已停止";
   }
  }
  return (result.Clean,stopEpoch);
 }

 public void CancelAndClear()=>_=BeginStopAndClearAsync();

 public async Task StopAndClearAsync()=>_=await BeginStopAndClearAsync().ConfigureAwait(false);

 string RevokedReason(string consent)=>!h.On("hardware")?"配置未启用":consent=="deny"?"已暂不读取":h.IsHardwareConsentExpired(clock())?"授权已过期回退":"待授权读取";

 public string GetHealthStatus(){
  if(!h.On("hardware"))return "未启用";
  var consent=ConsentState();
  if(consent=="deny")return "已暂不读取";
  if(consent is not ("allow" or "session"))return "待授权读取";
  if(Volatile.Read(ref active)!=0)return "采样中";
  if(failures>=3&&clock()<resumeAt)return "熔断降级中";
  if(Degraded||failures>0)return "采样降级/暂无读数";
  return Readings is [var first,..]&&first!="unavailable"?"运行中":"暂无读数";
 }

 async Task<(string[] readings,(string ram,string disks) metrics,Battery[] batteries,bool monitorRunning)> DefaultProbeAsync(CancellationToken ct,long myEpoch){
  ct.ThrowIfCancellationRequested();
  if(!h.On("hardware")||ConsentState() is not ("allow" or "session"))throw new OperationCanceledException(ct);
  var metrics=await Task.Run(()=>LocalMetrics.Read(h.Get("blockedDrives")),ct).ConfigureAwait(false);
  ct.ThrowIfCancellationRequested();
  if(!h.On("hardware")||ConsentState() is not ("allow" or "session"))throw new OperationCanceledException(ct);
  // 外设电量固定 30-60s 低频刷新，或由 WM_DEVICECHANGE 热插拔强制触发（严禁 1500ms 高频唤醒外设）
  Battery[] batteries;
  bool running;
  var nowUtc=clock();
  if(ShouldPollPeripheralBattery(nowUtc)){
   batteries=await Task.Run(()=>PeripheralBatteryService.ReadForHub(h),ct).ConfigureAwait(false);
   running=await Task.Run(()=>PeripheralBatteryService.RunningPath(h,PeripheralBatteryService.ResolveBatteryHubExe(h)),ct).ConfigureAwait(false);
   MarkPeripheralPolled(nowUtc);
  }else{
   lock(runGate){batteries=Batteries;running=MonitorRunning;}
  }
  ct.ThrowIfCancellationRequested();
  if(!h.On("hardware")||ConsentState() is not ("allow" or "session"))throw new OperationCanceledException(ct);
  var readings=await sampler.SampleMs(true,Sampler.PeriodMs(h),ct:ct,
   allowStart:()=>Volatile.Read(ref epoch)==myEpoch&&!ct.IsCancellationRequested&&h.On("hardware")&&ConsentState() is "allow" or "session").ConfigureAwait(false);
  return (readings,metrics,batteries,running);
 }

 public async Task RefreshAsync(CancellationToken ct){
  string consent;
  bool enabled;
  long myEpoch;
  lock(runGate){
   consent=ConsentState();
   enabled=h.On("hardware")&&consent is "allow" or "session";
   if(enabled){
    if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
    if(clock()<resumeAt){LastReason="熔断冷却";return;}
   }
   myEpoch=Volatile.Read(ref epoch);
  }
  if(!enabled){
   var (clean,stopEpoch)=await BeginStopAndClearAsync().ConfigureAwait(false);
   if(clean)lock(runGate){if(Volatile.Read(ref epoch)==stopEpoch)LastReason=RevokedReason(consent);}
   return;
  }
  if(Interlocked.Exchange(ref active,1)!=0)return;
  var sw=Stopwatch.StartNew();
  try{
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(TimeoutMs);
   lock(runGate)activeCts=deadline;
   try{
    (string[] readings,(string ram,string disks) metrics,Battery[] batteries,bool monitorRunning) res;
    if(probe!=null){
     var pRes=await probe(deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
     res=(pRes.readings,pRes.metrics,pRes.batteries,false);
    }else{
     res=await DefaultProbeAsync(deadline.Token,myEpoch).WaitAsync(deadline.Token).ConfigureAwait(false);
    }
    lock(runGate){
     consent=ConsentState();
     if(Volatile.Read(ref epoch)==myEpoch&&!deadline.IsCancellationRequested&&h.On("hardware")&&consent is "allow" or "session"){
      Readings=res.readings.Length>0?res.readings:["unavailable"];
      Metrics=res.metrics;
      Batteries=res.batteries;
      MonitorRunning=res.monitorRunning;
      failures=0;
      resumeAt=default;
      Degraded=false;
      LastReason="正常";
      return;
     }
    }
   }catch{
    bool degraded=false;
    lock(runGate){
     consent=ConsentState();
     if(Volatile.Read(ref epoch)==myEpoch&&h.On("hardware")&&consent is "allow" or "session"){
      if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
      var fail=FailurePolicy.Next(failures,clock());
      failures=fail.n;
      resumeAt=fail.resume;
      Degraded=true;
      Readings=["unavailable"];
      MonitorRunning=false;
      LastReason=failures>=3?"熔断冷却":"超时或异常降级";
      degraded=true;
     }
    }
    if(degraded){Warn.Note("sensor");return;}
   }finally{
    lock(runGate){if(ReferenceEquals(activeCts,deadline))activeCts=null;}
   }
   if(Volatile.Read(ref epoch)!=myEpoch){
    if(!IsEnabled)await sampler.StopConfirmedAsync(stopTimeoutMs).ConfigureAwait(false);
    return;
   }
   var (clean,stopEpoch)=await BeginStopAndClearAsync().ConfigureAwait(false);
   if(clean)lock(runGate){if(Volatile.Read(ref epoch)==stopEpoch)LastReason=RevokedReason(consent);}
  }finally{sw.Stop();LastDurationMs=sw.ElapsedMilliseconds;Volatile.Write(ref active,0);}
 }

 public Task StopAsync()=>StopAndClearAsync();
}
