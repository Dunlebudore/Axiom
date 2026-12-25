using System.Globalization;
using System.Text;
using System.Windows.Automation;

static class V180Tests {
 static IEnumerable<DependencyObject> Tree(DependencyObject obj){
  foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Tree(child))yield return nested;
  }
 }

 internal static async Task Run(Action<bool,string> check){
  var h=new Hub(true);
  var tempDir=Path.Combine(Layout.Evidence,"v180-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try{
   // 1) 3-mode display themes: Day / Night / EyeCare
   var palDay=ThemeTokens.ResolveForDisplayTheme(DisplayTheme.Day);
   var palNight=ThemeTokens.ResolveForDisplayTheme(DisplayTheme.Night);
   var palEye=ThemeTokens.ResolveForDisplayTheme(DisplayTheme.EyeCare);
   bool parseOk=ThemeTokens.ParseDisplayTheme("Night")==DisplayTheme.Night
    &&ThemeTokens.ParseDisplayTheme("护眼")==DisplayTheme.EyeCare
    &&ThemeTokens.ParseDisplayTheme("白天")==DisplayTheme.Day
    &&ThemeTokens.ParseDisplayTheme("",legacyEyeCare:true)==DisplayTheme.EyeCare;
   bool prefOk=h.UpdatePreference("displayTheme","Night",out _)
    &&ThemeTokens.ActiveDisplayTheme(h)==DisplayTheme.Night
    &&h.UpdatePreference("displayTheme","EyeCare",out _)
    &&ThemeTokens.ActiveDisplayTheme(h)==DisplayTheme.EyeCare
    &&!h.UpdatePreference("displayTheme","Neon",out _)
    &&h.UpdatePreference("displayTheme","Day",out _);
   check(!palDay.IsDark&&!palDay.EyeCare
    &&palNight.IsDark&&!palNight.EyeCare
    &&!palEye.IsDark&&palEye.EyeCare
    &&parseOk&&prefOk,"v180 three display themes day night eyecare persist and map");

   // 2) Global weather region auto-detect, offline filter, online geocode JSON parse & consent/timeout fallback
   var jpCity=WeatherService.DetectSystemDefaultCity(new RegionInfo("ja-JP"),TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time"));
   var gbCity=WeatherService.DetectSystemDefaultCity(new RegionInfo("en-GB"),TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"));
   var usCity=WeatherService.DetectSystemDefaultCity(new RegionInfo("en-US"),TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"));
   var cnCity=WeatherService.DetectSystemDefaultCity(new RegionInfo("zh-CN"),TimeZoneInfo.Utc);
   var byEn=WeatherService.FilterOfflineCities("tokyo");
   var byZh=WeatherService.FilterOfflineCities("伦敦");
   var geoJson="{\"results\":[{\"name\":\"京都\",\"country\":\"日本\",\"admin1\":\"京都府\",\"latitude\":35.0116,\"longitude\":135.7681},{\"name\":\"坏记录\",\"latitude\":999,\"longitude\":0}]}";
   var geoParsed=WeatherService.ParseGeocodingJson(geoJson);

   var hw=new Hub(true);
   int geoCalls=0;bool geoTimeout=false;
   var ws=new WeatherService(hw,Path.Combine(tempDir,"w180.json"),geocoderOverride:(_,ct)=>{
    geoCalls++;
    if(geoTimeout)throw new TimeoutException("timeout");
    return Task.FromResult(geoJson);
   });
   var blockedRes=await ws.SearchOnlineCitiesAsync("京都",CancellationToken.None);
   hw.UpdatePreference("weatherConsent","allow",out _);
   var okRes=await ws.SearchOnlineCitiesAsync("京都",CancellationToken.None);
   geoTimeout=true;
   var failRes=await ws.SearchOnlineCitiesAsync("京都",CancellationToken.None);
   check(jpCity.Name=="东京"&&gbCity.Name=="伦敦"&&usCity.Name=="纽约"&&cnCity.Name=="上海"
    &&byEn.Any(c=>c.Name=="东京")&&byZh.Any(c=>c.Name=="伦敦")
    &&WeatherService.Presets.Length>=40
    &&geoParsed.Length==1&&geoParsed[0].Name=="京都"
    &&geoCalls==2&&blockedRes.Results.Length==0&&blockedRes.Error.Contains("未授权")
    &&okRes.Results.Length==1&&okRes.Error==""
    &&failRes.Results.Length==0&&failRes.Error.Length>0,
    "v180 weather system region detect offline global filter and online geocode debounce fallback");

   // 3) AI quota agy JSON parse, codex parser, bottleneck thresholds & missing CLI hide
   const string agyJson="{\"models\":[{\"model\":\"Gemini Pro\",\"remainingPercent\":62,\"resetAt\":\"12:00\"},{\"model\":\"Claude Sonnet\",\"remainingPercent\":24,\"resetAt\":\"10:30\"},{\"model\":\"Flash\",\"usedPercent\":93}]}";
   var agyItems=AiQuotaService.ParseAgyUsageJson(agyJson);
   var codexItems=AiQuotaService.ParseCodexQuotaJson("{\"quotas\":[{\"name\":\"codex-5h\",\"remainingFraction\":0.45}]}");
   var hAi=new Hub(true);
   var aiSvc=new AiQuotaService(hAi,agyRunnerOverride:_=>Task.FromResult<string?>(agyJson));
   var snapOk=await aiSvc.RefreshAsync(CancellationToken.None);
   var aiMissing=new AiQuotaService(hAi,agyRunnerOverride:_=>Task.FromResult<string?>(null));
   var snapMiss=await aiMissing.RefreshAsync(CancellationToken.None);
   check(agyItems.Length==3
    &&Math.Abs(agyItems[0].RemainingPercent-7)<0.01
    &&codexItems.Length==1&&Math.Abs(codexItems[0].RemainingPercent-45)<0.01
    &&AiQuotaService.Classify(50)==AiQuotaSeverity.Normal
    &&AiQuotaService.Classify(25)==AiQuotaSeverity.Warning
    &&AiQuotaService.Classify(8)==AiQuotaSeverity.Critical
    &&snapOk.Available&&snapOk.BottleneckPercent is >6.9 and <7.1
    &&!snapMiss.Available&&snapMiss.BottleneckLabel=="--",
    "v180 ai quota agy json parse bottleneck thresholds and missing cli hide");

   // 4) GlobalHotkey conflict degrade & SleepInhibitor enable/auto-release
   var hkFail=new GlobalHotkeyManager(()=>{},registerFn:(_,_,_,_)=>false,unregisterFn:(_,_)=>true);
   bool regFail=!hkFail.TryRegisterRaw(new IntPtr(1234))&&hkFail.IsConflict&&!hkFail.IsRegistered&&hkFail.StatusText.Contains("静默降级");
   int unregCalls=0;
   var hkOk=new GlobalHotkeyManager(()=>{},registerFn:(_,_,_,_)=>true,unregisterFn:(_,_)=>{unregCalls++;return true;});
   bool regOk=hkOk.TryRegisterRaw(new IntPtr(1234))&&hkOk.IsRegistered&&!hkOk.IsConflict;
   hkOk.Unregister();

   var sleepFlags=new List<uint>();
   var sleep=new SleepInhibitor(f=>{sleepFlags.Add(f);return f;});
   bool sleepOn=sleep.Toggle()&&sleep.IsActive;
   sleep.Release();
   check(regFail&&regOk&&unregCalls==1
    &&sleepOn&&!sleep.IsActive
    &&sleepFlags.Count==2
    &&sleepFlags[0]==(SleepInhibitor.EsContinuous|SleepInhibitor.EsSystemRequired|SleepInhibitor.EsDisplayRequired)
    &&sleepFlags[1]==SleepInhibitor.EsContinuous,
    "v180 global hotkey register conflict degrade and prevent sleep auto release");

   // 5) QuickTools analysis, text clean, pure offline QR encoder & SnippetStore JSON persistence
   var analysis=QuickToolsHelper.AnalyzeText("Hello 世界\nLine 2");
   var noBreak=QuickToolsHelper.StripLineBreaks("第一行\r\n  第二行\n第三行");
   var noFmt=QuickToolsHelper.StripFormatting("**粗体** <b>标签</b> `code`");
   bool qrAscii=OfflineQrEncoder.TryEncode("https://example.com/axiom",out var qMat,out _)&&qMat!=null&&qMat.Size==qMat.Version*4+17;
   bool qrFinder=qMat!=null&&qMat.Modules[0,0]&&qMat.Modules[0,6]&&qMat.Modules[3,3]&&!qMat.Modules[1,1]
    &&qMat.Modules[0,qMat.Size-1]&&qMat.Modules[qMat.Size-1,0];
   bool qrUtf8=OfflineQrEncoder.TryEncode("源节点 AXIOM v1.8.0",out var qZh,out _)&&qZh!=null;
   bool qrOver=!OfflineQrEncoder.TryEncode(new string('A',300),out _,out var qrErr)&&qrErr.Contains("271");
   var qrBmp=qMat!=null?OfflineQrEncoder.RenderBitmap(qMat,4,2):null;

   var snipPath=Path.Combine(tempDir,"snippets.json");
   var snipStore=new SnippetStore(h,snipPath);
   var addedSnip=snipStore.Add("构建发布","dotnet publish -c Release --no-restore -warnaserror");
   var reloadedSnip=new SnippetStore(h,snipPath);
   bool snipOk=addedSnip!=null&&File.Exists(snipPath)
    &&reloadedSnip.Search("publish").Length==1
    &&reloadedSnip.Remove(addedSnip!.Id)
    &&new SnippetStore(h,snipPath).Search().Length==0;
   check(analysis.CjkChars==2&&analysis.LineCount==2&&analysis.Utf8Bytes>analysis.TotalChars
    &&noBreak=="第一行 第二行 第三行"
    &&!noFmt.Contains("**")&&!noFmt.Contains("<b>")&&!noFmt.Contains('`')
    &&qrAscii&&qrFinder&&qrUtf8&&qrOver
    &&qrBmp!=null&&qrBmp.IsFrozen&&qrBmp.PixelWidth>0
    &&snipOk,
    "v180 quick tools word count text clean offline qr matrix and snippet store");

   // 6) Unified 3-state refresh status across Mail / HotSearch / Weather / AiQuota
   var nowUtc=new DateTimeOffset(2026,12,25,0,30,0,TimeSpan.Zero);
   bool badgesOk=new RefreshStatusInfo(ServiceRefreshState.Refreshing,null).FormatBadge()=="刷新中…"
    &&new RefreshStatusInfo(ServiceRefreshState.Ready,nowUtc).FormatBadge().Contains("已更新")
    &&new RefreshStatusInfo(ServiceRefreshState.Degraded,nowUtc,"超时").FormatBadge().Contains("降级（超时）")
    &&new RefreshStatusInfo(ServiceRefreshState.Idle,null).FormatBadge()=="待刷新";
   var mailSt=new MailConnector(new Hub(true)).GetRefreshStatus();
   var hotSt=new HotSearchService(new Hub(true)).GetRefreshStatus(HotSearchService.CatHot);
   var weatherSt=new WeatherService(new Hub(true)).GetRefreshStatus();
   var aiSt=aiSvc.GetRefreshStatus();
   check(badgesOk
    &&mailSt.State==ServiceRefreshState.Idle
    &&hotSt.State==ServiceRefreshState.Idle
    &&weatherSt.State==ServiceRefreshState.Idle
    &&aiSt.State==ServiceRefreshState.Ready,
    "v180 unified 3state refresh status across mail hotsearch weather aiquota");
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

   // 3-mode theme switching
   bool tNight=w.SetDisplayThemeForCheck(DisplayTheme.Night)==DisplayTheme.Night;
   bool tEye=w.SetDisplayThemeForCheck(DisplayTheme.EyeCare)==DisplayTheme.EyeCare;
   bool tDay=w.SetDisplayThemeForCheck(DisplayTheme.Day)==DisplayTheme.Day;

   // AutomationIds & default hidden AI quota pill
   w.ToggleSettingsDropdownForCheck();
   w.UpdateLayout();
   var aids=Tree(w).Select(AutomationProperties.GetAutomationId).Where(s=>!string.IsNullOrEmpty(s)).ToHashSet(StringComparer.Ordinal);
   bool idsOk=aids.Contains("FooterThemeDayButton")
    &&aids.Contains("FooterThemeNightButton")
    &&aids.Contains("FooterEyeCareButton")
    &&aids.Contains("SettingsDropdownButton")
    &&aids.Contains("HardwareNetSpeedText")
    &&aids.Contains("FooterBrandText")
    &&aids.Contains("PreventSleepButton")
    &&aids.Contains("QuickToolboxButton")
    &&aids.Contains("SnippetBoardButton")
    &&aids.Contains("AiQuotaPillButton")
    &&aids.Contains("GlobalHotkeyToggleButton")
    &&aids.Contains("HotkeyStatusLabel");

   bool aiAlwaysVisible=w.AiQuotaVisibilityForCheck==Visibility.Visible;
   w.ApplyAiQuotaForCheck(new AiQuotaSnapshot(true,18,"AGY 18%",[new("AGY","Gemini",18,"12:00")],DateTimeOffset.UtcNow,"已更新"));
   bool aiShownAfter=w.AiQuotaVisibilityForCheck==Visibility.Visible;

   bool sleepOn=w.TogglePreventSleepForCheck()&&w.PreventSleepActiveForCheck;
   w.ReleaseSystemResources();
   bool sleepReleased=!w.PreventSleepActiveForCheck;

   // Responsive narrow wrap under 1190px
   bool wideNotNarrow=!w.IsNarrowFooterForCheck;
   w.Width=960;
   w.UpdateLayout();
   bool narrowWrapped=w.IsNarrowFooterForCheck;

   // On-demand drawer instantiation (zero crash)
   var tbWin=new QuickToolboxWindow(h);
   var snWin=new SnippetBoardWindow(h,new SnippetStore(h));
   var wrWin=new WeatherRegionPromptDialog(h,"上海","中国");
   var cpWin=new CityPickerDialog(h,new WeatherService(h));
   try{
    tbWin.Close();snWin.Close();wrWin.Close();cpWin.Close();
   }catch{}

   check(tNight&&tEye&&tDay&&idsOk&&aiAlwaysVisible&&aiShownAfter&&sleepOn&&sleepReleased&&wideNotNarrow&&narrowWrapped,
    "v180 ui three theme bar narrow wrap under 1190px and on demand drawers");
  }finally{
   w.ReleaseSystemResources();
   w.Close();
  }
 }
}
