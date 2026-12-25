using System.Reflection;

static class V161Tests {
 static Task ReaderTask(Sampler sampler)=>(Task)typeof(Sampler).GetField("reader",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(sampler)!;

 internal static async Task Run(Action<bool,string> check){
  var denied=new Sampler((_,_,_,_)=>Task.CompletedTask);
  var unavailable=await denied.Sample(true,1,allowStart:()=>false);
  check(unavailable is ["unavailable"]&&ReaderTask(denied)==null,"v161 denied start creates no reader");

  // Wait for the wrapper task itself, so a zero timeout never depends on thread-pool latency.
  foreach(bool fail in new[]{false,true}){
   var sampler=new Sampler((_,_,_,onCleanupError)=>{
    if(fail)onCleanupError!("读取器清理失败");
    return Task.CompletedTask;
   });
   await sampler.Sample(true,1);
   var reader=ReaderTask(sampler);
   await reader.WaitAsync(TimeSpan.FromSeconds(5));
   var clean=await sampler.StopConfirmedAsync(0);
   check(clean==!fail&&sampler.LastStopClean==!fail&&sampler.LastStopError==(fail?"读取器清理失败":""),
    fail?"v161 zero timeout preserves cleanup error":"v161 zero timeout completed reader");
  }

  // Hold the first stop inside Cancel while a second waiter drains the same reader.
  var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var cancelling=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var finishOld=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  using var resumeStop=new ManualResetEventSlim();
  int starts=0;
  var generations=new Sampler(async (_,_,ct,error)=>{
   if(Interlocked.Increment(ref starts)!=1)return;
   ct.Register(()=>{
    cancelling.TrySetResult();
    resumeStop.Wait(15000);
   });
   ready.SetResult();
   await finishOld.Task;
   error!("读取器清理失败");
  });
  await generations.Sample(true,1);
  await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
  var oldStop=Task.Run(()=>generations.StopConfirmedAsync());
  try{
   await cancelling.Task.WaitAsync(TimeSpan.FromSeconds(5));
   finishOld.SetResult();
   check(!await generations.StopConfirmedAsync(5000)&&!generations.LastStopClean&&generations.LastStopError=="读取器清理失败","v161 old reader cleanup error");
   await generations.Sample(true,1);
   await ReaderTask(generations).WaitAsync(TimeSpan.FromSeconds(5));
   check(starts==2&&!oldStop.IsCompleted,"v161 new reader starts before old stop returns");
  }finally{
   finishOld.TrySetResult();
   resumeStop.Set();
  }
  check(!await oldStop.WaitAsync(TimeSpan.FromSeconds(5))&&generations.LastStopClean&&generations.LastStopError=="","v161 stale stop returns failure without overwriting new reader");
  check(await generations.StopConfirmedAsync(0)&&generations.LastStopClean&&generations.LastStopError=="","v161 new reader stops cleanly");

  var revoked=new Hub(true);
  revoked.Config=Settings.Load(revoked,["hardware=true","hardwareConsent=allow"]);
  var failedReader=new Sampler((_,_,_,error)=>{
   error!("读取器清理失败");
   return Task.CompletedTask;
  });
  var failedHw=new HardwareConnector(revoked,failedReader,probe:_=>{
   revoked.Config["hardwareConsent"]="deny";
   return Task.FromResult((new[]{"sample"},("",""),Array.Empty<Battery>()));
  });
  await failedReader.Sample(true,1);
  await ReaderTask(failedReader).WaitAsync(TimeSpan.FromSeconds(5));
  await failedHw.RefreshAsync(CancellationToken.None);
  check(!failedHw.LastStopClean&&failedHw.LastReason=="读取器清理失败","v161 revoked probe preserves cleanup failure");

  var hungStarted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var hung=new Sampler((_,_,_,_)=>{hungStarted.TrySetResult();return release.Task;});
  await hung.Sample(true,1);
  await hungStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
  try{
   check(!await hung.StopConfirmedAsync(40)&&!hung.LastStopClean&&hung.LastStopError=="采样停止超时","v161 hung reader timeout");
  }finally{release.SetResult();}
  check(await hung.StopConfirmedAsync(500)&&hung.LastStopClean&&hung.LastStopError=="","v161 hung reader recovered");

  foreach(var path in new[]{"postConsent","catch","entry","disabled"}){
   var now=new DateTimeOffset(2026,12,25,0,0,0,TimeSpan.Zero);
   var hub=new Hub(true){UtcClock=()=>now};
   hub.Config=Settings.Load(hub,["hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=2026-12-25T01:00:00Z"]);
   var pathStarted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var finish=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var sampler=new Sampler((_,_,_,_)=>{pathStarted.TrySetResult();return finish.Task;});
   bool probed=false;
   // Expiry changes effective consent without racing the consent event's background stop.
   var hw=new HardwareConnector(hub,sampler,probe:_=>{
    probed=true;
    now=now.AddHours(2);
    if(path=="catch")throw new IOException();
    return Task.FromResult((new[]{"sample"},("",""),Array.Empty<Battery>()));
   },clock:()=>now,stopTimeoutMs:60);
   await sampler.Sample(true,1);
   await pathStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
   var runningReader=ReaderTask(sampler);
   if(path=="entry")now=now.AddHours(2);
   if(path=="disabled")hub.Config["hardware"]="false";
   try{
    await hw.RefreshAsync(CancellationToken.None);
    check(probed==(path is "postConsent" or "catch")&&!hw.LastStopClean&&hw.LastReason=="采样停止超时","v161 stop timeout "+path);
   }finally{
    finish.SetResult();
    await runningReader.WaitAsync(TimeSpan.FromSeconds(5));
    await hw.StopAndClearAsync();
   }
   check(hw.LastStopClean&&hw.LastReason==(path=="disabled"?"配置未启用":"授权已过期回退"),"v161 stop recovered "+path);
  }

  var h=new Hub(true){ForceDemandCacheInTest=true};
  bool locked=false;
  h.OnBeforeDemandCachePersist=()=>locked=Monitor.IsEntered(h.SyncGate);
  h.SaveDemandCache();
  check(locked,"v161 direct cache persist holds SyncGate");
  h.OnBeforeDemandCachePersist=()=>throw new IOException();
  h.S.Sync.Edit(new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","缓存测试",false,"desktop"));
  h.ProjectCloud();
  using var started=new ManualResetEventSlim();
  using var persisted=new ManualResetEventSlim();
  h.OnBeforeDemandCachePersist=()=>persisted.Set();
  Task writer;
  bool blocked;
  lock(h.SyncGate){
   writer=Task.Factory.StartNew(()=>{started.Set();h.SaveDemandCache();},CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
   blocked=started.Wait(5000)&&h.DemandCacheDirty&&!persisted.IsSet&&!writer.IsCompleted;
  }
  await writer.WaitAsync(TimeSpan.FromSeconds(5));
  check(blocked&&persisted.IsSet&&!h.DemandCacheDirty,"v161 cache waits for SyncGate then clears dirty");

  const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
  check(typeof(History101).GetMember("Production",flags).Length==0&&typeof(History101).GetMember("Load",flags).Length==0,"v161 history entry points removed");
 }

 static IEnumerable<DependencyObject> Children(DependencyObject parent){
  foreach(var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Children(child))yield return nested;
  }
 }

 internal static void UiChecks(Action<bool,string> check){
  var h=new Hub(true);
  h.Config=Settings.Load(h,[]);
  var w=new Window09(h);
  try{
   Button ButtonFor(string label)=>Children(w).OfType<Button>().First(b=>Equals(b.Content,label));
   void Click(string label)=>ButtonFor(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   bool Visible(string text)=>Children(w).OfType<TextBlock>().Any(t=>t.Text==text);

   int drawsStart=w.DrawCountForCheck;
   const string title="离线待办局部回归";
   bool added=w.AddTodoForCheck(title);
   var item=w.TodoStoreForCheck.Snapshot().First(x=>x.Text==title);
   check(added&&Visible(title)&&w.DrawCountForCheck==drawsStart,"v161 offline done badge and reopen");
   w.ToggleTodoForCheck(item.Id);
   var doneSec=Children(w).OfType<StackPanel>().First(p=>System.Windows.Automation.AutomationProperties.GetAutomationId(p)=="TodoDoneSection");
   var openSec=Children(w).OfType<StackPanel>().First(p=>System.Windows.Automation.AutomationProperties.GetAutomationId(p)=="TodoOpenListPanel");
   check(Children(doneSec).OfType<TextBlock>().Any(t=>t.Text==title)&&w.TodoStoreForCheck.Counts().Done==1,"v161 offline batch buttons");
   check(!Children(openSec).OfType<TextBlock>().Any(t=>t.Text==title),"v161 offline filter 已处理");
   w.ToggleTodoForCheck(item.Id);
   check(Children(openSec).OfType<TextBlock>().Any(t=>t.Text==title),"v161 offline filter 待发");
   var d=new FeedItem(item.Id,"demands",title,"desktop","done",item.CreatedAtUtc,true);
   check(FeedQuery.FormatMarkdown(d).Contains("[已处理 · 待发]"),"v161 offline markdown");
   var undo=new FeedUndoController(()=>DateTimeOffset.UtcNow);
   var book=new Book();
   var row=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","撤销引擎",false,"desktop");
   book.Merge(row);
   bool armed=undo.ApplyStatusChange(book,[row.id],true,"完成",()=>{});
   check(armed&&undo.Current!=null,"v161 undo visible");
   undo.Clear();
   check(undo.Current==null,"v161 undo expires to default");
   bool rearmed=undo.ApplyStatusChange(book,[row.id],false,"重开",()=>{});
   check(rearmed&&undo.Current!=null,"v161 reopen arms undo");
   Click("复制今日简报");
   check(w.StatusText=="已复制到剪贴板","v161 expiry preserves newer status");
  }finally{w.Close();}
 }
}
