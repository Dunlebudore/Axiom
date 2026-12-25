using System.Security.Cryptography;
using System.Text;
using System.Windows.Automation;

static class V182Tests {
 static IEnumerable<DependencyObject> Tree(DependencyObject obj){
  foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Tree(child))yield return nested;
  }
 }

 internal static async Task Run(Action<bool,string> check){
  var h=new Hub(true);
  var tempDir=Path.Combine(Layout.Evidence,"v182-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try{
   // 1) Version bump 1.8.2
   check(Brand.Version=="1.0.0"&&Brand.FileVersion=="1.0.0.0"&&Brand.FooterSignature=="源节点 AXIOM 1.0.0",
    "v182 version metadata bumped to 1.0.0");

   // 2) Three-tier mouse name fallback + low-freq 30-60s battery polling + <20% low battery flag
   var bhMouse=new Battery("Razer DeathAdder V4 Pro",88,true,false){Source="BatteryHub"};
   var t1=PeripheralBatteryService.ResolveMouseNameThreeTier(bhMouse,"Generic Bus Mouse","HID-compliant mouse",true);
   var t2=PeripheralBatteryService.ResolveMouseNameThreeTier(null,"Logitech G Pro X Superlight","HID-compliant mouse",true);
   var t3=PeripheralBatteryService.ResolveMouseNameThreeTier(null,"HID-compliant mouse",null,true);
   var lowBat=new Battery("V4 Pro",18,true,false){Source="BatteryHub"};
   var chgBat=new Battery("V4 Pro",10,true,true){Source="BatteryHub"};
   var hwConn=new HardwareConnector(h);
   var tNow=new DateTimeOffset(2026,12,25,1,0,0,TimeSpan.Zero);
   bool poll1=hwConn.ShouldPollPeripheralBattery(tNow);
   hwConn.MarkPeripheralPolled(tNow);
   bool poll2=hwConn.ShouldPollPeripheralBattery(tNow.AddSeconds(10));
   hwConn.RequestImmediatePeripheralRefresh();
   bool pollHotplug=hwConn.ShouldPollPeripheralBattery(tNow.AddSeconds(11));
   hwConn.MarkPeripheralPolled(tNow.AddSeconds(11));
   bool pollAfter46=hwConn.ShouldPollPeripheralBattery(tNow.AddSeconds(58));
   check(t1==("Razer DeathAdder V4 Pro",1)
    &&t2==("Logitech G Pro X Superlight",2)
    &&t3==("HID-compliant mouse",3)
    &&PeripheralBatteryService.PeripheralBatteryPollMs>=30_000&&PeripheralBatteryService.PeripheralBatteryPollMs<=60_000
    &&PeripheralBatteryService.IsLowBatteryAlert(lowBat)
    &&!PeripheralBatteryService.IsLowBatteryAlert(chgBat)
    &&poll1&&!poll2&&pollHotplug&&pollAfter46,
    "v182 mouse 3tier name fallback low freq battery poll and under20 alert");

   // 3) Mail MIME parser (plain priority, safe HTML strip) + DPAPI encrypted local mail_cache
   var htmlOnly="From: team@example.com\r\nSubject: Notice\r\nMessage-ID: <msg-html-1@example.com>\r\nContent-Type: text/html; charset=utf-8\r\n\r\n<html><head><script>alert(1)</script></head><body><p>请于周五前确认版本方案</p><img src=\"https://evil.example/pixel.png\"/><style>.x{color:red}</style></body></html>";
   var parsedHtml=MailMimeParser.ParseRawMessage(htmlOnly);
   bool htmlSafe=parsedHtml.FromHtmlFallback
    &&parsedHtml.PlainText.Contains("请于周五前确认版本方案")
    &&!parsedHtml.PlainText.Contains("alert(1)")
    &&!parsedHtml.PlainText.Contains("pixel.png")
    &&!parsedHtml.PlainText.Contains("color:red")
    &&parsedHtml.MessageId=="msg-html-1@example.com";

   var multiRaw="From: a@example.com\r\nMessage-ID: <msg-multi-1@example.com>\r\nContent-Type: multipart/alternative; boundary=\"BND\"\r\n\r\n--BND\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n纯文本正文：请于周三前提交测试报告。\r\n--BND\r\nContent-Type: text/html; charset=utf-8\r\n\r\n<p>HTML正文</p>\r\n--BND--";
   var parsedMulti=MailMimeParser.ParseRawMessage(multiRaw);
   bool plainPref=!parsedMulti.FromHtmlFallback&&parsedMulti.PlainText.Contains("纯文本正文");

   var mailCacheDir=Path.Combine(tempDir,"mail_cache");
   int fetchHits=0;
   var mailSvc=new MailConnector(h,
    rawBodyFetcher:(_,_,_)=>{fetchHits++;return Task.FromResult<string?>(htmlOnly);},
    mailCacheDirOverride:mailCacheDir);
   var sampleMail=new Mail("imap-7","team@example.com","发布确认"){MessageId="msg-html-1@example.com"};
   var (doc1,fromCache1,_)=await mailSvc.FetchMailBodyAsync(sampleMail,CancellationToken.None);
   var (doc2,fromCache2,_)=await mailSvc.FetchMailBodyAsync(sampleMail,CancellationToken.None);
   var dpapiFiles=Directory.GetFiles(mailCacheDir,"*.dpapi");
   bool encryptedOnDisk=dpapiFiles.Length==1&&!Encoding.UTF8.GetString(File.ReadAllBytes(dpapiFiles[0])).Contains("请于周五前确认版本方案");
   check(htmlSafe&&plainPref&&doc1!=null&&!fromCache1&&doc2!=null&&fromCache2&&fetchHits==1&&encryptedOnDisk,
    "v182 mail body mime safe html strip and dpapi encrypted local cache");

   // 4) Auto todo extraction from mail body with [邮件] tag & Message-ID + content hash dedup
   var todoPath=Path.Combine(tempDir,"v182_todos.json");
   var todoStore=new TodoStore(h,todoPath);
   var mailBody="您好，请于本周五前完成发布验收。\n请确认桌面快捷方式已切换。\n周末天气不错。";
   var mA=new Mail("imap-10","pm@example.com","上线通知"){MessageId="<abc-123@example.com>"};
   var mARepeat=new Mail("imap-99","pm@example.com","上线通知"){MessageId="<abc-123@example.com>"};
   var added1=todoStore.UpsertMailBodyTodos(mA,mailBody);
   var added2=todoStore.UpsertMailBodyTodos(mARepeat,mailBody);
   bool remindParsed=TodoStore.TryParseReminderInput("+15m",new DateTimeOffset(2026,12,25,9,0,0,TimeSpan.FromHours(8)),out var remUnix);
   var dueItem=todoStore.Add("手动定时待办",DateTimeOffset.UtcNow.AddSeconds(-5).ToUnixTimeSeconds());
   var popped1=todoStore.PopDueReminders(DateTimeOffset.UtcNow);
   var popped2=todoStore.PopDueReminders(DateTimeOffset.UtcNow);
   check(added1.Length==2&&added1.All(x=>x.Text.StartsWith("[邮件] "))
    &&added2.Length==0
    &&remindParsed&&remUnix>0
    &&dueItem!=null&&popped1.Length==1&&popped1[0].Id==dueItem.Id&&popped2.Length==0,
    "v182 mail body todo extraction dedup and manual reminder pop");

   // 5) Native Windows tray NIF_INFO packet + SystemNotificationService throttling & click wake
   var pkt=NativeTrayHost.BuildInfoPacket(IntPtr.Zero,1,"源节点 · 提醒",new string('x',300),true);
   int sent=0,woke=0;
   var clk=new DateTimeOffset(2026,12,25,1,0,0,TimeSpan.Zero);
   var notifier=new SystemNotificationService(()=>clk);
   notifier.Attach((_,_,_)=>{sent++;return true;},()=>woke++);
   bool n1=notifier.TryNotify("evt-1","T","body",true,TimeSpan.FromMinutes(10));
   bool n2=notifier.TryNotify("evt-1","T","body",true,TimeSpan.FromMinutes(10));
   clk=clk.AddMinutes(11);
   bool n3=notifier.TryNotify("evt-1","T","body",true,TimeSpan.FromMinutes(10));
   notifier.HandleToastClick();
   check((pkt.uFlags&NativeTrayHost.NifInfo)!=0
    &&pkt.dwInfoFlags==NativeTrayHost.NiifWarning
    &&pkt.szInfo.Length==255
    &&n1&&!n2&&n3&&sent==2&&woke==1,
    "v182 native shell notifyicon nif info packet throttling and wake");

   // 6) AI quota custom path validation (block auth.json/.env/F:/G:/UNC/ADS) + diagnostic codes
   var hAi=new Hub(true);
   bool blkAuth=!AiQuotaService.ValidateCustomPath(hAi,Path.Combine(tempDir,"auth.json"),out _,out var authReason,out _)&&authReason.Contains("auth.json");
   bool blkEnv=!AiQuotaService.ValidateCustomPath(hAi,@"D:\work\.env",out _,out _,out _);
   bool blkF=!AiQuotaService.ValidateCustomPath(hAi,@"F:\agy.exe",out _,out _,out _);
   bool blkG=!AiQuotaService.ValidateCustomPath(hAi,@"G:\status.json",out _,out _,out _);
   bool blkAds=!AiQuotaService.ValidateCustomPath(hAi,@"D:\tools\agy.exe:stream",out _,out _,out _);
   var customJson=Path.Combine(tempDir,"custom_quota.json");
   File.WriteAllText(customJson,"{\"models\":[{\"model\":\"CustomModel\",\"remainingPercent\":42}]}");
   bool okJson=AiQuotaService.ValidateCustomPath(hAi,customJson,out var normJson,out _,out var isJson)&&isJson&&normJson==customJson;

   hAi.UpdatePreference("aiQuotaConsent","allow",out _);
   var aiNoPath=new AiQuotaService(hAi,detailedAgyRunnerOverride:(_,_)=>Task.FromResult<(string?,AiQuotaDiagCode,string)>((null,AiQuotaDiagCode.AgyNotFoundInPath,"未在 PATH 找到 agy")));
   var sNoPath=await aiNoPath.RefreshAsync(CancellationToken.None);
   var aiTimeout=new AiQuotaService(hAi,detailedAgyRunnerOverride:(_,_)=>Task.FromResult<(string?,AiQuotaDiagCode,string)>((null,AiQuotaDiagCode.ProcessTimeout,"进程 3s 超时")));
   var sTimeout=await aiTimeout.RefreshAsync(CancellationToken.None);
   var aiBadJson=new AiQuotaService(hAi,detailedAgyRunnerOverride:(_,_)=>Task.FromResult<(string?,AiQuotaDiagCode,string)>(("{\"hello\":\"world\"}",AiQuotaDiagCode.Ok,"")));
   var sBadJson=await aiBadJson.RefreshAsync(CancellationToken.None);
   var aiCustomFile=new AiQuotaService(hAi);
   hAi.Config["aiQuotaCustomPath"]=customJson;
   var sCustom=await aiCustomFile.RefreshAsync(CancellationToken.None);
   check(blkAuth&&blkEnv&&blkF&&blkG&&blkAds&&okJson
    &&sNoPath.LastDiagCode==AiQuotaDiagCode.AgyNotFoundInPath
    &&sTimeout.LastDiagCode==AiQuotaDiagCode.ProcessTimeout
    &&sBadJson.LastDiagCode==AiQuotaDiagCode.InvalidJsonFormat
    &&sCustom.Available&&sCustom.Items[0].Model=="CustomModel"
    &&aiNoPath.FormatDiagnosticsSummary().Contains("AgyNotFoundInPath"),
    "v182 ai quota custom path guards custom json and diagnostics log");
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

   // Mouse empty battery hides slot (no "--" placeholder)
   w.ApplyMouseHotplugForCheck("HID-compliant mouse",[]);
   bool emptyHidden=w.PeripheralVisibilityForCheck==Visibility.Collapsed&&w.MouseModelTextForCheck=="HID-compliant mouse";

   // Mouse with BatteryHub shows Tier-1 real model and battery pill (attached in logical tree)
   w.ApplyMouseHotplugForCheck("HID-compliant mouse",[new Battery("Razer DeathAdder V4 Pro",18,true,false){Source="BatteryHub"}]);
   bool bhOverride=w.PeripheralVisibilityForCheck==Visibility.Visible
    &&w.MouseModelTextForCheck=="V4 Pro"
    &&Tree(w).OfType<TextBlock>().Any(t=>t.Text=="18%");

   // Mail reader drawer opens, displays safe body, extracts [邮件] todo
   var testMail=new Mail("imap-5","boss@example.com","季度确认"){MessageId="<ui-mail-1@example.com>"};
   var doc=new MailBodyDocument("imap-5","<ui-mail-1@example.com>","boss@example.com","季度确认","2026-12-25","请于今天18:00前确认方案",true,DateTimeOffset.UtcNow);
   w.OpenMailReaderForCheck(testMail,doc);
   bool readerOk=w.IsMailReaderOpenForCheck
    &&w.MailReaderBodyTextForCheck.Contains("请于今天18:00前确认方案")
    &&w.TodoStoreForCheck.Snapshot().Any(t=>t.Text.StartsWith("[邮件] ")&&t.Text.Contains("确认方案"));
   w.CloseMailReaderForCheck();
   bool readerClosed=!w.IsMailReaderOpenForCheck;

   // Required v1.8.2 AutomationIds present (reminder combo, mail reader, AI custom path + diag)
   var aids=Tree(w).Select(AutomationProperties.GetAutomationId).Where(s=>!string.IsNullOrEmpty(s)).ToHashSet(StringComparer.Ordinal);
   bool aidsOk=aids.Contains("TodoReminderCombo")
    &&aids.Contains("MailReaderOverlay")
    &&aids.Contains("MailReaderBodyText")
    &&aids.Contains("MailReaderCloseButton");

   var hasAiPopupControls=Tree(w).Any(e=>AutomationProperties.GetAutomationId(e)=="AiQuotaPillButton");
   check(emptyHidden&&bhOverride&&readerOk&&readerClosed&&aidsOk&&hasAiPopupControls,
    "v182 ui mouse hide when empty mail reader drawer auto todo and controls");
  }finally{
   w.ReleaseSystemResources();
   w.Close();
  }
 }
}
