using System.Windows.Media.Imaging;
static class Start{

 internal static bool Allowed(bool lab,string[] args)=>args is [] or ["--tray"] or ["--arm-163-once"] or ["--admin-sensors"] or ["--safe-start"] || lab&&args is ["--check"] or ["--wake-check"] or ["--prepare"] or ["--state-check"] or ["--probe"] or ["--admin-probe"] or ["--preview"];
 [STAThread] static int Main(string[] args){
  bool test=args is ["--check"] or ["--prepare"] or ["--state-check"] or ["--probe"] or ["--admin-probe"] or ["--preview"];
  bool safe=args is ["--safe-start"];
  if(Frame.Admin)return 7;
  Sampler.AdminRequested=args is ["--admin-sensors"];
  if(!Allowed(Layout.Lab,args))return 2;
  if(!AppContext.BaseDirectory.Equals(Layout.Root+@"\app\",StringComparison.OrdinalIgnoreCase))return 2;
  if(!test)return Desktop101.Run(args);
  using var mutex=new Mutex(true,"Local\\Hub110"+(test?"Test":"")+(Layout.Lab?Desktop101.LabSuffix:""),out var first);
  if(!first)return 3;
  try{
   Layout.Init();if(test){Warn.LogDirOverride=Path.Combine(Layout.Evidence,"test-logs");Layout.Ensure(Warn.LogDirOverride);}if(args is ["--probe"] or ["--admin-probe"])return Bench.Run(args[0]=="--admin-probe");if(args is ["--prepare"])return 0;if(args is ["--state-check"])return FoundationTests.StateCheck();var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
   var h=new Hub(test,safe);

   app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
   
   if(args is ["--preview"])return Window09.Preview(h);
   var results=new List<string>();
   void Check(bool pass,string name){if(!pass)throw new Exception(name);results.Add("PASS "+name);}
   Check(Allowed(false,["--safe-start"])&&!Allowed(false,["--check"])&&Allowed(false,[])&&Allowed(false,["--tray"])&&Allowed(false,["--arm-163-once"])&&!Allowed(false,["--wake-check"]),"live entry policy");
   var isolated=new Hub(true,true);foreach(var k in new[]{"syncEnabled","weather","memo","wallpaperEnabled"})isolated.Config[k]="true";
   Check(!isolated.On("weather")&&!isolated.On("memo")&&!isolated.On("syncEnabled")&&!isolated.On("wallpaperEnabled"),"safe switches");
   PeripheralBatteryService.HardwareChecks(h,Check);FoundationTests.Run(Check);PeripheralBatteryService.TestHub(Check);Window09.GlassTests(Check);Task.Run(()=>BackendTest.Run(Check)).GetAwaiter().GetResult();h.Config.Clear();
   h.Config["demoAnchor"]="2026-12-24";h.Config["hours.夜"]="17;08";
   h.Config["restMode"]="自由折腾";h.Config["whitelist"]="team@example.invalid";
   h.Config["countdown"]="2027-01-01|元旦;2027-05-01|劳动节";
   h.Today=new(2026,12,24);
   Check(Enumerable.Range(0,6).Select(i=>h.Shift(h.Today.AddDays(i))).SequenceEqual(h.Cycle)&&h.Shift(h.Today.AddDays(-1))=="休2","cycle");
   h.Swap(h.Today,"下");Check(h.Recovery&&h.Theme=="护眼纸感"&&h.Shift(h.Today.AddDays(1))=="白2","swap");
   h.Swap(h.Today,"休1");Check(h.Rest&&h.Mode=="自由折腾"&&h.Visible("#休1")&&!h.Visible("#白2"),"rest");
   h.Swap(h.Today,"自动");Check(h.Now=="白1","reset");
   var m=h.Important.Single();h.ConvertMail(m);h.ConvertMail(m);
   Check(!h.Important.Any()&&h.S.Jobs.Count(j=>j.Id==m.Id)==1,"local mail");
   h.S.Read.Clear();h.S.Jobs.RemoveAll(j=>j.Id==m.Id);
   h.Add("#折腾 静音键盘 249元 https://example.invalid");
   Check(h.S.Ideas.Single().Price=="249元"&&h.S.Ideas.Single().Link.StartsWith("https"),"idea");
   bool blocked=false;try{h.PathOK(@"Z:\bad");}catch(IOException){blocked=true;}Check(blocked,"drive allowlist");
   Task.Run(()=>ChannelTests.Run(Check)).GetAwaiter().GetResult();
   Task.Run(()=>CommuteTests.Run(Check)).GetAwaiter().GetResult();
   Task.Run(()=>V121Tests.Run(Check)).GetAwaiter().GetResult();
   V121Tests.AboutCardCheck(Check);
   Task.Run(()=>V130Tests.Run(Check)).GetAwaiter().GetResult();
   V130Tests.UiChecks(Check);
   Task.Run(()=>V140Tests.Run(Check)).GetAwaiter().GetResult();
   V140Tests.UiChecks(Check);
   Task.Run(()=>V150Tests.Run(Check)).GetAwaiter().GetResult();
   V150Tests.UiChecks(Check);
   Task.Run(()=>V160Tests.Run(Check)).GetAwaiter().GetResult();
   V160Tests.UiChecks(Check);
   Task.Run(()=>V161Tests.Run(Check)).GetAwaiter().GetResult();
   V161Tests.UiChecks(Check);
   Task.Run(()=>V163Tests.Run(Check)).GetAwaiter().GetResult();
   V163Tests.UiChecks(Check);
   Task.Run(()=>V170Tests.Run(Check)).GetAwaiter().GetResult();
   V170Tests.UiChecks(Check);
   Task.Run(()=>V171Tests.Run(Check)).GetAwaiter().GetResult();
   V171Tests.UiChecks(Check);
   Task.Run(()=>V180Tests.Run(Check)).GetAwaiter().GetResult();
   V180Tests.UiChecks(Check);
   Task.Run(()=>V181Tests.Run(Check)).GetAwaiter().GetResult();
   V181Tests.UiChecks(Check);
   Task.Run(()=>V182Tests.Run(Check)).GetAwaiter().GetResult();
   V182Tests.UiChecks(Check);
   Task.Run(()=>V183Tests.Run(Check)).GetAwaiter().GetResult();
   V183Tests.UiChecks(Check);
   Task.Run(()=>V184Tests.Run(Check)).GetAwaiter().GetResult();
   V184Tests.UiChecks(Check);
   h.Swap(h.Today,"夜");
   h.Config["weights"]="AI:3";var api=new Connect(h);Check(api.Weight("AI")==3,"weights");
   Check(FeedPool061.Parse(System.Text.Encoding.UTF8.GetBytes("<rss version=\"2.0\"><channel><title>demo</title><item><title>Game</title><link>https://example.invalid/demo</link><pubDate>Tue, 01 Dec 2020 10:00:00 GMT</pubDate></item></channel></rss>"),new("example.invalid","games","RSS"),DateTimeOffset.UtcNow).Single().Title=="Game","RSS");
   var wMain=new Window09(h){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
   wMain.Show();wMain.UpdateLayout();wMain.QuietTest();results.Add("PASS silent timeout");wMain.ValidateLayout();results.Add("PASS interactions single-window wide");
   wMain.Width=920;wMain.Height=660;wMain.UpdateLayout();wMain.ValidateLayout();results.Add("PASS interactions single-window narrow");
   wMain.Close();
   FoundationTests.ShutdownCheck(Check);
   File.WriteAllLines(Layout.Evidence+"/check.log",results);
   return 0;
  }catch(Exception e){if(test)File.WriteAllText(Layout.Evidence+"/check.log",e.GetType().Name);else MessageBox.Show("工作台未启动，请核对偏好及本地状态。");return 1;}
 }
}

















