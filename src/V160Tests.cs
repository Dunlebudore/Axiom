using System.Text;

static class V160Tests {
 internal static async Task Run(Action<bool,string> check){
  var dir=Path.Combine(Layout.Evidence,"v160-"+Guid.NewGuid().ToString("N"));
  Layout.Ensure(dir);
  try{
   var baseNow=new DateTimeOffset(2026,12,25,0,0,0,TimeSpan.Zero);

   // 1) session consent is memory-only, rejected if written to disk, and cleared on new Hub instance
   var prefSession=Path.Combine(dir,"session-pref.md");
   Atomic.Text(prefSession,"configVersion=1\nhardware=true\nhardwareConsent=unset\nhardwareConsentExpiresAt=\n");
   var hSess=new Hub(true){UtcClock=()=>baseNow};
   hSess.Config=Settings.Load(hSess,File.ReadAllLines(prefSession,Encoding.UTF8));
   hSess.SetHardwareConsent("session");
   var diskSession=File.ReadAllText(prefSession,Encoding.UTF8);
   var diskSessionCfg=Settings.Load(new Hub(true){UtcClock=()=>baseNow},["hardware=true","hardwareConsent=session"]);
   var hRestart=new Hub(true){UtcClock=()=>baseNow};
   hRestart.Config=Settings.Load(hRestart,File.ReadAllLines(prefSession,Encoding.UTF8));
   check(
    hSess.HardwareConsent=="session"&&
    hSess.HasValidHardwareConsent()&&
    !diskSession.Contains("hardwareConsent=session")&&
    diskSessionCfg["hardwareConsent"]=="unset"&&
    hRestart.HardwareConsent=="unset",
    "v160 session consent memory only");

   // 2) HardwareConnector gates on session, permanent allow, future allow, and zero-probes after expiry
   int probes=0;
   var clockNow=baseNow;
   var hGate=new Hub(true){UtcClock=()=>clockNow};
   hGate.Config=Settings.Load(hGate,["hardware=true","hardwareConsent=unset"]);
   var hw=new HardwareConnector(
    hGate,
    probe:_=>{probes++;return Task.FromResult((new[]{"CPU 10%"},("8/32","C 100GB"),Array.Empty<Battery>()));},
    clock:()=>clockNow);

   hGate.SetHardwareConsent("session");
   await hw.RefreshAsync(default);
   bool sessionOk=hw.IsEnabled&&probes==1&&hw.GetHealthStatus()=="运行中";

   hGate.SetHardwareConsent("allow");
   await hw.RefreshAsync(default);
   bool permAllowOk=hw.IsEnabled&&probes==2&&hGate.Get("hardwareConsentExpiresAt")=="";

   hGate.SetHardwareConsent("allow","2026-12-25T01:00:00Z");
   await hw.RefreshAsync(default);
   bool futureAllowOk=hw.IsEnabled&&probes==3&&hGate.Get("hardwareConsentExpiresAt")=="2026-12-25T01:00:00Z";

   clockNow=baseNow.AddHours(2);
   await hw.RefreshAsync(default);
   bool expiredZeroProbe=
    !hw.IsEnabled&&
    probes==3&&
    hw.GetHealthStatus()=="待授权读取"&&
    hw.LastReason=="授权已过期回退"&&
    hw.Readings is ["unavailable"];
   check(sessionOk&&permAllowOk&&futureAllowOk&&expiredZeroProbe,"v160 hardware connector session and expiry gate");

   // 3) hardwareConsentExpiresAt UTC ISO-8601 validation and fallback on Settings.Load
   bool validZ=Hub.TryParseUtcIso8601("2027-01-01T00:00:00Z",out _);
   bool validFrac=Hub.TryParseUtcIso8601("2027-01-01T00:00:00.123Z",out _);
   bool validPlusZero=Hub.TryParseUtcIso8601("2027-01-01T00:00:00+00:00",out _);
   var bad1=Settings.Load(new Hub(true){UtcClock=()=>baseNow},["hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=not-a-date"]);
   var bad2=Settings.Load(new Hub(true){UtcClock=()=>baseNow},["hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=2027-01-01"]);
   var bad3=Settings.Load(new Hub(true){UtcClock=()=>baseNow},["hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=2027-01-01T12:00:00+08:00"]);
   var bad4=Settings.Load(new Hub(true){UtcClock=()=>baseNow},["hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=2027-02-30T00:00:00Z"]);
   var hExpired=new Hub(true){UtcClock=()=>baseNow};
   hExpired.Config=Settings.Load(hExpired,["hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=2026-12-24T23:59:59Z"]);
   check(
    validZ&&validFrac&&validPlusZero&&
    bad1["hardwareConsent"]=="unset"&&bad1["hardwareConsentExpiresAt"]==""&&
    bad2["hardwareConsent"]=="unset"&&bad2["hardwareConsentExpiresAt"]==""&&
    bad3["hardwareConsent"]=="unset"&&bad3["hardwareConsentExpiresAt"]==""&&
    bad4["hardwareConsent"]=="unset"&&bad4["hardwareConsentExpiresAt"]==""&&
    hExpired.HardwareConsent=="unset"&&hExpired.Get("hardwareConsentExpiresAt")==""&&hExpired.IsHardwareConsentExpired(),
    "v160 expiresAt validation and fallback");

   // 4) Layout.Migrate appends hardwareConsentExpiresAt on synthetic v1.5.0 configVersion=1 file
   var migDir=Path.Combine(dir,"mig160");
   Layout.Ensure(migDir);
   var migPref=Path.Combine(migDir,"preferences.md");
   Atomic.Text(migPref,"configVersion=1\nsensorSeconds=10\ngpuSeconds=10\ntheme=护眼纸感\nhardwareConsent=allow\n");
   Layout.Migrate(migDir);
   var migBytes1=File.ReadAllBytes(migPref);
   var migLines=File.ReadAllLines(migPref,Encoding.UTF8);
   Layout.Migrate(migDir);
   var migBytes2=File.ReadAllBytes(migPref);
   check(
    File.Exists(Path.Combine(migDir,"preferences.bak"))&&
    migLines.Contains("hardwareConsent=allow")&&
    migLines.Contains("hardwareConsentExpiresAt=")&&
    migBytes1.SequenceEqual(migBytes2),
    "v160 migrate appends hardwareConsentExpiresAt");

   // 5) Revoke clears in-memory session, sets unset, clears expiresAt atomically with no leftover .tmp
   var revPref=Path.Combine(dir,"revoke-pref.md");
   Atomic.Text(revPref,"configVersion=1\nhardwareConsent=allow\nhardwareConsentExpiresAt=2027-06-01T00:00:00Z\n");
   var hRev=new Hub(true){UtcClock=()=>baseNow};
   hRev.Config=Settings.Load(hRev,File.ReadAllLines(revPref,Encoding.UTF8));
   hRev.SetHardwareConsent("session");
   hRev.Config["hardwareConsentExpiresAt"]="2027-06-01T00:00:00Z";
   hRev.RevokeHardwareConsent();
   Hub.PersistPreferences(revPref,("hardwareConsent","unset"),("hardwareConsentExpiresAt",""));
   var revLines=File.ReadAllLines(revPref,Encoding.UTF8);
   bool noTmp=!Directory.EnumerateFiles(dir,"*.tmp").Any();
   check(
    hRev.HardwareConsent=="unset"&&
    !hRev.HasValidHardwareConsent()&&
    hRev.Get("hardwareConsentExpiresAt")==""&&
    revLines.Contains("hardwareConsent=unset")&&
    revLines.Contains("hardwareConsentExpiresAt=")&&
    noTmp,
    "v160 revoke clears session and expiresAt atomically");

   // 8) 8-second FeedUndoController restores rows & pending state within window and expires at 8s
   var undoNow=baseNow;
   var undoCtrl=new FeedUndoController(()=>undoNow,TimeSpan.FromSeconds(8));
   var book=new Book();
   var idA=Guid.NewGuid().ToString();
   var idB=Guid.NewGuid().ToString();
   var rowA=new Row08(idA,Book.Now-120000,false,"需求","需求A",false,"wechat");
   var rowB=new Row08(idB,Book.Now-60000,false,"需求","需求B",false,"desktop");
   book.Merge(rowA);
   book.Edit(rowB); // idB already in Pending before batch action
   int mutateCalls=0;
   bool applied1=undoCtrl.ApplyStatusChange(book,[idA,idB],true,"已批量完成 2 条需求",()=>mutateCalls++);
   bool bothDone=book.Rows[idA].done==true&&book.Rows[idB].done==true&&undoCtrl.Current!=null;
   undoNow=undoNow.AddSeconds(5);
   bool undone=undoCtrl.Undo(book,()=>mutateCalls++,out var undoSummary);
   bool restoredExact=
    book.Rows[idA]==rowA&&
    !book.Pending.ContainsKey(idA)&&
    book.Rows[idB]==rowB&&
    book.Pending.TryGetValue(idB,out var restPendB)&&restPendB==rowB&&
    undoCtrl.Current==null&&
    undoSummary=="已批量完成 2 条需求";
   bool applied2=undoCtrl.ApplyStatusChange(book,[idA],true,"已完成 1 条需求",()=>mutateCalls++);
   undoNow=undoNow.AddSeconds(8);
   bool expiredClean=undoCtrl.GetActive()==null&&!undoCtrl.Undo(book,()=>mutateCalls++,out _)&&book.Rows[idA].done==true;
   check(applied1&&bothDone&&undone&&restoredExact&&applied2&&expiredClean&&mutateCalls==3,"v160 feed undo restore and expiry");

   // 9) State.Fold legacy DPAPI compatibility and zero new preferences.md keys
   var legacyNoFold=JsonSerializer.Deserialize<State>("{\"Day\":\"2026-12-24\",\"Mode\":\"工作\"}")!;
   var legacyNullFold=JsonSerializer.Deserialize<State>("{\"Day\":\"2026-12-24\",\"Fold\":null}")!;
   var hLegacy=new Hub(true){S=legacyNoFold};hLegacy.NormalizeState();
   var hNull=new Hub(true){S=legacyNullFold};hNull.NormalizeState();
   hLegacy.SetFolded("done",false);
   hLegacy.SetFolded("clip",false);
   hLegacy.SetFolded("about.diag",true);
   var sealedBytes=System.Security.Cryptography.ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(hLegacy.S),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
   var openedState=JsonSerializer.Deserialize<State>(System.Security.Cryptography.ProtectedData.Unprotect(sealedBytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser))!;
   bool noFoldPrefKey=!Layout.Template().Contains("fold",StringComparison.OrdinalIgnoreCase);
   check(
    hLegacy.IsFolded("count",true)&&
    hNull.IsFolded("done",true)&&
    !openedState.Fold["done"]&&
    !openedState.Fold["clip"]&&
    openedState.Fold["about.diag"]&&
    noFoldPrefKey,
    "v160 state fold persistence and legacy dpapi compat");

   // 10) Diagnostics delta duration and state/enabled transition markers
   var hDiag=new Hub(true){UtcClock=()=>baseNow};
   hDiag.Config=Settings.Load(hDiag,["hardware=true","hardwareConsent=unset"]);
   var apiDiag=new Connect(hDiag);
   var firstDiag=Diagnostics.Collect(hDiag,apiDiag);
   hDiag.SetHardwareConsent("allow");
   var secondDiag=Diagnostics.Collect(hDiag,apiDiag);
   var hwDelta=secondDiag.First(e=>e.Name=="Hardware").Delta;
   var wallDelta=secondDiag.First(e=>e.Name=="Wallpaper").Delta;
   var summaryDiag=Diagnostics.SummaryText(hDiag,apiDiag);
   var cmpPrev=new Dictionary<string,DiagEntry>{
    ["A"]=new("A",false,"待授权读取","未配置",10,"",""),
    ["B"]=new("B",true,"运行中","未配置",20,"",""),
    ["C"]=new("C",true,"运行中","未配置",15,"","")
   };
   var cmpCur=Diagnostics.CompareWithPrevious([
    new("A",true,"运行中","未配置",22,"",""),
    new("B",true,"运行中","未配置",13,"",""),
    new("C",true,"运行中","未配置",15,"","")
   ],cmpPrev);
   check(
    firstDiag.All(e=>e.Delta=="首次采样")&&
    hwDelta.Contains("启用:停用→启用")&&
    hwDelta.Contains("状态:待授权读取→")&&
    wallDelta=="Δ0ms · 无变化"&&
    summaryDiag.Contains("Δ")&&
    cmpCur[0].Delta.Contains("Δ+12ms")&&
    cmpCur[0].Delta.Contains("启用:停用→启用")&&
    cmpCur[0].Delta.Contains("状态:待授权读取→运行中")&&
    cmpCur[1].Delta=="Δ-7ms"&&
    cmpCur[2].Delta=="Δ0ms · 无变化",
    "v160 diagnostics delta duration and state change");

   // 12) Corrupt config lines and corrupted cache safely fall back without throwing
   var hBad=new Hub(true){UtcClock=()=>baseNow};
   hBad.Config=Settings.Load(hBad,[
    "not-a-kv-line",
    "hardware=maybe",
    "hardwareConsent=corrupt",
    "hardwareConsentExpiresAt=not-utc",
    "hardwareTimeoutMs=999999",
    "theme=不存在主题",
    "wechatBotImportDir=F:\\blocked",
    "feedExportDir=G:\\blocked",
    "updateRepo=http://bad",
    "syncEnabled=yes",
    "weather=yes"
   ]);
   var corruptCachePath=Path.Combine(dir,"corrupt-runtime.json");
   Atomic.Text(corruptCachePath,"{corrupt-json");
   var rebuiltCache=Hub.CacheRead(corruptCachePath);
   using var rebuiltDoc=JsonDocument.Parse(File.ReadAllBytes(corruptCachePath));
   check(
    hBad.Config["hardware"]=="false"&&
    hBad.Config["hardwareConsent"]=="unset"&&
    hBad.Config["hardwareConsentExpiresAt"]==""&&
    hBad.Config["hardwareTimeoutMs"]=="5000"&&
    hBad.Config["theme"]=="极简毛玻璃"&&
    hBad.Config["wechatBotImportDir"]==""&&
    hBad.Config["feedExportDir"]==""&&
    hBad.Config["updateRepo"]==""&&
    hBad.Config["syncEnabled"]=="false"&&
    hBad.Config["weather"]=="false"&&
    rebuiltCache.Forecast==""&&
    rebuiltDoc.RootElement.GetProperty("schemaVersion").GetInt32()==1,
    "v160 corrupt config and state fallback");

   // 13) Real connector timeout cancellation, circuit breaker cooldown, and recovery
   var brkNow=baseNow;
   var hHwBrk=new Hub(true){UtcClock=()=>brkNow};
   hHwBrk.Config=Settings.Load(hHwBrk,["hardware=true","hardwareConsent=allow","hardwareTimeoutMs=1000"]);
   int hwBrkCalls=0;
   var hwBrk=new HardwareConnector(
    hHwBrk,
    probe:async ct=>{
     int n=Interlocked.Increment(ref hwBrkCalls);
     if(n==1){await Task.Delay(Timeout.Infinite,ct);return (new[]{"never"},("",""),Array.Empty<Battery>());}
     if(n<=3)throw new TimeoutException("simulated timeout");
     return (new[]{"CPU 8%"},("8/32","C 100GB"),Array.Empty<Battery>());
    },
    clock:()=>brkNow);
   await hwBrk.RefreshAsync(default);
   bool hwFirstTimeout=hwBrk.Failures==1&&hwBrk.Degraded&&hwBrk.Readings is ["unavailable"];
   brkNow=brkNow.AddSeconds(15);await hwBrk.RefreshAsync(default);
   brkNow=brkNow.AddSeconds(15);await hwBrk.RefreshAsync(default);
   bool hwTripped=hwBrk.Failures==3&&hwBrk.GetHealthStatus()=="熔断降级中"&&hwBrk.LastReason=="熔断冷却";
   int hwTrippedCalls=hwBrkCalls;
   brkNow=brkNow.AddMinutes(10);await hwBrk.RefreshAsync(default);
   bool hwCooldownSkipped=hwBrkCalls==hwTrippedCalls&&hwBrk.LastReason=="熔断冷却";
   brkNow=brkNow.AddMinutes(21);await hwBrk.RefreshAsync(default);
   bool hwRecovered=hwBrk.Failures==0&&!hwBrk.Degraded&&hwBrk.GetHealthStatus()=="运行中"&&hwBrk.LastReason=="正常";

   var updNow=baseNow;
   var hUpdBrk=new Hub(true){UtcClock=()=>updNow};
   hUpdBrk.Config=Settings.Load(hUpdBrk,["updateRepo=example/axiom"]);
   int updBrkCalls=0;
   var updBrk=new UpdateChecker(
    hUpdBrk,
    fetcher:async ct=>{
     int n=Interlocked.Increment(ref updBrkCalls);
     if(n==1){await Task.Delay(Timeout.Infinite,ct);return "{}";}
     if(n<=3)throw new TimeoutException("simulated timeout");
     return "{\"tag_name\":\"v1.6.0\",\"html_url\":\"https://github.com/example/axiom/releases/tag/v1.6.0\"}";
    },
    clock:()=>updNow,
    currentVersion:"1.6.0",
    timeoutMs:120);
   await updBrk.RefreshAsync(default);
   updNow=updNow.AddSeconds(15);await updBrk.RefreshAsync(default);
   updNow=updNow.AddSeconds(15);await updBrk.RefreshAsync(default);
   bool updTripped=updBrk.Failures==3&&updBrk.GetHealthStatus()=="熔断冷却中";
   int updTrippedCalls=updBrkCalls;
   updNow=updNow.AddMinutes(10);await updBrk.RefreshAsync(default);
   bool updCooldownSkipped=updBrkCalls==updTrippedCalls;
   updNow=updNow.AddMinutes(21);await updBrk.RefreshAsync(default);
   bool updRecovered=updBrk.Failures==0&&updBrk.GetHealthStatus()=="已是最新 (v1.6.0)";

   check(hwFirstTimeout&&hwTripped&&hwCooldownSkipped&&hwRecovered&&updTripped&&updCooldownSkipped&&updRecovered,"v160 connector timeout circuit breaker and recovery");

   // 14) H01 & M03 (backend): mid-flight revoke cancels probe immediately, prevents stale commit, and does not trip breaker
   var hRevRun=new Hub(true){UtcClock=()=>baseNow};
   hRevRun.Config=Settings.Load(hRevRun,["hardware=true","hardwareConsent=allow"]);
   var enteredProbe=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var probeCancelled=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
   var hwRevRun=new HardwareConnector(
    hRevRun,
    probe:async ct=>{
     enteredProbe.TrySetResult();
     try{await Task.Delay(5000,ct);}catch(OperationCanceledException){probeCancelled.TrySetResult(true);throw;}
     probeCancelled.TrySetResult(false);
     return (new[]{"CPU 99%"},("16/32","C 50GB"),[new Battery("Mouse",88)]);
    },
    clock:()=>baseNow);
   var refreshTask=hwRevRun.RefreshAsync(default);
   await enteredProbe.Task;
   hRevRun.RevokeHardwareConsent();
   await refreshTask;
   var cancelledProbe=await probeCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
   check(
    cancelledProbe&&
    hwRevRun.Failures==0&&
    hwRevRun.Readings is ["unavailable"]&&
    hwRevRun.Metrics==("","")&&
    hwRevRun.Batteries.Length==0,
    "v160 h01 revoke cancels inflight probe and clears cache");

   // 15) H02: Undo protects tombstones & newer concurrent edits, uses forward-versioned compensation for synced rows
   var uClock=baseNow;
   var uCtrl=new FeedUndoController(()=>uClock,TimeSpan.FromSeconds(8));
   // (a) tombstone protection
   var bTomb=new Book();
   var tId=Guid.NewGuid().ToString();
   var tOrig=new Row08(tId,Book.Now-10000,false,"需求","墓碑测试",false,"wechat");
   bTomb.Merge(tOrig);
   uCtrl.ApplyStatusChange(bTomb,[tId],true,"完成1",()=>{});
   bTomb.Merge(new Row08(tId,Book.Now+1000,true));
   bool tombUndo=uCtrl.Undo(bTomb,()=>{},out _,out var tombSkip,out var tombComp);
   bool tombProtected=!tombUndo&&tombSkip==1&&tombComp==0&&bTomb.Retired.Contains(tId)&&bTomb.Rows[tId].deleted;
   // (b) concurrent newer remote edit protection
   var bConf=new Book();
   var cId=Guid.NewGuid().ToString();
   var cOrig=new Row08(cId,Book.Now-10000,false,"需求","原文",false,"wechat");
   bConf.Merge(cOrig);
   uCtrl.ApplyStatusChange(bConf,[cId],true,"完成1",()=>{});
   var newerRemote=new Row08(cId,Book.Now+5000,false,"需求","远端新版",false,"pwa");
   bConf.Merge(newerRemote);
   bool confUndo=uCtrl.Undo(bConf,()=>{},out _,out var confSkip,out var confComp);
   bool confProtected=!confUndo&&confSkip==1&&confComp==0&&bConf.Rows[cId]==newerRemote;
   // (c) already-synced row uses forward-versioned compensating edit
   var bComp=new Book();
   var sId=Guid.NewGuid().ToString();
   var sOrig=new Row08(sId,Book.Now-10000,false,"需求","已同步需求",false,"desktop");
   bComp.Merge(sOrig);
   uCtrl.ApplyStatusChange(bComp,[sId],true,"完成1",()=>{});
   var appliedRow=bComp.Rows[sId];
   bComp.Merge(appliedRow); // simulate server ACK -> Confirmed, removed from Pending
   bool compUndo=uCtrl.Undo(bComp,()=>{},out _,out var compSkip,out var compCount);
   bool compOk=
    compUndo&&compSkip==0&&compCount==1&&
    bComp.Rows[sId].done==false&&
    bComp.Rows[sId].updatedAt>appliedRow.updatedAt&&
    bComp.Pending.ContainsKey(sId);
   check(tombProtected&&confProtected&&compOk,"v160 h02 undo tombstone conflict and compensating semantics");

   // 16) H03: WechatInboxConnector isolates background scan; timeout leaves shared Book untouched
   var wxDirIso=Path.Combine(dir,"wx-iso");
   Layout.Ensure(wxDirIso);
   var hWxIso=new Hub(true){UtcClock=()=>baseNow};
   hWxIso.Config=Settings.Load(hWxIso,["wechatBotImportDir="+wxDirIso]);
   var lateRow=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","超时不应写入",false,"wechat");
   var wxIso=new WechatInboxConnector(
    hWxIso,
    ()=>baseNow,
    timeoutMs:80,
    scanner:async ct=>{await Task.Delay(500,ct);return ([lateRow],0);});
   await wxIso.RefreshAsync(default);
   bool timeoutClean=hWxIso.S.Sync.Rows.Count==0&&wxIso.Failures==1;
   var goodRow=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","正常提交",false,"wechat");
   var wxGood=new WechatInboxConnector(
    hWxIso,
    ()=>baseNow,
    timeoutMs:1000,
    scanner:_=>Task.FromResult((new Row08[]{goodRow},0)));
   await wxGood.RefreshAsync(default);
   bool commitOk=hWxIso.S.Sync.Rows.Count==1&&hWxIso.S.Sync.Rows.ContainsKey(goodRow.id)&&wxGood.LastImportedCount==1;
   check(timeoutClean&&commitOk,"v160 h03 wechat timeout isolation no partial book mutation");

   // 17) M02: PersistPreferences strips duplicate keys so old allow cannot resurrect after revoke
   var dupPref=Path.Combine(dir,"dup-pref.md");
   Atomic.Text(dupPref,"configVersion=1\nhardwareConsent=allow\nhardwareConsentExpiresAt=2027-01-01T00:00:00Z\ntheme=护眼纸感\nhardwareConsent=allow\nhardwareConsentExpiresAt=2027-06-01T00:00:00Z\n");
   Hub.PersistPreferences(dupPref,("hardwareConsent","unset"),("hardwareConsentExpiresAt",""));
   var dupLines=File.ReadAllLines(dupPref,Encoding.UTF8);
   var hDupLoaded=new Hub(true){UtcClock=()=>baseNow};
   hDupLoaded.Config=Settings.Load(hDupLoaded,dupLines);
   check(
    dupLines.Count(l=>l.StartsWith("hardwareConsent="))==1&&
    dupLines.Count(l=>l.StartsWith("hardwareConsentExpiresAt="))==1&&
    dupLines.All(l=>l!="hardwareConsent=allow")&&
    hDupLoaded.HardwareConsent=="unset"&&
    hDupLoaded.Get("hardwareConsentExpiresAt")=="",
    "v160 m02 persist preferences deduplicates duplicate keys");

   // 18) L01: Diagnostics.Inspect and SummaryText never consume delta
   var hL01=new Hub(true){UtcClock=()=>baseNow};
   hL01.Config=Settings.Load(hL01,["hardware=true","hardwareConsent=unset"]);
   var apiL01=new Connect(hL01);
   var c1=Diagnostics.Collect(hL01,apiL01);
   hL01.SetHardwareConsent("allow");
   var c2=Diagnostics.Collect(hL01,apiL01);
   var ins1=Diagnostics.Inspect(hL01,apiL01).First(e=>e.Name=="Hardware").Delta;
   var ins2=Diagnostics.Inspect(hL01,apiL01).First(e=>e.Name=="Hardware").Delta;
   var ins3=Diagnostics.Inspect(hL01,apiL01).First(e=>e.Name=="Hardware").Delta;
   var sum1=Diagnostics.SummaryText(hL01,apiL01);
   var sum2=Diagnostics.SummaryText(hL01,apiL01);
   hL01.SetHardwareConsent("deny");
   var live1=Diagnostics.Inspect(hL01,apiL01).First(e=>e.Name=="Hardware").Delta;
   var live2=Diagnostics.Inspect(hL01,apiL01).First(e=>e.Name=="Hardware").Delta;
   var sumLive=Diagnostics.SummaryText(hL01,apiL01);
   check(
    c1.All(e=>e.Delta=="首次采样")&&
    c2.First(e=>e.Name=="Hardware").Delta.Contains("启用:停用→启用")&&
    ins1.Contains("启用:停用→启用")&&ins2.Contains("启用:停用→启用")&&ins3.Contains("启用:停用→启用")&&
    sum1.Contains("启用:停用→启用")&&sum2.Contains("启用:停用→启用")&&
    live1.Contains("启用:启用→停用")&&live2.Contains("启用:启用→停用")&&sumLive.Contains("启用:启用→停用"),
    "v160 l01 diagnostics inspect and summary do not consume delta");

   // 20) H02-R: In-flight/dispatched sync row Undo uses forward-versioned compensating edit (late ACK cannot overwrite)
   var bInFlight=new Book();
   var infId=Guid.NewGuid().ToString();
   var infOrig=new Row08(infId,Book.Now-10000,false,"需求","在途需求",false,"wechat");
   bInFlight.Merge(infOrig);
   var infCtrl=new FeedUndoController(()=>baseNow,TimeSpan.FromSeconds(8));
   infCtrl.ApplyStatusChange(bInFlight,[infId],true,"完成1",()=>{});
   var infApplied=bInFlight.Rows[infId];
   bInFlight.InFlight[infId]=infApplied;
   bInFlight.Dispatched[infId]=infApplied;
   bool infUndo=infCtrl.Undo(bInFlight,()=>{},out _,out var infSkip,out var infComp);
   var compRow=bInFlight.Rows[infId];
   bInFlight.Merge(infApplied); // simulate late /api/sync ACK arriving after Undo
   check(
    infUndo&&infSkip==0&&infComp==1&&
    compRow.done==false&&
    compRow.updatedAt>infApplied.updatedAt&&
    bInFlight.Rows[infId]==compRow&&
    bInFlight.Pending.ContainsKey(infId),
    "v160 h02r undo inflight sync uses compensating edit");

   // 21) H03-R: WechatInboxConnector pre-merge validates full batch and rolls back atomically; Kv08 accepts SyncGate
   var wxAtomDir=Path.Combine(dir,"wx-atom");
   Layout.Ensure(wxAtomDir);
   var hAtom=new Hub(true){UtcClock=()=>baseNow};
   hAtom.Config=Settings.Load(hAtom,["wechatBotImportDir="+wxAtomDir]);
   var okItem=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","有效首条",false,"wechat");
   var badItem=new Row08(Guid.NewGuid().ToString(),0,false,"需求","非法时间戳",false,"wechat");
   var wxAtom=new WechatInboxConnector(
    hAtom,
    ()=>baseNow,
    timeoutMs:1000,
    scanner:_=>Task.FromResult((new Row08[]{okItem,badItem},0)));
   await wxAtom.RefreshAsync(default);
   bool rolledBack=hAtom.S.Sync.Rows.Count==0&&wxAtom.Failures==1;
   var kvGate=new Kv08(new HttpClient(),new Uri("https://example.invalid"),hAtom.S.Sync,hAtom.ProjectCloud,hAtom.SyncGate);
   check(rolledBack&&kvGate!=null,"v160 h03r wechat atomic batch rollback and kv08 syncgate");

   // 22) H01 epoch: Sampler generation drops stale frame & HardwareConnector epoch drops superseded probe
   var testSampler=new Sampler();
   var oldGen=testSampler.Generation;
   var cleanStop=await testSampler.StopConfirmedAsync();
   testSampler.AcceptFrame(oldGen,new Frame(Environment.TickCount64,false){Cpu="stale"});
   bool samplerDropped=cleanStop&&testSampler.LastStopClean&&testSampler.Current==null&&testSampler.Generation>oldGen;

   var hEpoch=new Hub(true){UtcClock=()=>baseNow};
   hEpoch.Config=Settings.Load(hEpoch,["hardware=true","hardwareConsent=allow"]);
   var probeEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var releaseProbe=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var hwEpoch=new HardwareConnector(
    hEpoch,
    probe:async _=>{
     probeEntered.TrySetResult();
     await releaseProbe.Task;
     return (new[]{"CPU 99%"},("16/32","C 50GB"),[new Battery("Mouse",77)]);
    },
    clock:()=>baseNow);
   var staleRun=hwEpoch.RefreshAsync(default);
   await probeEntered.Task;
   hEpoch.RevokeHardwareConsent();
   hEpoch.SetHardwareConsent("allow"); // re-grant new epoch while old probe is still returning
   releaseProbe.TrySetResult();
   await staleRun;
   bool connectorDropped=hwEpoch.Failures==0&&hwEpoch.Readings is ["unavailable"]&&hwEpoch.Metrics==("","")&&hwEpoch.Batteries.Length==0;
   check(samplerDropped&&connectorDropped,"v160 h01 sampler and connector epoch drops stale callback");

   // 23) M02: Revoke disk-write failure fails closed and returns error; allow write failure rejects grant
   var hFailRev=new Hub(true){UtcClock=()=>baseNow,ForcePersistInTest=true};
   hFailRev.Config=Settings.Load(hFailRev,["hardware=true","hardwareConsent=allow"]);
   hFailRev.PreferenceWriter=(_,_)=>throw new IOException("disk full");
   bool revOk=hFailRev.TryRevokeHardwareConsent(out var revErr);
   bool failClosed=!revOk&&revErr.Contains("落盘失败")&&!hFailRev.HasValidHardwareConsent()&&hFailRev.HardwareConsent=="unset";

   var hFailAllow=new Hub(true){UtcClock=()=>baseNow,ForcePersistInTest=true};
   hFailAllow.Config=Settings.Load(hFailAllow,["hardware=true","hardwareConsent=unset"]);
   hFailAllow.PreferenceWriter=(_,_)=>throw new IOException("disk full");
   bool allowOk=hFailAllow.TrySetHardwareConsent("allow",out var allowErr);
   bool allowRejected=!allowOk&&allowErr.Contains("落盘失败")&&hFailAllow.HardwareConsent=="unset"&&!hFailAllow.HasValidHardwareConsent();
   check(failClosed&&allowRejected,"v160 m02 revoke write failure surfaces error and fails closed");

   // 24) H02-R cross-batch: Kv08 re-checks Pending before batch 2 (skips revoked/replaced) & Dispatched pruning rules
   var bCross=new Book();
   var crossGate=new object();
   var pendingIds=new List<string>();
   for(int i=0;i<12;i++){
    var pid=Guid.NewGuid().ToString();
    pendingIds.Add(pid);
    bCross.Edit(new Row08(pid,Book.Now-5000+i,false,"需求","批次项"+i,false,"desktop"));
   }
   int syncCalls=0;
   var sentIds=new List<string>();
   var crossHandler=new InlineHttpHandler(async req=>{
    var path=req.RequestUri!.AbsolutePath;
    if(path=="/api/tasks"){
     var body=JsonSerializer.Serialize(new Page08([],null,Book.Now),Book.Wire);
     return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(body,Encoding.UTF8,"application/json")};
    }
    if(path=="/api/sync"){
     syncCalls++;
     var txt=await req.Content!.ReadAsStringAsync();
     using var doc=JsonDocument.Parse(txt);
     var items=doc.RootElement.GetProperty("changes").EnumerateArray().Select(e=>JsonSerializer.Deserialize<Row08>(e.GetRawText(),Book.Wire)!).ToArray();
     foreach(var it in items)sentIds.Add(it.id);
     if(syncCalls==1){
      lock(crossGate){
       bCross.Pending.Remove(pendingIds[10]); // simulate revoked before batch 2
       var old11=bCross.Pending[pendingIds[11]];
       bCross.Pending[pendingIds[11]]=old11 with{updatedAt=old11.updatedAt+200,text="新版11"};
      }
     }
     var acks=items.Select(it=>new Ack08("written",it)).ToArray();
     var reply=JsonSerializer.Serialize(new Batch08(acks,Book.Now),Book.Wire);
     return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(reply,Encoding.UTF8,"application/json")};
    }
    return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
   });
   using(var http=new HttpClient(crossHandler)){
    var kv=new Kv08(http,new Uri("https://example.invalid"),bCross,()=>{},crossGate);
    await kv.Run(()=>"0123456789abcdef-token",default,bearer:true);
   }
   bool batch2Skipped=syncCalls==1&&!sentIds.Contains(pendingIds[10])&&!sentIds.Contains(pendingIds[11])&&bCross.Dispatched.Count==0;
   // Verify Dispatched pruning on tombstone and Undo window expiry
   var pBook=new Book();
   var tombId=Guid.NewGuid().ToString();
   var tombRow=new Row08(tombId,Book.Now-1000,false,"需求","待删",false,"wechat");
   pBook.Merge(tombRow);
   pBook.Dispatched[tombId]=tombRow;
   pBook.Merge(new Row08(tombId,Book.Now+1000,true));
   bool tombPruned=!pBook.Dispatched.ContainsKey(tombId);

   var expNow=baseNow;
   var expCtrl=new FeedUndoController(()=>expNow,TimeSpan.FromSeconds(8));
   var expId=Guid.NewGuid().ToString();
   pBook.Merge(new Row08(expId,Book.Now-1000,false,"需求","待过期",false,"desktop"));
   expCtrl.ApplyStatusChange(pBook,[expId],true,"完成1",()=>{});
   pBook.Dispatched[expId]=pBook.Rows[expId];
   expNow=expNow.AddSeconds(9);
   expCtrl.ExpireIfNeeded(pBook);
   bool expPruned=!pBook.Dispatched.ContainsKey(expId);
   check(batch2Skipped&&tombPruned&&expPruned,"v160 h02r cross-batch undo skips revoked and prunes dispatched");

   // 25) H03-R: WechatInboxConnector persistence failure rolls back Book and ProjectCloud projection
   var wxRbDir=Path.Combine(dir,"wx-rb");
   Layout.Ensure(wxRbDir);
   var hRb=new Hub(true){UtcClock=()=>baseNow};
   hRb.Config=Settings.Load(hRb,["wechatBotImportDir="+wxRbDir]);
   var seedJob=new Row08(Guid.NewGuid().ToString(),Book.Now-5000,false,"待办","原云端待办",false,"desktop");
   var seedDemand=new Row08(Guid.NewGuid().ToString(),Book.Now-4000,false,"需求","原需求",false,"wechat");
   hRb.S.Sync.Merge(seedJob);
   hRb.S.Sync.Merge(seedDemand);
   hRb.ProjectCloud();
   int jobsBefore=hRb.S.Jobs.Count;
   hRb.OnBeforeProjectPersist=()=>throw new IOException("simulated disk full");
   var newDemand=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","不应保留",false,"wechat");
   var wxRb=new WechatInboxConnector(hRb,()=>baseNow,timeoutMs:1000,scanner:_=>Task.FromResult((new Row08[]{newDemand},0)));
   await wxRb.RefreshAsync(default);
   hRb.OnBeforeProjectPersist=null;
   check(
    wxRb.Failures==1&&
    wxRb.LastImportedCount==0&&
    hRb.S.Sync.Rows.Count==2&&
    !hRb.S.Sync.Rows.ContainsKey(newDemand.id)&&
    hRb.S.Jobs.Count==jobsBefore,
    "v160 h03r wechat persist failure rolls back book and projection");

   // 26) H01: Sampler atomic gen & stop failure preservation (cleanup error + hung stop + stale frame)
   var errSampler=new Sampler(async (_,_,_,onErr)=>{
    await Task.Delay(20);
    onErr?.Invoke("终止辅助进程失败");
   });
   await errSampler.Sample(true,10);
   await Task.Delay(50);
   var s1=await errSampler.StopConfirmedAsync(500);
   var s2=await errSampler.StopConfirmedAsync(500);
   bool cleanupPreserved=!s1&&!s2&&!errSampler.LastStopClean&&errSampler.LastStopError=="终止辅助进程失败";

   var hangStarted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var releaseHang=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var hangSampler=new Sampler(async (_,_,ct,_)=>{
    hangStarted.TrySetResult();
    await releaseHang.Task;
    ct.ThrowIfCancellationRequested();
   });
   var hangGen=hangSampler.Generation;
   await hangSampler.Sample(true,10);
   await hangStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
   var h1=await hangSampler.StopConfirmedAsync(60);
   var h2=await hangSampler.StopConfirmedAsync(60);
   hangSampler.AcceptFrame(hangGen,new Frame(Environment.TickCount64,false){Cpu="stale"});
   bool hungPreserved=!h1&&!h2&&!hangSampler.LastStopClean&&hangSampler.Current==null;
   releaseHang.TrySetResult();
   await Task.Delay(60);
   var h3=await hangSampler.StopConfirmedAsync(500);
   check(cleanupPreserved&&hungPreserved&&h3&&hangSampler.LastStopClean,"v160 h01 sampler atomic gen and stop failure preserved");

   // 28) H01: Concurrent StopConfirmedAsync calls wait on shared pendingStopTask & Sample() is blocked while stopping
   int starts=0;
   var firstStarted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var releaseStop=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var gateSampler=new Sampler(async (_,_,ct,_)=>{
    int n=Interlocked.Increment(ref starts);
    if(n==1){
     firstStarted.TrySetResult();
     await releaseStop.Task;
    }else{
     try{await Task.Delay(Timeout.Infinite,ct);}catch(OperationCanceledException){}
    }
   });
   await gateSampler.Sample(true,10);
   await firstStarted.Task;
   var stop1=gateSampler.StopConfirmedAsync(1000);
   var stop2=gateSampler.StopConfirmedAsync(1000);
   await Task.Delay(40);
   bool bothWaiting=!stop1.IsCompleted&&!stop2.IsCompleted;
   var blockedRes=await gateSampler.Sample(true,10);
   bool restartBlocked=starts==1&&blockedRes is ["unavailable"];
   releaseStop.TrySetResult();
   var stopResults=await Task.WhenAll(stop1,stop2);
   await gateSampler.Sample(true,10);
   await Task.Delay(30);
   bool restartedAfterClean=Volatile.Read(ref starts)==2;
   var finalStop=await gateSampler.StopConfirmedAsync(500);
   check(bothWaiting&&restartBlocked&&stopResults.All(x=>x)&&gateSampler.LastStopClean&&restartedAfterClean&&finalStop,"v160 h01 concurrent stop awaits shared task and blocks restart");

   // 29) H03-R: Save() ok + SaveDemandCache() fail marks DemandCacheDirty without split rollback
   var wxDirtyDir=Path.Combine(dir,"wx-dirty");
   Layout.Ensure(wxDirtyDir);
   var hDirty=new Hub(true){UtcClock=()=>baseNow,ForceDemandCacheInTest=true};
   hDirty.Config=Settings.Load(hDirty,["wechatBotImportDir="+wxDirtyDir]);
   hDirty.OnBeforeDemandCachePersist=()=>throw new IOException("cache disk full");
   var dirtyDemand=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"需求","缓存待重建需求",false,"wechat");
   var wxDirty=new WechatInboxConnector(hDirty,()=>baseNow,timeoutMs:1000,scanner:_=>Task.FromResult((new Row08[]{dirtyDemand},0)));
   await wxDirty.RefreshAsync(default);
   bool markedDirty=wxDirty.Failures==0&&wxDirty.LastImportedCount==1&&hDirty.S.Sync.Rows.ContainsKey(dirtyDemand.id)&&hDirty.DemandCacheDirty&&wxDirty.LastReason.Contains("需求缓存待重建");
   hDirty.OnBeforeDemandCachePersist=null;
   hDirty.SaveDemandCache();
   check(markedDirty&&!hDirty.DemandCacheDirty,"v160 h03r save ok demand cache fail marks dirty without split rollback");

   // 30) H02-R: Local delete tombstone in Pending + Retired MUST be dispatched by Kv08
   var delBook=new Book();
   var delId=Guid.NewGuid().ToString();
   delBook.Merge(new Row08(delId,Book.Now-5000,false,"需求","将被删除",false,"desktop"));
   delBook.Edit(new Row08(delId,Book.Now+10,true));
   var dispatchedDeletes=new List<Row08>();
   var delHandler=new InlineHttpHandler(async req=>{
    var path=req.RequestUri!.AbsolutePath;
    if(path=="/api/tasks"){
     var body=JsonSerializer.Serialize(new Page08([],null,Book.Now),Book.Wire);
     return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(body,Encoding.UTF8,"application/json")};
    }
    if(path=="/api/sync"){
     var txt=await req.Content!.ReadAsStringAsync();
     using var doc=JsonDocument.Parse(txt);
     var items=doc.RootElement.GetProperty("changes").EnumerateArray().Select(e=>JsonSerializer.Deserialize<Row08>(e.GetRawText(),Book.Wire)!).ToArray();
     dispatchedDeletes.AddRange(items);
     var acks=items.Select(it=>new Ack08("written",it)).ToArray();
     var reply=JsonSerializer.Serialize(new Batch08(acks,Book.Now),Book.Wire);
     return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(reply,Encoding.UTF8,"application/json")};
    }
    return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
   });
   using(var http=new HttpClient(delHandler)){
    var kv=new Kv08(http,new Uri("https://example.invalid"),delBook,()=>{},new object());
    await kv.Run(()=>"0123456789abcdef-token",default,bearer:true);
   }
   check(
    dispatchedDeletes.Any(x=>x.id==delId&&x.deleted)&&
    delBook.Pending.Count==0&&
    delBook.Dispatched.Count==0&&
    delBook.Retired.Contains(delId),
    "v160 h02r local delete tombstone in pending is dispatched");
  }finally{
   try{if(Directory.Exists(dir))Directory.Delete(dir,true);}catch{}
  }
 }

 internal static void UiChecks(Action<bool,string> check){
  static List<DependencyObject> CollectTree(DependencyObject obj){
   var list=new List<DependencyObject>();
   foreach(var item in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
    list.Add(item);list.AddRange(CollectTree(item));
   }
   return list;
  }

  // 6) ConsentDialog has 3 buttons, explicit privacy boundary, status/expiry hint, and never blocks in test/safe mode
  var hDlg=new Hub(true);
  hDlg.Config=Settings.Load(hDlg,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=unset"]);
  var dlg=new ConsentDialog(hDlg);
  try{
   var nodes=CollectTree(dlg);
   var btnLabels=nodes.OfType<Button>().Select(b=>b.Content?.ToString()??"").ToList();
   var allText=string.Join("\n",nodes.OfType<TextBlock>().Select(t=>t.Text));
   var hSafe=new Hub(true,safe:true);
   hSafe.Config=Settings.Load(hSafe,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=unset"]);
   check(
    dlg.Width==500&&
    btnLabels.Contains("暂不读取")&&btnLabels.Contains("仅本次会话")&&btnLabels.Contains("长期允许")&&
    allText.Contains("密码")&&allText.Contains("Cookie")&&allText.Contains("Token")&&allText.Contains("聊天明文")&&allText.Contains("F/G")&&
    allText.Contains("当前授权状态：")&&allText.Contains("有效期：")&&
    ConsentDialog.PromptIfNeeded(hDlg,null)=="unset"&&
    ConsentDialog.PromptIfNeeded(hSafe,null)=="unset",
    "v160 consent dialog 3 buttons and privacy notice");
  }finally{dlg.Close();}

  // 7) About card renders status, expiry, 4 buttons, session entry, and one-click revoke clears session & expiresAt
  var hAbout=new Hub(true);
  hAbout.Config=Settings.Load(hAbout,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=allow","hardwareConsentExpiresAt=2027-06-01T00:00:00Z"]);
  hAbout.S.Fold["about"]=false;
  var w=new Window09(hAbout){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   w.UpdateLayout();
   var nodes=CollectTree(w);
   var texts=nodes.OfType<TextBlock>().Select(t=>t.Text).ToList();
   var btns=nodes.OfType<Button>().ToList();
   var btnLabels=btns.Select(b=>b.Content?.ToString()??"").ToList();
   bool hasControls=
    texts.Any(t=>t.Contains("当前状态：")&&t.Contains("有效期："))&&
    btnLabels.Contains("仅本次会话")&&btnLabels.Contains("允许读取")&&btnLabels.Contains("暂不读取")&&btnLabels.Contains("重置待授权");

   btns.First(b=>b.Content?.ToString()=="仅本次会话").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   bool enteredSession=hAbout.HardwareConsent=="session"&&hAbout.HasValidHardwareConsent();

   w.UpdateLayout();
   CollectTree(w).OfType<Button>().First(b=>b.Content?.ToString()=="重置待授权").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   bool revokedAll=hAbout.HardwareConsent=="unset"&&!hAbout.HasValidHardwareConsent()&&hAbout.Get("hardwareConsentExpiresAt")=="";

   check(hasControls&&enteredSession&&revokedAll,"v160 about consent status expiry and revoke");
  }finally{w.Close();}

  // 11) Settings dropdown diagnostics fold toggle + Todo local add/toggle without full Draw
  var hUi=new Hub(true);
  hUi.Config=Settings.Load(hUi,["hardware=true"]);
  var wUi=new Window09(hUi){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wUi.ToggleSettingsDropdownForCheck();
   wUi.UpdateLayout();
   int drawsBefore=wUi.DrawCountForCheck;
   bool added=wUi.AddTodoForCheck("v160 局部待办项");
   var created=wUi.TodoStoreForCheck.Snapshot().FirstOrDefault(t=>t.Text=="v160 局部待办项");
   bool toggled=created!=null&&wUi.ToggleTodoForCheck(created.Id);
   bool noRedraw=wUi.DrawCountForCheck==drawsBefore;

   var expandDiagBtn=CollectTree(wUi).OfType<Button>().First(b=>b.Content?.ToString()=="展开诊断");
   expandDiagBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   wUi.UpdateLayout();
   bool diagExpanded=!hUi.S.Fold.GetValueOrDefault("about.diag",true);
   CollectTree(wUi).OfType<Button>().First(b=>b.Content?.ToString()=="收起诊断").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   wUi.UpdateLayout();
   bool diagCollapsed=hUi.S.Fold.GetValueOrDefault("about.diag",false);

   check(added&&toggled&&noRedraw&&diagCollapsed&&diagExpanded,"v160 feed undo toast and diag fold ui");
  }finally{wUi.Close();}

  // M03 UI check: SystemCell respects consent gate (no battery percentage leaked when deny or unset)
  var hSysDeny=new Hub(true);
  hSysDeny.Config=Settings.Load(hSysDeny,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=deny"]);
  var wSysDeny=new Window09(hSysDeny){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  var hSysUnset=new Hub(true);
  hSysUnset.Config=Settings.Load(hSysUnset,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=unset"]);
  var wSysUnset=new Window09(hSysUnset){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wSysDeny.UpdateLayout();
   wSysUnset.UpdateLayout();
   var denyTexts=CollectTree(wSysDeny).OfType<TextBlock>().Select(t=>t.Text).ToList();
   var unsetTexts=CollectTree(wSysUnset).OfType<TextBlock>().Select(t=>t.Text).ToList();
   check(wSysDeny.PowerStatusForCheck=="电源已停读"&&wSysUnset.PowerStatusForCheck=="电源待授权"
    &&!denyTexts.Any(t=>t.Contains("交流供电"))&&!unsetTexts.Any(t=>t.Contains("交流供电"))
    &&denyTexts.Any(t=>t.Contains("--  ·  已暂不读取")),"v160 m03 system cell respects consent gate");
  }finally{wSysDeny.Close();wSysUnset.Close();}

  // 27) M02 UI: session downgrade failure & ConsentDialog.ApplyDecision surface error without false success
  var hUiErr=new Hub(true){ForcePersistInTest=true};
  hUiErr.Config=Settings.Load(hUiErr,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=allow"]);
  hUiErr.PreferenceWriter=(_,_)=>throw new IOException("disk full");
  hUiErr.S.Fold["about"]=false;
  var wUiErr=new Window09(hUiErr){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wUiErr.UpdateLayout();
   var sessBtn=CollectTree(wUiErr).OfType<Button>().First(b=>b.Content?.ToString()=="仅本次会话");
   sessBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   var hDlgErr=new Hub(true){ForcePersistInTest=true};
   hDlgErr.Config=Settings.Load(hDlgErr,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=unset"]);
   hDlgErr.PreferenceWriter=(_,_)=>throw new IOException("disk full");
   var dlgNext=ConsentDialog.ApplyDecision(hDlgErr,"allow",out var dlgErr);
   check(
    wUiErr.StatusText.Contains("落盘失败")&&
    hUiErr.HardwareConsent=="allow"&&
    dlgErr.Contains("落盘失败")&&
    dlgNext=="unset",
    "v160 m02 ui session downgrade and consent dialog surface write error");
  }finally{wUiErr.Close();}
 }

 sealed class InlineHttpHandler(Func<HttpRequestMessage,Task<HttpResponseMessage>> handler):HttpMessageHandler{
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>handler(request);
 }
}
