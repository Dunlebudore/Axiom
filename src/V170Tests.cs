using System.Text.Json.Nodes;

static class V170Tests {
 internal static async Task Run(Action<bool,string> check){
  var h=new Hub(true);
  var versionPath=Path.Combine(Layout.App,"version.json");
  var node=JsonNode.Parse(File.ReadAllText(versionPath));
  var asm=typeof(Hub).Assembly.GetName().Version;
  check(node?["version"]?.GetValue<string>()=="1.0.0"
   &&node?["fileVersion"]?.GetValue<string>()=="1.0.0.0"
   &&Brand.Version=="1.0.0"
   &&Desktop101.LabSuffix==".Lab163"
   &&asm is {Major:1,Minor:0,Build:0},"v170 version metadata and lab163 mutex preserved");

  var palMono=ThemeTokens.ResolveForHub(h);
  var palSysLight=ThemeTokens.ResolvePalette(ThemeMode.FollowSystem,false,false);
  var palSysDark=ThemeTokens.ResolvePalette(ThemeMode.FollowSystem,true,false);
  var palEye=ThemeTokens.ResolvePalette(ThemeMode.MonoBlackWhite,false,true);
  var fallbackFromOld=ThemeTokens.ParseThemeMode("FollowWallpaperAccent");
  var bg=ThemeTokens.ResolveBackground(h);
  check(Enum.GetValues<ThemeMode>().Length==2
   &&ThemeTokens.ParseThemeMode(h.Get("themeMode","MonoBlackWhite"))==ThemeMode.MonoBlackWhite
   &&palMono.EffectiveMode==ThemeMode.MonoBlackWhite
   &&palSysLight.EffectiveMode==ThemeMode.FollowSystem
   &&palSysDark.IsDark
   &&palEye.EyeCare
   &&fallbackFromOld==ThemeMode.MonoBlackWhite
   &&bg is SolidColorBrush,"v170 theme modes mono system wallpaper desaturate and fallback");

  var hm=new Hub(true);
  hm.Config=Settings.Load(hm,[
   "themeMode=FollowWallpaperAccent",
   "modCommuteBar=maybe",
   "modDiagnosticsDetail=invalid",
   "modMail=bad"
  ]);
  var mvDef=ModuleVisibility.FromHub(hm);
  bool prefThemeOk=hm.UpdatePreference("themeMode","FollowSystem",out _)
   &&hm.Get("themeMode")=="FollowSystem"
   &&!hm.UpdatePreference("themeMode","FollowWallpaperAccent",out _)
   &&!hm.UpdatePreference("themeMode","Neon",out _);
  bool prefModOk=hm.UpdatePreference(ModuleVisibility.KeyExtendedLists,"true",out _)
   &&hm.Get(ModuleVisibility.KeyExtendedLists)=="true"
   &&!hm.UpdatePreference(ModuleVisibility.KeyCommuteBar,"yes",out _);
  check(mvDef.HardwareCards&&mvDef.AudioEndpoints&&mvDef.PeripheralBattery
   &&mvDef.MailModule&&mvDef.TodoModule&&mvDef.HotSearchModule&&mvDef.BriefModule
   &&!mvDef.DiagnosticsDetail&&!mvDef.ExtendedLists
   &&prefThemeOk&&prefModOk,"v170 module visibility defaults and preferences validation");

  using var fired=new ManualResetEventSlim(false);
  using var debouncer=new HidHotplugDebouncer(()=>fired.Set(),60);
  for(int i=0;i<5;i++)debouncer.Trigger();
  bool dispatched=fired.Wait(2000);
  var snapAudio=AudioEndpointWatcher.BuildSnapshot([
   new("r2","Secondary Render",AudioFlow.Render,false),
   new("r1","Primary Render",AudioFlow.Render,true),
   new("c2","Secondary Capture",AudioFlow.Capture,false),
   new("c1","Primary Capture",AudioFlow.Capture,true)
  ],"r1","c1");
  var tempDir=Path.Combine(Layout.Evidence,"v170-bh-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try{
   var missingRes=PeripheralBatteryService.InspectReadOnly(h,Path.Combine(tempDir,"BatteryHub.exe"),Path.Combine(tempDir,"missing.json"));
   var expiredPath=Path.Combine(tempDir,"expired.json");
   var expiredBody=new{version=1,source="snapshot",updated=DateTimeOffset.UtcNow.AddMinutes(-10),devices=new[]{new{name="M",kind="mouse",via="rx",connected=true,live=true,asleep=false,charging=false,state="current",percent=50,last_reading_at=DateTimeOffset.UtcNow.AddMinutes(-10)}}};
   File.WriteAllBytes(expiredPath,JsonSerializer.SerializeToUtf8Bytes(expiredBody));
   var expiredRes=PeripheralBatteryService.InspectReadOnly(h,Path.Combine(tempDir,"BatteryHub.exe"),expiredPath);
   var parsePath=Path.Combine(tempDir,"broken.json");
   File.WriteAllText(parsePath,"{broken");
   var parseRes=PeripheralBatteryService.InspectReadOnly(h,Path.Combine(tempDir,"BatteryHub.exe"),parsePath);
   var blockedRes=PeripheralBatteryService.InspectReadOnly(h,Path.Combine(tempDir,"BatteryHub.exe"),@"F:\WirelessBattery\status.json");
   var validPath=Path.Combine(tempDir,"valid.json");
   var now=DateTimeOffset.UtcNow;
   var validBody=new{version=1,source="snapshot",updated=now,devices=new[]{new{name="Mouse Pro",kind="mouse",via="rx",connected=true,live=true,asleep=false,charging=false,state="current",percent=80,last_reading_at=now.AddMinutes(-1)}}};
   File.WriteAllBytes(validPath,JsonSerializer.SerializeToUtf8Bytes(validBody));
   var exeMissingRes=PeripheralBatteryService.InspectReadOnly(h,Path.Combine(tempDir,"NoSuchBatteryHub.exe"),validPath,now);
   check(dispatched
    &&debouncer.RawEventCount==5
    &&debouncer.MergedCount==4
    &&debouncer.DispatchedCount==1
    &&HidHotplugWatcher.DescribeReason(new IntPtr(HidHotplugWatcher.DbtDeviceArrival)).Contains("0x8000")
    &&snapAudio.RenderEndpoints[0].Id=="r1"
    &&snapAudio.CaptureEndpoints[0].Id=="c1"
    &&missingRes.StatusCode==PeripheralBatteryService.BatteryHubStatusCode.StatusFileMissing
    &&expiredRes.StatusCode==PeripheralBatteryService.BatteryHubStatusCode.StatusExpired
    &&parseRes.StatusCode==PeripheralBatteryService.BatteryHubStatusCode.ParseFailed
    &&blockedRes.StatusCode==PeripheralBatteryService.BatteryHubStatusCode.PathBlocked
    &&exeMissingRes.StatusCode==PeripheralBatteryService.BatteryHubStatusCode.ExeNotFound
    &&exeMissingRes.Snapshot!=null,"v170 readonly diagnostics hid merge audio com and batteryhub status codes");
  }finally{
   try{if(Directory.Exists(tempDir))Directory.Delete(tempDir,true);}catch{}
  }
  await Task.CompletedTask;
 }

 internal static void UiChecks(Action<bool,string> check){
  var h=new Hub(true);
  h.Config=Settings.Load(h,[]);
  var w=new Window09(h){Width=1100,Height=520,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   for(int i=0;i<16;i++)w.AddTodoForCheck($"v170 待办 {i+1}");
   w.Show();
   w.UpdateLayout();
   w.LeftScrollForCheck!.ScrollToVerticalOffset(80);
   w.UpdateLayout();

   var leftSv=w.LeftScrollForCheck;
   var rightSv=w.RightScrollForCheck;

   bool initOk=w.IsDiagCollapsedForCheck
    &&w.HasDefaultAudioBadgeForCheck
    &&w.ExtendedListsVisibilityForCheck==Visibility.Collapsed
    &&!w.IsHardwareExpandedForCheck;

   bool aOff=!w.ToggleModuleForCheck(ModuleVisibility.KeyAudioEndpoints)&&w.AudioVisibilityForCheck==Visibility.Collapsed;
   bool pOff=!w.ToggleModuleForCheck(ModuleVisibility.KeyPeripheralBattery)&&w.PeripheralVisibilityForCheck==Visibility.Collapsed;
   bool eOn=w.ToggleModuleForCheck(ModuleVisibility.KeyExtendedLists)&&w.ExtendedListsVisibilityForCheck==Visibility.Visible;
   bool mOff=!w.ToggleModuleForCheck(ModuleVisibility.KeyMailModule)&&w.MailModuleVisibilityForCheck==Visibility.Collapsed;
   bool bOff=!w.ToggleModuleForCheck(ModuleVisibility.KeyBriefModule)&&w.BriefModuleVisibilityForCheck==Visibility.Collapsed;
   w.UpdateLayout();

   bool scrollPreserved=ReferenceEquals(w.LeftScrollForCheck,leftSv)
    &&ReferenceEquals(w.RightScrollForCheck,rightSv)
    &&w.LeftScrollForCheck!.VerticalOffset>0;

   check(initOk&&aOff&&pOff&&eOn&&mOff&&bOff&&scrollPreserved,"v170 ui theme module toggle audio pin and default collapsed diag preserve scroll");
  }finally{
   w.Close();
  }
 }
}
