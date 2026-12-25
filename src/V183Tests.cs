using System.Windows.Automation;

static class V183Tests {
 static IEnumerable<DependencyObject> Tree(DependencyObject obj){
  foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Tree(child))yield return nested;
  }
 }

 internal static Task Run(Action<bool,string> check){
  // 1) Version metadata bumped to 1.8.3
  check(Brand.Version=="1.0.0"
   &&Brand.FileVersion=="1.0.0.0"
   &&Brand.FooterSignature=="源节点 AXIOM 1.0.0",
   "v183 version metadata bumped to 1.0.0");

  // 2) Sanitized env info strictly excludes username, machine name, paths, emails, credentials
  var env11=FeedbackBuilder.BuildSanitizedEnvSummary(new Version(10,0,26100,1),"1.0.0");
  var env10=FeedbackBuilder.BuildSanitizedEnvSummary(new Version(10,0,19045,1),"1.0.0");
  var envReal=FeedbackBuilder.BuildSanitizedEnvSummary();
  var uName=Environment.UserName;
  var mName=Environment.MachineName;
  bool noLeak=!envReal.Contains(uName,StringComparison.OrdinalIgnoreCase)
   &&!envReal.Contains(mName,StringComparison.OrdinalIgnoreCase)
   &&!envReal.Contains(@"C:\",StringComparison.OrdinalIgnoreCase)
   &&!envReal.Contains(@"D:\",StringComparison.OrdinalIgnoreCase)
   &&!envReal.Contains(@":\")
   &&!envReal.Contains('@')
   &&!envReal.Contains("Users",StringComparison.OrdinalIgnoreCase);
  check(env11=="Axiom v1.0.0 | Windows 11 (10.0.26100)"
   &&env10=="Axiom v1.0.0 | Windows 10 (10.0.19045)"
   &&envReal.StartsWith($"Axiom v{Brand.Version} | ")
   &&noLeak,
   "v183 sanitized env summary excludes user machine paths and secrets");

  // 3) Empty validation, auto title extraction & plain text formatting
  var emptyVal=FeedbackBuilder.ValidateAndNormalize("标题","   \r\n  ");
  var autoTitle=FeedbackBuilder.ValidateAndNormalize("","  第一行描述问题发生时间\n第二行复现步骤");
  var plainWithEnv=FeedbackBuilder.FormatPlainText(FeedbackKind.Bug,autoTitle.Title,autoTitle.Body,true,new Version(10,0,26100,1),"1.0.0");
  var plainNoEnv=FeedbackBuilder.FormatPlainText(FeedbackKind.Suggestion,"建议标题","支持更多快捷键",false,new Version(10,0,26100,1),"1.0.0");
  check(!emptyVal.Ok&&emptyVal.Error.Contains("问题描述")
   &&autoTitle.Ok&&autoTitle.Title=="第一行描述问题发生时间"
   &&plainWithEnv.Contains("类型：Bug 反馈")&&plainWithEnv.Contains("Axiom v1.0.0")
   &&plainNoEnv.Contains("类型：功能建议")&&!plainNoEnv.Contains("基础环境信息"),
   "v183 feedback validation auto title and plain text formatting");

  // 4) GitHub Issues URL encoding, labels, unconfigured repo & >2000 char overflow guard
  var ghBug=FeedbackBuilder.BuildGitHubIssueUrl("owner/axiom",FeedbackKind.Bug,"闪退 & 卡顿","点击刷新后偶发闪退",true,new Version(10,0,26100,1),"1.0.0");
  var ghSug=FeedbackBuilder.BuildGitHubIssueUrl("owner/axiom",FeedbackKind.Suggestion,"新增快捷操作","希望支持更多主题",false,new Version(10,0,26100,1),"1.0.0");
  var ghNoRepo=FeedbackBuilder.BuildGitHubIssueUrl("",FeedbackKind.Bug,"t","b",true);
  var longBody=string.Join("\n",Enumerable.Range(1,120).Select(i=>$"第 {i} 行复现步骤详情用于触发 URL 长度超过 2000 字符保护机制"));
  var ghLong=FeedbackBuilder.BuildGitHubIssueUrl("owner/axiom",FeedbackKind.Bug,"超长反馈测试",longBody,true,new Version(10,0,26100,1),"1.0.0");
  check(ghBug.Ok&&!ghBug.OverflowedToClipboard&&ghBug.Url.StartsWith("https://github.com/owner/axiom/issues/new?title=")
   &&ghBug.Url.EndsWith("&labels=bug")&&ghBug.Url.Contains("%26")&&!ghBug.Url.Contains(" ")
   &&ghSug.Ok&&ghSug.Url.EndsWith("&labels=enhancement")
   &&!ghNoRepo.Ok&&ghNoRepo.Message.Contains("未配置 GitHub 仓库")
   &&ghLong.Ok&&ghLong.OverflowedToClipboard&&ghLong.Url.Length<=FeedbackBuilder.MaxUrlLength
   &&ghLong.Message.Contains("剪贴板")&&ghLong.FullPlainText.Contains("第 120 行"),
   "v183 github issue url encoding labels repo guard and 2000 overflow");

  // 5) Mailto fallback channel formatting & configurable public email
  var mailRes=FeedbackBuilder.BuildMailtoUrl(FeedbackKind.Bug,"邮件反馈标题","测试内容",true,osVerOverride:new Version(10,0,26100,1),appVersionOverride:"1.8.3");
  var mailLong=FeedbackBuilder.BuildMailtoUrl(FeedbackKind.Suggestion,"超长建议",longBody,true,osVerOverride:new Version(10,0,26100,1),appVersionOverride:"1.8.3");
  check(mailRes.Ok
   &&mailRes.Url.StartsWith($"mailto:{FeedbackBuilder.PublicFeedbackEmail}?subject=")
   &&mailRes.Url.Contains("&body=")
   &&mailRes.Message.Contains("已复制反馈内容")
   &&mailLong.Ok&&mailLong.OverflowedToClipboard&&mailLong.Url.Length<=FeedbackBuilder.MaxUrlLength,
   "v183 mailto fallback url formatting and public email constant");

  return Task.CompletedTask;
 }

 internal static void UiChecks(Action<bool,string> check){
  var h=new Hub(true);
  h.Config=Settings.Load(h,["updateRepo="]);
  var w=new Window09(h){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   w.ToggleSettingsDropdownForCheck();
   w.UpdateLayout();
   var fbBtn=Tree(w).OfType<Button>().FirstOrDefault(b=>AutomationProperties.GetAutomationId(b)=="SettingsFeedbackButton");
   var updBtn=Tree(w).OfType<Button>().FirstOrDefault(b=>AutomationProperties.GetAutomationId(b)=="SettingsCheckUpdateButton");
   bool entryOk=fbBtn!=null&&fbBtn.Content?.ToString()=="问题反馈与建议"&&fbBtn.IsEnabled&&updBtn!=null&&!updBtn.IsEnabled;

   // Exercise FeedbackDialog across empty validation, GitHub overflow & mailto fallback with injectable sinks
   var hRepo=new Hub(true);
   hRepo.Config=Settings.Load(hRepo,["updateRepo=example/axiom","displayTheme=EyeCare"]);
   var openedUrls=new List<string>();
   var copiedTexts=new List<string>();
   var dlg=new FeedbackDialog(hRepo,u=>openedUrls.Add(u),t=>copiedTexts.Add(t));
   bool dialogOk;
   try{
    var envCb=Tree(dlg).OfType<CheckBox>().FirstOrDefault(c=>AutomationProperties.GetAutomationId(c)=="FeedbackIncludeEnvCheck");
    bool defaultEnvChecked=envCb?.IsChecked==true;

    // Empty body rejected
    dlg.SetInputForCheck(FeedbackKind.Bug,"只有标题","   ",true);
    dlg.SubmitGitHubForCheck();
    bool emptyBlocked=dlg.StatusTextForCheck.Contains("问题描述")&&openedUrls.Count==0;

    // Long GitHub issue overflows to clipboard and opens short URL
    var longBody=string.Join("\n",Enumerable.Range(1,100).Select(i=>$"复现第 {i} 行，包含详细信息以验证剪贴板自动复制保护"));
    dlg.SetInputForCheck(FeedbackKind.Bug,"超长问题",longBody,true);
    dlg.SubmitGitHubForCheck();
    bool ghOverflowOk=copiedTexts.Count==1&&copiedTexts[0].Contains("复现第 100 行")
     &&openedUrls.Count==1&&openedUrls[0].Length<=FeedbackBuilder.MaxUrlLength
     &&dlg.StatusTextForCheck.Contains("剪贴板");

    // Mailto channel copies plain text and launches mailto:
    dlg.SetInputForCheck(FeedbackKind.Suggestion,"功能建议测试","希望增加导出按钮",true);
    dlg.SubmitMailForCheck();
    bool mailOk=copiedTexts.Count==2&&copiedTexts[1].Contains("功能建议")
     &&openedUrls.Count==2&&openedUrls[1].StartsWith("mailto:")
     &&dlg.StatusTextForCheck.Contains("已复制反馈内容");

    dialogOk=defaultEnvChecked&&emptyBlocked&&ghOverflowOk&&mailOk;
   }finally{dlg.Close();}

   check(entryOk&&dialogOk,"v183 ui settings feedback entry and dual channel dialog");
  }finally{
   w.ReleaseSystemResources();
   w.Close();
  }
 }
}
