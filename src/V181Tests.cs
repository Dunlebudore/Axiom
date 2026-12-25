using System.Globalization;
using System.Windows.Automation;

static class V181Tests {
 static IEnumerable<DependencyObject> Tree(DependencyObject obj){
  foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Tree(child))yield return nested;
  }
 }

 internal static async Task Run(Action<bool,string> check){
  var h=new Hub(true);
  var tempDir=Path.Combine(Layout.Evidence,"v181-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try{
   // 1) FirstRun unified 4-item ApplySelection (offline vs online)
   var hOff=new Hub(true);
   FirstRunSetupDialog.ApplySelection(hOff,"东京",35.6762,139.6503,false,false,false);
   bool offOk=hOff.Get("firstRunCompleted")=="true"
    &&hOff.Get("weatherCity")=="东京"
    &&hOff.Get("networkConsent")=="deny"
    &&hOff.Get("weatherConsent")=="deny"
    &&hOff.Get("hotSearchConsent")=="deny"
    &&hOff.Get("hardwareConsent")=="deny"
    &&hOff.Get("aiQuotaConsent")=="deny";
   var hOn=new Hub(true);
   FirstRunSetupDialog.ApplySelection(hOn,"上海",31.2304,121.4737,true,true,true);
   bool onOk=hOn.Get("firstRunCompleted")=="true"
    &&hOn.Get("networkConsent")=="allow"
    &&hOn.Get("weatherConsent")=="allow"
    &&hOn.Get("hotSearchConsent")=="allow"
    &&hOn.Get("hardwareConsent")=="allow"
    &&hOn.Get("aiQuotaConsent")=="allow";
   check(offOk&&onOk,"v181 first run unified 4item apply selection offline and online");

   // 2) AI quota 15s manual cooldown, consent gate & 4-min background poll interval
   var now=new DateTimeOffset(2026,12,25,1,0,0,TimeSpan.Zero);
   int calls=0;
   var hAi=new Hub(true);
   var ai=new AiQuotaService(hAi,
    agyRunnerOverride:_=>{calls++;return Task.FromResult<string?>("{\"models\":[{\"model\":\"Gemini\",\"remainingPercent\":55,\"window5h\":\"60%\",\"window7d\":\"55%\",\"reset_in_seconds\":3600}]}");},
    clock:()=>now);
   var (sDenied,_,_)=await ai.TryManualRefreshAsync(CancellationToken.None);
   hAi.UpdatePreference("aiQuotaConsent","allow",out _);
   var (sFirst,t1,_)=await ai.TryManualRefreshAsync(CancellationToken.None);
   now=now.AddSeconds(5);
   var (_,t2,rem2)=await ai.TryManualRefreshAsync(CancellationToken.None);
   int callsAfterT2=calls;
   now=now.AddSeconds(12);
   var (_,t3,_)=await ai.TryManualRefreshAsync(CancellationToken.None);
   bool pollOk=AiQuotaService.BackgroundPollMs>=180_000&&AiQuotaService.BackgroundPollMs<=300_000;
   check(AiQuotaService.ManualCooldownSeconds==15
    &&pollOk
    &&!sDenied.Available&&sDenied.ErrorReason.Contains("未授权")
    &&sFirst.Available&&!t1&&sFirst.Items[0].Window5h=="60%"&&sFirst.Items[0].Window7d=="55%"&&sFirst.Items[0].ResetCountdown.Length>0
    &&t2&&rem2 is >=9 and <=11&&callsAfterT2==1
    &&!t3&&calls==2,
    "v181 ai quota consent gate 15s cooldown 5h7d and 4min poll");

   // 3) 163 3-protocol presets & SMTP hint
   var pImap=MailPresets.ForProviderProtocol("163","IMAP");
   var pPop=MailPresets.ForProviderProtocol("163","POP3");
   var pSmtp=MailPresets.ForProviderProtocol("163","SMTP");
   check(pImap==("imap.163.com",993,true)
    &&pPop==("pop.163.com",995,true)
    &&pSmtp==("smtp.163.com",465,true),
    "v181 mail 163 three protocol presets imap pop3 smtp");

   // 4) HotSearch strict 10-item cap per category & parallel RefreshAllCategoriesAsync
   var cfgPath=Path.Combine(tempDir,"hot10.json");
   File.WriteAllText(cfgPath,"{\"timeoutMs\":4000,\"maxItems\":50,\"categories\":{\"hot\":[{\"name\":\"H\",\"type\":\"json\",\"url\":\"https://example.invalid/h\"}],\"game\":[{\"name\":\"G\",\"type\":\"json\",\"url\":\"https://example.invalid/g\"}],\"ai\":[{\"name\":\"A\",\"type\":\"json\",\"url\":\"https://example.invalid/a\"}]}}");
   var hs=new HotSearchService(h,cfgPath,Path.Combine(tempDir,"hot10_cache.json"),(cat,spec,_)=>
    Task.FromResult(Enumerable.Range(1,18).Select(i=>new HotTopic($"{cat}:{i}",$"{cat} 标题 {i}",spec.Name)).ToArray()));
   await hs.RefreshAllCategoriesAsync(CancellationToken.None);
   check(hs.MaxItems==10
    &&IntroSplash.Stage4EndMs==2000
    &&hs.GetTopics(HotSearchService.CatHot).Length==10
    &&hs.GetTopics(HotSearchService.CatGame).Length==10
    &&hs.GetTopics(HotSearchService.CatAi).Length==10,
    "v181 intro 2s and hotsearch strict 10 item cap parallel refresh");

   // 5) TodoStore mail keyword auto-generation & dedup
   var todoPath=Path.Combine(tempDir,"v181_todos.json");
   var store=new TodoStore(h,todoPath);
   int added=store.UpsertMailKeywordTodos([
    new("k1","a@example.com","请确认本周上线时间"),
    new("k2","b@example.com","周末美食推荐"),
    new("k3","c@example.com","核对服务器账单")
   ]);
   int addedDup=store.UpsertMailKeywordTodos([new("k1","a@example.com","请确认本周上线时间")]);
   check(added==2&&addedDup==0&&store.Counts()==(2,0,2),
    "v181 todo mail keyword auto generation and dedup");

   // 6) Toolbox: multi-timezone, unit conversion, C:/D: SHA-256, NativeOcr validation & NO_OCR_LANG fallback
   var clocks=QuickToolsHelper.GetWorldClocks(new DateTime(2026,12,25,0,0,0,DateTimeKind.Utc));
   bool tzOk=clocks.Length>=8&&clocks.Any(c=>c.City.Contains("北京")&&c.TimeText=="08:00:00");
   bool unitOk=QuickToolsHelper.TryConvertUnit("长度","km","m",1.5,out var meters)&&Math.Abs(meters-1500)<0.001
    &&QuickToolsHelper.TryConvertUnit("温度","°C","°F",0,out var f32)&&Math.Abs(f32-32)<0.001
    &&QuickToolsHelper.TryConvertUnit("数据","MB","KB",2,out var kb)&&Math.Abs(kb-2048)<0.001;
   var sampleFile=Path.Combine(tempDir,"sample.txt");
   File.WriteAllText(sampleFile,"axiom");
   var shaOk=QuickToolsHelper.ComputeFileSha256(sampleFile);
   var shaBlockF=QuickToolsHelper.ComputeFileSha256(@"F:\secret.txt");
   var ocrBlockG=!NativeOcr.ValidateImagePath(@"G:\img.png",out _,out _);
   var ocrBlockAds=!NativeOcr.ValidateImagePath(@"D:\img.png:ads",out _,out _);
   var ocrNoLang=NativeOcr.ParseWorkerOutput("NO_OCR_LANG",42);
   var ocrOk=NativeOcr.ParseWorkerOutput("OK:Hello 源节点",0);
   check(tzOk&&unitOk&&shaOk.Ok&&shaOk.Hash.Length==64&&!shaBlockF.Ok
    &&ocrBlockG&&ocrBlockAds&&!ocrNoLang.Success&&ocrNoLang.ErrorCode=="NO_OCR_LANG"&&ocrOk.Success&&ocrOk.Text=="Hello 源节点",
    "v181 toolbox world clocks units sha256 and native ocr fallback");

   // 7) GitHub Releases update check: notes, semantic compare, user message
   var hUpd=new Hub(true);
   hUpd.Config=Settings.Load(hUpd,["updateRepo=example/axiom"]);
   var updNew=new UpdateChecker(hUpd,_=>Task.FromResult("{\"tag_name\":\"v2.0.0\",\"html_url\":\"https://github.com/example/axiom/releases/tag/v2.0.0\",\"body\":\"新增功能 A\"}"),currentVersion:"1.8.1");
   await updNew.RefreshAsync(CancellationToken.None);
   var updSame=new UpdateChecker(hUpd,_=>Task.FromResult("{\"tag_name\":\"v1.8.1\",\"html_url\":\"https://github.com/example/axiom/releases/tag/v1.8.1\",\"body\":\"当前\"}"),currentVersion:"1.8.1");
   await updSame.RefreshAsync(CancellationToken.None);
   check(updNew.HasUpdate&&updNew.ReleaseNotes=="新增功能 A"&&updNew.ReleaseUrl!.StartsWith("https://github.com/")
    &&!updSame.HasUpdate&&updSame.GetUserDisplayMessage()=="当前已是最新版本",
    "v181 github releases update check notes and semantic compare");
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

   // Unified single-TextBlock date (exact equal font size & color) + always-visible AI quota button
   bool dateUnifiedOk=w.YearFontSizeForCheck==w.MonthFontSizeForCheck
    &&w.UnifiedDateTextForCheck.Contains("年")
    &&w.UnifiedDateTextForCheck.Contains("月")
    &&w.UnifiedDateTextForCheck.Contains("日")
    &&w.UnifiedDateTextForCheck.Contains("星期");
   bool aiAlwaysVisible=w.AiQuotaVisibilityForCheck==Visibility.Visible;

   // Todo native CheckBox moves item between open and done sections
   w.AddTodoForCheck("测试复选框待办");
   var created=w.TodoStoreForCheck.Snapshot().First(t=>t.Text=="测试复选框待办");
   var openPanel=Tree(w).OfType<StackPanel>().First(p=>AutomationProperties.GetAutomationId(p)=="TodoOpenListPanel");
   var donePanel=Tree(w).OfType<StackPanel>().First(p=>AutomationProperties.GetAutomationId(p)=="TodoDoneSection");
   var openCb=Tree(openPanel).OfType<CheckBox>().FirstOrDefault();
   bool hadOpenCb=openCb!=null;
   w.ToggleTodoForCheck(created.Id);
   var doneCb=Tree(donePanel).OfType<CheckBox>().FirstOrDefault();
   bool movedToDone=doneCb!=null&&doneCb.IsChecked==true;
   w.ToggleTodoForCheck(created.Id);
   bool restoredToOpen=w.TodoStoreForCheck.Snapshot(TodoFilter.Open).Any(t=>t.Id==created.Id);
   w.RemoveTodoForCheck(created.Id);

   // Settings contains CheckUpdate button
   w.ToggleSettingsDropdownForCheck();
   w.UpdateLayout();
   var hasUpdBtn=Tree(w).OfType<Button>().Any(b=>AutomationProperties.GetAutomationId(b)=="SettingsCheckUpdateButton");

   // MailConfigDialog 163 3-protocol auto-link & SMTP hint
   var dlg=new MailConfigDialog(h,new MailConnector(h),"163");
   bool protoOk;
   try{
    bool imapOk=dlg.HostTextForCheck=="imap.163.com"&&dlg.PortForCheck==993;
    dlg.SelectProtocolForCheck("POP3");
    bool popOk=dlg.HostTextForCheck=="pop.163.com"&&dlg.PortForCheck==995;
    dlg.SelectProtocolForCheck("SMTP");
    bool smtpOk=dlg.HostTextForCheck=="smtp.163.com"&&dlg.PortForCheck==465&&dlg.ProtocolHintTextForCheck.Contains("SMTP 仅用于发件");
    protoOk=imapOk&&popOk&&smtpOk;
   }finally{dlg.Close();}

   var firstRun=new FirstRunSetupDialog(h,new WeatherService(h));
   bool firstRunOk;
   try{
    var netCb=Tree(firstRun).OfType<CheckBox>().FirstOrDefault(c=>AutomationProperties.GetAutomationId(c)=="FirstRunNetworkCheck");
    firstRunOk=netCb!=null&&netCb.IsChecked==false;
   }finally{firstRun.Close();}

   check(dateUnifiedOk&&aiAlwaysVisible&&hadOpenCb&&movedToDone&&restoredToOpen&&hasUpdBtn&&protoOk&&firstRunOk,
    "v181 ui unified date ai button todo checkbox mail163 protocols and firstrun");
  }finally{
   w.ReleaseSystemResources();
   w.Close();
  }
 }
}
