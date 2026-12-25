using System.Text;
using System.Windows.Automation;

static class V171Tests {
 static IEnumerable<DependencyObject> Tree(DependencyObject obj){
  foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Tree(child))yield return nested;
  }
 }

 internal static async Task Run(Action<bool,string> check){
  var h=new Hub(true);
  var tempDir=Path.Combine(Layout.Evidence,"v171-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try{
   // 1) Mail config validation, DPAPI placeholder storage (isolated temp dir), non-blocking readonly fallback
   var credDir=Path.Combine(tempDir,"creds");
   var mail=new MailConnector(h,credDirOverride:credDir);
   var uncfgOk=mail.State==MailConnectionState.Unconfigured&&mail.GetHealthStatus().Contains("只读回退");
   bool badHost=!MailConnector.ValidateConfig(new("Custom","a@example.com","localhost",993,true,false),out _);
   bool badPort=!MailConnector.ValidateConfig(new("Gmail","a@example.com","imap.gmail.com",70000,true,false),out _);
   bool applyOk=mail.ApplyConfig("163","user@163.com","",993,true,"demo-auth-code",out _);
   var credFile=Path.Combine(credDir,"mail-secret.dpapi");
   bool dpapiWritten=File.Exists(credFile)&&!Encoding.UTF8.GetString(File.ReadAllBytes(credFile)).Contains("demo-auth-code");
   bool cleared=mail.ClearCredentialPlaceholder(out _)&&!File.Exists(credFile);
   var failMail=new MailConnector(h,fetcher:(_,_)=>Task.FromException<Mail[]>(new IOException("offline")),credDirOverride:credDir);
   h.Config["mailAddress"]="user@163.com";h.Config["mailImapHost"]="imap.163.com";
   await failMail.RefreshAsync(CancellationToken.None);
   bool failFallback=failMail.State==MailConnectionState.Failed&&failMail.GetHealthStatus().Contains("只读回退");
   check(uncfgOk&&badHost&&badPort&&applyOk&&dpapiWritten&&cleared&&failFallback,"v171 mail presets dpapi placeholder and readonly fallback");

   // 2) TodoStore JSON persistence in isolated temp path
   var todoPath=Path.Combine(tempDir,"todos.json");
   var store=new TodoStore(h,todoPath);
   var added=store.Add("准备晨间会议");
   bool addedOk=added!=null&&File.Exists(todoPath)&&store.Counts()==(1,0,1);
   store.Toggle(added!.Id);
   var reloaded=new TodoStore(h,todoPath);
   bool toggledPersisted=reloaded.Counts()==(0,1,1)&&reloaded.Snapshot(TodoFilter.Done).Length==1;
   int clearedTodos=reloaded.ClearCompleted();
   bool removedPersisted=clearedTodos==1&&new TodoStore(h,todoPath).Counts()==(0,0,0);
   check(addedOk&&toggledPersisted&&removedPersisted,"v171 todostore json persistence add toggle clear");

   // 3) HotSearchService: 3 categories, hot_feeds.json timeout clamping (3-5s), JSON parsing, cache fallback, "--" fallback
   var cfgPath=Path.Combine(tempDir,"hot_feeds.json");
   var cachePath=Path.Combine(tempDir,"hot_feeds_cache.json");
   File.WriteAllText(cfgPath,"{\"timeoutMs\":1000,\"categories\":{\"hot\":[{\"name\":\"DemoHot\",\"type\":\"json\",\"url\":\"https://example.invalid/hot.json\"}],\"game\":[{\"name\":\"DemoGame\",\"type\":\"json\",\"url\":\"https://example.invalid/game.json\"}],\"ai\":[{\"name\":\"DemoAi\",\"type\":\"json\",\"url\":\"https://example.invalid/ai.json\"}]}}",Encoding.UTF8);
   var jsonParsed=HotSearchService.ParseJsonTopics(Encoding.UTF8.GetBytes("{\"data\":[{\"title\":\"AI 发布新工具\",\"url\":\"https://example.invalid/1\",\"hot\":\"99w\"},{\"title\":\"坏链接\",\"url\":\"javascript:alert(1)\"}]}"),"DemoAi");
   bool shouldFail=false;
   var hot=new HotSearchService(h,cfgPath,cachePath,(cat,spec,_)=>{
    if(shouldFail)throw new TimeoutException("timeout");
    return Task.FromResult<HotTopic[]>([new($"{cat}:0",$"{spec.Name} 头条",spec.Name)]);
   });
   bool clamped3s=hot.TimeoutMs==3000;
   var hotRows=await hot.RefreshCategoryAsync(HotSearchService.CatHot,CancellationToken.None);
   shouldFail=true;
   var cachedFallback=await hot.RefreshCategoryAsync(HotSearchService.CatHot,CancellationToken.None);
   var noCacheFallback=await hot.RefreshCategoryAsync(HotSearchService.CatAi,CancellationToken.None);
   var aiStatus=hot.GetCategoryStatus(HotSearchService.CatAi);
   check(clamped3s
    &&jsonParsed.Length==2&&jsonParsed[0].HotScore=="99w"&&jsonParsed[1].Url==""
    &&hotRows.Length==1&&cachedFallback.Length==1&&hot.IsCategoryOffline(HotSearchService.CatHot)
    &&noCacheFallback.Length==0&&aiStatus=="--","v171 hotsearch 3cats timeout clamp json cache and dash fallback");

   // 4) Board/BIOS WMI sanitization + physical GPU filter + BatteryHub default path fallback
   var cleanNull=Frame.CleanFirmwareField("Default string");
   var cleanOem=Frame.CleanFirmwareField("To be filled by O.E.M.");
   var dmtfDate=Frame.FormatDmtfDate("20260206000000.000000+000");
   var notExposed=Frame.FormatFirmwareValue("Default string");
   var diagEmpty=Diagnostics.FormatBoardBiosSummary(null);
   var diagFull=Diagnostics.FormatBoardBiosSummary(new Frame(1,false,Board:"B650M AORUS PRO AX",BoardVendor:"Gigabyte",BiosVersion:"F40",BiosDate:"2026-02-06",BoardReason:Frame.ReasonOk,BiosReason:Frame.ReasonOk));
   var resolvedExe=PeripheralBatteryService.ResolveBatteryHubExe(new Hub(true));
   var physGpu=Frame.SelectPhysicalGpu(["OrayIddDriver Device","Microsoft Basic Display Adapter","Parsec Virtual Display Adapter","NVIDIA GeForce RTX 5070 Ti"]);
   var shortGpu=Frame.ShortenModel("NVIDIA GeForce RTX 5070 Ti",20);
   var shortCpu=Frame.ShortenModel("AMD Ryzen 7 9850X3D 8-Core Processor",20);
   check(cleanNull==null&&cleanOem==null&&dmtfDate=="2026-02-06"
    &&notExposed=="-- (固件未暴露)"
    &&diagEmpty.Contains("-- (固件未暴露)")&&diagEmpty.Contains("NOT_SAMPLED")
    &&diagFull.Contains("B650M AORUS PRO AX")&&diagFull.Contains("F40")&&diagFull.Contains("2026-02-06")
    &&physGpu=="NVIDIA GeForce RTX 5070 Ti"&&shortGpu=="RTX 5070 Ti"&&shortCpu=="Ryzen 7 9850X3D"
    &&resolvedExe.EndsWith("BatteryHub.exe",StringComparison.OrdinalIgnoreCase),"v171 board bios sanitize reason codes and batteryhub default exe");

   // 5) WeatherService consent gate, timeout clamp, Open-Meteo parse, cache fallback, "--" fallback
   var hw=new Hub(true);
   var wCache=Path.Combine(tempDir,"weather_bar.json");
   int wCalls=0;bool wFail=false;
   const string sampleMeteo="{\"current\":{\"temperature_2m\":18.5,\"weather_code\":0},\"daily\":{\"sunrise\":[\"2026-12-25T06:51\"],\"sunset\":[\"2026-12-25T17:00\"]}}";
   var ws=new WeatherService(hw,wCache,(_,_,_)=>{wCalls++;if(wFail)throw new TimeoutException();return Task.FromResult(sampleMeteo);},timeoutMs:500);
   bool wClamp=ws.TimeoutMs==3000;
   await ws.RefreshAsync(CancellationToken.None);
   bool wBlockedNoConsent=wCalls==0&&ws.FormatDisplay()=="--";
   hw.UpdatePreference("weatherConsent","allow",out _);
   var wSnap=await ws.RefreshAsync(CancellationToken.None);
   bool wParsed=wSnap!=null&&ws.FormatDisplay().Contains("18.5°C")&&ws.FormatDisplay().Contains("06:51")&&ws.FormatDisplay().Contains("17:00");
   wFail=true;
   var wFallback=await ws.RefreshAsync(CancellationToken.None);
   var wsReloaded=new WeatherService(hw,wCache,(_,_,_)=>Task.FromException<string>(new IOException("offline")));
   bool wCacheOk=wFallback!=null&&wsReloaded.FormatDisplay().Contains("(缓存)");
   check(wClamp&&wBlockedNoConsent&&wParsed&&wCacheOk,"v171 weather consent timeout parse and cache fallback");

   // 6) Settings.Load quiet on clean preferences.default.md (0 invalid-setting noise), still catches real invalid values
   var quietDir=Path.Combine(tempDir,"quiet-log");
   Directory.CreateDirectory(quietDir);
   var prevOverride=Warn.LogDirOverride;
   Warn.LogDirOverride=quietDir;
   try{
    var cleanLines=Layout.Template().Replace("\r\n","\n").Split('\n');
    var hQuiet=new Hub(true);
    hQuiet.Config=Settings.Load(hQuiet,cleanLines);
    var logFilesAfterClean=Directory.GetFiles(quietDir);
    int noiseCount=logFilesAfterClean.Sum(f=>File.ReadAllLines(f).Count(l=>l.Contains("invalid-setting")));
    var badCfg=Settings.Load(hQuiet,cleanLines.Concat(["hardwareTimeoutMs=99"]).ToArray());
    var logFilesAfterBad=Directory.GetFiles(quietDir);
    int realInvalidCount=logFilesAfterBad.Sum(f=>File.ReadAllLines(f).Count(l=>l.Contains("invalid-setting")));
    check(noiseCount==0&&realInvalidCount>=1&&badCfg["hardwareTimeoutMs"]=="5000","v171 settings load zero legacy noise and keeps real validation");
   }finally{
    Warn.LogDirOverride=prevOverride;
   }

   // 7) Intro custom asset validator blocks F:/G:/UNC/slash/ADS/../ReparsePoint and falls back safely
   var hIntro=new Hub(true);
   var introEmpty=IntroSplash.ValidateCustomAsset(hIntro,"");
   var introF=IntroSplash.ValidateCustomAsset(hIntro,@"F:\secret\intro.png");
   var introG=IntroSplash.ValidateCustomAsset(hIntro,@"G:\secret\intro.png");
   var introUnc=IntroSplash.ValidateCustomAsset(hIntro,@"\\server\share\intro.png");
   var introSlash=IntroSplash.ValidateCustomAsset(hIntro,@"C:/tmp/intro.png");
   var introAds=IntroSplash.ValidateCustomAsset(hIntro,@"D:\tmp\intro.png:stream");
   var introDotDot=IntroSplash.ValidateCustomAsset(hIntro,@"D:\tmp\..\intro.png");
   var introReparse=IntroSplash.ValidateCustomAsset(hIntro,@"C:\fake\reparse\intro.png",_=>FileAttributes.ReparsePoint);
   var introMissing=IntroSplash.ValidateCustomAsset(hIntro,Path.Combine(tempDir,"no-such-intro.png"));
   var exePath=Path.Combine(tempDir,"bad.exe");File.WriteAllBytes(exePath,[0x4D,0x5A]);
   var introExe=IntroSplash.ValidateCustomAsset(hIntro,exePath);
   var corruptPng=Path.Combine(tempDir,"corrupt.png");File.WriteAllBytes(corruptPng,[0x01,0x02,0x03]);
   var corruptValid=IntroSplash.ValidateCustomAsset(hIntro,corruptPng);
   var corruptDecodeNull=IntroSplash.TryLoadCustomBitmap(corruptPng)==null;
   // Minimal 1x1 valid PNG bytes
   byte[] miniPng=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
   var introDir=Path.Combine(tempDir,"intro-dir");Directory.CreateDirectory(introDir);
   var goodPng=Path.Combine(introDir,"intro.png");File.WriteAllBytes(goodPng,miniPng);
   var introFileOk=IntroSplash.ValidateCustomAsset(hIntro,goodPng);
   var introDirOk=IntroSplash.ValidateCustomAsset(hIntro,introDir);
   var goodBmp=IntroSplash.TryLoadCustomBitmap(goodPng);
   var rejectFPref=!hIntro.UpdatePreference("introCustomPath",@"F:\bad.png",out _);
   check(introEmpty.Status==IntroAssetStatus.BuiltInDefault&&introEmpty.UseBuiltInFallback
    &&introF.Status==IntroAssetStatus.PathBlocked&&introF.UseBuiltInFallback
    &&introG.Status==IntroAssetStatus.PathBlocked&&introG.UseBuiltInFallback
    &&introUnc.Status==IntroAssetStatus.PathBlocked
    &&introSlash.Status==IntroAssetStatus.PathBlocked
    &&introAds.Status==IntroAssetStatus.PathBlocked
    &&introDotDot.Status==IntroAssetStatus.PathBlocked
    &&introReparse.Status==IntroAssetStatus.PathBlocked
    &&introMissing.Status==IntroAssetStatus.NotFound&&introMissing.UseBuiltInFallback
    &&introExe.Status==IntroAssetStatus.UnsupportedFormat&&introExe.UseBuiltInFallback
    &&corruptValid.Status==IntroAssetStatus.CustomImageReady&&corruptDecodeNull
    &&introFileOk.Status==IntroAssetStatus.CustomImageReady&&!introFileOk.UseBuiltInFallback
    &&introDirOk.Status==IntroAssetStatus.CustomImageReady&&string.Equals(introDirOk.ResolvedPath,goodPng,StringComparison.OrdinalIgnoreCase)
    &&goodBmp!=null
    &&rejectFPref,"v171 intro custom asset validator blocks fg unc ads and falls back safely");

   // 8) NetworkSpeedMonitor standalone rate calculation, reset clamp, no NIC fallback and formatting
   long tick=1000;
   (long Rx,long Tx,string Name)? nicReading=(10000,5000,"Ethernet");
   var netMon=new NetworkSpeedMonitor(()=>nicReading,()=>tick);
   var nInit=netMon.Sample();
   tick=2000;nicReading=(10000+2048,5000+512,"Ethernet");
   var nOk=netMon.Sample();
   tick=3000;nicReading=(100,50,"Ethernet");
   var nReset=netMon.Sample();
   tick=4000;nicReading=null;
   var nNone=netMon.Sample();
   check(nInit.Reason=="INIT"&&nInit.DownBytesPerSec==null
    &&nOk.Reason=="OK"&&nOk.DownBytesPerSec is >2047 and <2049&&nOk.UpBytesPerSec is >511 and <513
    &&NetworkSpeedMonitor.FormatCompact(nOk)=="↓ 2 KB/s · ↑ 512 B/s"
    &&nReset.DownBytesPerSec==0&&nReset.UpBytesPerSec==0
    &&nNone.Reason=="NO_ACTIVE_NIC"&&NetworkSpeedMonitor.FormatCompact(nNone)=="↓ -- · ↑ --"
    &&Frame.MapSmbiosMemoryType(34)=="DDR5"&&Frame.MapSmbiosMemoryType(26)=="DDR4","v171 network speed monitor standalone rate and formatting");

   // 9) HotSearch built-in configurable providers + Xiaoheihe/HN JSON schema parsing + consent gate
   var hDefaultHot=new Hub(true);
   var hsDefault=new HotSearchService(hDefaultHot);
   var xhhJson=Encoding.UTF8.GetBytes("{\"result\":{\"links\":[{\"title\":\"小黑盒新闻示例\",\"link_url\":\"https://example.invalid/xhh\"}]}}");
   var hnJson=Encoding.UTF8.GetBytes("{\"hits\":[{\"title\":\"AI 模型更新\",\"url\":\"https://example.invalid/ai\",\"points\":128}]}");
   var xhhTopics=HotSearchService.ParseJsonTopics(xhhJson,"小黑盒");
   var hnTopics=HotSearchService.ParseJsonTopics(hnJson,"HN AI");
   bool consentBlockedLive=false;
   try{
    var hRealGate=new Hub(true){Test=false};
    hRealGate.Config["hotSearchConsent"]="unset";
    var hsGate=new HotSearchService(hRealGate);
    var res=await hsGate.RefreshCategoryAsync(HotSearchService.CatHot,CancellationToken.None);
    consentBlockedLive=hsGate.IsCategoryOffline(HotSearchService.CatHot)&&res.Length==0;
   }catch{consentBlockedLive=false;}
   check(hsDefault.GetSources(HotSearchService.CatHot).Length>=1
    &&hsDefault.GetSources(HotSearchService.CatGame).Any(s=>s.Name.Contains("小黑盒"))
    &&hsDefault.GetSources(HotSearchService.CatAi).Length>=1
    &&xhhTopics.Length==1&&xhhTopics[0].Url=="https://example.invalid/xhh"
    &&hnTopics.Length==1&&hnTopics[0].HotScore=="128"
    &&consentBlockedLive,"v171 hotsearch builtin configurable providers and json schemas");

   // 10) TodoStore mail summary sync helper remains idempotent if called directly (live UI decouples it)
   var syncTodoPath=Path.Combine(tempDir,"sync-todos.json");
   var syncStore=new TodoStore(h,syncTodoPath);
   var manualTodo=syncStore.Add("用户手动待办");
   int sync1=syncStore.UpsertMailSummaries([new("m10","a@example.com","审阅设计稿"),new("m11","b@example.com","核对发布清单")]);
   var mailItem=syncStore.Snapshot().First(x=>x.Id=="mail:m10");
   syncStore.Toggle(mailItem.Id);
   int sync2=syncStore.UpsertMailSummaries([new("m10","a@example.com","审阅设计稿"),new("m11","b@example.com","核对发布清单")]);
   var manualStillThere=syncStore.Snapshot().Any(x=>x.Id==manualTodo!.Id&&x.Text=="用户手动待办");
   var mailDoneKept=syncStore.Snapshot().First(x=>x.Id=="mail:m10").Done;
   check(sync1==2&&sync2==0&&manualStillThere&&mailDoneKept&&syncStore.Counts()==(2,1,3),"v171 mail async refresh closure syncs summaries to todo preserving manual items");

   // 11) HotSearch configurable MaxItems > 10, RSS parser summary & link validation, AI Chinese priority & translator slot
   var cfgMaxPath=Path.Combine(tempDir,"hot_max.json");
   var cacheMaxPath=Path.Combine(tempDir,"hot_max_cache.json");
   File.WriteAllText(cfgMaxPath,"{\"timeoutMs\":4000,\"maxItems\":25,\"categories\":{\"hot\":[{\"name\":\"DemoHot\",\"type\":\"json\",\"url\":\"https://example.invalid/h\"}],\"ai\":[{\"name\":\"DemoEn\",\"type\":\"json\",\"url\":\"https://example.invalid/en\"},{\"name\":\"DemoZh\",\"type\":\"json\",\"url\":\"https://example.invalid/zh\"}]}}",Encoding.UTF8);
   var hs15=new HotSearchService(h,cfgMaxPath,cacheMaxPath,(cat,spec,_)=>{
    if(cat==HotSearchService.CatHot){
     return Task.FromResult(Enumerable.Range(1,15).Select(i=>new HotTopic($"h:{i}",$"热榜条目标题 {i}",spec.Name,$"https://example.invalid/{i}",$"{i}w",$"摘要 {i}")).ToArray());
    }
    if(spec.Name=="DemoEn"){
     return Task.FromResult<HotTopic[]>([new("e:1","Open weights model released for developers",spec.Name,"https://example.invalid/e1")]);
    }
    return Task.FromResult<HotTopic[]>([new("z:1","国产开源大模型正式发布",spec.Name,"https://example.invalid/z1")]);
   });
   var hot15Rows=await hs15.RefreshCategoryAsync(HotSearchService.CatHot,CancellationToken.None);
   var aiNoTrans=await hs15.RefreshCategoryAsync(HotSearchService.CatAi,CancellationToken.None);
   var hsTrans=new HotSearchService(h,cfgMaxPath,cacheMaxPath,(_,spec,_)=>
    spec.Name=="DemoEn"
     ?Task.FromResult<HotTopic[]>([new("e:1","Open weights model released for developers",spec.Name,"https://example.invalid/e1")])
     :Task.FromResult<HotTopic[]>([new("z:1","国产开源大模型正式发布",spec.Name,"https://example.invalid/z1")]),
    translatorOverride:(_,_)=>Task.FromResult<string?>("面向开发者的开源权重模型发布"));
   var aiWithTrans=await hsTrans.RefreshCategoryAsync(HotSearchService.CatAi,CancellationToken.None);
   var rssXml=Encoding.UTF8.GetBytes("<rss version=\"2.0\"><channel><title>Demo</title><item><title>游戏快讯</title><link>https://news.example.com/1</link><description><![CDATA[<p>这是<b>游戏摘要</b>内容</p>]]></description></item></channel></rss>");
   var rssParsed=HotSearchService.ParseRssTopics(rssXml,"游研社",20);
   bool urlGuardOk=HotSearchService.TryValidateExternalUrl("https://example.com/a",out _)
    &&!HotSearchService.TryValidateExternalUrl("javascript:alert(1)",out _)
    &&!HotSearchService.TryValidateExternalUrl("file:///C:/Windows/win.ini",out _);
   bool gameSourcesReady=hsDefault.GetSources(HotSearchService.CatGame).Length>=2
    &&hsDefault.GetCategoryEmptyReason(HotSearchService.CatGame).Length>0;
   check(hot15Rows.Length==10
    &&aiNoTrans.Length==2&&!HotSearchService.NeedsChineseTranslation(aiNoTrans[0].Title)&&aiNoTrans[1].IsForeignFallback
    &&aiWithTrans.Any(x=>x.TranslatedTitle=="面向开发者的开源权重模型发布")
    &&rssParsed.Length==1&&rssParsed[0].Summary=="这是 游戏摘要 内容"&&rssParsed[0].Url=="https://news.example.com/1"
    &&urlGuardOk&&gameSourcesReady,"v171 hotsearch maxitems rss summary ai zh priority and url guard");

   // 12) Mail RFC 2047 decode & explicit status feedback with timestamp (zero plaintext leak)
   var b64Sub=Convert.ToBase64String(Encoding.UTF8.GetBytes("重要周报摘要"));
   var decodedSub=MailConnector.DecodeMimeHeader($"=?UTF-8?B?{b64Sub}?=");
   var hUncfgMail=new Hub(true);
   var mailFeedback=new MailConnector(hUncfgMail,credDirOverride:credDir);
   await mailFeedback.RefreshAsync(CancellationToken.None);
   var uncfgMsg=mailFeedback.LastStatusMessage;
   var hFailMail=new Hub(true);
   hFailMail.Config["mailAddress"]="user@163.com";hFailMail.Config["mailImapHost"]="imap.163.com";
   var failMail2=new MailConnector(hFailMail,fetcher:(_,_)=>Task.FromException<Mail[]>(new TimeoutException()),credDirOverride:credDir);
   await failMail2.RefreshAsync(CancellationToken.None);
   var failMsg=failMail2.LastStatusMessage;
   check(decodedSub=="重要周报摘要"
    &&uncfgMsg.Contains("未配置")&&Regex.IsMatch(uncfgMsg,@"\d{2}:\d{2}:\d{2}")
    &&failMsg.Contains("刷新失败")&&failMsg.Contains("只读回退")&&Regex.IsMatch(failMsg,@"\d{2}:\d{2}:\d{2}"),
    "v171 mail mime decode and explicit refresh status feedback");
  }finally{
   try{if(Directory.Exists(tempDir))Directory.Delete(tempDir,true);}catch{}
  }
 }

 internal static void UiChecks(Action<bool,string> check){
  var h=new Hub(true);
  h.Config=Settings.Load(h,[]);
  var w=new Window09(h){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   w.Show();
   w.UpdateLayout();
   var allText=Tree(w).OfType<TextBlock>().Select(t=>t.Text)
    .Concat(Tree(w).OfType<Button>().Select(b=>b.Content?.ToString()??"")).ToList();

   // Forbidden legacy phrases must not appear anywhere in UI
   string[] forbidden=["个人中心","个人中枢","演示班表","白1","白2","夜班","自由折腾","配游戏","跑 AI","工作附件","小红车","游戏暂停壁纸","统一信息流","北京时间","已保存 · modHotSearch"];
   bool cleanUi=!forbidden.Any(f=>allText.Any(t=>t.Contains(f)));

   // Bottom-right anchor & balanced time font weight & weather slash bar
   bool footerOk=w.BottomRightBrandTextForCheck=="源节点 AXIOM 1.0.0";
   bool timeBalanced=w.TimeFontSizeForCheck>w.MonthFontSizeForCheck
    &&w.MonthFontSizeForCheck==w.YearFontSizeForCheck;
   bool weatherInitDash=w.WeatherDisplayForCheck=="--";

   // Brief card must not repeat peripheral / hardware fields
   var briefText=w.BriefTextForCheck;
   bool briefNoPeripherals=!briefText.Contains("外设")&&!briefText.Contains("主板")&&!briefText.Contains("BIOS")&&!briefText.Contains("鼠标");

   // Eye-care toggle
   bool beforeEye=w.EyeCareModeForCheck;
   bool afterEye=w.ToggleEyeCareForCheck();
   bool eyeToggled=beforeEye!=afterEye;

   // 4 action modules visible & switchable
   bool modulesOk=ModuleVisibility.ActionModuleCount==4
    &&w.MailModuleVisibilityForCheck==Visibility.Visible
    &&w.TodoModuleVisibilityForCheck==Visibility.Visible
    &&w.HotSearchModuleVisibilityForCheck==Visibility.Visible
    &&w.BriefModuleVisibilityForCheck==Visibility.Visible;

   // Todo local refresh does NOT invoke full Draw()
   int draws=w.DrawCountForCheck;
   w.AddTodoForCheck("不触发整页 Draw");
   var created=w.TodoStoreForCheck.Snapshot().First(t=>t.Text=="不触发整页 Draw");
   w.ToggleTodoForCheck(created.Id);
   w.RemoveTodoForCheck(created.Id);
   bool noFullDraw=w.DrawCountForCheck==draws;

   // Compact hardware summary default collapsed & expand shows audio + Board/BIOS
   bool hwCollapsedInit=!w.IsHardwareExpandedForCheck&&w.HardwareDetailVisibilityForCheck==Visibility.Collapsed;
   w.ToggleHardwareExpandForCheck();
   bool hwExpandedOk=w.IsHardwareExpandedForCheck&&w.HardwareDetailVisibilityForCheck==Visibility.Visible&&w.HasDefaultAudioBadgeForCheck;

   // Right-top dropdown toggle does not call Draw() and hotsearch label shows "（需联网）"
   int drawsBeforeMenu=w.DrawCountForCheck;
   bool opened=w.ToggleSettingsDropdownForCheck();
   bool hotLabelOk=Tree(w).OfType<Button>().Any(b=>(b.Content?.ToString()??"").StartsWith("热搜（需联网）"));
   bool closed=!w.ToggleSettingsDropdownForCheck();
   bool menuNoDraw=opened&&closed&&w.DrawCountForCheck==drawsBeforeMenu;

   // Mail quick triggers present
   bool mailBtnsOk=Tree(w).OfType<Button>().Any(b=>b.Content?.ToString()=="Gmail")
    &&Tree(w).OfType<Button>().Any(b=>b.Content?.ToString()=="163");

   // Minimal AutomationIds present
   var aids=Tree(w).Select(AutomationProperties.GetAutomationId).Where(s=>!string.IsNullOrEmpty(s)).ToHashSet(StringComparer.Ordinal);
   bool aidsOk=aids.Contains("DateTimeWeatherBar")
    &&aids.Contains("HardwareSummaryBar")
    &&aids.Contains("HardwareExpandButton")
    &&aids.Contains("HardwareNetSpeedChip")
    &&aids.Contains("HardwareNetSpeedText")
    &&aids.Contains("ActionModuleMail")
    &&aids.Contains("ActionModuleTodo")
    &&aids.Contains("ActionModuleHotSearch")
    &&aids.Contains("ActionModuleBrief")
    &&aids.Contains("SettingsDropdownButton")
    &&aids.Contains("FooterBrandText")
    &&aids.Contains("FooterEyeCareButton")
    &&aids.Contains("IntroToggleButton")
    &&aids.Contains("IntroCustomAssetButton")
    &&aids.Contains("HardwareTimeoutCombo")
    &&aids.Contains("AdvancedSettingsToggleButton")
    &&aids.Contains("IntroAssetStatusLabel")
    &&aids.Contains("IntroOverlayPanel");

   var settingsBtn=Tree(w).OfType<Button>().FirstOrDefault(b=>AutomationProperties.GetAutomationId(b)=="SettingsDropdownButton");
   bool bottomSettingsOk=settingsBtn!=null
    &&settingsBtn.Content?.ToString()=="⋯ 设置"
    &&AutomationProperties.GetName(settingsBtn)=="设置";

   // Network speed chip is in footer, NOT inside HardwareSummaryBar
   var hwBarEl=Tree(w).FirstOrDefault(e=>AutomationProperties.GetAutomationId(e)=="HardwareSummaryBar");
   bool netNotInHwBar=hwBarEl!=null&&!Tree(hwBarEl).Any(e=>AutomationProperties.GetAutomationId(e)=="HardwareNetSpeedText");

   // Standalone network speed chip updates independently of CPU
   w.ApplyNetRateForCheck(new NetworkRateSnapshot(1024*5,1024,"Ethernet","OK"));
   bool netUiOk=w.NetRateTextForCheck=="↓ 5 KB/s · ↑ 1 KB/s";

   // Brief above Mail, Todo restored in live UI, ReadOnlyDiag hidden in live settings
   bool layoutPolicyOk=w.BriefAboveMailForCheck&&w.TodoShownInLiveUiForCheck&&!w.HasReadOnlyDiagInLiveSettingsForCheck;

   check(cleanUi&&footerOk&&timeBalanced&&weatherInitDash&&briefNoPeripherals&&eyeToggled&&modulesOk&&noFullDraw&&hwCollapsedInit&&hwExpandedOk&&hotLabelOk&&menuNoDraw&&mailBtnsOk&&aidsOk&&bottomSettingsOk&&netNotInHwBar&&netUiOk&&layoutPolicyOk,"v171 single window clean ui 4modules local refresh and dropdown");

   // Hardware chips omit trailing " · --" when temperature is missing, append only when present
   w.ApplyFrameForCheck(new Frame(10,false,Cpu:"AMD Ryzen 7 9850X3D",CpuLoad:12,CpuTemp:null,Gpu:"NVIDIA GeForce RTX 5070 Ti",GpuLoad:5,GpuTemp:36,RamKind:"DDR5 6000",RamTemp:null),"14.2 / 32 GB  ·  44%");
   bool noTailDash=w.CpuChipTextForCheck=="Ryzen 7 9850X3D · 12%"
    &&!w.CpuChipTextForCheck.EndsWith("--")
    &&w.GpuChipTextForCheck=="RTX 5070 Ti · 5% · 36°C"
    &&w.RamChipTextForCheck=="DDR5 6000 · 44%"
    &&!w.RamChipTextForCheck.EndsWith("--");
   w.ApplyFrameForCheck(new Frame(11,false,Cpu:"AMD Ryzen 7 9850X3D",CpuLoad:15,CpuTemp:55,Gpu:"NVIDIA GeForce RTX 5070 Ti",GpuLoad:2,GpuTemp:null,RamKind:"DDR5 6000",RamTemp:null),"14.2 / 32 GB  ·  44%");
   bool tempConditionalOk=w.CpuChipTextForCheck=="Ryzen 7 9850X3D · 15% · 55°C"
    &&w.GpuChipTextForCheck=="RTX 5070 Ti · 2%"
    &&!w.GpuChipTextForCheck.EndsWith("--");
   check(noTailDash&&tempConditionalOk,"v171 hardware chips omit trailing dash when temp missing");

   // Intro 1.25s 4-stage lifecycle, skip without Draw(), settings toggle, and import dialog validation
   int drawsBeforeIntro=w.DrawCountForCheck;
   w.TriggerIntroForCheck();
   bool s1=IntroSplash.Stage4EndMs==2000&&w.IsIntroActiveForCheck&&w.IntroStageForCheck==IntroStage.Ignite;
   w.AdvanceIntroStageForCheck(IntroStage.Expand);
   bool s2=w.IntroStageForCheck==IntroStage.Expand;
   w.AdvanceIntroStageForCheck(IntroStage.Form);
   bool s3=w.IntroStageForCheck==IntroStage.Form;
   w.AdvanceIntroStageForCheck(IntroStage.InterfaceReady);
   bool s4=w.IntroStageForCheck==IntroStage.InterfaceReady;
   w.SkipIntroForCheck();
   bool skippedOk=!w.IsIntroActiveForCheck&&w.IntroStageForCheck==IntroStage.Completed&&w.DrawCountForCheck==drawsBeforeIntro;
   bool toggleOffOk=h.UpdatePreference("introAnimationEnabled","false",out _)&&h.Get("introAnimationEnabled")=="false";
   bool toggleOnOk=h.UpdatePreference("introAnimationEnabled","true",out _)&&h.Get("introAnimationEnabled")=="true";
   var impDlg=new IntroAssetImportDialog(h);
   bool impBlockedOk;
   try{
    impBlockedOk=impDlg.ValidateInputForCheck(@"F:\x.png").Status==IntroAssetStatus.PathBlocked
     &&impDlg.ValidateInputForCheck(@"G:\x.png").Status==IntroAssetStatus.PathBlocked
     &&impDlg.ValidateInputForCheck(@"\\srv\share\x.png").Status==IntroAssetStatus.PathBlocked
     &&impDlg.ValidateInputForCheck(@"D:\a.png:ads").Status==IntroAssetStatus.PathBlocked
     &&impDlg.ValidateInputForCheck("").Status==IntroAssetStatus.BuiltInDefault;
   }finally{impDlg.Close();}
   check(s1&&s2&&s3&&s4&&skippedOk&&toggleOffOk&&toggleOnOk&&impBlockedOk,"v171 intro 4stage lifecycle skip and settings toggle");

   // HotSearch network consent bounce-back on cancel & allow on approve
   var hHot=new Hub(true);
   hHot.Config=Settings.Load(hHot,["modHotSearch=false","hotSearchConsent=unset"]);
   var wHot=new Window09(hHot);
   try{
    bool cancelResult=wHot.ApplyHotSearchToggleWithConsent(true,()=>false);
    bool stayedOff=!cancelResult&&hHot.Get(ModuleVisibility.KeyHotSearchModule)=="false"&&hHot.Get("hotSearchConsent")=="unset";
    bool approveResult=wHot.ApplyHotSearchToggleWithConsent(true,()=>true);
    bool turnedOn=approveResult&&hHot.Get(ModuleVisibility.KeyHotSearchModule)=="true"&&hHot.Get("hotSearchConsent")=="allow";
    check(stayedOff&&turnedOn,"v171 hotsearch network consent cancel rollback and approve");
   }finally{wHot.Close();}

   // MailConfigDialog presets (Gmail / 163) non-blocking instantiation
   var dGmail=new MailConfigDialog(h,new MailConnector(h),"Gmail");
   var d163=new MailConfigDialog(h,new MailConnector(h),"163");
   try{
    check(dGmail.SelectedProviderForCheck=="Gmail"&&dGmail.HostTextForCheck=="imap.gmail.com"&&dGmail.PortForCheck==993
     &&d163.SelectedProviderForCheck=="163"&&d163.HostTextForCheck=="imap.163.com"&&d163.PortForCheck==993,"v171 mail config dialog gmail and 163 presets");
   }finally{dGmail.Close();d163.Close();}
  }finally{
   w.Close();
  }
 }
}
