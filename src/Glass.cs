using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using Line=System.Windows.Shapes.Path;

partial class Window09 {
 static Brush Hex(string c)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
 static string Level(int n)=>n>50?"#34D399":n>15?"#FBBF24":"#F87171";
 static Line Stroke(string d,Brush ink,double width=1.75)=>new(){
  Data=Geometry.Parse(d),Stroke=ink,StrokeThickness=width,StrokeLineJoin=PenLineJoin.Round,
  StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
 static Border Cell(int percent,bool charging){
  if(percent is <0 or >100)throw new ArgumentOutOfRangeException();
  var ink=Hex(Level(percent));
  var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
  var dark=Hex("#112F34");
  if(charging)row.Children.Add(new Line{Data=Geometry.Parse("M7 0 L0 8 H4 L3 14 L11 5 H7 Z"),Fill=dark,Margin=new Thickness(0,0,3,0),VerticalAlignment=VerticalAlignment.Center});
  var pct=new TextBlock{Text=percent+"%",FontFamily=new FontFamily("Segoe UI"),FontWeight=FontWeights.Bold,FontSize=12,Foreground=dark,VerticalAlignment=VerticalAlignment.Center};
  Typography.SetNumeralAlignment(pct,FontNumeralAlignment.Tabular);
  row.Children.Add(pct);
  var fill=new Border{Child=row,Width=(charging?52:42)+(charging?24:34)*percent/100d,CornerRadius=new CornerRadius(10),Background=ink,HorizontalAlignment=HorizontalAlignment.Left};
  return new Border{Width=80,Height=22,CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1),Padding=new Thickness(1.5),Child=fill,
   Background=Hex("#26526A73"),BorderBrush=percent<=15?Hex("#F87171"):percent<20?Hex("#FBBF24"):Hex("#60829D9C"),ToolTip=charging?"正在充电":percent<20?"低电量 (<20%)":"剩余电量"};
 }

 StackPanel mouseSlot=new(),systemSlot=new();
 DisplayInfo? displayInfo;
 string mouseModel="";
 bool mouseDetected;
 AudioSnapshot audioSnapshot=AudioSnapshot.Empty;
 TextBlock? displayMeta,mouseModelText,speakerMeta,micMeta;
 Border? speakerCard,micCard;
 Border? speakerDefaultBadge,micDefaultBadge;
 StackPanel? audioExtendedPanel;
 StackPanel? aboutDiagPanel;
 Button? aboutDiagToggle;
 Action? fillAboutDiag;
 bool aboutDiagClosed;

 Border? mailCardHost,todoCardHost,hotCardHost,briefCardHost;
 StackPanel? hardwareDetailPanel;
 Button? hardwareExpandBtn;
 bool hardwareExpanded;
 TextBlock? boardBiosSummaryLabel;
 TextBlock? hardwarePowerLabel;
 StackPanel? audioStripHost;
 StackPanel? batteryExtraHost;

 internal ModuleVisibility ModuleVisibilityForCheck=>ModuleVisibility.FromHub(h);
 internal ThemeMode ThemeModeForCheck=>ThemeTokens.ParseThemeMode(h.Get("themeMode","MonoBlackWhite"));
 internal Visibility HardwareVisibilityForCheck=>core.Visibility;
 internal Visibility HardwareDetailVisibilityForCheck=>hardwareDetailPanel?.Visibility??Visibility.Collapsed;
 internal bool IsHardwareExpandedForCheck=>hardwareExpanded;
 internal Visibility AudioVisibilityForCheck=>audioStripHost?.Visibility??Visibility.Collapsed;
 internal Visibility PeripheralVisibilityForCheck=>mouseSlot.Visibility;
 internal Visibility ExtendedListsVisibilityForCheck=>audioExtendedPanel?.Visibility??Visibility.Collapsed;
 internal Visibility MailModuleVisibilityForCheck=>mailCardHost?.Visibility??Visibility.Collapsed;
 internal Visibility TodoModuleVisibilityForCheck=>todoCardHost?.Visibility??Visibility.Collapsed;
 internal Visibility HotSearchModuleVisibilityForCheck=>hotCardHost?.Visibility??Visibility.Collapsed;
 internal Visibility BriefModuleVisibilityForCheck=>briefCardHost?.Visibility??Visibility.Collapsed;
 internal bool IsDiagCollapsedForCheck=>aboutDiagClosed;
 internal bool HasDefaultAudioBadgeForCheck=>speakerDefaultBadge!=null&&micDefaultBadge!=null;

 internal bool ToggleHardwareExpandForCheck(){
  hardwareExpanded=!hardwareExpanded;
  ApplyHardwareExpandLocal();
  return hardwareExpanded;
 }

 void ApplyHardwareExpandLocal(){
  if(hardwareDetailPanel!=null)hardwareDetailPanel.Visibility=hardwareExpanded?Visibility.Visible:Visibility.Collapsed;
  if(hardwareExpandBtn!=null)hardwareExpandBtn.Content=hardwareExpanded?I18n.T(h,"hw.collapse"):I18n.T(h,"hw.expand");
 }

 internal bool ToggleModuleForCheck(string key){
  bool def=key is not (ModuleVisibility.KeyDiagnosticsDetail or ModuleVisibility.KeyExtendedLists);
  bool next=h.Get(key,def?"true":"false")!="true";
  h.Config[key]=next?"true":"false";
  ApplyModuleVisibility();
  return next;
 }

 void ApplyModuleVisibility(){
  var mv=ModuleVisibility.FromHub(h);
  core.Visibility=mv.HardwareCards?Visibility.Visible:Visibility.Collapsed;
  if(audioStripHost!=null)audioStripHost.Visibility=mv.AudioEndpoints?Visibility.Visible:Visibility.Collapsed;
  if(speakerCard!=null)speakerCard.Visibility=mv.AudioEndpoints?Visibility.Visible:Visibility.Collapsed;
  if(micCard!=null)micCard.Visibility=mv.AudioEndpoints?Visibility.Visible:Visibility.Collapsed;
  mouseSlot.Visibility=mv.PeripheralBattery&&mouseSlot.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
  if(batteryExtraHost!=null)batteryExtraHost.Visibility=mv.PeripheralBattery&&badges.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
  if(audioExtendedPanel!=null)audioExtendedPanel.Visibility=mv.ExtendedLists?Visibility.Visible:Visibility.Collapsed;
  if(mailCardHost!=null)mailCardHost.Visibility=mv.MailModule?Visibility.Visible:Visibility.Collapsed;
  if(todoCardHost!=null)todoCardHost.Visibility=mv.TodoModule?Visibility.Visible:Visibility.Collapsed;
  if(hotCardHost!=null)hotCardHost.Visibility=mv.HotSearchModule?Visibility.Visible:Visibility.Collapsed;
  if(briefCardHost!=null)briefCardHost.Visibility=mv.BriefModule?Visibility.Visible:Visibility.Collapsed;
  if(aboutDiagPanel!=null&&aboutDiagToggle!=null){
   bool targetClosed=h.IsFolded("about.diag",!mv.DiagnosticsDetail);
   if(targetClosed!=aboutDiagClosed){
    aboutDiagClosed=targetClosed;
    aboutDiagToggle.Content=aboutDiagClosed?"展开诊断":"收起诊断";
    fillAboutDiag?.Invoke();
   }
  }
 }

 static bool Mouse(string name)=>Regex.IsMatch(name,@"\bmouse\b|鼠标|DeathAdder|Viper|Basilisk|Superlight",RegexOptions.IgnoreCase);
 static string ShortDisplayLabel(DisplayInfo? info){
  if(info==null)return "--";
  var name=info.Name.Replace("HEC ","",StringComparison.OrdinalIgnoreCase).Trim();
  return info.RefreshHz>0?$"{name} {info.RefreshHz}Hz":name;
 }
 static string ShortMouseLabel(string? model){
  if(string.IsNullOrWhiteSpace(model))return "--";
  var s=model.Trim();
  if(s.Contains("DeathAdder V4 Pro",StringComparison.OrdinalIgnoreCase))return "V4 Pro";
  return s.Length>24?s[..24]:s;
 }

 void UpdateDisplayCard(){
  if(displayMeta!=null)displayMeta.Text=ShortDisplayLabel(displayInfo);
  if(displayMeta!=null)displayMeta.ToolTip=DisplayProbe.FormatTooltip(displayInfo);
 }
 void UpdateMouseCard(){
  if(mouseModelText!=null){
   var bhMouse=accessories.FirstOrDefault(b=>Mouse(b.Name)&&b.Connected&&b.Source.Equals("BatteryHub",StringComparison.OrdinalIgnoreCase));
   var nativeName=!string.IsNullOrWhiteSpace(mouseModel)?mouseModel:sampler.Current?.MouseName;
   var (resolved,tier)=PeripheralBatteryService.ResolveMouseNameThreeTier(bhMouse,nativeName,null,mouseDetected||accessories.Any(b=>Mouse(b.Name)));
   mouseModelText.Text=ShortMouseLabel(resolved);
   mouseModelText.ToolTip=string.IsNullOrWhiteSpace(resolved)
    ?"指向设备 · 未检测到物理无线鼠标"
    :$"指向设备 · {resolved}（优先级 {tier}）· HID 热插拔监听 (300ms)";
  }
 }
 void UpdateAudioCards(){
  if(speakerMeta!=null)speakerMeta.Text=AudioEndpointWatcher.FormatEndpointLabel(audioSnapshot.DefaultRenderName);
  if(speakerCard!=null)speakerCard.ToolTip=AudioEndpointWatcher.FormatEndpointTooltip("音频输出",audioSnapshot.DefaultRenderName,audioSnapshot.RenderEndpoints);
  if(micMeta!=null)micMeta.Text=AudioEndpointWatcher.FormatEndpointLabel(audioSnapshot.DefaultCaptureName);
  if(micCard!=null)micCard.ToolTip=AudioEndpointWatcher.FormatEndpointTooltip("音频输入",audioSnapshot.DefaultCaptureName,audioSnapshot.CaptureEndpoints);
  audioWatcher?.UpdateCounts(audioSnapshot);
  if(audioExtendedPanel!=null){
   audioExtendedPanel.Children.Clear();
   var extras=audioSnapshot.RenderEndpoints.Where(e=>!e.IsDefault)
    .Select(e=>(Flow:"输出",Info:e))
    .Concat(audioSnapshot.CaptureEndpoints.Where(e=>!e.IsDefault).Select(e=>(Flow:"输入",Info:e)))
    .ToList();
   if(extras.Count==0){
    var emptyTb=T(audioExtendedPanel,"扩展音频端点 · 暂无其他端点",11,4);
    emptyTb.Opacity=0.68;
   }else{
    foreach(var item in extras){
     var tb=T(audioExtendedPanel,$"扩展{item.Flow} · {item.Info.FriendlyName}{(item.Info.IsActive?"":" (未激活)")}",11,4);
     tb.Opacity=item.Info.IsActive?0.68:0.42;
     tb.Margin=new Thickness(3,1,3,1);
    }
   }
  }
 }

 internal string DisplayMetaTextForCheck=>displayMeta?.Text??"";
 internal string MouseModelTextForCheck=>mouseModelText?.Text??"";
 internal string SpeakerMetaTextForCheck=>speakerMeta?.Text??"";
 internal string MicMetaTextForCheck=>micMeta?.Text??"";
 internal void ApplyDisplayForCheck(DisplayInfo? info){displayInfo=info;UpdateDisplayCard();}
 internal void ApplyMouseHotplugForCheck(string model,Battery[]? next=null){mouseModel=model??"";if(next!=null)accessories=next;UpdateMouseCard();ShowBattery();}
 internal void ApplyAudioForCheck(AudioSnapshot? snapshot){audioSnapshot=snapshot??AudioSnapshot.Empty;UpdateAudioCards();}

 void ShowBattery(){
  mouseSlot.Children.Clear();
  badges.Children.Clear();
  var mv=ModuleVisibility.FromHub(h);
  var mouse=accessories.FirstOrDefault(b=>Mouse(b.Name));
  if(mouse==null){
   // 未运行 BatteryHub 且无蓝牙鼠标电量时静默隐藏，不报红、不留 "--"
   mouseSlot.Visibility=Visibility.Collapsed;
  }else{
   mouseSlot.Visibility=mv.PeripheralBattery?Visibility.Visible:Visibility.Collapsed;
   var cell=Cell(mouse.Percent,!mouse.IsStale&&mouse.IsCharging);
   cell.Margin=new Thickness(4,0,0,0);
   if(mouse.SampleTime is {} sample)cell.ToolTip=$"{mouse.Source} · {sample.LocalDateTime:HH:mm:ss} · {cell.ToolTip}";
   mouseSlot.Children.Add(cell);
   if(mouse.IsStale){
    cell.Opacity=.65;
    var staleTb=TabularText(new TextBlock{Text=$" 上次 {mouse.SampleTime?.LocalDateTime:MM/dd HH:mm}",Foreground=B(4),FontSize=11,VerticalAlignment=VerticalAlignment.Center});
    staleTb.MinHeight=18;
    mouseSlot.Children.Add(staleTb);
   }
  }
  foreach(var b in accessories.Where(b=>!Mouse(b.Name)&&!b.IsStale)){
   T(badges,(Regex.IsMatch(b.Name,"keyboard|键盘",RegexOptions.IgnoreCase)?"键盘 · ":Regex.IsMatch(b.Name,"gamepad|controller|手柄",RegexOptions.IgnoreCase)?"手柄 · ":"")+(b.Name.Length>16?b.Name[..16]+"…":b.Name),11,4);
   badges.Children.Add(Cell(b.Percent,b.Charging));
  }
  if(batteryExtraHost!=null)batteryExtraHost.Visibility=mv.PeripheralBattery&&badges.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
  UpdateMouseCard();
  if(!h.Test&&h.On("hardware")&&h.HasValidHardwareConsent()){
   foreach(var low in accessories.Where(PeripheralBatteryService.IsLowBatteryAlert)){
    notifier.TryNotify(
     "low-bat:"+low.Name,
     "源节点 · 外设低电量提醒",
     $"{low.Name} 剩余电量 {low.Percent}%（低于 20%），请及时充电。",
     isWarning:true,
     throttle:TimeSpan.FromMinutes(30));
   }
  }
 }

 int lastSys=-1;
 void SystemCell(){
  if(!h.On("hardware")||!h.HasValidHardwareConsent()){
   var stateKey=!h.On("hardware")?1024:h.HardwareConsent=="deny"?1025:1026;
   if(lastSys==stateKey)return;
   lastSys=stateKey;
   systemSlot.Children.Clear();
   systemSlot.Visibility=Visibility.Collapsed;
   power.ToolTip=null;
   power.Text=!h.On("hardware")?"电源未启用":h.HardwareConsent=="deny"?"电源已停读":"电源待授权";
   if(hardwarePowerLabel!=null){hardwarePowerLabel.Text=power.Text;hardwarePowerLabel.Visibility=Visibility.Visible;}
   return;
  }
  bool good=GetSystemPowerStatus(out var p)&&p.Percent<=100&&p.Flag!=255&&(p.Flag&128)==0;
  var key=good?p.Percent+((p.Flag&8)!=0?128:0):512;
  if(lastSys==key)return;
  lastSys=key;
  systemSlot.Children.Clear();
  power.Text=good?"本机":p.AC==1?"交流供电":"电源待验";
  if(good){
   systemSlot.Visibility=Visibility.Visible;
   systemSlot.Children.Add(Cell(p.Percent,(p.Flag&8)!=0));
   if(hardwarePowerLabel!=null){hardwarePowerLabel.Text=power.Text;hardwarePowerLabel.Visibility=Visibility.Visible;}
  }else{
   // 台式机无电池自动隐藏，不报红、不留占位
   systemSlot.Visibility=Visibility.Collapsed;
   if(hardwarePowerLabel!=null){hardwarePowerLabel.Text="";hardwarePowerLabel.Visibility=Visibility.Collapsed;}
  }
 }

 internal static void GlassTests(Action<bool,string> check){
  check(Level(51)=="#34D399"&&Level(50)=="#FBBF24"&&Level(20)=="#FBBF24"&&Level(16)=="#FBBF24"&&Level(15)=="#F87171","battery boundaries");
  check(((Border)Cell(74,false).Child).Width>((Border)Cell(15,false).Child).Width&&((TextBlock)((StackPanel)((Border)Cell(74,false).Child).Child).Children[0]).Text=="74%","inline battery label + fill");
  check(Mouse("Wireless Mouse")&&!Mouse("Wireless Keyboard"),"generic mouse");
  check(((StackPanel)((Border)Cell(15,true).Child).Child).Children.Count==2,"charge glyph");
 }

 // 已取消 --preview 截图，保留只读空入口以防误调用
 internal static int Preview(Hub h)=>0;
}
