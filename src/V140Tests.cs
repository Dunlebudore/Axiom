using System.Text;

static class V140Tests {
 internal static async Task Run(Action<bool,string> check){
  var dir=Path.Combine(Layout.Evidence,"v140-"+Guid.NewGuid().ToString("N"));
  Layout.Ensure(dir);
  var now=new DateTimeOffset(2026,12,24,15,0,0,TimeSpan.Zero);

  // 1) hardwareConsent validation & HardwareConnector gate
  var defCfg=Settings.Load(new Hub(true),["hardware=true"]);
  var badCfg=Settings.Load(new Hub(true),["hardware=true","hardwareConsent=maybe"]);
  check(defCfg["hardwareConsent"]=="unset"&&badCfg["hardwareConsent"]=="unset","v140 consent defaults and rejects invalid");

  int probes=0;
  var hUnset=new Hub(true);
  hUnset.Config=Settings.Load(hUnset,["hardware=true","hardwareConsent=unset"]);
  var hwUnset=new HardwareConnector(hUnset,probe:_=>{probes++;return Task.FromResult((new[]{"CPU 5%"},("4/32","C 100GB"),Array.Empty<Battery>()));},clock:()=>now);
  await hwUnset.RefreshAsync(default);
  check(!hwUnset.IsEnabled&&probes==0&&hwUnset.GetHealthStatus()=="待授权读取","v140 consent unset zero probe");

  var hDeny=new Hub(true);
  hDeny.Config=Settings.Load(hDeny,["hardware=true","hardwareConsent=deny"]);
  var hwDeny=new HardwareConnector(hDeny,probe:_=>{probes++;return Task.FromResult((new[]{"CPU 5%"},("4/32","C 100GB"),Array.Empty<Battery>()));},clock:()=>now);
  await hwDeny.RefreshAsync(default);
  check(!hwDeny.IsEnabled&&probes==0&&hwDeny.GetHealthStatus()=="已暂不读取","v140 consent deny zero probe");

  hUnset.SetHardwareConsent("allow");
  await hwUnset.RefreshAsync(default);
  check(hwUnset.IsEnabled&&probes==1&&hwUnset.GetHealthStatus()=="运行中"&&hwUnset.LastReason=="正常","v140 consent unset to allow probes");

  // 2) Diagnostics collection & sanitization
  var hDiag=new Hub(true);
  hDiag.Config=Settings.Load(hDiag,["hardware=true","hardwareConsent=deny","wechatBotImportDir="+dir]);
  var api=new Connect(hDiag);
  var entries=Diagnostics.Collect(hDiag,api);
  var rawSummary=Diagnostics.Sanitize(@"C:\Users\alice\secret\file.json token=abc123 secret=xyz");
  var fullSummary=Diagnostics.SummaryText(hDiag,api);
  check(
   entries.Length==4&&
   entries.Select(e=>e.Name).SequenceEqual(["Hardware","Wallpaper","WechatInbox","UpdateCheck"])&&
   !rawSummary.Contains("alice")&&!rawSummary.Contains("abc123")&&!rawSummary.Contains("xyz")&&
   fullSummary.Contains("硬件授权=deny"),
   "v140 diagnostics collects 4 connectors and sanitizes");

  // 3) FeedQuery keyword filter, 4-state status filter, markdown format & safe export
  FeedItem[] sample=[
   new("1","demands","整理交班摘要","wechat","held",100),
   new("2","demands","核对库存清单","desktop","pending",200),
   new("3","demands","归档本周记录","pwa","done",300),
   new("4","demands","更新提醒文案","wechat","open",400)
  ];
  check(FeedQuery.Filter(sample,"","all").Length==4,"v140 feed filter all");
  check(FeedQuery.Filter(sample,"","held") is [{Id:"1"}],"v140 feed filter held");
  check(FeedQuery.Filter(sample,"","pending") is [{Id:"2"}],"v140 feed filter pending");
  check(FeedQuery.Filter(sample,"","done") is [{Id:"3"}],"v140 feed filter done");
  check(FeedQuery.Filter(sample,"交班","all") is [{Id:"1"}],"v140 feed filter keyword");
  check(FeedQuery.FormatMarkdown(sample[0]).Contains("[待核对]")&&FeedQuery.FormatMarkdown(sample[0]).Contains("微信"),"v140 feed format markdown");

  var hExpOff=new Hub(true);hExpOff.Config=Settings.Load(hExpOff,["feedExportDir="]);
  bool offThrew=false;try{FeedQuery.ExportSnapshot(hExpOff,"demands",sample,"","all");}catch(InvalidOperationException){offThrew=true;}
  check(offThrew,"v140 feed export disabled when empty");

  var badF=Settings.Load(hExpOff,["feedExportDir=F:\\blocked"]);
  var badG=Settings.Load(hExpOff,["feedExportDir=G:\\blocked"]);
  var badZ=Settings.Load(hExpOff,["feedExportDir=Z:\\blocked"]);
  check(badF["feedExportDir"]==""&&badG["feedExportDir"]==""&&badZ["feedExportDir"]=="","v140 feed export rejects blocked drives");

  var expDir=Path.Combine(dir,"export");Layout.Ensure(expDir);
  var hExp=new Hub(true);hExp.Config=Settings.Load(hExp,["feedExportDir="+expDir]);
  var exportedPath=FeedQuery.ExportSnapshot(hExp,"demands",FeedQuery.Filter(sample,"交班","all"),"交班","all");
  var exportedText=File.ReadAllText(exportedPath,Encoding.UTF8);
  check(File.Exists(exportedPath)&&exportedText.Contains("整理交班摘要"),"v140 feed export writes snapshot");

  // 4) ShiftTemplates for all 6 shifts & handoff summary
  var allHaveTemplates=new[]{"白1","白2","夜","下","休1","休2"}.All(s=>ShiftTemplates.ForShift(s).Length>=2);
  var hShift=new Hub(true);hShift.Today=new(2026,12,24);
  hShift.Config=Settings.Load(hShift,["demoAnchor=2026-12-24","shiftTemplatesEnabled=true"]);
  var summary=ShiftTemplates.BuildHandoffSummary(hShift,"07时 10°");
  check(allHaveTemplates&&summary.Contains("交接与复盘摘要")&&summary.Contains("2026-12-24"),"v140 shift templates and summary");

  // 5) Layout.Migrate appends v1.4.0 keys on configVersion=1
  var migDir=Path.Combine(dir,"mig140");Layout.Ensure(migDir);
  var migPref=Path.Combine(migDir,"preferences.md");
  Atomic.Text(migPref,"configVersion=1\nsensorSeconds=10\ngpuSeconds=10\ntheme=护眼纸感\n");
  Layout.Migrate(migDir);
  var migLines=File.ReadAllLines(migPref,Encoding.UTF8);
  check(migLines.Contains("theme=护眼纸感")&&migLines.Contains("hardwareConsent=unset")&&migLines.Contains("feedExportDir=")&&migLines.Contains("shiftTemplatesEnabled=true"),"v140 migrate appends new keys");

  // 6) UpdatePreference validation (timeout, blocked dirs, consent cycling, toggles)
  var hPref=new Hub(true);
  hPref.Config=Settings.Load(hPref,["hardware=true","hardwareConsent=unset"]);
  check(
   hPref.UpdatePreference("hardwareTimeoutMs","8000",out _)&&hPref.Get("hardwareTimeoutMs")=="8000"&&
   !hPref.UpdatePreference("hardwareTimeoutMs","500",out _)&&
   !hPref.UpdatePreference("wechatBotImportDir","F:\\secret",out _)&&
   !hPref.UpdatePreference("feedExportDir","G:\\secret",out _)&&
   hPref.UpdatePreference("hardwareConsent","allow",out _)&&hPref.HardwareConsent=="allow"&&
   hPref.UpdatePreference("hardwareConsent","deny",out _)&&hPref.HardwareConsent=="deny"&&
   hPref.UpdatePreference("hardwareConsent","unset",out _)&&hPref.HardwareConsent=="unset"&&
   hPref.UpdatePreference("memoPillHideWhenDisabled","true",out _)&&hPref.Get("memoPillHideWhenDisabled")=="true",
   "v140 update preference validates and persists");
 }

 internal static void UiChecks(Action<bool,string> check){
  static List<DependencyObject> CollectTree(DependencyObject obj){
   var list=new List<DependencyObject>();
   foreach(var item in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
    list.Add(item);list.AddRange(CollectTree(item));
   }
   return list;
  }

  // ConsentDialog never blocks in test mode
  var hUnset=new Hub(true);hUnset.Config=Settings.Load(hUnset,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=unset"]);
  check(ConsentDialog.PromptIfNeeded(hUnset,null)=="unset","v140 consent dialog non-blocking in test");

  // deny state renders soft placeholder on hardware cards
  var hDeny=new Hub(true);hDeny.Config=Settings.Load(hDeny,["demoAnchor=2026-12-24","hardware=true","hardwareConsent=deny"]);
  var wDeny=new Window09(hDeny){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wDeny.UpdateLayout();
   var texts=CollectTree(wDeny).OfType<TextBlock>().Select(t=>t.Text).ToList();
   check(texts.Any(t=>t.Contains("--  ·  已暂不读取"))&&!texts.Any(t=>t.Contains("交流供电"))&&!texts.Any(t=>t.Contains("硬件  ·  10 s")),"v140 deny state renders placeholder");
  }finally{wDeny.Close();}

  // shift templates removed from v1.7.1-ux UI
  var hNoTpl=new Hub(true);hNoTpl.Config=Settings.Load(hNoTpl,["shiftTemplatesEnabled=false"]);
  var wNoTpl=new Window09(hNoTpl){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wNoTpl.UpdateLayout();
   var btns=CollectTree(wNoTpl).OfType<Button>().Select(b=>b.Content?.ToString()??"").ToList();
   check(btns.All(t=>!t.Contains("晨间交班要点核对"))&&btns.Contains("复制今日简报"),"v140 shift templates toggle hides chips");
  }finally{wNoTpl.Close();}

  // Visual config controls rendered inside right-top settings dropdown
  var hCfg=new Hub(true);hCfg.Config=Settings.Load(hCfg,["hardware=true"]);
  var wCfg=new Window09(hCfg){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wCfg.ToggleSettingsDropdownForCheck();
   wCfg.UpdateLayout();
   var btns=CollectTree(wCfg).OfType<Button>().Select(b=>b.Content?.ToString()??"").ToList();
   check(
    btns.Contains("允许读取")&&btns.Contains("暂不读取")&&btns.Contains("重置待授权")&&
    btns.Contains("白天")&&btns.Contains("黑夜")&&btns.Contains("护眼")&&
    btns.Contains("复制脱敏诊断摘要"),
    "v140 visual config controls rendered");
  }finally{wCfg.Close();}
 }
}
