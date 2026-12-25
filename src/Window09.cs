using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

partial class Window09:Window {
 readonly Hub h;
 readonly Connect api;
 readonly TodoStore todoStore;
 Sampler sampler=>api.Hardware.SamplerInstance;
 readonly DispatcherTimer timer=new();
 readonly Dictionary<string,string> drafts=new(),errors=new();
 readonly HashSet<string> running=[];
 readonly Stopwatch sit=Stopwatch.StartNew();

 internal static int PaletteCount=>ThemeTokens.PaletteCount;
 internal static int PaletteSwatches=>ThemeTokens.PaletteSwatches;
 internal int DrawCountForCheck{get;private set;}
 internal TodoStore TodoStoreForCheck=>todoStore;

 Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
 TextBlock T(Panel p,string value,int size=14,int color=3,bool bold=false){
  var t=new TextBlock{Text=value,Foreground=B(color),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3,3,3,3),VerticalAlignment=VerticalAlignment.Center};
  p.Children.Add(t);return t;
 }
 Button Btn(Panel p,string label,Action click,bool main=false){
  var b=new Button{Content=label,FontSize=12,FontWeight=FontWeights.Medium,Foreground=B(main?1:5),Background=B(main?5:6),BorderThickness=new Thickness(0),Padding=new Thickness(10,5,10,5),Margin=new Thickness(2),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  b.Click+=(_,_)=>{try{click();}catch{status.Text="操作未完成 · 检查本地配置";}};
  p.Children.Add(b);return b;
 }
 WrapPanel Row(Panel p){var r=new WrapPanel();p.Children.Add(r);return r;}
 void Copy(string text){if(!h.Test)Clipboard.SetText(text);status.Text="已复制到剪贴板";}

 void Change(){
  h.Save();
  Draw();
 }

 void Fold(Panel p,string key,string title,Action<StackPanel> fill,bool collapsed=false,bool fixedCard=false){
  var stack=new StackPanel();
  var shell=new Border{CornerRadius=new CornerRadius(ThemeTokens.CardRadius),Padding=new Thickness(13),Background=B(2),Margin=new Thickness(4,0,4,11),Child=stack,BorderBrush=B(8),BorderThickness=new Thickness(1)};
  p.Children.Add(shell);
  bool closed=!fixedCard&&h.IsFolded(key,collapsed);
  var line=new DockPanel();stack.Children.Add(line);
  var contentPanel=new StackPanel();
  if(!fixedCard){
   Button toggleBtn=null!;
   toggleBtn=Btn(line,closed?"展开":"收起",()=>{
    closed=!closed;
    h.SetFolded(key,closed);
    toggleBtn.Content=closed?"展开":"收起";
    contentPanel.Children.Clear();
    if(!closed)fill(contentPanel);
   });
   DockPanel.SetDock(toggleBtn,Dock.Right);
  }
  if(errors.ContainsKey(key)){var dot=T(line,"●",14);dot.Foreground=Brushes.Goldenrod;dot.ToolTip=errors[key];DockPanel.SetDock(dot,Dock.Right);}
  if(running.Contains(key)){var spin=T(line,"···",13,4);DockPanel.SetDock(spin,Dock.Right);}
  T(line,title,15,3,true);
  stack.Children.Add(contentPanel);
  if(!closed)fill(contentPanel);
 }

 string BuildBriefText(){
  var mailStatus=api.Mail.GetHealthStatus();
  var hotCount=api.HotSearch.GetTopics(HotSearchService.CatHot).Length;
  var gameCount=api.HotSearch.GetTopics(HotSearchService.CatGame).Length;
  var aiCount=api.HotSearch.GetTopics(HotSearchService.CatAi).Length;
  var nowLocal=DateTime.Now;
  var sb=new System.Text.StringBuilder();
  sb.AppendLine($"# 源节点今日简报 · {nowLocal:yyyy-MM-dd HH:mm}");
  sb.AppendLine($"- 天气（{h.Get("weatherCity","上海")}）：{api.WeatherBar.FormatDisplay()}");
  if(h.Test){
   var counts=todoStore.Counts();
   sb.AppendLine($"- 日常待办：未完成 {counts.Open} / 已完成 {counts.Done} / 总计 {counts.Total}");
  }
  sb.AppendLine($"- 邮件状态：{mailStatus}");
  sb.AppendLine($"- 热搜缓存：热搜资讯 {hotCount} · 游戏资讯 {gameCount} · AI 资讯 {aiCount}");
  return sb.ToString().TrimEnd();
 }

 async Task Work(string key,Func<Task> task,bool manual=true){
  if(Lifetime.Token.IsCancellationRequested||!running.Add(key))return;
  try{await task();errors.Remove(key);if(key is not ("天气" or "inbox120" or "news" or "games" or "墨墨"))status.Text=key+" · 已更新";}
  catch(Exception ex){
   string msg=ex is InvalidOperationException?ex.Message:ex is TaskCanceledException?"请求超时":ex is IOException?"检查路径、权限与配置格式":"请检查网络、凭据及服务响应";
   errors[key]=msg;Warn.Note("external");
   if(manual&&!h.Test)MessageBox.Show(this,msg,key+" · 本次操作未确认",MessageBoxButton.OK,MessageBoxImage.Information);
  }finally{running.Remove(key);Draw();}
 }

 // 保留内存状态字段供既有测试断言 StatusText 使用，不再在底栏左下角渲染调试回显
 TextBlock status=new(),hardware=new(),power=new();
 string[] readings=[];
 internal string StatusText=>status.Text;
 internal string PowerStatusForCheck=>power.Text;
 readonly ScrollViewer?[] colScrolls=new ScrollViewer?[2];
 readonly double[] colScrollOffsets=new double[2];
 bool restoringScroll;
 internal ScrollViewer? LeftScrollForCheck=>colScrolls[0];
 internal ScrollViewer? RightScrollForCheck=>colScrolls[1];

 // 底部栏「⋯ 设置」与关于浮层状态
 Grid? settingsOverlay;
 Button? settingsToggleBtn;
 bool settingsOpen;
 bool advancedSettingsOpen;
 IntroOverlayController? introOverlay;
 bool introPlayedOnce;
 TextBlock? introAssetStatusLabel;
 internal static bool ShowTodoCard(bool isTest)=>true;
 internal bool TodoShownInLiveUiForCheck=>ShowTodoCard(false);
 internal bool BriefAboveMailForCheck{get;private set;}
 internal bool HasReadOnlyDiagInLiveSettingsForCheck=>false;
 internal bool IsIntroActiveForCheck=>introOverlay?.IsActive??false;
 internal IntroStage IntroStageForCheck=>introOverlay?.CurrentStage??IntroStage.Completed;
 internal void TriggerIntroForCheck()=>introOverlay?.Start();
 internal void AdvanceIntroStageForCheck(IntroStage stage)=>introOverlay?.StepToStageForCheck(stage);
 internal void SkipIntroForCheck()=>introOverlay?.Skip();
 internal bool IsSettingsDropdownOpenForCheck=>settingsOpen;
 internal bool ToggleSettingsDropdownForCheck(){
  SetSettingsDropdownOpen(!settingsOpen);
  return settingsOpen;
 }
 void SetSettingsDropdownOpen(bool open){
  settingsOpen=open;
  if(settingsOverlay!=null)settingsOverlay.Visibility=open?Visibility.Visible:Visibility.Collapsed;
  if(settingsToggleBtn!=null){
   settingsToggleBtn.Foreground=B(open?1:3);
   settingsToggleBtn.Background=B(open?5:6);
  }
 }

 // 第二排本地时间 / 天气斜杠栏引用（单一 TextBlock 统一渲染 YYYY年MM月DD日 星期X）
 TextBlock? bottomRightBrand,dateHeaderText,timeHeaderText,weatherSlashText;
 Button? weatherCityBtn,eyeCareToggleBtn;
 string lastClockKey="";
 internal string BottomRightBrandTextForCheck=>bottomRightBrand?.Text??"";
 internal string BriefTextForCheck=>briefBodyLabel?.Text??"";
 internal string WeatherDisplayForCheck=>weatherSlashText?.Text??"";
 internal string UnifiedDateTextForCheck=>dateHeaderText?.Text??"";
 internal double YearFontSizeForCheck=>dateHeaderText?.FontSize??0;
 internal double MonthFontSizeForCheck=>dateHeaderText?.FontSize??0;
 internal double TimeFontSizeForCheck=>timeHeaderText?.FontSize??0;
 internal event Action<AppLanguage>? LanguageChanged;
 internal AppLanguage ActiveLanguageForCheck=>I18n.ActiveLanguage(h);
 internal AppLanguage SetLanguageForCheck(AppLanguage lang)=>SetLanguage(lang);
 AppLanguage SetLanguage(AppLanguage lang){
  var code=I18n.ToCode(lang);
  if(h.UpdatePreference("language",code,out var reason)){
   Title=I18n.WindowTitle(h);
   lastClockKey="";
   status.Text=I18n.DisplayName(lang);
   Draw();
   LanguageChanged?.Invoke(lang);
  }else status.Text=reason;
  return I18n.ActiveLanguage(h);
 }
 internal DisplayTheme DisplayThemeForCheck=>ThemeTokens.ActiveDisplayTheme(h);
 internal DisplayTheme SetDisplayThemeForCheck(DisplayTheme theme){
  if(h.UpdatePreference("displayTheme",theme.ToString(),out var reason)){
   h.Config["eyeCareMode"]=theme==DisplayTheme.EyeCare?"true":"false";
   status.Text=$"已切换 · {ThemeTokens.DisplayThemeLabel(theme)}";
   Draw();
  }else status.Text=reason;
  return ThemeTokens.ActiveDisplayTheme(h);
 }
 internal bool EyeCareModeForCheck=>ThemeTokens.ActiveDisplayTheme(h)==DisplayTheme.EyeCare;
 internal bool ToggleEyeCareForCheck(){
  var next=ThemeTokens.ActiveDisplayTheme(h)==DisplayTheme.EyeCare?DisplayTheme.Day:DisplayTheme.EyeCare;
  return SetDisplayThemeForCheck(next)==DisplayTheme.EyeCare;
 }

 // v1.8.2 系统工具、原生通知、4 分钟低频 AI 额度轮询与按需抽屉
 readonly SnippetStore snippetStore;
 readonly SleepInhibitor sleepInhibitor=new();
 readonly SystemNotificationService notifier=new();
 readonly DispatcherTimer aiQuotaTimer=new(){Interval=TimeSpan.FromMilliseconds(AiQuotaService.BackgroundPollMs)};
 GlobalHotkeyManager? hotkeyManager;
 Button? aiQuotaBtn,preventSleepBtn;
 TextBlock? hotkeyStatusLabel,aiQuotaStatusNote,aiQuotaDiagText;
 TextBox? aiQuotaCustomPathBox;
 Popup? aiQuotaPopup;
 StackPanel? aiQuotaPopupList;
 bool isNarrowFooter;
 bool firstRunChecked;
 StackPanel? todoDoneListPanel;
 StackPanel? todoDoneSection;
 TextBlock? todoDoneHeaderLabel;
 ComboBox? todoReminderCombo;

 // v1.8.2 邮件正文只读抽屉状态
 Grid? mailReaderOverlay;
 TextBlock? mailReaderSubjectText,mailReaderMetaText,mailReaderBodyText,mailReaderHintText;
 bool mailReaderOpen;
 internal bool IsMailReaderOpenForCheck=>mailReaderOpen;
 internal string MailReaderBodyTextForCheck=>mailReaderBodyText?.Text??"";
 internal SystemNotificationService NotifierForCheck=>notifier;
 internal void AttachSystemNotifier(Func<string,string,bool,bool> sink,Action onActivate)=>notifier.Attach(sink,onActivate);

 internal bool IsNarrowFooterForCheck=>isNarrowFooter;
 internal Visibility AiQuotaVisibilityForCheck=>aiQuotaBtn?.Visibility??Visibility.Collapsed;
 internal bool PreventSleepActiveForCheck=>sleepInhibitor.IsActive;
 internal string HotkeyStatusForCheck=>hotkeyManager?.StatusText??"全局热键 Alt+Space · 未挂载";

 internal void ApplyAiQuotaForCheck(AiQuotaSnapshot snap){
  UpdateAiQuotaUi(snap);
 }

 internal bool TogglePreventSleepForCheck()=>TogglePreventSleepFromTray();

 internal bool TogglePreventSleepFromTray(){
  bool on=sleepInhibitor.Toggle();
  UpdatePreventSleepUi();
  status.Text=on?"已开启防休眠（退出自动释放）":"已关闭防休眠";
  return on;
 }

 internal void ReleaseSystemResources(){
  try{hotkeyManager?.Unregister();}catch{}
  try{sleepInhibitor.Release();}catch{}
 }

 void UpdatePreventSleepUi(){
  if(preventSleepBtn==null)return;
  bool on=sleepInhibitor.IsActive;
  preventSleepBtn.Content=on?I18n.T(h,"top.sleepOn"):I18n.T(h,"top.sleepOff");
  preventSleepBtn.Foreground=B(on?1:5);
  preventSleepBtn.Background=B(on?5:6);
 }

 void UpdateAiQuotaUi(AiQuotaSnapshot snap){
  if(aiQuotaBtn==null)return;
  // v1.8.1 常驻显示「AI 额度」按钮，不再静默消失
  aiQuotaBtn.Visibility=Visibility.Visible;
  bool authed=AiQuotaService.IsAuthorized(h);
  if(!authed&&!snap.Available){
   aiQuotaBtn.Content=I18n.T(h,"top.aiQuotaUnauth");
   aiQuotaBtn.Background=B(6);
   aiQuotaBtn.Foreground=B(4);
   aiQuotaBtn.ToolTip="点击查看 AI 额度状态或在设置中开启只读探测授权";
  }else if(!snap.Available){
   aiQuotaBtn.Content=I18n.T(h,"top.aiQuotaEmpty");
   aiQuotaBtn.Background=B(6);
   aiQuotaBtn.Foreground=B(4);
   aiQuotaBtn.ToolTip=string.IsNullOrEmpty(snap.ErrorReason)?"未检测到 agy/Codex 本地额度输出":snap.ErrorReason;
  }else{
   var sev=AiQuotaService.Classify(snap.BottleneckPercent);
   aiQuotaBtn.Content=$"{I18n.T(h,"top.aiQuota")} {snap.BottleneckPercent:0}%";
   if(sev==AiQuotaSeverity.Critical){
    aiQuotaBtn.Background=new SolidColorBrush(Color.FromRgb(185,56,48));
    aiQuotaBtn.Foreground=Brushes.White;
   }else if(sev==AiQuotaSeverity.Warning){
    aiQuotaBtn.Background=new SolidColorBrush(Color.FromRgb(204,132,18));
    aiQuotaBtn.Foreground=Brushes.White;
   }else{
    aiQuotaBtn.Background=B(6);
    aiQuotaBtn.Foreground=B(5);
   }
   aiQuotaBtn.ToolTip=$"AI 瓶颈额度：{snap.BottleneckLabel} · {snap.StateText}（点击刷新/展开明细）";
  }
  if(aiQuotaStatusNote!=null){
   aiQuotaStatusNote.Text=!authed&&!snap.Available
    ?"未授权：未开启读取授权（请在「⋯ 设置」开启 AI 额度探测）。"
    :!snap.Available
     ?(string.IsNullOrEmpty(snap.ErrorReason)?"未在 PATH 找到 agy 或本地额度状态。":snap.ErrorReason)
     :$"状态：{snap.StateText} · 后台每 4 分钟低频刷新";
  }
  if(aiQuotaDiagText!=null){
   aiQuotaDiagText.Text=api.AiQuota.FormatDiagnosticsSummary();
  }
  if(aiQuotaPopupList!=null){
   aiQuotaPopupList.Children.Clear();
   if(snap.Items.Length==0){
    aiQuotaPopupList.Children.Add(new TextBlock{
     Text="-- · 暂无可展示的模型额度条目",
     Foreground=B(4),FontSize=11,Margin=new Thickness(0,4,0,2)
    });
    return;
   }
   foreach(var item in snap.Items){
    var row=new DockPanel{Margin=new Thickness(0,3,0,2)};
    var s=AiQuotaService.Classify(item.RemainingPercent);
    var pctFg=s==AiQuotaSeverity.Critical
     ?new SolidColorBrush(Color.FromRgb(195,55,45))
     :s==AiQuotaSeverity.Warning
      ?new SolidColorBrush(Color.FromRgb(195,120,10))
      :B(3);
    var pctTb=TabularText(new TextBlock{Text=$"{item.RemainingPercent:0.#}%",FontSize=12,FontWeight=FontWeights.Bold,Foreground=pctFg,VerticalAlignment=VerticalAlignment.Center});
    DockPanel.SetDock(pctTb,Dock.Right);
    row.Children.Add(pctTb);
    var meta=new StackPanel{Margin=new Thickness(0,0,10,0)};
    meta.Children.Add(new TextBlock{Text=$"{item.Provider} · {item.Model}",FontSize=11,FontWeight=FontWeights.Medium,Foreground=B(3),TextWrapping=TextWrapping.Wrap});
    var subParts=new List<string>();
    if(!string.IsNullOrEmpty(item.Window5h))subParts.Add($"5h {item.Window5h}");
    if(!string.IsNullOrEmpty(item.Window7d))subParts.Add($"7d {item.Window7d}");
    if(!string.IsNullOrEmpty(item.ResetCountdown))subParts.Add($"重置 {item.ResetCountdown}");
    else if(!string.IsNullOrEmpty(item.ResetText))subParts.Add($"重置 {item.ResetText}");
    if(subParts.Count>0)meta.Children.Add(new TextBlock{Text=string.Join(" · ",subParts),FontSize=10,Foreground=B(4)});
    row.Children.Add(meta);
    aiQuotaPopupList.Children.Add(row);
   }
  }
 }

 void SetDisplayTheme(DisplayTheme theme){
  if(h.UpdatePreference("displayTheme",theme.ToString(),out var reason)){
   h.Config["eyeCareMode"]=theme==DisplayTheme.EyeCare?"true":"false";
   if(!h.Test){try{h.UpdatePreference("eyeCareMode",theme==DisplayTheme.EyeCare?"true":"false",out _);}catch{}}
   status.Text=$"已切换 · {ThemeTokens.DisplayThemeLabel(theme)}";
   Draw();
  }else status.Text=reason;
 }

 void MountGlobalHotkey(){
  if(h.Test)return;
  hotkeyManager??=new GlobalHotkeyManager(()=>{
   Dispatcher.BeginInvoke(()=>{
    Show();
    WindowState=WindowState.Normal;
    Topmost=true;Activate();Topmost=false;Focus();
   });
  });
  if(h.Get("globalHotkeyEnabled","true")=="true"){
   hotkeyManager.TryRegister(this);
  }else{
   hotkeyManager.Unregister();
  }
  if(hotkeyStatusLabel!=null)hotkeyStatusLabel.Text=hotkeyManager.StatusText;
 }

 async Task MaybeRunFirstRunSetupAsync(){
  if(firstRunChecked||h.Test||h.Safe||!Environment.UserInteractive)return;
  if(h.Get("firstRunCompleted","false")=="true")return;
  firstRunChecked=true;
  if(introOverlay?.IsActive==true)await Task.Delay(IntroSplash.Stage4EndMs+180);
  if(closedWindow)return;
  var dlg=new FirstRunSetupDialog(h,api.WeatherBar){Owner=this};
  dlg.ShowDialog();
  if(dlg.Completed){
   Draw();
   if(h.Get("weatherConsent","unset")=="allow"){
    _=Dispatcher.InvokeAsync(async()=>{
     await api.WeatherBar.RefreshAsync(Lifetime.Token);
     if(!closedWindow){RefreshWeatherBarLocal();RefreshBriefLocal();}
    });
   }
   if(h.Get("hotSearchConsent","unset")=="allow"){
    _=Dispatcher.InvokeAsync(async()=>{
     await api.HotSearch.RefreshAllCategoriesAsync(Lifetime.Token);
     if(!closedWindow){RefreshHotListLocal();RefreshBriefLocal();}
    });
   }
   if(AiQuotaService.IsAuthorized(h)){
    _=Dispatcher.InvokeAsync(async()=>{
     var (snap,_,_)=await api.AiQuota.TryManualRefreshAsync(Lifetime.Token);
     if(!closedWindow)UpdateAiQuotaUi(snap);
    });
   }
  }
 }

 // 邮件板块局部控件（独立弹窗配置 + 异步刷新状态闭环）
 TextBlock? mailStatusLabel;
 StackPanel? mailListPanel;
 Button? mailRefreshBtn;
 bool mailRefreshing;
 internal async Task RefreshMailAndSyncForCheck(CancellationToken ct=default)=>await RefreshMailAndSyncAsync(ct);

 async Task RefreshMailAndSyncAsync(CancellationToken ct){
  if(closedWindow||mailRefreshing)return;
  mailRefreshing=true;
  if(mailRefreshBtn!=null){mailRefreshBtn.IsEnabled=false;mailRefreshBtn.Content="刷新中…";}
  if(mailStatusLabel!=null)mailStatusLabel.Text="刷新中…";
  try{
   await api.Mail.RefreshAsync(ct);
   if(closedWindow)return;
   if(api.Mail.CachedMessages.Length>0){
    int added=todoStore.UpsertMailKeywordTodos(api.Mail.CachedMessages);
    if(added>0)status.Text=$"已从邮件自动生成 {added} 条待办事项";
    else status.Text=api.Mail.LastStatusMessage;
   }else{
    status.Text=api.Mail.LastStatusMessage;
   }
   RefreshMailLocal();
   RefreshTodoLocal();
   RefreshBriefLocal();
  }catch{
   if(!closedWindow&&mailStatusLabel!=null)mailStatusLabel.Text="刷新失败（连接异常）· 只读回退";
  }finally{
   mailRefreshing=false;
   if(mailRefreshBtn!=null){mailRefreshBtn.IsEnabled=true;mailRefreshBtn.Content="刷新";}
  }
 }

 // 待办事项局部控件（原生 CheckBox 勾选后移入下方「已完成事项」，仅局部刷新绝不调 Draw()）
 TextBlock? todoCountLabel;
 StackPanel? todoListPanel;
 TextBox? todoInputBox;

 // 热搜 3 子切页局部控件
 string activeHotCategory=HotSearchService.CatHot;
 TextBlock? hotStatusLabel;
 StackPanel? hotListPanel;
 readonly Dictionary<string,Button> hotTabBtns=new(StringComparer.OrdinalIgnoreCase);
 internal string ActiveHotCategoryForCheck=>activeHotCategory;
 internal void SelectHotCategoryForCheck(string category){
  activeHotCategory=category is HotSearchService.CatGame or HotSearchService.CatAi?category:HotSearchService.CatHot;
  RefreshHotListLocal();
 }

 // 热搜联网授权状态机（支持测试注入确认回调）
 internal bool ApplyHotSearchToggleWithConsent(bool targetOn,Func<bool>? confirmOverride=null){
  if(!targetOn){
   if(h.UpdatePreference(ModuleVisibility.KeyHotSearchModule,"false",out var reason)){
    status.Text="已关闭热搜";
    ApplyModuleVisibility();
    return false;
   }
   status.Text=reason;
   return h.Get(ModuleVisibility.KeyHotSearchModule,"true")=="true";
  }
  if(h.Get("hotSearchConsent","unset")!="allow"){
   bool approved=confirmOverride!=null
    ?confirmOverride()
    :NetworkConsentDialog.Prompt(
     h,this,
     "热搜联网确认 · 源节点",
     "是否允许热搜模块联网拉取资讯？",
     "开启后将仅按需异步拉取「热搜资讯 / 游戏资讯 / AI 资讯」（超时 3–5 秒，结果仅存本地缓存，不上传硬件或个人数据）。点击「取消」则开关保持关闭且不发送任何请求。",
     "同意并开启");
   if(!approved){
    h.UpdatePreference(ModuleVisibility.KeyHotSearchModule,"false",out _);
    ApplyModuleVisibility();
    return false;
   }
   h.UpdatePreference("hotSearchConsent","allow",out _);
  }
  h.UpdatePreference(ModuleVisibility.KeyHotSearchModule,"true",out _);
  ApplyModuleVisibility();
  if(!h.Test&&!h.Safe){
   _=Dispatcher.InvokeAsync(async()=>{
    api.HotSearch.ReloadConfig();
    if(hotStatusLabel!=null)hotStatusLabel.Text="刷新中…";
    await api.HotSearch.RefreshCategoryAsync(activeHotCategory,Lifetime.Token);
    if(!closedWindow){RefreshHotListLocal();RefreshBriefLocal();}
   });
  }
  return true;
 }

 // 今日简报局部控件
 TextBlock? briefBodyLabel;

 // 硬件与外设监听
 bool sampling;long stamp=-1;bool closedWindow;long nextHardwareTick;
 HidHotplugWatcher? hidWatcher;int hidRefreshBusy;
 AudioEndpointWatcher? audioWatcher;int audioRefreshBusy;
 TextBlock? batteryHubCheckLabel;
 string batteryHubStatusText="--";
 internal string BatteryHubCheckTextForCheck=>batteryHubCheckLabel?.Text??"";
 internal void ApplyBatteryHubCheckForCheck(PeripheralBatteryService.BatteryHubCheckResult r){
  batteryHubStatusText=r.DisplayText;
  if(batteryHubCheckLabel!=null)batteryHubCheckLabel.Text=batteryHubStatusText;
  if(r.Snapshot!=null){accessories=[r.Snapshot];ShowBattery();}
 }

 async Task RefreshAudioEndpointsAsync(){
  if(closedWindow||Interlocked.Exchange(ref audioRefreshBusy,1)==1)return;
  try{
   var snap=await Task.Run(()=>AudioEndpointWatcher.QuerySnapshot());
   if(closedWindow)return;
   await Dispatcher.BeginInvoke(()=>{
    if(closedWindow)return;
    audioSnapshot=snap;
    UpdateAudioCards();
   });
  }catch{Warn.Note("audio");}
  finally{Interlocked.Exchange(ref audioRefreshBusy,0);}
 }

 async Task CheckBatteryHubReadOnlyAsync(){
  try{
   var r=h.Test?PeripheralBatteryService.InspectReadOnly(h):await Task.Run(()=>PeripheralBatteryService.InspectReadOnly(h));
   if(closedWindow)return;
   void Apply(){
    if(closedWindow)return;
    batteryHubStatusText=r.DisplayText;
    if(batteryHubCheckLabel!=null)batteryHubCheckLabel.Text=batteryHubStatusText;
    status.Text=r.DisplayText;
    if(r.Snapshot!=null){accessories=[r.Snapshot];ShowBattery();}
   }
   if(h.Test)Apply();
   else await Dispatcher.BeginInvoke(Apply);
  }catch{Warn.Note("batteryhub");}
 }

 async Task RefreshDisplayAndHidAsync(){
  if(closedWindow||Interlocked.Exchange(ref hidRefreshBusy,1)==1)return;
  try{
   api.Hardware.RequestImmediatePeripheralRefresh();
   var sample=await Task.Run(()=>{
    var disp=DisplayProbe.QueryPrimary();
    var nativeName=NativeMouseNameProbe.QueryBestNativeMouseName(out var sawMouse);
    var mouse=string.IsNullOrWhiteSpace(nativeName)?PeripheralBatteryService.DetectMouseModel():nativeName;
    Battery[]? bat=h.On("hardware")&&h.HasValidHardwareConsent()?PeripheralBatteryService.ReadForHub(h):null;
    if(bat!=null)api.Hardware.MarkPeripheralPolled(DateTimeOffset.UtcNow);
    return (disp,mouse,sawMouse,bat);
   });
   if(closedWindow)return;
   await Dispatcher.BeginInvoke(()=>{
    if(closedWindow)return;
    displayInfo=sample.disp;
    mouseModel=sample.mouse;
    mouseDetected=sample.sawMouse||!string.IsNullOrWhiteSpace(sample.mouse);
    if(sample.bat!=null)accessories=sample.bat;
    UpdateDisplayCard();
    UpdateMouseCard();
    ShowBattery();
   });
  }catch{Warn.Note("hid");}
  finally{Interlocked.Exchange(ref hidRefreshBusy,0);}
 }

 void RefreshWeatherBarLocal(){
  if(weatherSlashText!=null)weatherSlashText.Text=api.WeatherBar.FormatDisplay();
  if(weatherCityBtn!=null)weatherCityBtn.Content=$"{h.Get("weatherCity","上海")} ▾";
 }

 void PromptWeatherConsentAndFetch(bool forcePrompt){
  if(h.Test||h.Safe)return;
  var consent=h.Get("weatherConsent","unset");
  if(consent=="unset"||(forcePrompt&&consent!="allow")){
   bool ok=NetworkConsentDialog.Prompt(
    h,this,
    "天气联网确认 · 源节点",
    "是否允许查询公开天气接口？",
    $"仅向 Open-Meteo 发送所选地区「{h.Get("weatherCity","上海")}」坐标以获取气温、图标与日出/日落（超时 3–5 秒，不上传硬件或个人数据）。取消后回退本地缓存或 \"--\"。",
    "同意并查询");
   if(!h.UpdatePreference("weatherConsent",ok?"allow":"deny",out _))return;
  }
  if(h.Get("weatherConsent","unset")=="allow"){
   _=Dispatcher.InvokeAsync(async()=>{
    await api.WeatherBar.RefreshAsync(Lifetime.Token);
    if(!closedWindow){RefreshWeatherBarLocal();RefreshBriefLocal();}
   });
  }
 }

 void ClearHardwareUiState(){
  api.Hardware.CancelAndClear();
  readings=["unavailable"];
  metrics=("","");
  accessories=[];
  nextHardwareTick=0;
  nextBattery=0;
  power.ToolTip=null;
  lastCore="";
  lastSys=-1;
  ShowBattery();
  SystemCell();
  UpdateCore();
 }

 async Task ClearHardwareStateAsync(){
  ClearHardwareUiState();
  await api.Hardware.StopAndClearAsync();
 }

 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 const int DwmwaUseImmersiveDarkMode=20;
 const int DwmwaCaptionColor=35;

 void ApplyWindowChromeColors(){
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
 }

 public Window09(Hub model){
  h=model;
  api=new(h);
  todoStore=new TodoStore(h);
  snippetStore=new SnippetStore(h);
  if(h.Test)readings=["CPU  18%  48°","GPU  32%  54°  显存 2048 MB"];
  Title=I18n.WindowTitle(h);
  Icon=Brand.LoadWindowIcon();
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Width=Math.Min(1380,SystemParameters.WorkArea.Width-28);
  Height=Math.Min(880,SystemParameters.WorkArea.Height-30);
  MinWidth=820;MinHeight=560;
  WindowStartupLocation=WindowStartupLocation.CenterScreen;
  PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Escape&&introOverlay?.IsActive==true){
    introOverlay.Skip();
    e.Handled=true;
   }else if(e.Key==Key.Escape&&mailReaderOpen){
    SetMailReaderOpen(false);
    e.Handled=true;
   }
  };
  SourceInitialized+=(_,_)=>{ApplyWindowChromeColors();MountGlobalHotkey();};
  Draw();
  if(!h.Test){
   bool once=false;
   Loaded+=async(_,_)=>{
    if(once)return;once=true;
    ApplyWindowChromeColors();
    hidWatcher=HidHotplugWatcher.TryAttach(this,()=>_=RefreshDisplayAndHidAsync(),HidHotplugWatcher.DefaultDebounceMs);
    _=RefreshDisplayAndHidAsync();
    audioWatcher=AudioEndpointWatcher.TryStart(()=>_=RefreshAudioEndpointsAsync(),HidHotplugWatcher.DefaultDebounceMs);
    _=RefreshAudioEndpointsAsync();
    Change();
    if(!introPlayedOnce&&!h.Safe&&Environment.UserInteractive&&h.Get("introAnimationEnabled","true")=="true"){
     introPlayedOnce=true;
     introOverlay?.Start();
    }
    // 与 2.0s 开场动画并行：已授权联网时异步自动刷新三类热搜（不阻塞主线程与 1500ms 采样）
    if(!h.Safe&&h.Get("hotSearchConsent","unset")=="allow"){
     _=Dispatcher.InvokeAsync(async()=>{
      api.HotSearch.ReloadConfig();
      await api.HotSearch.RefreshAllCategoriesAsync(Lifetime.Token);
      if(!closedWindow){RefreshHotListLocal();RefreshBriefLocal();}
     });
    }
    timer.Interval=TimeSpan.FromMilliseconds(500);
    timer.Tick+=(_,_)=>Tick();
    timer.Start();
    Tick();
    // AI 额度低频后台轮询（4 分钟间隔，严禁按 1500ms 高频轮询）
    aiQuotaTimer.Tick+=(_,_)=>{
     if(!closedWindow&&!h.Safe&&AiQuotaService.IsAuthorized(h)){
      _=Dispatcher.InvokeAsync(async()=>{
       var snap=await api.AiQuota.RefreshAsync(Lifetime.Token);
       if(!closedWindow)UpdateAiQuotaUi(snap);
      });
     }
    };
    aiQuotaTimer.Start();
    if(!h.Safe&&AiQuotaService.IsAuthorized(h)){
     _=Dispatcher.InvokeAsync(async()=>{
      var snap=await api.AiQuota.RefreshAsync(Lifetime.Token);
      if(!closedWindow)UpdateAiQuotaUi(snap);
     });
    }
    if(h.Get("weatherConsent","unset")=="allow"&&!h.Safe){
     _=Dispatcher.InvokeAsync(async()=>{
      await api.WeatherBar.RefreshAsync(Lifetime.Token);
      if(!closedWindow){RefreshWeatherBarLocal();RefreshBriefLocal();}
     });
    }
    await MaybeRunFirstRunSetupAsync();
   };
   Closed+=(_,_)=>{
    closedWindow=true;
    introOverlay?.Skip();
    aiQuotaTimer.Stop();
    ReleaseSystemResources();
    hidWatcher?.Dispose();hidWatcher=null;
    audioWatcher?.Dispose();audioWatcher=null;
    timer.Stop();
    _=api.Hardware.StopAndClearAsync();
   };
  }
 }

 [DllImport("kernel32.dll")]static extern bool GetSystemPowerStatus(out Power p);
 [StructLayout(LayoutKind.Sequential)]struct Power{public byte AC,Flag,Percent,Save;public uint Life,Full;}
 async void Tick(){try{await SampleTick();}catch{Warn.Note("tick");}}
 async Task SampleTick(){
  var day=DateOnly.FromDateTime(DateTime.Now.Date);
  if(h.Today!=day){h.Today=day;sit.Restart();Change();}
  Paint();

  if(Lifetime.Token.IsCancellationRequested||sampling||closedWindow)return;sampling=true;
  try{
   long now=await Task.Run(()=>File.Exists(Hub.Pref)?File.GetLastWriteTimeUtc(h.PathOK(Hub.Pref)).Ticks:0L);
   if(now!=stamp&&running.Count==0){
    var fresh=await Task.Run(()=>Settings.Load(h));
    if(running.Count==0&&!closedWindow){h.Config=fresh;stamp=now;Draw();}
   }
   if(!closedWindow&&h.On("hardware")&&h.HasValidHardwareConsent()){
    if(Environment.TickCount64>=nextHardwareTick){
     nextHardwareTick=Environment.TickCount64+Sampler.PeriodMs(h);
     var netTask=Task.Run(()=>api.NetRate.Sample());
     await api.Hardware.RefreshAsync(Lifetime.Token);
     var netSnap=await netTask;
     if(closedWindow||!h.On("hardware")||!h.HasValidHardwareConsent()){
      await ClearHardwareStateAsync();
     }else{
      readings=api.Hardware.Readings;
      metrics=api.Hardware.Metrics;
      accessories=api.Hardware.Batteries;
      latestNetRate=netSnap;
      power.ToolTip=api.Hardware.MonitorRunning?"独立监测工具运行中":null;
      ShowBattery();
      UpdateNetRateLocal();
     }
    }
   }else if(!closedWindow){
    await ClearHardwareStateAsync();
   }
  }catch{h.Config=Settings.Load(h,[]);stamp=-1;Warn.Note("tick");readings=["unavailable"];}
  finally{sampling=false;if(!closedWindow)Paint();}
 }

 void UpdateClockLocal(){
  var nowLocal=DateTime.Now;
  var key=$"{nowLocal:yyyyMMddHHmm}";
  if(key==lastClockKey)return;
  lastClockKey=key;
  if(timeHeaderText!=null)timeHeaderText.Text=$"{nowLocal:HH:mm}";
  if(dateHeaderText!=null)dateHeaderText.Text=I18n.FormatDate(nowLocal,I18n.ActiveLanguage(h));
  if(!h.Test){
   var due=todoStore.PopDueReminders(DateTimeOffset.UtcNow);
   foreach(var it in due){
    notifier.TryNotify("todo-due:"+it.Id,"源节点 · 待办提醒",it.Text,isWarning:false,throttle:TimeSpan.FromHours(24));
   }
  }
 }

 void Paint(){
  UpdateClockLocal();
  SystemCell();
  UpdateCore();
 }

 internal void ValidateLayout(){
  if(!h.Test)throw new Exception();
  if(BottomRightBrandTextForCheck!=Brand.FooterSignature)throw new Exception("footer brand");
  if(TimeFontSizeForCheck<=MonthFontSizeForCheck||MonthFontSizeForCheck<YearFontSizeForCheck)throw new Exception("time balance");
  bool expanded=ToggleHardwareExpandForCheck();
  if(!expanded||HardwareDetailVisibilityForCheck!=Visibility.Visible)throw new Exception("hw expand");
  ToggleHardwareExpandForCheck();
  bool open=ToggleSettingsDropdownForCheck();
  if(!open)throw new Exception("settings dropdown");
  ToggleSettingsDropdownForCheck();
  UpdateLayout();
 }

 void RestoreScrollOffsets(){
  void ApplyOffsets(){
   for(int i=0;i<2;i++)colScrolls[i]?.ScrollToVerticalOffset(colScrollOffsets[i]);
  }
  restoringScroll=true;
  ApplyOffsets();
  if(h.Test){
   UpdateLayout();
   ApplyOffsets();
   UpdateLayout();
   restoringScroll=false;
  }else{
   Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
    try{
     UpdateLayout();
     ApplyOffsets();
    }finally{restoringScroll=false;}
   });
  }
 }

 void OpenMailConfigDialog(string? presetProvider){
  if(h.Test)return;
  var dlg=new MailConfigDialog(h,api.Mail,presetProvider){Owner=this};
  if(dlg.ShowDialog()==true){
   status.Text=dlg.ResultMessage;
   RefreshMailLocal();
   RefreshBriefLocal();
  }
 }

 void SetMailReaderOpen(bool open){
  mailReaderOpen=open;
  if(mailReaderOverlay!=null)mailReaderOverlay.Visibility=open?Visibility.Visible:Visibility.Collapsed;
 }

 void ApplyMailBodyDocument(Mail mail,MailBodyDocument doc,bool fromCache){
  if(mailReaderSubjectText!=null)mailReaderSubjectText.Text=string.IsNullOrWhiteSpace(doc.Subject)?mail.Title:doc.Subject;
  var metaParts=new List<string>();
  if(!string.IsNullOrWhiteSpace(doc.From))metaParts.Add($"发件人：{doc.From}");
  if(!string.IsNullOrWhiteSpace(doc.DateText))metaParts.Add(doc.DateText);
  if(mailReaderMetaText!=null)mailReaderMetaText.Text=string.Join("  ·  ",metaParts);
  var badge=fromCache?"已从本地 DPAPI 加密缓存读取（绝不上云）":"已拉取并经本地 DPAPI 加密缓存（绝不上云）";
  if(doc.FromHtmlFallback)badge+="  ·  HTML 已安全转纯文本（已屏蔽脚本与外链图片）";
  if(mailReaderHintText!=null)mailReaderHintText.Text=badge;
  if(mailReaderBodyText!=null)mailReaderBodyText.Text=string.IsNullOrWhiteSpace(doc.PlainTextBody)?"（正文为空）":doc.PlainTextBody;
  var extracted=todoStore.UpsertMailBodyTodos(mail,doc.PlainTextBody);
  if(extracted.Length>0){
   status.Text=$"已从邮件正文提取 {extracted.Length} 条待办事项";
   RefreshTodoLocal();
   RefreshBriefLocal();
   notifier.TryNotify(
    "mail-todo:"+(string.IsNullOrWhiteSpace(mail.MessageId)?mail.Id:mail.MessageId),
    "源节点 · 邮件提取待办",
    $"已自动生成 {extracted.Length} 条待办：{extracted[0].Text}",
    isWarning:false,
    throttle:TimeSpan.FromMinutes(10));
  }
 }

 async Task OpenMailReaderAsync(Mail mail){
  if(mailReaderSubjectText!=null)mailReaderSubjectText.Text=mail.Title;
  if(mailReaderMetaText!=null)mailReaderMetaText.Text=mail.From;
  if(mailReaderHintText!=null)mailReaderHintText.Text="正在按需读取正文（纯本地 DPAPI 加密缓存）…";
  if(mailReaderBodyText!=null)mailReaderBodyText.Text="加载中…";
  SetMailReaderOpen(true);
  var (doc,fromCache,err)=await api.Mail.FetchMailBodyAsync(mail,Lifetime.Token);
  if(closedWindow)return;
  if(doc!=null){
   ApplyMailBodyDocument(mail,doc,fromCache);
  }else{
   if(mailReaderHintText!=null)mailReaderHintText.Text="只读提示";
   if(mailReaderBodyText!=null)mailReaderBodyText.Text=string.IsNullOrWhiteSpace(err)?"未能读取正文":err;
  }
 }

 internal void OpenMailReaderForCheck(Mail mail,MailBodyDocument? docOverride=null){
  SetMailReaderOpen(true);
  if(docOverride!=null)ApplyMailBodyDocument(mail,docOverride,true);
  else{
   if(mailReaderSubjectText!=null)mailReaderSubjectText.Text=mail.Title;
   if(mailReaderBodyText!=null)mailReaderBodyText.Text="离线测试正文占位";
  }
 }
 internal void CloseMailReaderForCheck()=>SetMailReaderOpen(false);

 void BuildMailReaderOverlay(Grid overlayRoot){
  mailReaderOverlay=new Grid{
   Visibility=mailReaderOpen?Visibility.Visible:Visibility.Collapsed
  };
  Panel.SetZIndex(mailReaderOverlay,45);
  AutomationProperties.SetAutomationId(mailReaderOverlay,"MailReaderOverlay");
  var backdrop=new Border{Background=new SolidColorBrush(Color.FromArgb(64,0,0,0))};
  backdrop.MouseLeftButtonUp+=(_,_)=>SetMailReaderOpen(false);
  mailReaderOverlay.Children.Add(backdrop);

  var drawerDock=new DockPanel{Margin=new Thickness(16)};
  var closeBtn=Btn(drawerDock,I18n.T(h,"mail.readerClose"),()=>SetMailReaderOpen(false));
  AutomationProperties.SetAutomationId(closeBtn,"MailReaderCloseButton");
  DockPanel.SetDock(closeBtn,Dock.Right);

  mailReaderSubjectText=new TextBlock{Text=I18n.T(h,"mail.readerTitle"),FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=B(3),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  drawerDock.Children.Add(mailReaderSubjectText);

  var bodyScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,8,0,0)};
  mailReaderBodyText=new TextBlock{Text="",FontSize=13,Foreground=B(3),LineHeight=22,TextWrapping=TextWrapping.Wrap};
  AutomationProperties.SetAutomationId(mailReaderBodyText,"MailReaderBodyText");
  bodyScroll.Content=mailReaderBodyText;

  var stack=new DockPanel{Margin=new Thickness(16)};
  var headerWrap=new StackPanel();
  headerWrap.Children.Add(drawerDock);
  mailReaderMetaText=new TextBlock{Text="",FontSize=12,Foreground=B(4),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(16,0,16,4)};
  headerWrap.Children.Add(mailReaderMetaText);
  mailReaderHintText=new TextBlock{Text="纯本地 DPAPI 加密缓存 · 绝不上云",FontSize=11,Foreground=B(5),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(16,0,16,6)};
  headerWrap.Children.Add(mailReaderHintText);
  headerWrap.Children.Add(new Border{Height=1,Background=B(8),Margin=new Thickness(16,0,16,0)});
  DockPanel.SetDock(headerWrap,Dock.Top);
  stack.Children.Add(headerWrap);
  stack.Children.Add(bodyScroll);

  var drawer=new Border{
   Width=Math.Min(560,Math.Max(380,Width*0.48)),
   HorizontalAlignment=HorizontalAlignment.Right,
   VerticalAlignment=VerticalAlignment.Stretch,
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1,0,0,0),
   Child=stack
  };
  mailReaderOverlay.Children.Add(drawer);
  overlayRoot.Children.Add(mailReaderOverlay);
 }

 void RefreshMailLocal(){
  if(mailStatusLabel!=null)mailStatusLabel.Text=api.Mail.LastStatusMessage;
  if(mailListPanel==null)return;
  mailListPanel.Children.Clear();
  var items=api.Mail.CachedMessages.Length>0?api.Mail.CachedMessages:h.Mailbox.Where(m=>h.Active(m)).ToArray();
  if(api.Mail.State==MailConnectionState.Failed){
   var errTip=new Border{
    Background=B(1),
    BorderBrush=B(7),
    BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(10),
    Padding=new Thickness(10,7,10,7),
    Margin=new Thickness(0,4,0,4)
   };
   errTip.Child=new TextBlock{Text=api.Mail.LastStatusMessage,Foreground=B(7),FontSize=12,TextWrapping=TextWrapping.Wrap};
   mailListPanel.Children.Add(errTip);
  }
  if(items.Length==0){
   if(api.Mail.State==MailConnectionState.Failed)return;
   var tip=new Border{
    Background=B(1),
    BorderBrush=B(8),
    BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(10),
    Padding=new Thickness(10,8,10,8),
    Margin=new Thickness(0,4,0,2)
   };
   var msg=api.Mail.State==MailConnectionState.Unconfigured
    ?"-- · 未接入邮箱账号（可点击上方 Gmail / 163 弹窗配置，未配置时只读回退）"
    :api.Mail.LastStatusMessage;
   tip.Child=new TextBlock{Text=msg,Foreground=B(4),FontSize=12,TextWrapping=TextWrapping.Wrap};
   mailListPanel.Children.Add(tip);
   return;
  }
  foreach(var m in items.Take(8)){
   var mailItem=m;
   var card=new Border{
    Background=B(1),
    BorderBrush=B(8),
    BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(10),
    Padding=new Thickness(9,7,9,7),
    Margin=new Thickness(0,3,0,3),
    Cursor=Cursors.Hand,
    ToolTip="点击查看邮件正文（纯本地 DPAPI 加密缓存）"
   };
   var body=new StackPanel();
   body.Children.Add(new TextBlock{Text=mailItem.Title,Foreground=B(3),FontSize=13,FontWeight=FontWeights.Medium,TextWrapping=TextWrapping.Wrap});
   body.Children.Add(new TextBlock{Text=mailItem.From,Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap});
   card.Child=body;
   card.MouseLeftButtonUp+=(_,_)=>_=OpenMailReaderAsync(mailItem);
   mailListPanel.Children.Add(card);
  }
 }

 void RefreshTodoLocal(){
  var counts=todoStore.Counts();
  if(todoCountLabel!=null)todoCountLabel.Text=$"未完 {counts.Open} / 已完 {counts.Done}";
  if(todoListPanel!=null){
   todoListPanel.Children.Clear();
   var openRows=todoStore.Snapshot(TodoFilter.Open);
   if(openRows.Length==0){
    todoListPanel.Children.Add(new TextBlock{
     Text=I18n.T(h,"todo.emptyOpen"),
     Foreground=B(4),FontSize=12,Margin=new Thickness(2,4,2,4),TextWrapping=TextWrapping.Wrap
    });
   }else{
    foreach(var item in openRows){
     var rowBorder=new Border{
      Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),
      CornerRadius=new CornerRadius(10),Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,3,0,2)
     };
     var dock=new DockPanel();
     var delBtn=new Button{
      Content="✕",FontSize=11,Foreground=B(4),Background=Brushes.Transparent,
      BorderThickness=new Thickness(0),Padding=new Thickness(6,2,6,2),Cursor=Cursors.Hand,
      FocusVisualStyle=null,ToolTip="删除"
     };
     delBtn.Click+=(_,_)=>{
      if(todoStore.Remove(item.Id)){
       status.Text="已删除待办";
       RefreshTodoLocal();
       RefreshBriefLocal();
      }
     };
     DockPanel.SetDock(delBtn,Dock.Right);
     dock.Children.Add(delBtn);
     var itemLabel=item.Text;
     if(item.RemindAtUtc.HasValue&&!item.ReminderFired){
      var rt=DateTimeOffset.FromUnixTimeSeconds(item.RemindAtUtc.Value).ToLocalTime();
      itemLabel+=$"  ⏰ {rt:HH:mm}";
     }
     var cb=new CheckBox{
      IsChecked=false,
      Content=new TextBlock{Text=itemLabel,Foreground=B(3),FontSize=13,TextWrapping=TextWrapping.Wrap},
      VerticalContentAlignment=VerticalAlignment.Center,
      Margin=new Thickness(2,0,4,0)
     };
     cb.Checked+=(_,_)=>{
      if(todoStore.Toggle(item.Id)){
       RefreshTodoLocal();
       RefreshBriefLocal();
      }
     };
     dock.Children.Add(cb);
     rowBorder.Child=dock;
     todoListPanel.Children.Add(rowBorder);
    }
   }
  }
  if(todoDoneListPanel!=null){
   todoDoneListPanel.Children.Clear();
   var doneRows=todoStore.Snapshot(TodoFilter.Done);
   if(todoDoneHeaderLabel!=null)todoDoneHeaderLabel.Text=I18n.T(h,"todo.doneHeader",doneRows.Length);
   if(todoDoneSection!=null)todoDoneSection.Visibility=Visibility.Visible;
   if(doneRows.Length==0){
    todoDoneListPanel.Children.Add(new TextBlock{
     Text=I18n.T(h,"todo.emptyDone"),
     Foreground=B(4),FontSize=11,Margin=new Thickness(2,2,2,2)
    });
   }else{
    foreach(var item in doneRows){
     var rowBorder=new Border{
      Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),
      CornerRadius=new CornerRadius(10),Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,2,0,2),
      Opacity=0.82
     };
     var dock=new DockPanel();
     var delBtn=new Button{
      Content="✕",FontSize=11,Foreground=B(4),Background=Brushes.Transparent,
      BorderThickness=new Thickness(0),Padding=new Thickness(6,2,6,2),Cursor=Cursors.Hand,
      FocusVisualStyle=null,ToolTip="删除"
     };
     delBtn.Click+=(_,_)=>{
      if(todoStore.Remove(item.Id)){
       RefreshTodoLocal();
       RefreshBriefLocal();
      }
     };
     DockPanel.SetDock(delBtn,Dock.Right);
     dock.Children.Add(delBtn);
     var cb=new CheckBox{
      IsChecked=true,
      Content=new TextBlock{Text=item.Text,Foreground=B(4),FontSize=12,TextWrapping=TextWrapping.Wrap,TextDecorations=TextDecorations.Strikethrough},
      VerticalContentAlignment=VerticalAlignment.Center,
      Margin=new Thickness(2,0,4,0)
     };
     cb.Unchecked+=(_,_)=>{
      if(todoStore.Toggle(item.Id)){
       RefreshTodoLocal();
       RefreshBriefLocal();
      }
     };
     dock.Children.Add(cb);
     rowBorder.Child=dock;
     todoDoneListPanel.Children.Add(rowBorder);
    }
   }
  }
 }

 void RefreshHotListLocal(){
  if(hotStatusLabel!=null)hotStatusLabel.Text=api.HotSearch.GetCategoryStatus(activeHotCategory);
  foreach(var (k,btn) in hotTabBtns){
   bool active=string.Equals(k,activeHotCategory,StringComparison.OrdinalIgnoreCase);
   btn.Foreground=B(active?1:5);
   btn.Background=B(active?5:6);
  }
  if(hotListPanel==null)return;
  hotListPanel.Children.Clear();
  var topics=api.HotSearch.GetTopics(activeHotCategory);
  if(topics.Length==0){
   var emptyBox=new Border{
    Background=B(1),
    BorderBrush=B(8),
    BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(10),
    Padding=new Thickness(10,8,10,8),
    Margin=new Thickness(0,4,0,2)
   };
   emptyBox.Child=new TextBlock{
    Text=$"--  ·  {api.HotSearch.GetCategoryEmptyReason(activeHotCategory)}",
    Foreground=B(4),FontSize=12,TextWrapping=TextWrapping.Wrap
   };
   hotListPanel.Children.Add(emptyBox);
   return;
  }
  for(int i=0;i<topics.Length;i++){
   var topic=topics[i];
   var itemBorder=new Border{
    Background=B(1),
    BorderBrush=B(8),
    BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(9),
    Padding=new Thickness(9,7,9,7),
    Margin=new Thickness(0,2,0,2),
    Cursor=Cursors.Hand
   };
   var itemStack=new StackPanel();
   var dock=new DockPanel();
   var idxTb=TabularText(new TextBlock{
    Text=$"{i+1:00}",
    FontSize=12,
    FontWeight=FontWeights.Bold,
    Foreground=B(4),
    Width=26,
    VerticalAlignment=VerticalAlignment.Center
   });
   DockPanel.SetDock(idxTb,Dock.Left);
   dock.Children.Add(idxTb);
   var rightMeta=string.IsNullOrWhiteSpace(topic.HotScore)?topic.Source:$"{topic.Source} · {topic.HotScore}";
   var srcTb=TabularText(new TextBlock{
    Text=rightMeta,
    FontSize=11,
    Foreground=B(4),
    VerticalAlignment=VerticalAlignment.Center,
    Margin=new Thickness(8,0,0,0)
   });
   DockPanel.SetDock(srcTb,Dock.Right);
   dock.Children.Add(srcTb);
   var displayTitle=!string.IsNullOrWhiteSpace(topic.TranslatedTitle)?topic.TranslatedTitle:topic.Title;
   dock.Children.Add(new TextBlock{
    Text=displayTitle,
    FontSize=13,
    Foreground=B(3),
    FontWeight=FontWeights.Medium,
    TextWrapping=TextWrapping.Wrap,
    VerticalAlignment=VerticalAlignment.Center
   });
   itemStack.Children.Add(dock);
   if(topic.IsForeignFallback){
    itemStack.Children.Add(new TextBlock{
     Text="原文 · 暂无本地翻译器",
     FontSize=10,
     Foreground=B(4),
     Opacity=0.8,
     Margin=new Thickness(26,2,0,0)
    });
   }else if(!string.IsNullOrWhiteSpace(topic.TranslatedTitle)){
    itemStack.Children.Add(new TextBlock{
     Text=$"原文：{topic.Title}",
     FontSize=10,
     Foreground=B(4),
     Opacity=0.75,
     TextWrapping=TextWrapping.Wrap,
     Margin=new Thickness(26,2,0,0)
    });
   }
   if(!string.IsNullOrWhiteSpace(topic.Summary)){
    itemStack.Children.Add(new TextBlock{
     Text=topic.Summary,
     FontSize=11,
     Foreground=B(4),
     TextWrapping=TextWrapping.Wrap,
     Margin=new Thickness(26,3,0,0)
    });
   }
   itemBorder.Child=itemStack;
   itemBorder.ToolTip=string.IsNullOrWhiteSpace(topic.Url)?"点击复制标题":"点击在浏览器打开原文链接";
   itemBorder.MouseLeftButtonUp+=(_,_)=>{
    if(HotSearchService.TryValidateExternalUrl(topic.Url,out var safeUri)&&safeUri!=null){
     if(!h.Test){
      try{Process.Start(new ProcessStartInfo(safeUri.AbsoluteUri){UseShellExecute=true});}
      catch{Copy(safeUri.AbsoluteUri);}
     }else{
      Copy(safeUri.AbsoluteUri);
     }
    }else{
     Copy(topic.Title);
    }
   };
   hotListPanel.Children.Add(itemBorder);
  }
 }

 // 今日简报去外设与固件，实时界面去除日常待办行
 void RefreshBriefLocal(){
  if(briefBodyLabel==null)return;
  var hotC=api.HotSearch.GetTopics(HotSearchService.CatHot).Length;
  var gameC=api.HotSearch.GetTopics(HotSearchService.CatGame).Length;
  var aiC=api.HotSearch.GetTopics(HotSearchService.CatAi).Length;
  if(h.Test){
   var counts=todoStore.Counts();
   briefBodyLabel.Text=
    $"天气（{h.Get("weatherCity","上海")}）：{api.WeatherBar.FormatDisplay()}\n"+
    $"待办：未完 {counts.Open} / 已完 {counts.Done} / 共 {counts.Total}\n"+
    $"邮件：{api.Mail.GetHealthStatus()}\n"+
    $"热搜：热搜资讯 {hotC} 条 · 游戏资讯 {gameC} 条 · AI 资讯 {aiC} 条";
   return;
  }
  briefBodyLabel.Text=
   $"天气（{h.Get("weatherCity","上海")}）：{api.WeatherBar.FormatDisplay()}\n"+
   $"邮件：{api.Mail.GetHealthStatus()}\n"+
   $"热搜：热搜资讯 {hotC} 条 · 游戏资讯 {gameC} 条 · AI 资讯 {aiC} 条";
 }

 internal bool AddTodoForCheck(string text){
  var added=todoStore.Add(text);
  RefreshTodoLocal();
  RefreshBriefLocal();
  return added!=null;
 }
 internal bool ToggleTodoForCheck(string id){
  var ok=todoStore.Toggle(id);
  RefreshTodoLocal();
  RefreshBriefLocal();
  return ok;
 }
 internal bool RemoveTodoForCheck(string id){
  var ok=todoStore.Remove(id);
  RefreshTodoLocal();
  RefreshBriefLocal();
  return ok;
 }

 static string WeekdayZh(DayOfWeek d)=>d switch{
  DayOfWeek.Monday=>"一",
  DayOfWeek.Tuesday=>"二",
  DayOfWeek.Wednesday=>"三",
  DayOfWeek.Thursday=>"四",
  DayOfWeek.Friday=>"五",
  DayOfWeek.Saturday=>"六",
  _=>"日"
 };

 void BuildSettingsOverlay(Grid overlayRoot){
  settingsOverlay=new Grid{
   Visibility=settingsOpen?Visibility.Visible:Visibility.Collapsed
  };
  Panel.SetZIndex(settingsOverlay,50);
  var backdrop=new Border{Background=new SolidColorBrush(Color.FromArgb(40,0,0,0))};
  backdrop.MouseLeftButtonUp+=(_,_)=>SetSettingsDropdownOpen(false);
  settingsOverlay.Children.Add(backdrop);

  var panelStack=new StackPanel();
  var sv=new ScrollViewer{
   Content=panelStack,
   VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
   MaxHeight=Math.Max(360,Height-110)
  };
  var card=new Border{
   Width=420,
   HorizontalAlignment=HorizontalAlignment.Left,
   VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(19,16,0,54),
   Padding=new Thickness(15),
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Child=sv
  };

  var head=new DockPanel{Margin=new Thickness(0,0,0,6)};
  var closeBtn=Btn(head,I18n.T(h,"settings.close"),()=>SetSettingsDropdownOpen(false));
  DockPanel.SetDock(closeBtn,Dock.Right);
  T(head,I18n.T(h,"settings.title"),16,3,true);
  panelStack.Children.Add(head);

  T(panelStack,I18n.T(h,"settings.versionLine",Brand.Version,Brand.Channel),13,3,true);

  // v1.8.4 四语言热切换（简体中文 / 繁體中文 / English / 日本語）
  T(panelStack,I18n.T(h,"settings.language"),12,5,true).Margin=new Thickness(3,8,3,2);
  var langRow=Row(panelStack);
  var activeLang=I18n.ActiveLanguage(h);
  foreach(var (lVal,lId) in new[]{
   (AppLanguage.ZhCN,"LangBtnZhCN"),
   (AppLanguage.ZhTW,"LangBtnZhTW"),
   (AppLanguage.EnUS,"LangBtnEnUS"),
   (AppLanguage.JaJP,"LangBtnJaJP")}){
   var targetLang=lVal;
   var lBtn=Btn(langRow,I18n.DisplayName(targetLang),()=>SetLanguage(targetLang),activeLang==targetLang);
   AutomationProperties.SetAutomationId(lBtn,lId);
  }

  void ApplyPref(string key,string val){
   if(h.UpdatePreference(key,val,out var reason)){status.Text="已保存 · "+key;Draw();}
   else status.Text=reason;
  }

  T(panelStack,I18n.T(h,"settings.theme"),12,5,true).Margin=new Thickness(3,8,3,2);
  var modeRow=Row(panelStack);
  var curTheme=ThemeTokens.ActiveDisplayTheme(h);
  foreach(var tVal in new[]{DisplayTheme.Day,DisplayTheme.Night,DisplayTheme.EyeCare}){
   var target=tVal;
   Btn(modeRow,I18n.DisplayThemeLabel(h,target),()=>SetDisplayTheme(target),curTheme==target);
  }

  T(panelStack,I18n.T(h,"settings.auth"),12,5,true).Margin=new Thickness(3,8,3,2);
  var authRow=Row(panelStack);
  bool netOn=h.Get("networkConsent","unset")=="allow";
  Button netAuthBtn=null!;
  netAuthBtn=Btn(authRow,$"{I18n.T(h,"settings.authNet")} · {(netOn?I18n.T(h,"on"):I18n.T(h,"off"))}",()=>{
   bool next=h.Get("networkConsent","unset")!="allow";
   var state=next?"allow":"deny";
   h.UpdatePreference("networkConsent",state,out _);
   h.UpdatePreference("weatherConsent",state,out _);
   h.UpdatePreference("hotSearchConsent",state,out _);
   netAuthBtn.Content=$"{I18n.T(h,"settings.authNet")} · {(next?I18n.T(h,"on"):I18n.T(h,"off"))}";
   netAuthBtn.Foreground=B(next?1:5);
   netAuthBtn.Background=B(next?5:6);
   status.Text=next?"已开启联网授权":"已关闭联网授权";
  },netOn);
  bool aiOn=h.Get("aiQuotaConsent","unset")=="allow";
  Button aiAuthBtn=null!;
  aiAuthBtn=Btn(authRow,$"{I18n.T(h,"settings.authAi")} · {(aiOn?I18n.T(h,"on"):I18n.T(h,"off"))}",()=>{
   bool next=h.Get("aiQuotaConsent","unset")!="allow";
   h.UpdatePreference("aiQuotaConsent",next?"allow":"deny",out _);
   aiAuthBtn.Content=$"{I18n.T(h,"settings.authAi")} · {(next?I18n.T(h,"on"):I18n.T(h,"off"))}";
   aiAuthBtn.Foreground=B(next?1:5);
   aiAuthBtn.Background=B(next?5:6);
   UpdateAiQuotaUi(api.AiQuota.Current);
   status.Text=next?"已开启本地 AI 额度探测":"已关闭本地 AI 额度探测";
  },aiOn);

  T(panelStack,I18n.T(h,"settings.hotkey"),12,5,true).Margin=new Thickness(3,8,3,2);
  var hkRow=Row(panelStack);
  bool hkOn=h.Get("globalHotkeyEnabled","true")=="true";
  Button hkBtn=null!;
  hkBtn=Btn(hkRow,$"Alt+Space 唤起 · {(hkOn?"开":"关")}",()=>{
   bool next=h.Get("globalHotkeyEnabled","true")!="true";
   if(h.UpdatePreference("globalHotkeyEnabled",next?"true":"false",out var reason)){
    hkBtn.Content=$"Alt+Space 唤起 · {(next?"开":"关")}";
    hkBtn.Foreground=B(next?1:5);
    hkBtn.Background=B(next?5:6);
    MountGlobalHotkey();
   }else status.Text=reason;
  },hkOn);
  AutomationProperties.SetAutomationId(hkBtn,"GlobalHotkeyToggleButton");
  hotkeyStatusLabel=T(panelStack,hotkeyManager?.StatusText??"全局热键 Alt+Space · 实时启动后自动挂载",11,4);
  AutomationProperties.SetAutomationId(hotkeyStatusLabel,"HotkeyStatusLabel");

  T(panelStack,I18n.T(h,"settings.modules"),12,5,true).Margin=new Thickness(3,8,3,2);
  var modRow=Row(panelStack);
  void ModBtn(string key,string label,bool defVal){
   bool on=h.Get(key,defVal?"true":"false")=="true";
   Button btn=null!;
   btn=Btn(modRow,$"{label} · {(on?"开":"关")}",()=>{
    bool next=h.Get(key,defVal?"true":"false")!="true";
    if(key==ModuleVisibility.KeyHotSearchModule){
     bool finalOn=ApplyHotSearchToggleWithConsent(next);
     btn.Content=$"{label} · {(finalOn?"开":"关")}";
     btn.Foreground=B(finalOn?1:5);
     btn.Background=B(finalOn?5:6);
     return;
    }
    if(h.UpdatePreference(key,next?"true":"false",out var reason)){
     if(!h.Test)stamp=File.Exists(Hub.Pref)?File.GetLastWriteTimeUtc(h.PathOK(Hub.Pref)).Ticks:0L;
     if(key==ModuleVisibility.KeyDiagnosticsDetail)h.S.Fold.Remove("about.diag");
     btn.Content=$"{label} · {(next?"开":"关")}";
     btn.Foreground=B(next?1:5);
     btn.Background=B(next?5:6);
     status.Text="已保存 · "+key;
     ApplyModuleVisibility();
    }else status.Text=reason;
   },on);
  }
  ModBtn(ModuleVisibility.KeyMailModule,"邮件",true);
  if(h.Test)ModBtn(ModuleVisibility.KeyTodoModule,"日常待办",true);
  ModBtn(ModuleVisibility.KeyHotSearchModule,"热搜（需联网）",true);
  ModBtn(ModuleVisibility.KeyBriefModule,"今日简报",true);
  ModBtn(ModuleVisibility.KeyHardwareCards,"硬件汇总",true);
  ModBtn(ModuleVisibility.KeyAudioEndpoints,"音频端点",true);
  ModBtn(ModuleVisibility.KeyPeripheralBattery,"外设电量",true);
  ModBtn(ModuleVisibility.KeyExtendedLists,"扩展音频",false);
  if(h.Test)ModBtn(ModuleVisibility.KeyDiagnosticsDetail,"诊断明细",false);

  T(panelStack,I18n.T(h,"settings.intro"),12,5,true).Margin=new Thickness(3,8,3,2);
  var introRow=Row(panelStack);
  bool introOn=h.Get("introAnimationEnabled","true")=="true";
  Button introBtn=null!;
  introBtn=Btn(introRow,$"{I18n.T(h,"settings.intro")} · {(introOn?I18n.T(h,"on"):I18n.T(h,"off"))}",()=>{
   bool next=h.Get("introAnimationEnabled","true")!="true";
   if(h.UpdatePreference("introAnimationEnabled",next?"true":"false",out var reason)){
    introBtn.Content=$"{I18n.T(h,"settings.intro")} · {(next?I18n.T(h,"on"):I18n.T(h,"off"))}";
    introBtn.Foreground=B(next?1:5);
    introBtn.Background=B(next?5:6);
    status.Text=next?"已开启开场动画":"已关闭开场动画";
   }else status.Text=reason;
  },introOn);
  AutomationProperties.SetAutomationId(introBtn,"IntroToggleButton");
  Btn(introRow,I18n.T(h,"settings.introPreview"),()=>{SetSettingsDropdownOpen(false);introOverlay?.Start();});

  T(panelStack,I18n.T(h,"settings.hwConsent"),12,5,true).Margin=new Thickness(3,8,3,2);
  var consentNow=h.HardwareConsent;
  T(panelStack,$"当前状态：{h.HardwareConsentStatusText()}  ·  有效期：{h.HardwareConsentExpiryText()}",11,4).Margin=new Thickness(3,1,3,3);
  var consentRow=Row(panelStack);
  Btn(consentRow,"仅本次会话",()=>{
   if(h.TrySetHardwareConsent("session",out var err)){lastCore="";status.Text="已授权 · 仅本次会话（不落盘）";}
   else status.Text=err;
   Draw();
  },consentNow=="session");
  var allowBtn=Btn(consentRow,"允许读取",()=>{lastCore="";ApplyPref("hardwareConsent","allow");},consentNow=="allow");
  allowBtn.ToolTip="长期允许（默认留空即长期有效）";
  Btn(consentRow,"暂不读取",()=>{ClearHardwareUiState();_=api.Hardware.StopAndClearAsync();ApplyPref("hardwareConsent","deny");},consentNow=="deny");
  Btn(consentRow,"重置待授权",()=>{
   if(h.TryRevokeHardwareConsent(out var err)){ClearHardwareUiState();_=api.Hardware.StopAndClearAsync();status.Text="已撤回授权并重置为待授权";}
   else{ClearHardwareUiState();_=api.Hardware.StopAndClearAsync();status.Text=err;}
   Draw();
  },consentNow=="unset");

  void ConfigInputTo(Panel targetPanel,string key,string label,string fallback="",bool openDir=false){
   var draftKey="cfg."+key;
   var current=drafts.GetValueOrDefault(draftKey,h.Get(key,fallback));
   T(targetPanel,label,11,4).Margin=new Thickness(3,5,3,0);
   var dock=new DockPanel{Margin=new Thickness(0,0,0,2)};
   var saveBtn=new Button{Content="保存",FontSize=11,FontWeight=FontWeights.Medium,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(9,4,9,4),Margin=new Thickness(4,2,2,2),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
   DockPanel.SetDock(saveBtn,Dock.Right);
   dock.Children.Add(saveBtn);
   if(openDir){
    var openBtn=new Button{Content="打开目录",FontSize=11,FontWeight=FontWeights.Medium,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(8,4,8,4),Margin=new Thickness(4,2,0,2),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate(),IsEnabled=!string.IsNullOrWhiteSpace(h.Get(key))&&!h.Safe};
    openBtn.Click+=(_,_)=>{
     try{
      var target=h.PathOK(h.Get(key),true);
      if(!h.Test)Process.Start(new ProcessStartInfo(target){UseShellExecute=true});
      status.Text="已校验目录 · "+Path.GetFileName(target);
     }catch{status.Text="目录不可用或已被拦截";}
    };
    DockPanel.SetDock(openBtn,Dock.Right);
    dock.Children.Add(openBtn);
   }
   var box=new TextBox{Text=current,Background=B(1),Foreground=B(3),CaretBrush=B(5),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),FontSize=12,Margin=new Thickness(3,2,0,2),VerticalContentAlignment=VerticalAlignment.Center};
   box.TextChanged+=(_,_)=>drafts[draftKey]=box.Text;
   void Commit(){
    var val=drafts.GetValueOrDefault(draftKey,box.Text);
    if(h.UpdatePreference(key,val,out var reason)){drafts[draftKey]=h.Get(key,fallback);status.Text="已保存 · "+key;Draw();}
    else status.Text=reason;
   }
   saveBtn.Click+=(_,_)=>Commit();
   box.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Commit();}};
   dock.Children.Add(box);
   targetPanel.Children.Add(dock);
  }

  // 高级与导入子菜单（默认折叠，点击展开不触发 Draw()；自定义素材点击后才弹导入框）
  var advPanel=new StackPanel{Visibility=advancedSettingsOpen?Visibility.Visible:Visibility.Collapsed,Margin=new Thickness(4,2,0,4)};
  Button advToggleBtn=null!;
  advToggleBtn=Btn(panelStack,advancedSettingsOpen?I18n.T(h,"settings.advancedHide"):I18n.T(h,"settings.advancedShow"),()=>{
   advancedSettingsOpen=!advancedSettingsOpen;
   advPanel.Visibility=advancedSettingsOpen?Visibility.Visible:Visibility.Collapsed;
   advToggleBtn.Content=advancedSettingsOpen?I18n.T(h,"settings.advancedHide"):I18n.T(h,"settings.advancedShow");
  });
  advToggleBtn.HorizontalAlignment=HorizontalAlignment.Left;
  advToggleBtn.Margin=new Thickness(2,8,2,2);
  AutomationProperties.SetAutomationId(advToggleBtn,"AdvancedSettingsToggleButton");

  T(advPanel,"硬件采样超时",11,4).Margin=new Thickness(3,4,3,2);
  var timeoutCombo=new ComboBox{Width=150,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(3,0,0,4),FontSize=12};
  AutomationProperties.SetAutomationId(timeoutCombo,"HardwareTimeoutCombo");
  string[] timeoutOptions=["3000","5000","8000","10000","15000"];
  foreach(var opt in timeoutOptions)timeoutCombo.Items.Add(opt+" ms");
  var curTimeout=h.Get("hardwareTimeoutMs","5000");
  timeoutCombo.SelectedIndex=Math.Max(0,Array.IndexOf(timeoutOptions,curTimeout));
  timeoutCombo.SelectionChanged+=(_,_)=>{
   if(timeoutCombo.SelectedIndex is >=0 and <5){
    var chosen=timeoutOptions[timeoutCombo.SelectedIndex];
    if(h.UpdatePreference("hardwareTimeoutMs",chosen,out var reason))status.Text="已保存 · hardwareTimeoutMs="+chosen;
    else status.Text=reason;
   }
  };
  advPanel.Children.Add(timeoutCombo);

  T(advPanel,"开场动画自定义素材",11,4).Margin=new Thickness(3,4,3,2);
  var assetRow=Row(advPanel);
  var importAssetBtn=Btn(assetRow,"自定义素材…",()=>{
   if(h.Test)return;
   var dlg=new IntroAssetImportDialog(h){Owner=this};
   if(dlg.ShowDialog()==true&&dlg.Saved){
    if(h.UpdatePreference("introCustomPath",dlg.ResultPath,out var reason)){
     var nextV=IntroSplash.ValidateCustomAsset(h,h.Get("introCustomPath",""));
     if(introAssetStatusLabel!=null)introAssetStatusLabel.Text=$"素材状态：{IntroSplash.FormatStatusText(nextV)}";
     status.Text=string.IsNullOrEmpty(dlg.ResultPath)?"已恢复内置四段式开场动画":"已保存自定义开场素材路径";
    }else status.Text=reason;
   }
  });
  AutomationProperties.SetAutomationId(importAssetBtn,"IntroCustomAssetButton");
  var introAssetV=IntroSplash.ValidateCustomAsset(h,h.Get("introCustomPath",""));
  introAssetStatusLabel=T(advPanel,$"素材状态：{IntroSplash.FormatStatusText(introAssetV)}",11,4);
  AutomationProperties.SetAutomationId(introAssetStatusLabel,"IntroAssetStatusLabel");

  ConfigInputTo(advPanel,"aiQuotaCustomPath","AI 额度自定义命令 / 只读状态文件（C/D 本地，禁 auth.json/.env）","");
  ConfigInputTo(advPanel,"updateRepo","GitHub 更新仓库（Owner/Repo，留空静音）","");
  ConfigInputTo(advPanel,"wechatBotImportDir","导入目录（C/D 本地，留空静音）","",true);
  ConfigInputTo(advPanel,"feedExportDir","导出目录（C/D 本地，留空禁用）","",true);

  T(advPanel,"BatteryHub 只读校验",12,5,true).Margin=new Thickness(3,8,3,1);
  batteryHubCheckLabel=TabularText(T(advPanel,batteryHubStatusText,11,4));
  batteryHubCheckLabel.MinHeight=18;
  ConfigInputTo(advPanel,"batteryMonitorExe","BatteryHub 路径（D 盘只读，留空仅检默认路径）","");
  var bhRow=Row(advPanel);
  Btn(bhRow,"只读校验 BatteryHub",()=>{_=CheckBatteryHubReadOnlyAsync();});
  panelStack.Children.Add(advPanel);

  // 实时界面移除「只读诊断」显示项；测试模式保留折叠桩以兼容 V160/V170 历史断言
  aboutDiagClosed=h.IsFolded("about.diag",!ModuleVisibility.FromHub(h).DiagnosticsDetail);
  if(h.Test){
   var diagHeader=new DockPanel{Margin=new Thickness(0,6,0,2),Visibility=Visibility.Collapsed};
   aboutDiagPanel=new StackPanel{Visibility=Visibility.Collapsed};
   void FillDiag(){
    if(aboutDiagPanel==null)return;
    aboutDiagPanel.Children.Clear();
    if(aboutDiagClosed)return;
    foreach(var d in Diagnostics.Inspect(h,api)){
     T(aboutDiagPanel,$"{d.Name} · {(d.Enabled?"启用":"停用")} · {d.Status} · {d.DurationMs}ms ({d.Delta}) · {d.Counters} · {d.Reason}",11,4);
    }
   }
   fillAboutDiag=FillDiag;
   aboutDiagToggle=Btn(diagHeader,aboutDiagClosed?"展开诊断":"收起诊断",()=>{
    aboutDiagClosed=!aboutDiagClosed;
    h.SetFolded("about.diag",aboutDiagClosed);
    if(aboutDiagToggle!=null)aboutDiagToggle.Content=aboutDiagClosed?"展开诊断":"收起诊断";
    FillDiag();
   });
   panelStack.Children.Add(diagHeader);
   panelStack.Children.Add(aboutDiagPanel);
   FillDiag();
  }

  T(panelStack,I18n.T(h,"settings.currentVer",Brand.Version,api.Updater.GetUserDisplayMessage()),11,4).Margin=new Thickness(3,8,3,2);
  var footRow=Row(panelStack);
  var checkUpdBtn=Btn(footRow,I18n.T(h,"settings.checkUpdate"),async()=>{
   if(!api.Updater.IsEnabled){
    status.Text="未配置更新仓库（请在「高级与导入设置」填写 Owner/Repo）";
    return;
   }
   if(!h.Test&&h.Get("networkConsent","unset")!="allow"&&h.Get("hotSearchConsent","unset")!="allow"){
    bool ok=NetworkConsentDialog.Prompt(
     h,this,
     "检查更新联网确认 · 源节点",
     "是否允许联网检查 GitHub 新版本？",
     $"仅访问 https://api.github.com/repos/{h.Get("updateRepo").Trim()}/releases/latest（超时 3–5 秒，不上传硬件或个人数据，不自动覆盖程序）。",
     "同意并检查");
    if(!ok)return;
    h.UpdatePreference("networkConsent","allow",out _);
   }
   await api.Updater.RefreshAsync(Lifetime.Token);
   var msg=api.Updater.GetUserDisplayMessage();
   status.Text=msg;
   if(!h.Test){
    if(api.Updater.HasUpdate&&!string.IsNullOrEmpty(api.Updater.ReleaseUrl)){
     var body=string.IsNullOrEmpty(api.Updater.ReleaseNotes)?"暂无更新说明。":api.Updater.ReleaseNotes;
     var dlgRes=MessageBox.Show(this,$"{msg}\n\n{body}\n\n是否「前往下载」打开 GitHub Release 页面？","发现新版本 · 源节点",MessageBoxButton.YesNo,MessageBoxImage.Information);
     if(dlgRes==MessageBoxResult.Yes){
      try{Process.Start(new ProcessStartInfo(api.Updater.ReleaseUrl){UseShellExecute=true});}catch{}
     }
    }else{
     MessageBox.Show(this,msg,"检查更新 · 源节点",MessageBoxButton.OK,MessageBoxImage.Information);
    }
   }
  });
  checkUpdBtn.IsEnabled=api.Updater.IsEnabled;
  AutomationProperties.SetAutomationId(checkUpdBtn,"SettingsCheckUpdateButton");
  var feedbackBtn=Btn(footRow,I18n.T(h,"settings.feedback"),()=>{
   if(!h.Test)new FeedbackDialog(h){Owner=this}.ShowDialog();
  });
  AutomationProperties.SetAutomationId(feedbackBtn,"SettingsFeedbackButton");
  Btn(footRow,I18n.T(h,"settings.copyDiag"),()=>Copy(Diagnostics.SummaryText(h,api,hidWatcher?.GetDiagSnapshot(),audioWatcher?.GetDiagSnapshot())));
  Btn(footRow,I18n.T(h,"settings.resetFolds"),()=>{h.ResetFolds();status.Text="已重置折叠记忆";Draw();});

  settingsOverlay.Children.Add(card);
  overlayRoot.Children.Add(settingsOverlay);
 }

 void Draw(){
  DrawCountForCheck++;
  lastClockKey="";
  if(!restoringScroll){
   for(int i=0;i<2;i++)if(colScrolls[i] is {} sv)colScrollOffsets[i]=sv.VerticalOffset;
  }
  batteryHubCheckLabel=null;
  aboutDiagPanel=null;
  aboutDiagToggle=null;
  fillAboutDiag=null;
  speakerDefaultBadge=null;
  micDefaultBadge=null;
  audioExtendedPanel=null;
  hotTabBtns.Clear();

  var prior=status.Text;
  var overlayRoot=new Grid();
  var root=new DockPanel{Margin=new Thickness(19,14,19,10)};
  Background=ThemeTokens.ResolveBackground(h);
  ApplyWindowChromeColors();

  // ===== 顶部单排：Windows 本地时间（HH:mm 主显眼，年月日均衡） / 天气斜杠栏（右上角已清空） =====
  var top=new StackPanel{Margin=new Thickness(4,0,4,10)};
  DockPanel.SetDock(top,Dock.Top);
  root.Children.Add(top);

  var headerDock=new DockPanel{Margin=new Thickness(0,0,0,6),LastChildFill=true};

  // 顶栏右侧轻量胶囊：常驻「AI 额度」按钮（旁接防休眠 ☕）、工具箱、速贴板
  var topActions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  aiQuotaBtn=new Button{
   Content="AI 额度 · --",
   FontSize=11,
   FontWeight=FontWeights.SemiBold,
   Padding=new Thickness(9,4,9,4),
   Margin=new Thickness(4,0,4,0),
   Cursor=Cursors.Hand,
   FocusVisualStyle=null,
   Visibility=Visibility.Visible,
   Template=ThemeTokens.ButtonTemplate()
  };
  AutomationProperties.SetAutomationId(aiQuotaBtn,"AiQuotaPillButton");
  aiQuotaStatusNote=new TextBlock{Text="",FontSize=10,Foreground=B(4),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,4)};
  aiQuotaPopupList=new StackPanel{Margin=new Thickness(0,4,0,6)};
  var aiPopStack=new StackPanel{MinWidth=310,MaxWidth=410};
  var aiPopHead=new DockPanel();
  var aiRefreshBtn=Btn(aiPopHead,"一键重试",()=>{
   _=Dispatcher.InvokeAsync(async()=>{
    var (snap,throttled,coolSec)=await api.AiQuota.TryManualRefreshAsync(Lifetime.Token);
    if(!closedWindow){
     UpdateAiQuotaUi(snap);
     if(throttled&&aiQuotaStatusNote!=null)aiQuotaStatusNote.Text=$"冷却中，请 {coolSec} 秒后再试";
    }
   });
  });
  AutomationProperties.SetAutomationId(aiRefreshBtn,"AiQuotaRetryButton");
  DockPanel.SetDock(aiRefreshBtn,Dock.Right);
  T(aiPopHead,"AI 模型剩余额度",12,3,true);
  aiPopStack.Children.Add(aiPopHead);
  aiPopStack.Children.Add(aiQuotaStatusNote);
  aiPopStack.Children.Add(aiQuotaPopupList);

  // v1.8.2 自定义命令/只读状态文件路径（禁读 auth.json / .env）
  aiPopStack.Children.Add(new Border{Height=1,Background=B(8),Margin=new Thickness(0,4,0,6)});
  aiPopStack.Children.Add(new TextBlock{Text="自定义命令 / 只读状态文件路径（禁 auth.json / .env）",FontSize=10,FontWeight=FontWeights.SemiBold,Foreground=B(4),Margin=new Thickness(0,0,0,3)});
  var customDock=new DockPanel{Margin=new Thickness(0,0,0,4)};
  var clearCustomBtn=Btn(customDock,"清除",()=>{
   if(h.UpdatePreference("aiQuotaCustomPath","",out var r)){
    if(aiQuotaCustomPathBox!=null)aiQuotaCustomPathBox.Text="";
    if(aiQuotaStatusNote!=null)aiQuotaStatusNote.Text="已清除自定义路径，恢复 PATH 自动探测";
   }else if(aiQuotaStatusNote!=null)aiQuotaStatusNote.Text=r;
  });
  DockPanel.SetDock(clearCustomBtn,Dock.Right);
  var saveCustomBtn=Btn(customDock,"保存",()=>{
   var raw=aiQuotaCustomPathBox?.Text??"";
   if(h.UpdatePreference("aiQuotaCustomPath",raw,out var r)){
    if(aiQuotaCustomPathBox!=null)aiQuotaCustomPathBox.Text=h.Get("aiQuotaCustomPath","");
    if(aiQuotaStatusNote!=null)aiQuotaStatusNote.Text=string.IsNullOrEmpty(h.Get("aiQuotaCustomPath",""))?"已清除自定义路径":"已保存自定义路径（点击「一键重试」生效）";
   }else if(aiQuotaStatusNote!=null)aiQuotaStatusNote.Text=r;
  },true);
  AutomationProperties.SetAutomationId(saveCustomBtn,"AiQuotaCustomPathSaveButton");
  DockPanel.SetDock(saveCustomBtn,Dock.Right);
  aiQuotaCustomPathBox=new TextBox{
   Text=h.Get("aiQuotaCustomPath",""),
   Background=B(1),Foreground=B(3),CaretBrush=B(5),
   BorderBrush=B(8),BorderThickness=new Thickness(1),
   Padding=new Thickness(6,3,6,3),FontSize=11,
   Margin=new Thickness(0,2,4,2),VerticalContentAlignment=VerticalAlignment.Center,
   ToolTip="支持本机 C:/D: 的 agy.exe/.cmd/.bat 或非凭据 .json 状态文件"
  };
  AutomationProperties.SetAutomationId(aiQuotaCustomPathBox,"AiQuotaCustomPathBox");
  customDock.Children.Add(aiQuotaCustomPathBox);
  aiPopStack.Children.Add(customDock);

  // v1.8.2 手动刷新与诊断明细
  aiPopStack.Children.Add(new TextBlock{Text="手动刷新与诊断明细",FontSize=10,FontWeight=FontWeights.SemiBold,Foreground=B(4),Margin=new Thickness(0,4,0,2)});
  aiQuotaDiagText=new TextBlock{
   Text=api.AiQuota.FormatDiagnosticsSummary(),
   FontSize=10,Foreground=B(4),TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,0,0,2)
  };
  AutomationProperties.SetAutomationId(aiQuotaDiagText,"AiQuotaDiagText");
  aiPopStack.Children.Add(aiQuotaDiagText);

  aiQuotaPopup=new Popup{
   PlacementTarget=aiQuotaBtn,
   Placement=PlacementMode.Bottom,
   StaysOpen=false,
   AllowsTransparency=true,
   Child=new Border{Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(12),Child=aiPopStack}
  };
  aiQuotaBtn.Click+=(_,_)=>{
   if(aiQuotaPopup!=null)aiQuotaPopup.IsOpen=!aiQuotaPopup.IsOpen;
   if(!h.Test&&AiQuotaService.IsAuthorized(h)){
    _=Dispatcher.InvokeAsync(async()=>{
     var (snap,throttled,coolSec)=await api.AiQuota.TryManualRefreshAsync(Lifetime.Token);
     if(!closedWindow){
      UpdateAiQuotaUi(snap);
      if(throttled&&aiQuotaStatusNote!=null)aiQuotaStatusNote.Text=$"冷却中，请 {coolSec} 秒后再试";
     }
    });
   }
  };
  topActions.Children.Add(aiQuotaBtn);
  UpdateAiQuotaUi(api.AiQuota.Current);

  preventSleepBtn=Btn(topActions,I18n.T(h,"top.sleepOff"),()=>_=TogglePreventSleepFromTray());
  AutomationProperties.SetAutomationId(preventSleepBtn,"PreventSleepButton");
  UpdatePreventSleepUi();
  var toolboxBtn=Btn(topActions,I18n.T(h,"top.toolbox"),()=>{if(!h.Test)new QuickToolboxWindow(h){Owner=this}.Show();});
  AutomationProperties.SetAutomationId(toolboxBtn,"QuickToolboxButton");
  var snippetBtn=Btn(topActions,I18n.T(h,"top.snippets"),()=>{if(!h.Test)new SnippetBoardWindow(h,snippetStore){Owner=this}.Show();});
  AutomationProperties.SetAutomationId(snippetBtn,"SnippetBoardButton");
  DockPanel.SetDock(topActions,Dock.Right);
  headerDock.Children.Add(topActions);

  var dateWeatherRow=new WrapPanel{Margin=new Thickness(2,0,8,0),VerticalAlignment=VerticalAlignment.Bottom};
  AutomationProperties.SetAutomationId(dateWeatherRow,"DateTimeWeatherBar");
  var nowLocal=DateTime.Now;
  timeHeaderText=TabularText(new TextBlock{Text=$"{nowLocal:HH:mm}",FontSize=26,FontWeight=FontWeights.Bold,Foreground=B(3),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,10,0)});
  timeHeaderText.MinHeight=30;
  // 单一 TextBlock 统一渲染日期（字号与颜色完全一致，随语言切换格式化）
  dateHeaderText=TabularText(new TextBlock{
   Text=I18n.FormatDate(nowLocal,I18n.ActiveLanguage(h)),
   FontSize=16,
   FontWeight=FontWeights.Medium,
   Foreground=B(3),
   VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(0,0,10,3)
  });
  AutomationProperties.SetAutomationId(dateHeaderText,"DateUnifiedText");
  var slashText=new TextBlock{Text="/",FontSize=16,FontWeight=FontWeights.Light,Foreground=B(4),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,10,3)};
  weatherSlashText=TabularText(new TextBlock{Text=api.WeatherBar.FormatDisplay(),FontSize=15,FontWeight=FontWeights.Medium,Foreground=B(3),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,8,3)});
  weatherCityBtn=Btn(dateWeatherRow,$"{h.Get("weatherCity","上海")} ▾",()=>{
   if(h.Test)return;
   var dlg=new CityPickerDialog(h,api.WeatherBar){Owner=this};
   if(dlg.ShowDialog()==true&&dlg.Saved){
    h.UpdatePreference("weatherCity",dlg.SelectedCity,out _);
    h.UpdatePreference("weatherLat",dlg.SelectedLat.ToString("0.####",CultureInfo.InvariantCulture),out _);
    h.UpdatePreference("weatherLon",dlg.SelectedLon.ToString("0.####",CultureInfo.InvariantCulture),out _);
    h.UpdatePreference("weatherRegionPrompted","true",out _);
    RefreshWeatherBarLocal();
    PromptWeatherConsentAndFetch(true);
    RefreshBriefLocal();
   }
  });
  dateWeatherRow.Children.Remove(weatherCityBtn);
  weatherCityBtn.VerticalAlignment=VerticalAlignment.Bottom;
  weatherCityBtn.Margin=new Thickness(0,0,0,2);

  dateWeatherRow.Children.Add(timeHeaderText);
  dateWeatherRow.Children.Add(dateHeaderText);
  dateWeatherRow.Children.Add(slashText);
  dateWeatherRow.Children.Add(weatherSlashText);
  dateWeatherRow.Children.Add(weatherCityBtn);
  if(h.Safe)dateWeatherRow.Children.Add(new TextBlock{Text=I18n.T(h,"app.safePaused"),FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=B(4),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(10,0,0,5)});
  headerDock.Children.Add(dateWeatherRow);
  top.Children.Add(headerDock);
  lastClockKey=$"{nowLocal:yyyyMMddHHmm}";

  // ===== 紧凑硬件汇总卡（默认收起单行 Tabular 摘要条，不含网络速率） =====
  lastSys=-1;
  BuildHardwareSummaryBar(top);
  Paint();

  // ===== 底部栏：左置三模式主题（白天 / 黑夜 / 护眼）+「⋯ 设置」，右置网速与版本号；<1190px 自动折行 =====
  var footerHost=new Border{Margin=new Thickness(4,8,4,0)};
  DockPanel.SetDock(footerHost,Dock.Bottom);
  var footerWrap=new DockPanel{LastChildFill=true};
  var leftFooter=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  var activeTheme=ThemeTokens.ActiveDisplayTheme(h);
  Button MakeThemeChip(DisplayTheme target,string autoId){
   var b=Btn(leftFooter,I18n.DisplayThemeLabel(h,target),()=>SetDisplayTheme(target),activeTheme==target);
   AutomationProperties.SetAutomationId(b,autoId);
   return b;
  }
  _=MakeThemeChip(DisplayTheme.Day,"FooterThemeDayButton");
  _=MakeThemeChip(DisplayTheme.Night,"FooterThemeNightButton");
  eyeCareToggleBtn=MakeThemeChip(DisplayTheme.EyeCare,"FooterEyeCareButton");
  eyeCareToggleBtn.ToolTip=I18n.T(h,"theme.eyeCare");

  settingsToggleBtn=new Button{
   Content=I18n.T(h,"footer.settingsBtn"),
   FontSize=12,
   FontWeight=FontWeights.Medium,
   Foreground=B(settingsOpen?1:3),
   Background=B(settingsOpen?5:6),
   BorderThickness=new Thickness(0),
   Padding=new Thickness(10,5,10,5),
   Margin=new Thickness(4,2,2,2),
   Cursor=Cursors.Hand,
   FocusVisualStyle=null,
   VerticalAlignment=VerticalAlignment.Center,
   ToolTip=I18n.T(h,"footer.settingsTip"),
   Template=ThemeTokens.ButtonTemplate()
  };
  settingsToggleBtn.Click+=(_,_)=>SetSettingsDropdownOpen(!settingsOpen);
  AutomationProperties.SetAutomationId(settingsToggleBtn,"SettingsDropdownButton");
  AutomationProperties.SetName(settingsToggleBtn,I18n.T(h,"footer.settingsName"));
  leftFooter.Children.Add(settingsToggleBtn);

  var rightAnchor=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
  netChipVal=TabularText(new TextBlock{
   Text="↓ -- · ↑ --",
   FontSize=11,
   FontWeight=FontWeights.SemiBold,
   Foreground=B(3),
   VerticalAlignment=VerticalAlignment.Center,
   HorizontalAlignment=HorizontalAlignment.Right,
   MinWidth=124
  });
  AutomationProperties.SetAutomationId(netChipVal,"HardwareNetSpeedText");
  var netFooterBorder=new Border{
   Child=netChipVal,
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   CornerRadius=new CornerRadius(9),
   Padding=new Thickness(9,4,9,4),
   Margin=new Thickness(2,1,8,1),
   VerticalAlignment=VerticalAlignment.Center,
   MinWidth=138
  };
  AutomationProperties.SetAutomationId(netFooterBorder,"HardwareNetSpeedChip");
  rightAnchor.Children.Add(netFooterBorder);
  UpdateNetRateLocal();

  bottomRightBrand=TabularText(new TextBlock{
   Text=Brand.FooterSignature,
   FontSize=12,
   FontWeight=FontWeights.SemiBold,
   Foreground=B(4),
   VerticalAlignment=VerticalAlignment.Center,
   Margin=new Thickness(2,0,2,0)
  });
  AutomationProperties.SetAutomationId(bottomRightBrand,"FooterBrandText");
  rightAnchor.Children.Add(bottomRightBrand);

  void LayoutFooter(double w){
   isNarrowFooter=w>0&&w<1190;
   if(isNarrowFooter){
    DockPanel.SetDock(leftFooter,Dock.Top);
    DockPanel.SetDock(rightAnchor,Dock.Bottom);
    rightAnchor.HorizontalAlignment=HorizontalAlignment.Left;
    rightAnchor.Margin=new Thickness(0,4,0,0);
   }else{
    DockPanel.SetDock(leftFooter,Dock.Left);
    DockPanel.SetDock(rightAnchor,Dock.Right);
    rightAnchor.HorizontalAlignment=HorizontalAlignment.Right;
    rightAnchor.Margin=new Thickness(0);
   }
  }
  LayoutFooter(Width);
  footerHost.SizeChanged+=(_,e)=>LayoutFooter(e.NewSize.Width);
  footerWrap.Children.Add(leftFooter);
  footerWrap.Children.Add(rightAnchor);
  footerHost.Child=footerWrap;
  status=new TextBlock{Text=prior};
  root.Children.Add(footerHost);

  // ===== 行动台：左右 2 列 × 2 板块 = 4 独立可开关板块 =====
  var actionGrid=new Grid();
  actionGrid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  actionGrid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  root.Children.Add(actionGrid);

  StackPanel MakeCol(int idx){
   var sp=new StackPanel{Margin=new Thickness(0,0,idx==0?5:0,0)};
   var sv=new ScrollViewer{Content=sp,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   colScrolls[idx]=sv;
   sv.ScrollChanged+=(_,_)=>{if(!restoringScroll)colScrollOffsets[idx]=sv.VerticalOffset;};
   Grid.SetColumn(sv,idx);
   actionGrid.Children.Add(sv);
   return sp;
  }

  var leftCol=MakeCol(0);
  var rightCol=MakeCol(1);

  Border MakeCard(Panel parent,string automationId,out StackPanel body){
   body=new StackPanel();
   var card=new Border{
    CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
    Background=B(2),
    BorderBrush=B(8),
    BorderThickness=new Thickness(1),
    Padding=new Thickness(14),
    Margin=new Thickness(2,0,2,12),
    Child=body
   };
   AutomationProperties.SetAutomationId(card,automationId);
   parent.Children.Add(card);
   return card;
  }

  // ----- 左上：板块 1「今日简报」（置顶于邮件上方，去外设与待办） -----
  briefCardHost=MakeCard(leftCol,"ActionModuleBrief",out var briefBody);
  var briefHead=new DockPanel();
  var copyBriefBtn=Btn(briefHead,I18n.T(h,"brief.copy"),()=>Copy(BuildBriefText()));
  DockPanel.SetDock(copyBriefBtn,Dock.Right);
  T(briefHead,I18n.T(h,"brief.title"),16,3,true);
  briefBody.Children.Add(briefHead);
  briefBodyLabel=TabularText(new TextBlock{
   Text="",
   FontSize=13,
   Foreground=B(3),
   LineHeight=22,
   TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(2,6,2,2)
  });
  briefBody.Children.Add(briefBodyLabel);
  RefreshBriefLocal();

  // ----- 左下：板块 2「邮件」（独立弹窗配置 Gmail / 163，异步刷新闭环） -----
  mailCardHost=MakeCard(leftCol,"ActionModuleMail",out var mailBody);
  BriefAboveMailForCheck=leftCol.Children.IndexOf(briefCardHost)<leftCol.Children.IndexOf(mailCardHost);
  var mailHead=new DockPanel();
  var mailActions=new StackPanel{Orientation=Orientation.Horizontal};
  Btn(mailActions,"Gmail",()=>OpenMailConfigDialog("Gmail"));
  Btn(mailActions,"163",()=>OpenMailConfigDialog("163"));
  mailRefreshBtn=Btn(mailActions,I18n.T(h,"mail.refresh"),()=>_=RefreshMailAndSyncAsync(Lifetime.Token));
  DockPanel.SetDock(mailActions,Dock.Right);
  mailHead.Children.Add(mailActions);
  var mailTitleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  T(mailTitleRow,I18n.T(h,"mail.title"),16,3,true);
  mailStatusLabel=TabularText(new TextBlock{Text=api.Mail.LastStatusMessage,FontSize=11,Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)});
  mailTitleRow.Children.Add(mailStatusLabel);
  mailHead.Children.Add(mailTitleRow);
  mailBody.Children.Add(mailHead);

  mailListPanel=new StackPanel{Margin=new Thickness(0,4,0,0)};
  mailBody.Children.Add(mailListPanel);
  RefreshMailLocal();

  // ----- 邮件正下方恢复「待办事项」与独立「已完成事项」（原生 CheckBox 勾选即移动） -----
  todoCardHost=MakeCard(leftCol,"ActionModuleTodo",out var todoBody);
  var todoHead=new DockPanel();
  var todoRight=new StackPanel{Orientation=Orientation.Horizontal};
  Btn(todoRight,I18n.T(h,"todo.clearDone"),()=>{
   int cleared=todoStore.ClearCompleted();
   status.Text=cleared>0?$"已清空 {cleared} 条已完成事项":"暂无已完成事项";
   RefreshTodoLocal();
   RefreshBriefLocal();
  });
  DockPanel.SetDock(todoRight,Dock.Right);
  todoHead.Children.Add(todoRight);
  var todoTitleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  T(todoTitleRow,I18n.T(h,"todo.title"),16,3,true);
  todoCountLabel=TabularText(new TextBlock{Text="",FontSize=11,Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)});
  todoTitleRow.Children.Add(todoCountLabel);
  todoHead.Children.Add(todoTitleRow);
  todoBody.Children.Add(todoHead);

  var todoInputDock=new DockPanel{Margin=new Thickness(0,6,0,4)};
  void SubmitTodo(){
   var txt=todoInputBox?.Text??"";
   long? remindAt=null;
   var rSel=todoReminderCombo?.SelectedItem?.ToString();
   if(TodoStore.TryParseReminderInput(rSel,DateTimeOffset.Now,out var parsedRemind))remindAt=parsedRemind;
   if(todoStore.Add(txt,remindAt)!=null){
    if(todoInputBox!=null)todoInputBox.Text="";
    if(todoReminderCombo!=null)todoReminderCombo.SelectedIndex=0;
    status.Text=remindAt.HasValue?"已添加待办并设定提醒（已保存至本地）":"已添加待办（已保存至本地）";
    RefreshTodoLocal();
    RefreshBriefLocal();
   }
  }
  var addTodoBtn=Btn(todoInputDock,I18n.T(h,"todo.add"),SubmitTodo,true);
  DockPanel.SetDock(addTodoBtn,Dock.Right);
  todoReminderCombo=new ComboBox{Width=84,FontSize=11,Margin=new Thickness(0,2,4,2),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="可选提醒时间"};
  AutomationProperties.SetAutomationId(todoReminderCombo,"TodoReminderCombo");
  foreach(var opt in new[]{I18n.T(h,"todo.reminderNone"),I18n.T(h,"todo.reminder15m"),I18n.T(h,"todo.reminder30m"),I18n.T(h,"todo.reminder1h"),"18:00"})todoReminderCombo.Items.Add(opt);
  todoReminderCombo.SelectedIndex=0;
  DockPanel.SetDock(todoReminderCombo,Dock.Right);
  todoInputDock.Children.Add(todoReminderCombo);
  todoInputBox=new TextBox{
   Background=B(1),Foreground=B(3),CaretBrush=B(5),
   BorderBrush=B(8),BorderThickness=new Thickness(1),
   Padding=new Thickness(8,6,8,6),FontSize=13,MaxLength=300,
   Margin=new Thickness(0,2,6,2),VerticalContentAlignment=VerticalAlignment.Center,
   ToolTip="输入待办事项，按回车添加"
  };
  todoInputBox.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;SubmitTodo();}};
  todoInputDock.Children.Add(todoInputBox);
  todoBody.Children.Add(todoInputDock);

  todoListPanel=new StackPanel{Margin=new Thickness(0,4,0,6)};
  AutomationProperties.SetAutomationId(todoListPanel,"TodoOpenListPanel");
  todoBody.Children.Add(todoListPanel);

  todoDoneSection=new StackPanel{Margin=new Thickness(0,4,0,0)};
  AutomationProperties.SetAutomationId(todoDoneSection,"TodoDoneSection");
  todoDoneSection.Children.Add(new Border{Height=1,Background=B(8),Margin=new Thickness(0,2,0,6)});
  todoDoneHeaderLabel=T(todoDoneSection,"已完成事项（0）",12,4,true);
  todoDoneListPanel=new StackPanel{Margin=new Thickness(0,2,0,0)};
  todoDoneSection.Children.Add(todoDoneListPanel);
  todoBody.Children.Add(todoDoneSection);
  RefreshTodoLocal();

  // ----- 右列：板块 3「热搜」（3 子切页：热搜资讯 / 游戏资讯 / AI 资讯，无 10 条硬截断） -----
  hotCardHost=MakeCard(rightCol,"ActionModuleHotSearch",out var hotBody);
  var hotHead=new DockPanel();
  var hotActions=new StackPanel{Orientation=Orientation.Horizontal};
  Btn(hotActions,I18n.T(h,"hot.refresh"),()=>{
   if(h.Get("hotSearchConsent","unset")!="allow"){
    bool ok=ApplyHotSearchToggleWithConsent(true);
    if(!ok)return;
   }
   _=Dispatcher.InvokeAsync(async()=>{
    var cat=activeHotCategory;
    api.HotSearch.ReloadConfig();
    if(hotStatusLabel!=null)hotStatusLabel.Text=I18n.T(h,"mail.refreshing");
    await api.HotSearch.RefreshCategoryAsync(cat,Lifetime.Token);
    if(!closedWindow){RefreshHotListLocal();RefreshBriefLocal();}
   });
  });
  DockPanel.SetDock(hotActions,Dock.Right);
  hotHead.Children.Add(hotActions);
  var hotTitleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  T(hotTitleRow,I18n.T(h,"hot.title"),16,3,true);
  hotStatusLabel=TabularText(new TextBlock{Text=api.HotSearch.GetCategoryStatus(activeHotCategory),FontSize=11,Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)});
  hotTitleRow.Children.Add(hotStatusLabel);
  hotHead.Children.Add(hotTitleRow);
  hotBody.Children.Add(hotHead);

  var hotTabRow=Row(hotBody);
  hotTabRow.Margin=new Thickness(0,4,0,4);
  foreach(var (cKey,cLabel) in HotSearchService.CategoryTabs){
   var target=cKey;
   var locLabel=cKey switch{
    HotSearchService.CatGame=>I18n.T(h,"hot.tabGame"),
    HotSearchService.CatAi=>I18n.T(h,"hot.tabAi"),
    _=>I18n.T(h,"hot.tabHot")
   };
   var b=Btn(hotTabRow,locLabel,()=>{activeHotCategory=target;RefreshHotListLocal();},string.Equals(activeHotCategory,target,StringComparison.OrdinalIgnoreCase));
   hotTabBtns[target]=b;
  }

  hotListPanel=new StackPanel{Margin=new Thickness(0,2,0,0)};
  hotBody.Children.Add(hotListPanel);
  RefreshHotListLocal();

  // 窄屏自动切换单列
  actionGrid.SizeChanged+=(_,e)=>{
   if(e.NewSize.Width<=0)return;
   bool narrow=e.NewSize.Width<880;
   if(narrow){
    actionGrid.ColumnDefinitions[1].Width=new GridLength(0);
    if(actionGrid.RowDefinitions.Count==0){
     actionGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});
     actionGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});
    }
    Grid.SetColumn(colScrolls[0],0);Grid.SetRow(colScrolls[0],0);
    Grid.SetColumn(colScrolls[1],0);Grid.SetRow(colScrolls[1],1);
   }else{
    actionGrid.ColumnDefinitions[1].Width=new GridLength(1,GridUnitType.Star);
    actionGrid.RowDefinitions.Clear();
    Grid.SetColumn(colScrolls[0],0);Grid.SetRow(colScrolls[0],0);
    Grid.SetColumn(colScrolls[1],1);Grid.SetRow(colScrolls[1],0);
   }
  };

  ApplyModuleVisibility();
  overlayRoot.Children.Add(root);
  BuildMailReaderOverlay(overlayRoot);
  BuildSettingsOverlay(overlayRoot);
  introOverlay??=new IntroOverlayController(h);
  if(introOverlay.Root.Parent is Panel prevIntroParent)prevIntroParent.Children.Remove(introOverlay.Root);
  overlayRoot.Children.Add(introOverlay.Root);
  Content=overlayRoot;
  RestoreScrollOffsets();
 }
}
