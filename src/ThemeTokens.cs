using Microsoft.Win32;

internal enum ThemeMode { MonoBlackWhite, FollowSystem }
internal enum DisplayTheme { Day, Night, EyeCare }

internal sealed record ResolvedPalette(
 Color[] Swatches,
 Color AccentBadgeBg,
 Color AccentBadgeFg,
 Color MutedStatusFg,
 bool IsDark,
 bool EyeCare,
 ThemeMode EffectiveMode,
 DisplayTheme ActiveDisplayTheme=DisplayTheme.Day);

static class ThemeTokens {
 internal const double CardRadius=18;
 internal const double HardwareRadius=16;
 internal const double PillRadius=13;
 internal const double IconRadius=12;
 internal const double ButtonRadius=10;

 // 保留历史静态常量以兼容既有断言；新 UI 一律通过 ResolveBrush/ResolveBackground 读取中性三模式色板
 internal static readonly string[][] Palettes=[
  ["#E6F1F2","#F6F9FC","#DEFFFFFF","#173843","#506A74","#096E69","#D6F1E9","#B34930","#85FFFFFF"],
  ["#0B1220","#141B2D","#D9182438","#EBF4FF","#9BB0C9","#4EF0DB","#1B384A","#FF9E75","#4865EBD9"],
  ["#ECE5D5","#F5F0E3","#E8FBF8EF","#332E24","#6B614D","#3F6243","#DFE7D0","#A6452B","#90D4C8AE"]
 ];

 // 0:底背景 1:次底/输入底 2:卡片底 3:主文字 4:次文字 5:主强调(中性) 6:次按钮/高亮底 7:警示 8:边框
 static readonly string[] DayStandardSwatches=["#F2F2F7","#F2F2F7","#FFFFFF","#1C1C1E","#6E6E73","#1C1C1E","#E5E5EA","#B34A3C","#E5E5EA"];
 static readonly string[] NightStandardSwatches=["#0E0E10","#141417","#1C1C1E","#F5F5F7","#98989D","#F2F2F7","#2C2C2E","#E08578","#2C2C2E"];
 static readonly string[] EyeCareSwatches=["#F1EDE4","#EAE4D7","#FBF9F4","#24221D","#666055","#2D2A24","#E6E0D3","#9E4E40","#DDD6C7"];

 internal static int PaletteCount=>Palettes.Length;
 internal static int PaletteSwatches=>Palettes[0].Length;

 internal static int ThemeIndex(string[] themes,string activeTheme){
  var idx=Array.IndexOf(themes,activeTheme);
  return idx>=0&&idx<Palettes.Length?idx:0;
 }

 internal static Color ColorOf(string[] themes,string activeTheme,int index)=>
  (Color)ColorConverter.ConvertFromString(Palettes[ThemeIndex(themes,activeTheme)][index]);

 internal static Brush BrushOf(string[] themes,string activeTheme,int index)=>
  new SolidColorBrush(ColorOf(themes,activeTheme,index));

 internal static LinearGradientBrush BackgroundOf(string[] themes,string activeTheme)=>
  new(ColorOf(themes,activeTheme,0),ColorOf(themes,activeTheme,1),38);

 internal static ThemeMode ParseThemeMode(string? raw){
  if(string.IsNullOrWhiteSpace(raw))return ThemeMode.MonoBlackWhite;
  return string.Equals(raw.Trim(),"followsystem",StringComparison.OrdinalIgnoreCase)
   ?ThemeMode.FollowSystem
   :ThemeMode.MonoBlackWhite;
 }

 internal static DisplayTheme ParseDisplayTheme(string? raw,bool legacyEyeCare=false){
  if(!string.IsNullOrWhiteSpace(raw)){
   var s=raw.Trim();
   if(string.Equals(s,"Night",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"黑夜",StringComparison.Ordinal))
    return DisplayTheme.Night;
   if(string.Equals(s,"EyeCare",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"护眼",StringComparison.Ordinal))
    return DisplayTheme.EyeCare;
   if(string.Equals(s,"Day",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"白天",StringComparison.Ordinal))
    return DisplayTheme.Day;
  }
  return legacyEyeCare?DisplayTheme.EyeCare:DisplayTheme.Day;
 }

 internal static string DisplayThemeLabel(DisplayTheme theme)=>theme switch{
  DisplayTheme.Night=>"黑夜",
  DisplayTheme.EyeCare=>"护眼",
  _=>"白天"
 };

 static Color FromHex(string hex)=>(Color)ColorConverter.ConvertFromString(hex);

 internal static bool ReadSystemIsDark(){
  try{
   using var pers=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",false);
   return pers?.GetValue("AppsUseLightTheme") is int light&&light==0;
  }catch{
   return false;
  }
 }

 internal static ResolvedPalette ResolvePalette(ThemeMode mode,bool darkHint,bool eyeCare=false){
  if(eyeCare){
   var sw=EyeCareSwatches.Select(FromHex).ToArray();
   return new ResolvedPalette(sw,sw[5],FromHex("#FFFFFF"),sw[7],false,true,mode,DisplayTheme.EyeCare);
  }
  var baseHex=darkHint?NightStandardSwatches:DayStandardSwatches;
  var swatches=baseHex.Select(FromHex).ToArray();
  var badgeBg=swatches[5];
  var badgeFg=FromHex(darkHint?"#121212":"#FFFFFF");
  var active=darkHint?DisplayTheme.Night:DisplayTheme.Day;
  return new ResolvedPalette(swatches,badgeBg,badgeFg,swatches[7],darkHint,false,mode,active);
 }

 internal static ResolvedPalette ResolveForDisplayTheme(DisplayTheme theme)=>theme switch{
  DisplayTheme.Night=>ResolvePalette(ThemeMode.MonoBlackWhite,true,false),
  DisplayTheme.EyeCare=>ResolvePalette(ThemeMode.MonoBlackWhite,false,true),
  _=>ResolvePalette(ThemeMode.MonoBlackWhite,false,false)
 };

 internal static DisplayTheme ActiveDisplayTheme(Hub h){
  var raw=h.Get("displayTheme","");
  if(!string.IsNullOrWhiteSpace(raw))return ParseDisplayTheme(raw,false);
  if(h.Get("eyeCareMode","false")=="true")return DisplayTheme.EyeCare;
  var mode=ParseThemeMode(h.Get("themeMode","MonoBlackWhite"));
  return mode==ThemeMode.FollowSystem&&!h.Test&&ReadSystemIsDark()?DisplayTheme.Night:DisplayTheme.Day;
 }

 internal static ResolvedPalette ResolveForHub(Hub h)=>
  ResolveForDisplayTheme(ActiveDisplayTheme(h));

 internal static Brush ResolveBrush(Hub h,int index){
  var pal=ResolveForHub(h);
  return new SolidColorBrush(pal.Swatches[Math.Clamp(index,0,pal.Swatches.Length-1)]);
 }

 internal static Brush ResolveBackground(Hub h)=>
  new SolidColorBrush(ResolveForHub(h).Swatches[0]);

 internal static (Brush Bg,Brush Fg) ResolveAccentBadge(Hub h){
  var pal=ResolveForHub(h);
  return (new SolidColorBrush(pal.AccentBadgeBg),new SolidColorBrush(pal.AccentBadgeFg));
 }

 internal static ControlTemplate ButtonTemplate(){
  var tpl=new ControlTemplate(typeof(Button));
  var bd=new FrameworkElementFactory(typeof(Border));
  bd.Name="bd";
  bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(ButtonRadius));
  bd.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
  bd.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
  var cp=new FrameworkElementFactory(typeof(ContentPresenter));
  cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
  cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
  bd.AppendChild(cp);
  tpl.VisualTree=bd;
  var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
  hover.Setters.Add(new Setter(UIElement.OpacityProperty,0.90,"bd"));
  tpl.Triggers.Add(hover);
  var dis=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
  dis.Setters.Add(new Setter(UIElement.OpacityProperty,0.48,"bd"));
  tpl.Triggers.Add(dis);
  return tpl;
 }
}
