using System.Globalization;
using System.Reflection;

internal enum AppLanguage { ZhCN, ZhTW, EnUS, JaJP }

internal static class I18n {
 internal static readonly AppLanguage[] AllLanguages=[
  AppLanguage.ZhCN,
  AppLanguage.ZhTW,
  AppLanguage.EnUS,
  AppLanguage.JaJP
 ];

 internal static readonly string[] SupportedCodes=["zh-CN","zh-TW","en-US","ja-JP"];

 static readonly Dictionary<AppLanguage,Dictionary<string,string>> Packs=LoadAllPacks();

 static Dictionary<AppLanguage,Dictionary<string,string>> LoadAllPacks(){
  var map=new Dictionary<AppLanguage,Dictionary<string,string>>();
  var asm=Assembly.GetExecutingAssembly();
  foreach(var lang in AllLanguages){
   var code=ToCode(lang);
   var resName=$"lang.{code}.json";
   try{
    using var stream=asm.GetManifestResourceStream(resName);
    if(stream==null){map[lang]=[];continue;}
    var dict=JsonSerializer.Deserialize<Dictionary<string,string>>(stream);
    map[lang]=dict??[];
   }catch{
    map[lang]=[];
   }
  }
  return map;
 }

 internal static string ToCode(AppLanguage lang)=>lang switch{
  AppLanguage.ZhTW=>"zh-TW",
  AppLanguage.EnUS=>"en-US",
  AppLanguage.JaJP=>"ja-JP",
  _=>"zh-CN"
 };

 internal static string DisplayName(AppLanguage lang)=>lang switch{
  AppLanguage.ZhTW=>"繁體中文",
  AppLanguage.EnUS=>"English",
  AppLanguage.JaJP=>"日本語",
  _=>"简体中文"
 };

 internal static AppLanguage Parse(string? raw){
  var s=(raw??"").Trim();
  if(string.Equals(s,"zh-TW",StringComparison.OrdinalIgnoreCase)
   ||string.Equals(s,"zh-Hant",StringComparison.OrdinalIgnoreCase)
   ||string.Equals(s,"zh-HK",StringComparison.OrdinalIgnoreCase)
   ||string.Equals(s,"zh-MO",StringComparison.OrdinalIgnoreCase)
   ||string.Equals(s,"繁體中文",StringComparison.Ordinal))return AppLanguage.ZhTW;
  if(s.StartsWith("en",StringComparison.OrdinalIgnoreCase)
   ||string.Equals(s,"English",StringComparison.OrdinalIgnoreCase))return AppLanguage.EnUS;
  if(s.StartsWith("ja",StringComparison.OrdinalIgnoreCase)
   ||string.Equals(s,"日本語",StringComparison.Ordinal))return AppLanguage.JaJP;
  return AppLanguage.ZhCN;
 }

 internal static AppLanguage DetectSystemLanguage(CultureInfo? culture=null){
  var name=(culture??CultureInfo.CurrentUICulture).Name;
  if(name.StartsWith("ja",StringComparison.OrdinalIgnoreCase))return AppLanguage.JaJP;
  if(name.StartsWith("en",StringComparison.OrdinalIgnoreCase))return AppLanguage.EnUS;
  if(name.StartsWith("zh-TW",StringComparison.OrdinalIgnoreCase)
   ||name.StartsWith("zh-HK",StringComparison.OrdinalIgnoreCase)
   ||name.StartsWith("zh-MO",StringComparison.OrdinalIgnoreCase)
   ||name.Contains("Hant",StringComparison.OrdinalIgnoreCase))return AppLanguage.ZhTW;
  return AppLanguage.ZhCN;
 }

 internal static AppLanguage ActiveLanguage(Hub h)=>Parse(h.Get("language","zh-CN"));

 internal static string T(AppLanguage lang,string key,params object[] args){
  string? val=null;
  if(Packs.TryGetValue(lang,out var dict)&&dict.TryGetValue(key,out var found)&&!string.IsNullOrEmpty(found)){
   val=found;
  }else if(Packs.TryGetValue(AppLanguage.ZhCN,out var fb)&&fb.TryGetValue(key,out var fbVal)&&!string.IsNullOrEmpty(fbVal)){
   val=fbVal;
  }
  if(val==null)return key;
  if(args.Length==0)return val;
  try{return string.Format(CultureInfo.InvariantCulture,val,args);}catch{return val;}
 }

 internal static string T(Hub h,string key,params object[] args)=>T(ActiveLanguage(h),key,args);

 internal static string DisplayThemeLabel(Hub h,DisplayTheme theme)=>theme switch{
  DisplayTheme.Night=>T(h,"theme.night"),
  DisplayTheme.EyeCare=>T(h,"theme.eyeCare"),
  _=>T(h,"theme.day")
 };

 internal static string WindowTitle(Hub h){
  var baseTitle=$"{T(h,"app.full")} · v{Brand.Version}";
  return h.Safe?$"{baseTitle} · {T(h,"app.safeMode")}":baseTitle;
 }

 internal static string FormatDate(DateTime localDt,AppLanguage lang)=>lang switch{
  AppLanguage.EnUS=>localDt.ToString("yyyy-MM-dd ddd",CultureInfo.InvariantCulture),
  AppLanguage.JaJP=>$"{localDt:yyyy年MM月dd日} ({localDt.DayOfWeek switch{
   DayOfWeek.Monday=>"月",
   DayOfWeek.Tuesday=>"火",
   DayOfWeek.Wednesday=>"水",
   DayOfWeek.Thursday=>"木",
   DayOfWeek.Friday=>"金",
   DayOfWeek.Saturday=>"土",
   _=>"日"
  }})",
  _=>$"{localDt:yyyy年MM月dd日} 星期{localDt.DayOfWeek switch{
   DayOfWeek.Monday=>"一",
   DayOfWeek.Tuesday=>"二",
   DayOfWeek.Wednesday=>"三",
   DayOfWeek.Thursday=>"四",
   DayOfWeek.Friday=>"五",
   DayOfWeek.Saturday=>"六",
   _=>"日"
  }}"
 };

 internal static int PackKeyCount(AppLanguage lang)=>Packs.TryGetValue(lang,out var d)?d.Count:0;

 internal static bool VerifyAllPacksComplete(out string error){
  error="";
  if(!Packs.TryGetValue(AppLanguage.ZhCN,out var zh)||zh.Count<50){
   error="zh-CN 语言包未加载或条目不足";
   return false;
  }
  var baseKeys=zh.Keys.ToHashSet(StringComparer.Ordinal);
  foreach(var lang in AllLanguages){
   if(!Packs.TryGetValue(lang,out var d)||d.Count==0){
    error=$"{ToCode(lang)} 语言包缺失";
    return false;
   }
   var missing=baseKeys.Where(k=>!d.ContainsKey(k)||string.IsNullOrWhiteSpace(d[k])).ToArray();
   if(missing.Length>0){
    error=$"{ToCode(lang)} 缺失或空键值：{string.Join(",",missing.Take(5))}";
    return false;
   }
   var extra=d.Keys.Where(k=>!baseKeys.Contains(k)).ToArray();
   if(extra.Length>0){
    error=$"{ToCode(lang)} 存在多余键值：{string.Join(",",extra.Take(5))}";
    return false;
   }
  }
  return true;
 }
}
