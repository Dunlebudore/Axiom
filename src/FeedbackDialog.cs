using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Input;

internal enum FeedbackKind { Bug, Suggestion }

internal sealed record FeedbackUrlResult(
 bool Ok,
 string Url,
 bool OverflowedToClipboard,
 string FullPlainText,
 string Message);

internal static class FeedbackBuilder {
 // 公开反馈邮箱与默认仓库常量（可配置，源码严禁写死任何邮箱密码、授权码或私人 Webhook 密钥）
 internal const string PublicFeedbackEmail="hongz_5om3yduaar@aka.yeah.net";
 internal const string DefaultGitHubRepo="Dunlebudore/Axiom";
 internal const int MaxUrlLength=2000;
 static readonly Regex RepoPattern=new(@"^[A-Za-z0-9_.-]{1,64}/[A-Za-z0-9_.-]{1,100}$",RegexOptions.CultureInvariant);

 internal static string BuildSanitizedEnvSummary(Version? osVerOverride=null,string? appVersionOverride=null){
  var ver=osVerOverride??Environment.OSVersion.Version;
  var appVer=string.IsNullOrWhiteSpace(appVersionOverride)?Brand.Version:appVersionOverride.Trim();
  string osLabel=ver.Major==10
   ?(ver.Build>=22000?"Windows 11":"Windows 10")
   :$"Windows {ver.Major}.{ver.Minor}";
  // 严格脱敏：仅包含应用版本与 OS 版本号，绝不包含用户名、机器名、盘符路径、邮箱、序列号或任何凭据
  return $"Axiom v{appVer} | {osLabel} ({ver.Major}.{ver.Minor}.{ver.Build})";
 }

 internal static (bool Ok,string Title,string Body,string Error) ValidateAndNormalize(string? rawTitle,string? rawBody){
  var body=(rawBody??"").Replace("\r\n","\n").Trim();
  if(body.Length==0)return (false,"","","请填写问题描述后再提交");
  var title=(rawTitle??"").Replace("\r\n"," ").Replace('\n',' ').Trim();
  if(title.Length==0){
   var firstLine=body.Split('\n').Select(l=>l.Trim()).FirstOrDefault(l=>l.Length>0)??"";
   firstLine=Regex.Replace(firstLine,@"\s+"," ");
   title=firstLine.Length>60?firstLine[..60].TrimEnd()+"…":firstLine;
  }
  return (true,title,body,"");
 }

 internal static string FormatPlainText(FeedbackKind kind,string title,string body,bool includeEnv,Version? osVerOverride=null,string? appVersionOverride=null){
  var kindText=kind==FeedbackKind.Bug?"Bug 反馈":"功能建议";
  var sb=new System.Text.StringBuilder();
  sb.AppendLine($"类型：{kindText}");
  sb.AppendLine($"标题：{title}");
  sb.AppendLine("问题描述：");
  sb.Append(body);
  if(includeEnv){
   sb.AppendLine();
   sb.AppendLine("---");
   sb.Append("基础环境信息（已脱敏）：");
   sb.Append(BuildSanitizedEnvSummary(osVerOverride,appVersionOverride));
  }
  return sb.ToString();
 }

 internal static FeedbackUrlResult BuildGitHubIssueUrl(
  string? repo,
  FeedbackKind kind,
  string? rawTitle,
  string? rawBody,
  bool includeEnv,
  Version? osVerOverride=null,
  string? appVersionOverride=null){
  var (ok,title,body,err)=ValidateAndNormalize(rawTitle,rawBody);
  if(!ok)return new FeedbackUrlResult(false,"",false,"",err);
  var fullPlain=FormatPlainText(kind,title,body,includeEnv,osVerOverride,appVersionOverride);
  var cleanRepo=(repo??"").Trim();
  if(!RepoPattern.IsMatch(cleanRepo)){
   return new FeedbackUrlResult(
    false,
    "",
    false,
    fullPlain,
    "未配置 GitHub 仓库（请在「⋯ 设置 → 高级与导入设置」填写 Owner/Repo，或改用邮件反馈）");
  }
  var label=kind==FeedbackKind.Bug?"bug":"enhancement";
  var encodedTitle=Uri.EscapeDataString(title);
  var encodedBody=Uri.EscapeDataString(fullPlain);
  var url=$"https://github.com/{cleanRepo}/issues/new?title={encodedTitle}&body={encodedBody}&labels={label}";
  if(url.Length<=MaxUrlLength){
   return new FeedbackUrlResult(true,url,false,fullPlain,"正在打开 GitHub Issues 页面…");
  }
  const string placeholder="（内容较长，已自动复制到剪贴板，请直接粘贴）";
  var encodedPlaceholder=Uri.EscapeDataString(placeholder);
  var shortTitle=title;
  var shortUrl=$"https://github.com/{cleanRepo}/issues/new?title={Uri.EscapeDataString(shortTitle)}&body={encodedPlaceholder}&labels={label}";
  while(shortUrl.Length>MaxUrlLength&&shortTitle.Length>4){
   shortTitle=shortTitle[..^4];
   shortUrl=$"https://github.com/{cleanRepo}/issues/new?title={Uri.EscapeDataString(shortTitle+"…")}&body={encodedPlaceholder}&labels={label}";
  }
  if(shortUrl.Length>MaxUrlLength){
   shortUrl=$"https://github.com/{cleanRepo}/issues/new?labels={label}";
  }
  return new FeedbackUrlResult(
   true,
   shortUrl,
   true,
   fullPlain,
   "内容较长，已自动复制到剪贴板，请在页面直接粘贴");
 }

 internal static FeedbackUrlResult BuildMailtoUrl(
  FeedbackKind kind,
  string? rawTitle,
  string? rawBody,
  bool includeEnv,
  string? emailOverride=null,
  Version? osVerOverride=null,
  string? appVersionOverride=null){
  var (ok,title,body,err)=ValidateAndNormalize(rawTitle,rawBody);
  if(!ok)return new FeedbackUrlResult(false,"",false,"",err);
  var appVer=string.IsNullOrWhiteSpace(appVersionOverride)?Brand.Version:appVersionOverride.Trim();
  var email=string.IsNullOrWhiteSpace(emailOverride)?PublicFeedbackEmail:emailOverride.Trim();
  var fullPlain=FormatPlainText(kind,title,body,includeEnv,osVerOverride,appVersionOverride);
  var subject=$"[Axiom v{appVer} {(kind==FeedbackKind.Bug?"Bug":"建议")}] {title}";
  var url=$"mailto:{email}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(fullPlain)}";
  bool overflow=false;
  if(url.Length>MaxUrlLength){
   overflow=true;
   const string placeholder="（详细反馈内容已复制到剪贴板，请直接粘贴）";
   var shortSub=subject.Length>80?subject[..80]+"…":subject;
   url=$"mailto:{email}?subject={Uri.EscapeDataString(shortSub)}&body={Uri.EscapeDataString(placeholder)}";
  }
  return new FeedbackUrlResult(true,url,overflow,fullPlain,"已复制反馈内容，正在打开邮件客户端");
 }
}

internal sealed class FeedbackDialog:Window {
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 const int DwmwaUseImmersiveDarkMode=20;
 const int DwmwaCaptionColor=35;

 readonly Hub h;
 readonly Action<string> openUrl;
 readonly Action<string> copyClipboard;
 readonly RadioButton bugRadio,suggestionRadio;
 readonly TextBox titleBox,bodyBox;
 readonly CheckBox includeEnvCheck;
 readonly TextBlock statusLabel;

 internal string StatusTextForCheck=>statusLabel.Text;

 internal FeedbackDialog(
  Hub h,
  Action<string>? openUrlOverride=null,
  Action<string>? copyClipboardOverride=null){
  this.h=h;
  openUrl=openUrlOverride??(url=>{
   Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
  });
  copyClipboard=copyClipboardOverride??(text=>{
   if(!h.Test)Clipboard.SetText(text);
  });

  Title=$"{I18n.T(h,"fb.title")} · {I18n.T(h,"app.name")}";
  Icon=Brand.LoadWindowIcon();
  Width=520;
  SizeToContent=SizeToContent.Height;
  ResizeMode=ResizeMode.NoResize;
  WindowStartupLocation=h.Test?WindowStartupLocation.Manual:WindowStartupLocation.CenterOwner;
  if(h.Test){Left=-5000;ShowActivated=false;ShowInTaskbar=false;WindowStyle=WindowStyle.None;}
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  SourceInitialized+=(_,_)=>{
   if(h.Test||!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))return;
   try{
    var hwnd=new System.Windows.Interop.WindowInteropHelper(this).Handle;
    if(hwnd==IntPtr.Zero)return;
    var pal=ThemeTokens.ResolveForHub(h);
    int isDark=pal.IsDark?1:0;
    _=DwmSetWindowAttribute(hwnd,DwmwaUseImmersiveDarkMode,ref isDark,sizeof(int));
    var bg=pal.Swatches[0];
    int colorRef=bg.R|(bg.G<<8)|(bg.B<<16);
    _=DwmSetWindowAttribute(hwnd,DwmwaCaptionColor,ref colorRef,sizeof(int));
   }catch{}
  };

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var card=new Border{
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(18),
   Margin=new Thickness(12)
  };
  var stack=new StackPanel();
  card.Child=stack;

  stack.Children.Add(new TextBlock{
   Text=I18n.T(h,"fb.title"),
   Foreground=B(3),FontSize=17,FontWeight=FontWeights.Bold,
   Margin=new Thickness(0,0,0,4)
  });
  stack.Children.Add(new TextBlock{
   Text=I18n.T(h,"fb.subtitle"),
   Foreground=B(4),FontSize=12,TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,0,0,12)
  });

  // 1) 反馈类型
  var kindRow=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,10)};
  bugRadio=new RadioButton{
   Content=I18n.T(h,"fb.bug"),IsChecked=true,Foreground=B(3),FontSize=13,
   GroupName="FeedbackKindGroup",Margin=new Thickness(0,0,18,0),
   VerticalContentAlignment=VerticalAlignment.Center
  };
  AutomationProperties.SetAutomationId(bugRadio,"FeedbackKindBugRadio");
  suggestionRadio=new RadioButton{
   Content=I18n.T(h,"fb.suggestion"),IsChecked=false,Foreground=B(3),FontSize=13,
   GroupName="FeedbackKindGroup",VerticalContentAlignment=VerticalAlignment.Center
  };
  AutomationProperties.SetAutomationId(suggestionRadio,"FeedbackKindSuggestionRadio");
  kindRow.Children.Add(bugRadio);
  kindRow.Children.Add(suggestionRadio);
  stack.Children.Add(kindRow);

  // 2) 简短标题（选填）
  stack.Children.Add(new TextBlock{Text=I18n.T(h,"fb.titleLabel"),Foreground=B(4),FontSize=11,Margin=new Thickness(0,0,0,3)});
  titleBox=new TextBox{
   Background=B(1),Foreground=B(3),CaretBrush=B(5),
   BorderBrush=B(8),BorderThickness=new Thickness(1),
   Padding=new Thickness(8,6,8,6),FontSize=13,MaxLength=120,
   Margin=new Thickness(0,0,0,10)
  };
  AutomationProperties.SetAutomationId(titleBox,"FeedbackTitleBox");
  stack.Children.Add(titleBox);

  // 3) 问题描述（必填）
  stack.Children.Add(new TextBlock{Text=I18n.T(h,"fb.bodyLabel"),Foreground=B(4),FontSize=11,Margin=new Thickness(0,0,0,3)});
  bodyBox=new TextBox{
   Background=B(1),Foreground=B(3),CaretBrush=B(5),
   BorderBrush=B(8),BorderThickness=new Thickness(1),
   Padding=new Thickness(8,7,8,7),FontSize=13,Height=130,
   AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
   VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
   VerticalContentAlignment=VerticalAlignment.Top,
   Margin=new Thickness(0,0,0,10)
  };
  AutomationProperties.SetAutomationId(bodyBox,"FeedbackBodyBox");
  stack.Children.Add(bodyBox);

  // 4) 脱敏基础环境信息（默认勾选）
  includeEnvCheck=new CheckBox{
   Content=I18n.T(h,"fb.includeEnv"),IsChecked=true,Foreground=B(3),FontSize=12,
   VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,0,2)
  };
  AutomationProperties.SetAutomationId(includeEnvCheck,"FeedbackIncludeEnvCheck");
  stack.Children.Add(includeEnvCheck);

  var envPreview=new TextBlock{
   Text=$"将附带：{FeedbackBuilder.BuildSanitizedEnvSummary()}（不含用户名、路径、邮箱或凭据）",
   Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(20,0,0,12)
  };
  AutomationProperties.SetAutomationId(envPreview,"FeedbackEnvPreviewText");
  stack.Children.Add(envPreview);

  // 5) 双通道按钮
  var btnRow=new WrapPanel{Margin=new Thickness(0,2,0,6)};
  Button MakeBtn(string label,Action onClick,bool primary){
   var b=new Button{
    Content=label,FontSize=12,FontWeight=FontWeights.Medium,
    Foreground=B(primary?1:5),Background=B(primary?5:6),
    BorderThickness=new Thickness(0),Padding=new Thickness(12,7,12,7),
    Margin=new Thickness(0,0,8,4),Cursor=Cursors.Hand,FocusVisualStyle=null,
    Template=ThemeTokens.ButtonTemplate()
   };
   b.Click+=(_,_)=>onClick();
   btnRow.Children.Add(b);
   return b;
  }

  var ghBtn=MakeBtn(I18n.T(h,"fb.submitGh"),()=>SubmitGitHub(),true);
  AutomationProperties.SetAutomationId(ghBtn,"FeedbackSubmitGitHubBtn");
  var mailBtn=MakeBtn(I18n.T(h,"fb.submitMail"),()=>SubmitMail(),false);
  AutomationProperties.SetAutomationId(mailBtn,"FeedbackSubmitMailBtn");
  var closeBtn=MakeBtn(I18n.T(h,"fb.close"),()=>Close(),false);
  closeBtn.Margin=new Thickness(0,0,0,4);
  stack.Children.Add(btnRow);

  statusLabel=new TextBlock{
   Text="",Foreground=B(4),FontSize=12,TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,4,0,0),MinHeight=18
  };
  AutomationProperties.SetAutomationId(statusLabel,"FeedbackStatusText");
  stack.Children.Add(statusLabel);

  Content=card;
  PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
 }

 FeedbackKind SelectedKind=>suggestionRadio.IsChecked==true?FeedbackKind.Suggestion:FeedbackKind.Bug;

 void SubmitGitHub(){
  var repo=h.Get("updateRepo","");
  if(string.IsNullOrWhiteSpace(repo))repo=FeedbackBuilder.DefaultGitHubRepo;
  var res=FeedbackBuilder.BuildGitHubIssueUrl(
   repo,
   SelectedKind,
   titleBox.Text,
   bodyBox.Text,
   includeEnvCheck.IsChecked==true);
  if(!res.Ok){
   if(!string.IsNullOrEmpty(res.FullPlainText)){
    try{copyClipboard(res.FullPlainText);}catch{}
   }
   statusLabel.Text=res.Message;
   return;
  }
  if(res.OverflowedToClipboard){
   try{copyClipboard(res.FullPlainText);}catch{}
  }
  statusLabel.Text=res.Message;
  try{openUrl(res.Url);}catch{statusLabel.Text="未能打开默认浏览器，请确认系统浏览器配置";}
 }

 void SubmitMail(){
  var res=FeedbackBuilder.BuildMailtoUrl(
   SelectedKind,
   titleBox.Text,
   bodyBox.Text,
   includeEnvCheck.IsChecked==true);
  if(!res.Ok){
   statusLabel.Text=res.Message;
   return;
  }
  try{copyClipboard(res.FullPlainText);}catch{}
  statusLabel.Text=res.Message;
  try{openUrl(res.Url);}catch{statusLabel.Text="已复制反馈内容，未能自动打开邮件客户端，请手动粘贴发送";}
 }

 internal void SetInputForCheck(FeedbackKind kind,string title,string body,bool includeEnv){
  bugRadio.IsChecked=kind==FeedbackKind.Bug;
  suggestionRadio.IsChecked=kind==FeedbackKind.Suggestion;
  titleBox.Text=title;
  bodyBox.Text=body;
  includeEnvCheck.IsChecked=includeEnv;
 }
 internal void SubmitGitHubForCheck()=>SubmitGitHub();
 internal void SubmitMailForCheck()=>SubmitMail();
}
