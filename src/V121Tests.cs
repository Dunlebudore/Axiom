using System.Text;

static class V121Tests {
 internal static async Task Run(Action<bool,string> check){
  var dir=Path.Combine(Layout.Evidence,"v121-"+Guid.NewGuid().ToString("N"));
  Layout.Ensure(dir);
  var fakeExe=Path.Combine(dir,"wallpaper64.exe");
  File.WriteAllBytes(fakeExe,[]);

  // 1) Wallpaper Engine: disabled silent no-op
  var hWallOff=new Hub(true);
  hWallOff.Today=new(2026,12,24);
  hWallOff.Config=Settings.Load(hWallOff,["demoAnchor=2026-12-24","wallpaperEnabled=false","wallpaperExe="+fakeExe,"wallpaperPauseInGame=true"]);
  var offCommands=new List<string>();
  var wallOff=new WallpaperConnector(hWallOff,()=>true,(_,args,_)=>{offCommands.Add(string.Join(" ",args));return Task.FromResult(true);});
  await wallOff.RefreshAsync(default);
  check(!wallOff.IsEnabled&&offCommands.Count==0&&wallOff.GetHealthStatus()=="未启用","v121 wallpaper disabled silent");

  // 2) Wallpaper Engine: enabled without running process degrades silently without tripping breaker
  var now=new DateTimeOffset(2026,12,24,12,0,0,TimeSpan.Zero);
  var hWallMissing=new Hub(true);
  hWallMissing.Today=new(2026,12,24);
  hWallMissing.Config=Settings.Load(hWallMissing,["demoAnchor=2026-12-24","wallpaperEnabled=true","wallpaperExe="+fakeExe,"wallpaperPauseInGame=true"]);
  var missingCommands=new List<string>();
  var wallMissing=new WallpaperConnector(hWallMissing,()=>false,(_,args,_)=>{missingCommands.Add(string.Join(" ",args));return Task.FromResult(true);},()=>now);
  await wallMissing.RefreshAsync(default);
  check(wallMissing.IsEnabled&&missingCommands.Count==0&&wallMissing.Failures==0&&wallMissing.GetHealthStatus().Contains("安静降级"),"v121 wallpaper not running silent degrade");

  // 3) Wallpaper Engine: WorkModeBus pause on 游戏, resume on 工作/自由折腾
  var hWall=new Hub(true);
  hWall.Today=new(2026,12,24);
  hWall.Config=Settings.Load(hWall,["demoAnchor=2026-12-24","wallpaperEnabled=true","wallpaperExe="+fakeExe,"wallpaperPauseInGame=true"]);
  var commands=new List<string>();
  var wallLive=new WallpaperConnector(hWall,()=>true,(_,args,_)=>{commands.Add(string.Join(" ",args));return Task.FromResult(true);},()=>now);
  hWall.SetMode("游戏");
  await Task.Delay(120);
  check(wallLive.IsPaused&&commands.SequenceEqual(["pause"])&&wallLive.GetHealthStatus().Contains("已暂停"),"v121 wallpaper bus pauses in game");
  hWall.SetMode("工作");
  await Task.Delay(120);
  check(!wallLive.IsPaused&&commands.SequenceEqual(["pause","play"]),"v121 wallpaper bus resumes in work");
  hWall.SetMode("游戏");
  await Task.Delay(120);
  hWall.SetMode("自由折腾");
  await Task.Delay(120);
  check(!wallLive.IsPaused&&commands.SequenceEqual(["pause","play","pause","play"]),"v121 wallpaper bus resumes in free mode");

  // 4) Wallpaper Engine: 3x failures trip circuit breaker, recover after cooldown
  int failCalls=0;bool shouldFail=true;
  var hBreaker=new Hub(true);hBreaker.Today=new(2026,12,24);
  hBreaker.Config=Settings.Load(hBreaker,["demoAnchor=2026-12-24","wallpaperEnabled=true","wallpaperExe="+fakeExe,"wallpaperPauseInGame=true"]);
  var wallBreaker=new WallpaperConnector(hBreaker,()=>true,(_,_,_)=>{failCalls++;if(shouldFail)throw new IOException();return Task.FromResult(true);},()=>now);
  for(int i=0;i<3;i++){now=now.AddSeconds(15);await wallBreaker.ApplyModeAsync("游戏",default);}
  int afterTrip=failCalls;
  now=now.AddMinutes(10);
  await wallBreaker.ApplyModeAsync("游戏",default);
  check(afterTrip==3&&failCalls==3&&wallBreaker.GetHealthStatus()=="熔断冷却中","v121 wallpaper circuit breaker open");
  shouldFail=false;
  now=now.AddMinutes(25);
  await wallBreaker.ApplyModeAsync("游戏",default);
  check(failCalls==4&&wallBreaker.IsPaused&&wallBreaker.Failures==0,"v121 wallpaper circuit breaker recovers");

  // 5) Multi-theme persistence on isolated preferences.md fixture
  var prefPath=Path.Combine(dir,"preferences.md");
  Atomic.Text(prefPath,"configVersion=1\ntheme=极简毛玻璃\nrestMode=自由折腾\n");
  Hub.PersistPreference(prefPath,"theme","护眼纸感");
  var hPaper=new Hub(true);
  hPaper.Config=Settings.Load(hPaper,File.ReadAllLines(prefPath,Encoding.UTF8));
  check(hPaper.Config["theme"]=="护眼纸感"&&hPaper.Theme=="护眼纸感","v121 theme paper persists and reloads");
  Hub.PersistPreference(prefPath,"theme","暗黑赛博");
  var hCyber=new Hub(true);
  hCyber.Config=Settings.Load(hCyber,File.ReadAllLines(prefPath,Encoding.UTF8));
  check(hCyber.Config["theme"]=="暗黑赛博"&&hCyber.Theme=="暗黑赛博","v121 theme cyber persists and reloads");
  var invalidTheme=Settings.Load(hCyber,["theme=未知主题"]);
  check(invalidTheme["theme"]=="极简毛玻璃","v121 invalid theme falls back");
  check(Window09.PaletteCount==3&&Window09.PaletteSwatches==9,"v121 theme palettes complete");

  // 6) Update check: empty repo disabled (0 calls), invalid repo rejected, newer/same/error mocked
  var hUpd=new Hub(true);
  hUpd.Config=Settings.Load(hUpd,["updateRepo="]);
  int updCalls=0;
  var updOff=new UpdateChecker(hUpd,_=>{updCalls++;return Task.FromResult("{}");},()=>now,"1.2.1");
  await updOff.RefreshAsync(default);
  check(!updOff.IsEnabled&&updCalls==0&&updOff.GetHealthStatus().Contains("静音禁用"),"v121 update disabled when repo empty");

  var badRepo=Settings.Load(hUpd,["updateRepo=https://evil.example/a/b"]);
  check(badRepo["updateRepo"]=="","v121 invalid updateRepo rejected");

  hUpd.Config=Settings.Load(hUpd,["updateRepo=example/axiom"]);
  var updNew=new UpdateChecker(hUpd,_=>Task.FromResult("{\"tag_name\":\"v1.3.0\",\"html_url\":\"https://github.com/example/axiom/releases/tag/v1.3.0\"}"),()=>now,"1.2.1");
  await updNew.RefreshAsync(default);
  check(updNew.HasUpdate&&updNew.LatestVersion=="1.3.0"&&updNew.GetHealthStatus()=="发现新版本 v1.3.0","v121 update detects newer release");

  var updSame=new UpdateChecker(hUpd,_=>Task.FromResult("{\"tag_name\":\"v1.2.1\",\"html_url\":\"https://github.com/example/axiom/releases/tag/v1.2.1\"}"),()=>now,"1.2.1");
  await updSame.RefreshAsync(default);
  check(!updSame.HasUpdate&&updSame.GetHealthStatus()=="已是最新 (v1.2.1)","v121 update recognizes current version");

  int errCalls=0;
  var updErr=new UpdateChecker(hUpd,_=>{errCalls++;throw new HttpRequestException("offline");},()=>now,"1.2.1");
  for(int i=0;i<3;i++){now=now.AddSeconds(15);await updErr.RefreshAsync(default);}
  int afterErr=errCalls;
  now=now.AddMinutes(5);
  await updErr.RefreshAsync(default);
  check(afterErr==3&&errCalls==3&&updErr.GetHealthStatus()=="熔断冷却中","v121 update offline breaker");

  // 7) Layout.Migrate appends missing v1.2.1 keys even on configVersion=1
  var migDir=Path.Combine(dir,"migrate");
  Layout.Ensure(migDir);
  var migPref=Path.Combine(migDir,"preferences.md");
  Atomic.Text(migPref,"configVersion=1\nsensorSeconds=10\ngpuSeconds=10\ntheme=护眼纸感\n");
  Layout.Migrate(migDir);
  var migLines=File.ReadAllLines(migPref,Encoding.UTF8);
  check(migLines.Contains("theme=护眼纸感")&&migLines.Contains("wallpaperPauseInGame=true")&&migLines.Contains("updateRepo="),"v121 migrate appends missing keys");
 }

 internal static void AboutCardCheck(Action<bool,string> check){
  var h=new Hub(true);
  h.Config=Settings.Load(h,["updateRepo="]);
  var w=new Window09(h){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   w.ToggleSettingsDropdownForCheck();
   w.UpdateLayout();
   IEnumerable<DependencyObject> Tree(DependencyObject obj){
    foreach(var item in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
     yield return item;foreach(var c in Tree(item))yield return c;
    }
   }
   var nodes=Tree(w).ToList();
   var texts=nodes.OfType<TextBlock>().Select(t=>t.Text).ToList();
   var btn=nodes.OfType<Button>().FirstOrDefault(b=>b.Content?.ToString()=="检查更新");
   check(w.IsSettingsDropdownOpenForCheck&&texts.Any(t=>t.Contains("版本  ·  v1.0.0"))&&texts.Any(t=>t.Contains("更新检查"))&&btn!=null&&!btn.IsEnabled,"v121 about card expanded");
  }finally{w.Close();}
 }
}
