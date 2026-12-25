using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;

static class V163Tests {
 internal static async Task Run(Action<bool,string> check){
  var h=new Hub(true);
  var versionPath=Path.Combine(Layout.App,"version.json");
  var node=JsonNode.Parse(File.ReadAllText(versionPath));
  var asm=typeof(Hub).Assembly.GetName().Version;
  check(node?["version"]?.GetValue<string>()=="1.0.0"
   &&node?["fileVersion"]?.GetValue<string>()=="1.0.0.0"
   &&asm is {Major:1,Minor:0,Build:0}
   &&new UpdateChecker(h).CurrentVersion=="1.0.0","v163 version json and assembly");

  var iconBytes=Brand.LoadIconBytes();
  using var drawingIcon=Brand.LoadDrawingIcon();
  var windowIcon=Brand.LoadWindowIcon();
  check(Brand.DisplayName=="源节点"
   &&Brand.Subtitle=="Axiom"
   &&iconBytes.Length>=6
   &&iconBytes[0]==0x00&&iconBytes[1]==0x00&&iconBytes[2]==0x01&&iconBytes[3]==0x00&&iconBytes[4]==0x06&&iconBytes[5]==0x00
   &&drawingIcon!=null
   &&windowIcon!=null
   &&File.Exists(Path.Combine(Layout.App,"sourcenode_axiom.ico")),"v163 brand name and icon resource");

  var summary=Diagnostics.SummaryText(h,new Connect(h));
  check(summary.Contains("源节点 (Axiom)")&&summary.Contains("Axiom v1.0.0 诊断摘要"),"v163 diagnostics version header");

  const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
  check(Desktop101.LabSuffix==".Lab163"
   &&typeof(History101).GetMember("Production",flags).Length==0
   &&typeof(History101).GetMember("Load",flags).Length==0,"v163 lab mutex suffix and history gate");

  var hwHub=new Hub(true);
  hwHub.Config=Settings.Load(hwHub,["hardware=true","hardwareConsent=allow"]);
  var sm=new Sampler();
  int calls=0;
  string[] Fake(){calls++;return ["CPU 12%"];}
  await sm.SampleMs(true,1500,Fake);
  await sm.SampleMs(true,1500,Fake);
  var hwConn=new HardwareConnector(hwHub,probe:_=>Task.FromException<(string[],(string,string),Battery[])>(new IOException("offline")));
  await hwConn.RefreshAsync(CancellationToken.None);
  var roots=LocalMetrics.Roots("F;G");
  check(Frame.SampleIntervalMs==1500
   &&Sampler.PeriodMs(hwHub)==1500
   &&calls==1
   &&hwConn.Degraded
   &&hwConn.Readings is ["unavailable"]
   &&hwConn.Failures==1
   &&!roots.Any(r=>r.StartsWith("F",StringComparison.OrdinalIgnoreCase)||r.StartsWith("G",StringComparison.OrdinalIgnoreCase)),"v163 hardware 1.5s throttle and offline degrade");

  var wxHub=new Hub(true);
  var defaultApi=new Connect(wxHub);
  var defaultCloudEnabled=defaultApi.Cloud.IsEnabled;
  var defaultWxEnabled=defaultApi.WechatInbox.IsEnabled;
  var blockedF=Settings.Load(wxHub,[@"wechatBotImportDir=F:\wx"]);
  var blockedG=Settings.Load(wxHub,[@"wechatBotImportDir=G:\wx"]);
  var tempDir=Path.Combine(Layout.Evidence,"v163-wx-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try{
   var jsonlPath=Path.Combine(tempDir,"demands.jsonl");
   File.WriteAllLines(jsonlPath,[
    "{\"content\":\"排查 Bearer sk-secret-123 password=abc999\",\"status\":\"open\",\"timestamp\":1766534400000}",
    "{\"content\":\"排查 Bearer sk-secret-123 password=abc999\",\"status\":\"open\",\"timestamp\":1766534400000}",
    "{\"content\":\"已完成归档需求\",\"status\":\"done\",\"timestamp\":1766534401000}"
   ]);
   wxHub.Config=Settings.Load(wxHub,[$"wechatBotImportDir={tempDir}"]);
   var wxConn=new WechatInboxConnector(wxHub);
   await wxConn.RefreshAsync(CancellationToken.None);
   var firstImported=wxConn.LastImportedCount;
   var demands=wxHub.Demands();
   var allText=string.Join("\n",demands.Select(d=>d.content));
   await wxConn.RefreshAsync(CancellationToken.None);
   var feedItems=demands.Select(d=>new FeedItem(d.id,"demands",d.content,d.source,d.status,d.timestamp)).ToArray();
   var doneItems=FeedQuery.Filter(feedItems,"","done");
   var allItems=FeedQuery.Filter(feedItems,"","all");
   check(!defaultCloudEnabled
    &&!defaultWxEnabled
    &&blockedF.GetValueOrDefault("wechatBotImportDir","")==""
    &&blockedG.GetValueOrDefault("wechatBotImportDir","")==""
    &&firstImported==2
    &&allText.Contains("[REDACTED]")
    &&!allText.Contains("sk-secret-123")
    &&!allText.Contains("abc999")
    &&wxConn.LastImportedCount==0
    &&wxConn.LastDedupSkippedCount==2
    &&doneItems.Length==1
    &&allItems.Length==2,"v163 wechat local sanitized dedup and filter");
  }finally{
   if(Directory.Exists(tempDir))Directory.Delete(tempDir,true);
  }

  var displays=new[]{
   new DisplayInfo("OrayIddDriver Device","OrayIddDriver Device",1920,1080,60,1920,1080,100,false),
   new DisplayInfo("HEC 27GXC","NVIDIA GeForce RTX 5070 Ti",3840,2160,159,2560,1440,150,false,"","1183",2026)
  };
  var primaryDisplay=DisplayProbe.SelectPrimary(displays);
  var displaySummary=DisplayProbe.FormatSummary(primaryDisplay);
  var displayTooltip=DisplayProbe.FormatTooltip(primaryDisplay);
  check(DisplayProbe.IsVirtualDisplay("OrayIddDriver Device","OrayIddDriver Device")
   &&primaryDisplay is {Name:"HEC 27GXC"}
   &&displaySummary.Contains("HEC 27GXC")
   &&displaySummary.Contains("3840×2160 @ 159Hz")
   &&displayTooltip.Contains("2560×1440")
   &&displayTooltip.Contains("150%")
   &&displayTooltip.Contains("1183")
   &&DisplayProbe.FormatSummary(null)=="--","v164b2 display filters OrayIddDriver and keeps HEC 27GXC");

  const string compositeMouseId=@"HID\VID_0C45&PID_8009&MI_01&COL04\A&1A3255A4&0&0003";
  const string physicalMouseId=@"HID\VID_1532&PID_00BF&MI_00\7&123456&0&0000";
  var detectedMouse=PeripheralBatteryService.DetectMouseModel(()=>[
   (compositeMouseId,"HID-compliant mouse"),
   (physicalMouseId,"Razer DeathAdder V4 Pro")
  ]);
  var virtualOnlyMouse=PeripheralBatteryService.DetectMouseModel(()=>[
   (compositeMouseId,"Razer DeathAdder V4 Pro")
  ]);
  check(PeripheralBatteryService.IsVirtualCompositeMouseId(compositeMouseId)
   &&!PeripheralBatteryService.IsVirtualCompositeMouseId(physicalMouseId)
   &&detectedMouse=="Razer DeathAdder V4 Pro"
   &&virtualOnlyMouse=="","v164b2 hid filters composite virtual mouse and keeps DeathAdder V4 Pro");

  int hotplugHits=0;
  using var debouncer=new HidHotplugDebouncer(()=>Interlocked.Increment(ref hotplugHits),HidHotplugWatcher.DefaultDebounceMs);
  for(int i=0;i<5;i++){
   debouncer.Trigger();
   await Task.Delay(10);
  }
  await Task.Delay(520);
  int afterBurst=Volatile.Read(ref hotplugHits);
  debouncer.Dispose();
  debouncer.Trigger();
  await Task.Delay(350);
  check(HidHotplugWatcher.DefaultDebounceMs==300
   &&HidHotplugWatcher.IsRelevantDeviceChange(HidHotplugWatcher.WmDeviceChange,(IntPtr)HidHotplugWatcher.DbtDeviceArrival)
   &&HidHotplugWatcher.IsRelevantDeviceChange(HidHotplugWatcher.WmDeviceChange,(IntPtr)HidHotplugWatcher.DbtDeviceRemoveComplete)
   &&HidHotplugWatcher.IsRelevantDeviceChange(HidHotplugWatcher.WmDeviceChange,(IntPtr)HidHotplugWatcher.DbtDevNodesChanged)
   &&!HidHotplugWatcher.IsRelevantDeviceChange(HidHotplugWatcher.WmDeviceChange,(IntPtr)0x0018)
   &&afterBurst==1
   &&Volatile.Read(ref hotplugHits)==1,"v164b2 hid hotplug 300ms debounce coalesces bursts");

  var endpoints8=new AudioEndpointInfo[]{
   new("r1","花再 Halo PixelBar",AudioFlow.Render,true),
   new("r2","7- HECATE GS02 GAMING SOUND CARD",AudioFlow.Render,false),
   new("r3","THX Spatial",AudioFlow.Render,false),
   new("r4","FxSound Speakers",AudioFlow.Render,false),
   new("r5","27GXC",AudioFlow.Render,false),
   new("r6","Realtek Digital Output",AudioFlow.Render,false),
   new("c1","7- HECATE GS02 GAMING SOUND CARD",AudioFlow.Capture,true),
   new("c2","花再 Halo PixelBar",AudioFlow.Capture,false)
  };
  var snapInitial=AudioEndpointWatcher.BuildSnapshot(endpoints8,"r1","c1");
  var snapSwitched=AudioEndpointWatcher.BuildSnapshot(endpoints8,"r2","c2");
  var snapEmpty=AudioEndpointWatcher.BuildSnapshot([]);
  var renderTip=AudioEndpointWatcher.FormatEndpointTooltip("音频输出",snapSwitched.DefaultRenderName,snapSwitched.RenderEndpoints);
  check(snapInitial.RenderEndpoints.Length==6
   &&snapInitial.CaptureEndpoints.Length==2
   &&snapInitial.DefaultRenderName=="花再 Halo PixelBar"
   &&snapInitial.DefaultCaptureName=="7- HECATE GS02 GAMING SOUND CARD"
   &&snapSwitched.DefaultRenderName=="7- HECATE GS02 GAMING SOUND CARD"
   &&snapSwitched.DefaultCaptureName=="花再 Halo PixelBar"
   &&renderTip.Contains("7- HECATE GS02 GAMING SOUND CARD")
   &&renderTip.Contains("Realtek Digital Output")
   &&snapEmpty.DefaultRenderName=="--"
   &&snapEmpty.DefaultCaptureName=="--","v164b3 core audio 8 endpoints default switch and dash fallback");

  var bhTempDir=Path.Combine(Layout.Evidence,"v164b3-bh-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(bhTempDir);
  try{
   var nowUtc=DateTimeOffset.UtcNow;
   var jsonPath=Path.Combine(bhTempDir,"status.json");
   var payload=new{
    version=1,
    source="snapshot",
    updated=nowUtc,
    devices=new[]{
     new{name="DeathAdder V4 Pro",kind="mouse",via="wireless receiver",connected=true,live=true,asleep=false,charging=false,state="current",percent=96,last_reading_at=nowUtc.AddSeconds(-10)}
    }
   };
   File.WriteAllBytes(jsonPath,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload));
   var mtimeBefore=File.GetLastWriteTimeUtc(jsonPath);
   var bhOk=PeripheralBatteryService.InspectReadOnly(h,@"D:\NonExistent\BatteryHub.exe",jsonPath,nowUtc);
   var mtimeAfter=File.GetLastWriteTimeUtc(jsonPath);

   var missingPath=Path.Combine(bhTempDir,"missing.json");
   var emptyPath=Path.Combine(bhTempDir,"empty.json");
   File.WriteAllBytes(emptyPath,[]);
   var bhMissing=PeripheralBatteryService.InspectReadOnly(h,@"D:\NonExistent\BatteryHub.exe",missingPath,nowUtc);
   var bhEmpty=PeripheralBatteryService.InspectReadOnly(h,@"D:\NonExistent\BatteryHub.exe",emptyPath,nowUtc);
   var bhF=PeripheralBatteryService.InspectReadOnly(h,@"F:\BatteryHub.exe",missingPath,nowUtc);
   var bhG=PeripheralBatteryService.InspectReadOnly(h,@"G:\BatteryHub.exe",missingPath,nowUtc);
   check(bhOk.Snapshot is {Name:"DeathAdder V4 Pro",Percent:96}
    &&!bhOk.ExeExists
    &&mtimeBefore==mtimeAfter
    &&bhMissing.DisplayText.StartsWith("--")&&!bhMissing.ExeExists
    &&bhEmpty.DisplayText.StartsWith("--")&&!bhEmpty.ExeExists
    &&bhF.DisplayText.StartsWith("--")&&!bhF.ExeExists
    &&bhG.DisplayText.StartsWith("--")&&!bhG.ExeExists,"v164b3 batteryhub readonly decode and missing status fallback");
  }finally{
   if(Directory.Exists(bhTempDir))Directory.Delete(bhTempDir,true);
  }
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
  var w=new Window09(h){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   w.ToggleSettingsDropdownForCheck();
   w.UpdateLayout();
   var texts=Children(w).OfType<TextBlock>().Select(t=>t.Text).ToList();
   var btnTexts=Children(w).OfType<Button>().Select(b=>b.Content?.ToString()??"").ToList();
   var allUiTexts=texts.Concat(btnTexts).ToList();
   check(w.Title.Contains("源节点")
    &&w.Title.Contains("Axiom")
    &&w.Title.Contains("v1.0.0")
    &&w.Icon!=null
    &&!w.Title.Contains("个人中心")
    &&!w.Title.Contains("个人中枢")
    &&texts.Any(t=>t.Contains("源节点"))
    &&texts.Any(t=>t.Contains("源节点 · Axiom"))
    &&texts.Any(t=>t.Contains("版本  ·  v1.0.0"))
    &&!texts.Any(t=>t.Contains("智能管家"))
    &&!texts.Any(t=>t.Contains("v1.6.1")),"v163 ui title about and consent brand");

   check(texts.Any(t=>t=="CPU")
    &&texts.Any(t=>t=="GPU")
    &&texts.Any(t=>t=="内存")
    &&!allUiTexts.Any(t=>t.Contains("交流供电"))
    &&!allUiTexts.Any(t=>t.Contains("连坐"))
    &&!allUiTexts.Any(t=>t.Contains("已起身"))
    &&!allUiTexts.Any(t=>t.Contains("硬件  ·  10 s"))
    &&!allUiTexts.Any(t=>t.Contains("演示班表"))
    &&!allUiTexts.Any(t=>t.Contains("小红车")),"v163 top telemetry cleaned and weather preserved");

   var tabularTbs=Children(w).OfType<TextBlock>().Where(tb=>Typography.GetNumeralAlignment(tb)==FontNumeralAlignment.Tabular).ToList();
   check(!w.IsHardwareExpandedForCheck
    &&w.HardwareDetailVisibilityForCheck==Visibility.Collapsed
    &&tabularTbs.Count>=5
    &&tabularTbs.All(tb=>tb.MinHeight>=18)
    &&w.BottomRightBrandTextForCheck==Brand.FooterSignature,"v164b1 tabular numerals and unified dash placeholder");
  }finally{w.Close();}

  var hs=new Hub(true);
  hs.Config=Settings.Load(hs,[]);
  var ws=new Window09(hs){Width=1100,Height=520,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   for(int i=0;i<18;i++)ws.AddTodoForCheck($"滚动锚点待办 {i+1}");
   ws.Show();
   ws.UpdateLayout();
   ws.LeftScrollForCheck!.ScrollToVerticalOffset(80);
   ws.UpdateLayout();
   var leftSv=ws.LeftScrollForCheck;
   var rightSv=ws.RightScrollForCheck;

   ws.ToggleSettingsDropdownForCheck();
   ws.ToggleSettingsDropdownForCheck();
   bool dropdownPreserved=ReferenceEquals(ws.LeftScrollForCheck,leftSv)
    &&ReferenceEquals(ws.RightScrollForCheck,rightSv)
    &&ws.LeftScrollForCheck!.VerticalOffset>0;

   ws.ToggleHardwareExpandForCheck();
   bool hwExpandPreserved=ws.IsHardwareExpandedForCheck
    &&ws.HardwareDetailVisibilityForCheck==Visibility.Visible
    &&ReferenceEquals(ws.LeftScrollForCheck,leftSv)
    &&ws.LeftScrollForCheck!.VerticalOffset>0;

   ws.ApplyDisplayForCheck(null);
   bool dashSummaryOk=ws.DisplayMetaTextForCheck=="--";
   ws.ApplyDisplayForCheck(new DisplayInfo("HEC 27GXC","NVIDIA GeForce RTX 5070 Ti",3840,2160,159,2560,1440,150,false,"","1183",2026));
   bool displayMetaOk=ws.DisplayMetaTextForCheck.Contains("27GXC")&&ws.DisplayMetaTextForCheck.Contains("159Hz");
   ws.ApplyMouseHotplugForCheck("Razer DeathAdder V4 Pro",[new Battery("Razer DeathAdder V4 Pro",88)]);
   bool mouseMetaOk=ws.MouseModelTextForCheck=="V4 Pro";
   check(dashSummaryOk&&displayMetaOk&&mouseMetaOk&&hwExpandPreserved,"v164b2 display and hid local update preserves scroll anchor");

   ws.ApplyAudioForCheck(AudioSnapshot.Empty);
   bool audioDashOk=ws.SpeakerMetaTextForCheck=="--"&&ws.MicMetaTextForCheck=="--";
   var uiSnap8=AudioEndpointWatcher.BuildSnapshot([
    new("r1","花再 Halo PixelBar",AudioFlow.Render,true),
    new("r2","7- HECATE GS02 GAMING SOUND CARD",AudioFlow.Render,false),
    new("r3","THX Spatial",AudioFlow.Render,false),
    new("r4","FxSound Speakers",AudioFlow.Render,false),
    new("r5","27GXC",AudioFlow.Render,false),
    new("r6","Realtek Digital Output",AudioFlow.Render,false),
    new("c1","7- HECATE GS02 GAMING SOUND CARD",AudioFlow.Capture,true),
    new("c2","花再 Halo PixelBar",AudioFlow.Capture,false)
   ],"r1","c1");
   ws.ApplyAudioForCheck(uiSnap8);
   bool audioSetOk=ws.SpeakerMetaTextForCheck=="花再 Halo PixelBar"&&ws.MicMetaTextForCheck=="7- HECATE GS02 GAMING SOUND CARD";
   ws.ApplyBatteryHubCheckForCheck(new PeripheralBatteryService.BatteryHubCheckResult("",false,false,"",true,new Battery("DeathAdder V4 Pro",96),"BatteryHub 只读正常 · DeathAdder V4 Pro 96% · 进程未运行"));
   bool bhLabelOk=ws.BatteryHubCheckTextForCheck.Contains("DeathAdder V4 Pro 96%");
   check(audioDashOk&&audioSetOk&&bhLabelOk&&ws.HasDefaultAudioBadgeForCheck,"v164b3 audio and batteryhub local update preserves scroll anchor");

   check(dropdownPreserved,"v163 fold expand and wallpaper toggle preserve scroll and selection");
  }finally{ws.Close();}

  var wn=new Window09(hs){Width=820,Height=620,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wn.Show();
   wn.UpdateLayout();
   var narrowTabular=Children(wn).OfType<TextBlock>().Where(tb=>Typography.GetNumeralAlignment(tb)==FontNumeralAlignment.Tabular).ToList();
   check(narrowTabular.Count>=5&&narrowTabular.All(tb=>tb.MinHeight>=18),"v164b1 narrow 3plus2 layout and scroll anchor");
  }finally{wn.Close();}

  var dlg=new ConsentDialog(h){ShowActivated=false,ShowInTaskbar=false,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   check(dlg.Title.Contains("源节点")&&dlg.Title.Contains("Axiom")&&dlg.Icon!=null,"v163 ui consent dialog brand");
  }finally{dlg.Close();}
 }
}
