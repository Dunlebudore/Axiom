using System.Text;

static class V130Tests {
 internal static async Task Run(Action<bool,string> check){
  var dir=Path.Combine(Layout.Evidence,"v130-"+Guid.NewGuid().ToString("N"));
  Layout.Ensure(dir);
  var now=new DateTimeOffset(2026,12,24,14,0,0,TimeSpan.Zero);

  // 1) HardwareConnector: disabled silent no-op & timeout range clamping
  var hHwOff=new Hub(true);
  hHwOff.Config=Settings.Load(hHwOff,["hardware=false","hardwareTimeoutMs=500"]);
  int hwOffCalls=0;
  var hwOff=new HardwareConnector(hHwOff,probe:_=>{hwOffCalls++;return Task.FromResult((new[]{"ok"},("1/2","C 10GB"),Array.Empty<Battery>()));},clock:()=>now);
  await hwOff.RefreshAsync(default);
  check(!hwOff.IsEnabled&&hwOffCalls==0&&hwOff.GetHealthStatus()=="未启用"&&hwOff.TimeoutMs==5000,"v130 hardware disabled and timeout floor clamped");

  var hHwHi=new Hub(true);
  hHwHi.Config=Settings.Load(hHwHi,["hardware=true","hardwareConsent=allow","hardwareTimeoutMs=99999"]);
  check(hHwHi.Num("hardwareTimeoutMs",0)==5000,"v130 hardware timeout ceiling clamped");

  // 2) HardwareConnector: 3x failure/timeout trips circuit breaker, recovers after cooldown
  var hHw=new Hub(true);
  hHw.Config=Settings.Load(hHw,["hardware=true","hardwareConsent=allow","hardwareTimeoutMs=1000"]);
  int hwCalls=0;bool hwFail=true;
  var hw=new HardwareConnector(hHw,probe:_=>{hwCalls++;if(hwFail)throw new TimeoutException();return Task.FromResult((new[]{"CPU 10%"},("8 / 32 GB","C 100 GB"),Array.Empty<Battery>()));},clock:()=>now);
  for(int i=0;i<3;i++){now=now.AddSeconds(15);await hw.RefreshAsync(default);}
  int trippedAt=hwCalls;
  now=now.AddMinutes(10);
  await hw.RefreshAsync(default);
  check(trippedAt==3&&hwCalls==3&&hw.Degraded&&hw.Readings is ["unavailable"]&&hw.GetHealthStatus()=="熔断降级中","v130 hardware circuit breaker open");
  hwFail=false;
  now=now.AddMinutes(25);
  await hw.RefreshAsync(default);
  check(hwCalls==4&&!hw.Degraded&&hw.Readings is ["CPU 10%"]&&hw.GetHealthStatus()=="运行中","v130 hardware circuit breaker recovers");

  // 3) Generalized peripherals: dedup generic mouse
  var dup=new StaticBatteryFixture([new("Wireless Mouse",70,true,false),new("Wireless Mouse",80,true,true){IsStale=true}]);
  var collected=PeripheralBatteryService.Collect(hHw,dup);
  check(collected is [{Name:"Wireless Mouse",Percent:70,IsStale:false}],"v130 generic peripheral dedup");

  // 4) memoPillHideWhenDisabled validation & ActiveFeedTab default
  var memoDefault=Settings.Load(hHw,[]);
  var memoTrue=Settings.Load(hHw,["memoPillHideWhenDisabled=true"]);
  var memoBad=Settings.Load(hHw,["memoPillHideWhenDisabled=invalid"]);
  check(memoDefault["memoPillHideWhenDisabled"]=="false"&&memoTrue["memoPillHideWhenDisabled"]=="true"&&memoBad["memoPillHideWhenDisabled"]=="false"&&hHw.S.ActiveFeedTab=="news","v130 memo pill config and feed tab default");

  // 5) WechatInboxConnector: empty dir silent no-op
  var hWxOff=new Hub(true);
  hWxOff.Config=Settings.Load(hWxOff,["wechatBotImportDir="]);
  var wxOff=new WechatInboxConnector(hWxOff,()=>now);
  await wxOff.RefreshAsync(default);
  check(!wxOff.IsEnabled&&wxOff.GetHealthStatus().Contains("静音禁用"),"v130 wechat empty dir disabled");

  // 6) WechatInboxConnector: .json + .jsonl import, dedup, oversize skip
  var wxDir=Path.Combine(dir,"wechat-inbox");
  Layout.Ensure(wxDir);
  File.WriteAllText(Path.Combine(wxDir,"batch.json"),"[{\"id\":\"item-1\",\"content\":\"整理交班摘要\",\"timestamp\":1766544000000,\"status\":\"open\"}]",Encoding.UTF8);
  File.WriteAllText(Path.Combine(wxDir,"stream.jsonl"),"{\"id\":\"item-2\",\"text\":\"核对库存清单\",\"timestamp\":1766544100000,\"done\":true}\n{invalid-json}\n{\"id\":\"item-1\",\"content\":\"整理交班摘要\",\"timestamp\":1766544000000}\n",Encoding.UTF8);
  File.WriteAllText(Path.Combine(wxDir,"huge.json"),"{\"content\":\""+new string('x',WechatInboxConnector.MaxFileBytes+128)+"\"}",Encoding.UTF8);

  var hWx=new Hub(true);
  hWx.Config=Settings.Load(hWx,["wechatBotImportDir="+wxDir]);
  var wx=new WechatInboxConnector(hWx,()=>now);
  await wx.RefreshAsync(default);
  var firstCount=hWx.Demands().Length;
  check(wx.IsEnabled&&firstCount==2&&wx.SkippedOversizeCount==1&&hWx.S.Sync.Pending.Count==0&&hWx.Demands().All(d=>d.source=="wechat"),"v130 wechat import and oversize skip");
  await wx.RefreshAsync(default);
  check(hWx.Demands().Length==2&&wx.LastImportedCount==0&&hWx.S.Sync.Pending.Count==0,"v130 wechat reimport deduplicates");

  // 7) WechatInboxConnector: blocked drives, invalid segment, and reparse-point rejection
  var badF=Settings.Load(hWx,["wechatBotImportDir=F:\\secret"]);
  var badG=Settings.Load(hWx,["wechatBotImportDir=G:\\secret"]);
  var badZ=Settings.Load(hWx,["wechatBotImportDir=Z:\\other"]);
  check(badF["wechatBotImportDir"]==""&&badG["wechatBotImportDir"]==""&&badZ["wechatBotImportDir"]=="","v130 wechat blocked drive rejected");

  var badSeg=Settings.Load(hWx,["wechatBotImportDir="+wxDir+"\\bad."]);
  check(badSeg["wechatBotImportDir"]=="","v130 wechat invalid segment rejected");

  bool reparseRejected=false;
  try{hWx.PathOK(wxDir,true,_=>FileAttributes.Directory|FileAttributes.ReparsePoint);}catch(IOException){reparseRejected=true;}
  check(reparseRejected,"v130 wechat reparse point rejected");

  // 8) Layout.Migrate appends v1.3.0 keys on configVersion=1
  var migDir=Path.Combine(dir,"migrate130");
  Layout.Ensure(migDir);
  var migPref=Path.Combine(migDir,"preferences.md");
  Atomic.Text(migPref,"configVersion=1\nsensorSeconds=10\ngpuSeconds=10\ntheme=暗黑赛博\n");
  Layout.Migrate(migDir);
  var migLines=File.ReadAllLines(migPref,Encoding.UTF8);
  check(migLines.Contains("theme=暗黑赛博")&&migLines.Contains("wechatBotImportDir=")&&migLines.Contains("memoPillHideWhenDisabled=false")&&migLines.Contains("hardwareTimeoutMs=5000"),"v130 migrate appends new keys");
 }

 sealed class StaticBatteryFixture(Battery[] rows):IBatteryProvider {
  public Battery[] Read(Hub h)=>rows;
 }

 internal static void UiChecks(Action<bool,string> check){
  static List<DependencyObject> CollectTree(DependencyObject obj){
   var list=new List<DependencyObject>();
   foreach(var item in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
    list.Add(item);
    list.AddRange(CollectTree(item));
   }
   return list;
  }

  // 1) Action bench 4 split modules rendered cleanly (邮件 / 日常待办 / 热搜 / 今日简报)
  var hShow=new Hub(true);
  hShow.Config=Settings.Load(hShow,["memo=false","memoPillHideWhenDisabled=false"]);
  var wShow=new Window09(hShow){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wShow.UpdateLayout();
   var texts=CollectTree(wShow).OfType<TextBlock>().Select(t=>t.Text).ToList();
   check(texts.Contains("邮件")&&texts.Contains("待办事项")&&texts.Contains("热搜")&&texts.Contains("今日简报"),"v130 memo pill placeholder shown");
  }finally{wShow.Close();}

  // 2) Settings dropdown toggles keep main modules clean
  var hHide=new Hub(true);
  hHide.Config=Settings.Load(hHide,["memo=false","memoPillHideWhenDisabled=true"]);
  var wHide=new Window09(hHide){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wHide.UpdateLayout();
   var texts=CollectTree(wHide).OfType<TextBlock>().Select(t=>t.Text).ToList();
   check(!texts.Contains("墨墨 · 未启用")&&!texts.Contains("统一信息流"),"v130 memo pill hidden when configured");
  }finally{wHide.Close();}

  // 3) HotSearch 3 sub-tabs switching (热搜资讯 / 游戏资讯 / AI 资讯) and empty "--" fallback
  var hFeed=new Hub(true);
  hFeed.Config=Settings.Load(hFeed,[]);
  var wFeed=new Window09(hFeed){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wFeed.UpdateLayout();
   var btns=CollectTree(wFeed).OfType<Button>().ToList();
   var hasAllTabs=btns.Any(b=>b.Content?.ToString()=="热搜资讯")&&btns.Any(b=>b.Content?.ToString()=="游戏资讯")&&btns.Any(b=>b.Content?.ToString()=="AI 资讯");
   btns.First(b=>b.Content?.ToString()=="游戏资讯").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   var tabGame=wFeed.ActiveHotCategoryForCheck;
   btns.First(b=>b.Content?.ToString()=="AI 资讯").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   var tabAi=wFeed.ActiveHotCategoryForCheck;
   var textsEmpty=CollectTree(wFeed).OfType<TextBlock>().Select(t=>t.Text).ToList();
   check(hasAllTabs&&tabGame==HotSearchService.CatGame&&tabAi==HotSearchService.CatAi&&textsEmpty.Any(t=>t.Contains("--")),"v130 unified feed tabs switch and persist");
  }finally{wFeed.Close();}
 }
}
