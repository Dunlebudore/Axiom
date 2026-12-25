global using System.IO;
global using System.Net.Http;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Diagnostics;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
record Job(string Id,string Text,bool Done=false);
record Mail(string Id,string From,string Title){
 public string MessageId{get;init;}="";
 public string DateText{get;init;}="";
}
record Idea(string Id,string Text,string Link,string Price);
class State {
 public bool Baseline {get;set;}
 public HashSet<string> NoticeKeys {get;set;}=[];
 public HashSet<string> Seen {get;set;}=[];
 public string SeenDay {get;set;}="";
 public Book Sync {get;set;}=new(); public List<Job> Jobs {get;set;}=[];
 public HashSet<string> Read {get;set;}=[];
 public Dictionary<string,bool> Fold {get;set;}=[];
 public List<Idea> Ideas {get;set;}=[];
 public string Day {get;set;}="";
 public string Mode {get;set;}="";
 public string Theme {get;set;}="";
 public string WeatherDay {get;set;}="";
 public string Forecast {get;set;}="";
 public string WeatherKey {get;set;}="";
 public string ActiveFeedTab {get;set;}="news";
 public Dictionary<string,string[]> Feeds {get;set;}=[];
}
partial class Hub {

 public static bool IsLab=>Layout.Lab;
 public static string Pref=>Path.Combine(Layout.Data,"preferences.md");
 public static string Shifts=>Path.Combine(Layout.Data,"shifts.local");
 public static string Store=>Path.Combine(Layout.Data,"state.dpapi");
 public readonly bool Safe;
 public readonly string[] Cycle=["白1","白2","夜","下","休1","休2"];
 public readonly string[] Modes=["工作","自由折腾","游戏","跑 AI"];
 public readonly string[] Themes=["极简毛玻璃","暗黑赛博","护眼纸感"];
 public readonly WorkModeBus ModeBus=new();
 internal readonly object SyncGate=new();
 internal event Action<string>? HardwareConsentChanged;
 public Dictionary<string,string> Config=new();
 public DateOnly Today=DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).Date);
 public State S=new();
 public bool Test;
 public string Get(string key,string fallback="")=>Config.GetValueOrDefault(key,fallback);
 public bool On(string key)=> (!Safe || key=="hardware") && Get(key)=="true";
 public string[] List(string key)=>Get(key).Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
 public int Num(string key,int fallback)=>int.TryParse(Get(key),out var n)?n:fallback;
 public string Date=>Today.ToString("yyyy-MM-dd");
 public bool Demo=>!DateOnly.TryParseExact(Get("anchor"),"yyyy-MM-dd",out _);
 public string Shift(DateOnly date){
  var change=Get("shift."+date.ToString("yyyy-MM-dd"));
  if(Cycle.Contains(change))return change;
  var anchor=DateOnly.ParseExact(Get(Demo?"demoAnchor":"anchor"),"yyyy-MM-dd",CultureInfo.InvariantCulture);
  return Cycle[((date.DayNumber-anchor.DayNumber)%6+6)%6];
 }
 public string Now=>Shift(Today);
 public bool Recovery=>Now=="下";
 public bool Rest=>Now.StartsWith("休");
 public string Mode=>S.Day==Date&&Modes.Contains(S.Mode)?S.Mode:Rest&&Modes.Contains(Get("restMode"))?Get("restMode"):"工作";
 public string Theme=>S.Day==Date&&Themes.Contains(S.Theme)?S.Theme:Get(Rest?"restTheme":"theme") is string t&&Themes.Contains(t)&&!Recovery?t:Recovery?"护眼纸感":Themes[0];
 public bool GPU=>Mode is "游戏" or "跑 AI";
 bool sessionHardwareConsent;
 string? failClosedConsent;
 internal bool ForcePersistInTest;
 internal Action<string,(string key,string value)[]> PreferenceWriter=PersistPreferences;
 bool ShouldPersist=>!Test||ForcePersistInTest;
 internal Func<DateTimeOffset> UtcClock=()=>DateTimeOffset.UtcNow;
 internal string HardwareConsentFallbackNote="";
 internal static bool TryParseUtcIso8601(string? raw,out DateTimeOffset utc){
  utc=default;
  var s=(raw??"").Trim();
  if(s==""||!Regex.IsMatch(s,@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|\+00:00)$"))return false;
  if(!DateTimeOffset.TryParse(s,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out utc))return false;
  return utc.Offset==TimeSpan.Zero;
 }
 public string GetEffectiveHardwareConsent(DateTimeOffset? atUtc=null){
  if(failClosedConsent!=null)return failClosedConsent;
  if(sessionHardwareConsent)return "session";
  var raw=Get("hardwareConsent","unset");
  if(raw=="deny")return "deny";
  if(raw=="allow"){
   var expRaw=Get("hardwareConsentExpiresAt","").Trim();
   if(expRaw=="")return "allow";
   if(!TryParseUtcIso8601(expRaw,out var expUtc))return "unset";
   if(expUtc<=(atUtc??UtcClock()))return "unset";
   return "allow";
  }
  return "unset";
 }
 public string HardwareConsent=>GetEffectiveHardwareConsent();
 public bool HasValidHardwareConsent(DateTimeOffset? atUtc=null)=>GetEffectiveHardwareConsent(atUtc) is "session" or "allow";
 public bool TryGetHardwareConsentExpiresAt(out DateTimeOffset utc)=>TryParseUtcIso8601(Get("hardwareConsentExpiresAt",""),out utc);
 public bool IsHardwareConsentExpired(DateTimeOffset? atUtc=null){
  if(sessionHardwareConsent)return false;
  if(Get("hardwareConsent","unset")=="allow"&&TryGetHardwareConsentExpiresAt(out var expUtc))return expUtc<=(atUtc??UtcClock());
  return Get("hardwareConsent","unset")=="unset"&&HardwareConsentFallbackNote=="expired";
 }
 public bool IsHardwareConsentInvalidExpiry()=>!sessionHardwareConsent&&Get("hardwareConsent","unset")=="unset"&&HardwareConsentFallbackNote=="invalid";
 public string HardwareConsentStatusText(DateTimeOffset? atUtc=null)=>GetEffectiveHardwareConsent(atUtc) switch{
  "session"=>"仅本次会话（不落盘，重启清零）",
  "allow"=>"长期允许",
  "deny"=>"已暂不读取",
  _=>IsHardwareConsentExpired(atUtc)?"待授权（已过期自动回退）":IsHardwareConsentInvalidExpiry()?"待授权（过期时间无效已回退）":"待授权"
 };
 public string HardwareConsentExpiryText(DateTimeOffset? atUtc=null)=>GetEffectiveHardwareConsent(atUtc) switch{
  "session"=>"本次运行有效（重启清零）",
  "allow"=>TryGetHardwareConsentExpiresAt(out var expUtc)?expUtc.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture)+" UTC":"长期有效（未设期限）",
  "deny"=>"未授权",
  _=>IsHardwareConsentExpired(atUtc)?"已到期回退":IsHardwareConsentInvalidExpiry()?"时间格式异常已清空":"未设置"
 };
 public bool TrySetHardwareConsent(string value,out string error,string? expiresAtUtc=null){
  error="";
  if(value=="session"){
   if(Get("hardwareConsent","unset")=="allow"&&ShouldPersist){
    try{PreferenceWriter(Pref,[("hardwareConsent","unset"),("hardwareConsentExpiresAt","")]);}
    catch{Warn.Note("preferences");error="配置落盘失败，未能切换仅本次会话";return false;}
    Config["hardwareConsent"]="unset";
    Config["hardwareConsentExpiresAt"]="";
   }else if(Get("hardwareConsent","unset")=="allow"){
    Config["hardwareConsent"]="unset";
    Config["hardwareConsentExpiresAt"]="";
   }
   failClosedConsent=null;
   sessionHardwareConsent=true;
   HardwareConsentFallbackNote="";
   HardwareConsentChanged?.Invoke("session");
   return true;
  }
  if(value is not ("unset" or "allow" or "deny")){error="授权值须为 unset/session/allow/deny";return false;}
  if(value is "unset" or "deny"){
   var target=value;
   sessionHardwareConsent=false;
   failClosedConsent=target;
   HardwareConsentFallbackNote="";
   HardwareConsentChanged?.Invoke(target);
   if(ShouldPersist){
    try{PreferenceWriter(Pref,[("hardwareConsent",target),("hardwareConsentExpiresAt","")]);}
    catch{Warn.Note("preferences");error="已停止本次硬件读取，但配置落盘失败（重启后可能恢复旧授权）";return false;}
   }
   failClosedConsent=null;
   Config["hardwareConsent"]=target;
   Config["hardwareConsentExpiresAt"]="";
   return true;
  }
  var expVal="";
  if(!string.IsNullOrWhiteSpace(expiresAtUtc)){
   if(!TryParseUtcIso8601(expiresAtUtc,out var parsed)||parsed<=UtcClock()){
    var note=TryParseUtcIso8601(expiresAtUtc,out _)?"expired":"invalid";
    sessionHardwareConsent=false;
    failClosedConsent="unset";
    HardwareConsentFallbackNote=note;
    HardwareConsentChanged?.Invoke("unset");
    if(ShouldPersist){
     try{PreferenceWriter(Pref,[("hardwareConsent","unset"),("hardwareConsentExpiresAt","")]);}
     catch{Warn.Note("preferences");error="授权期限无效且已停止读取，但配置落盘失败（重启后可能恢复旧授权）";return false;}
    }
    failClosedConsent=null;
    Config["hardwareConsent"]="unset";
    Config["hardwareConsentExpiresAt"]="";
    return true;
   }
   expVal=parsed.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture);
  }
  if(ShouldPersist){
   try{PreferenceWriter(Pref,[("hardwareConsent","allow"),("hardwareConsentExpiresAt",expVal)]);}
   catch{Warn.Note("preferences");error="配置落盘失败，未启用长期允许";return false;}
  }
  failClosedConsent=null;
  sessionHardwareConsent=false;
  HardwareConsentFallbackNote="";
  Config["hardwareConsent"]="allow";
  Config["hardwareConsentExpiresAt"]=expVal;
  HardwareConsentChanged?.Invoke("allow");
  return true;
 }
 public bool TryRevokeHardwareConsent(out string error)=>TrySetHardwareConsent("unset",out error);
 public void SetHardwareConsent(string value,string? expiresAtUtc=null)=>_=TrySetHardwareConsent(value,out _,expiresAtUtc);
 public void RevokeHardwareConsent()=>_=TryRevokeHardwareConsent(out _);
 public bool UpdatePreference(string key,string rawValue,out string reason){
  var val=(rawValue??"").Trim();
  reason="";
  switch(key){
   case "theme":
    if(!Themes.Contains(val)){reason="无效主题名称";return false;}
    SaveTheme(val);
    return true;
   case "hardwareConsent":
    return TrySetHardwareConsent(val,out reason);
   case "hardwareConsentExpiresAt":
    if(val!=""){
     if(!TryParseUtcIso8601(val,out var parsedExp)){reason="过期时间须为 UTC ISO-8601（如 2026-12-31T23:59:59Z）或留空";return false;}
     val=parsedExp.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture);
    }
    break;
   case "wallpaperEnabled":
    if(val is not ("true" or "false")){reason="开关值须为 true/false";return false;}
    if(val=="true"&&string.IsNullOrWhiteSpace(Get("wallpaperExe"))){reason="请先配置有效的 wallpaperExe";return false;}
    break;
   case "wallpaperPauseInGame":
   case "memoPillHideWhenDisabled":
   case "shiftTemplatesEnabled":
   case ModuleVisibility.KeyCommuteBar:
   case ModuleVisibility.KeyHardwareCards:
   case ModuleVisibility.KeyAudioEndpoints:
   case ModuleVisibility.KeyPeripheralBattery:
   case ModuleVisibility.KeyDiagnosticsDetail:
   case ModuleVisibility.KeyExtendedLists:
   case ModuleVisibility.KeyMailModule:
   case ModuleVisibility.KeyTodoModule:
   case ModuleVisibility.KeyHotSearchModule:
   case ModuleVisibility.KeyBriefModule:
   case "eyeCareMode":
   case "mailUseSsl":
   case "introAnimationEnabled":
   case "weatherRegionPrompted":
   case "globalHotkeyEnabled":
   case "firstRunCompleted":
    if(val is not ("true" or "false")){reason="开关值须为 true/false";return false;}
    break;
   case "networkConsent":
   case "aiQuotaConsent":
    if(val is not ("unset" or "allow" or "deny")){reason="授权值须为 unset/allow/deny";return false;}
    break;
   case "mailProtocol":
    if(val is not ("IMAP" or "POP3" or "SMTP")){reason="协议仅支持 IMAP / POP3 / SMTP";return false;}
    break;
   case "aiQuotaCustomPath":
    if(!AiQuotaService.ValidateCustomPath(this,val,out var normAiPath,out var aiPathReason,out _)){
     reason=aiPathReason;
     return false;
    }
    val=normAiPath;
    break;
   case "displayTheme":
    if(val is not ("Day" or "Night" or "EyeCare")){reason="主题仅支持 Day / Night / EyeCare";return false;}
    break;
   case "language":
    if(!I18n.SupportedCodes.Contains(val,StringComparer.Ordinal)){reason="语言仅支持 zh-CN / zh-TW / en-US / ja-JP";return false;}
    break;
   case "introCustomPath":
    if(val!=""){
     var introCheck=IntroSplash.ValidateCustomAsset(this,val);
     if(introCheck.Status is IntroAssetStatus.PathBlocked or IntroAssetStatus.UnsupportedFormat or IntroAssetStatus.FileTooLarge){
      reason=introCheck.Reason;
      return false;
     }
     if(introCheck.Status==IntroAssetStatus.CustomImageReady)val=introCheck.ResolvedPath;
    }
    break;
   case "weatherConsent":
   case "hotSearchConsent":
    if(val is not ("unset" or "allow" or "deny")){reason="授权值须为 unset/allow/deny";return false;}
    break;
   case "weatherCity":
    if(val.Length is 0 or >40||val.Any(char.IsControl)){reason="城市名称须为 1–40 个字符";return false;}
    break;
   case "weatherLat":
    if(!double.TryParse(val,NumberStyles.Float,CultureInfo.InvariantCulture,out var wLat)||Math.Abs(wLat)>90){reason="纬度范围须为 -90..90";return false;}
    val=wLat.ToString("0.####",CultureInfo.InvariantCulture);
    break;
   case "weatherLon":
    if(!double.TryParse(val,NumberStyles.Float,CultureInfo.InvariantCulture,out var wLon)||Math.Abs(wLon)>180){reason="经度范围须为 -180..180";return false;}
    val=wLon.ToString("0.####",CultureInfo.InvariantCulture);
    break;
   case "themeMode":
    if(!string.Equals(val,"MonoBlackWhite",StringComparison.OrdinalIgnoreCase)&&!string.Equals(val,"FollowSystem",StringComparison.OrdinalIgnoreCase)){
     reason="主题模式仅支持 MonoBlackWhite / FollowSystem";
     return false;
    }
    val=ThemeTokens.ParseThemeMode(val).ToString();
    break;
   case "mailProvider":
    if(val is not ("Gmail" or "163" or "QQ" or "Custom")){reason="邮箱类型须为 Gmail / 163 / QQ / Custom";return false;}
    break;
   case "mailAddress":
    if(val!=""&&(val.Length>120||val.Any(char.IsControl)||!Regex.IsMatch(val,@"^[^@\s]+@[^@\s]+\.[^@\s]+$"))){reason="邮箱地址格式无效";return false;}
    break;
   case "mailImapHost":
    if(val!=""&&(val.Length>120||!Uri.CheckHostName(val).Equals(UriHostNameType.Dns)||val.Equals("localhost",StringComparison.OrdinalIgnoreCase))){reason="IMAP 主机须为合法 DNS 域名";return false;}
    break;
   case "mailImapPort":
    if(!int.TryParse(val,out var port)||port is <1 or >65535){reason="IMAP 端口范围须为 1–65535";return false;}
    val=port.ToString();
    break;
   case "batteryMonitorExe":
    if(val!=""){
     try{val=PeripheralBatteryService.MonitorPath(this,val);}
     catch{reason="仅允许本机 D 盘 BatteryHub.exe 路径";return false;}
    }
    break;
   case "hardwareTimeoutMs":
    if(!int.TryParse(val,out var ms)||ms<1000||ms>15000){reason="超时范围须为 1000–15000 ms";return false;}
    val=ms.ToString();
    break;
   case "wechatBotImportDir":
   case "feedExportDir":
    if(val!=""){
     try{val=PathOK(val,true);}
     catch{reason="仅允许本机 C/D 非屏蔽普通目录";return false;}
    }
    break;
   default:
    reason="不支持的配置项";
    return false;
  }
  if(ShouldPersist){
   try{PreferenceWriter(Pref,[(key,val)]);}
   catch{reason="配置写入失败";return false;}
  }
  Config[key]=val;
  return true;
 }
 public void SetMode(string mode){
  var prev=Mode;
  if(S.Day!=Date)S.Theme="";
  S.Day=Date;
  S.Mode=mode;
  ModeBus.Publish(prev,Mode);
 }
 internal void NormalizeState(){
  S.Fold??=[];
  S.NoticeKeys??=[];
  S.Seen??=[];
  S.Jobs??=[];
  S.Read??=[];
  S.Ideas??=[];
  S.Feeds??=[];
  S.Sync??=new();
 }
 public bool IsFolded(string key,bool defaultCollapsed=false)=>(S.Fold??=[]).GetValueOrDefault(key,defaultCollapsed);
 public void SetFolded(string key,bool collapsed){(S.Fold??=[])[key]=collapsed;Save();}
 public void ToggleFold(string key,bool defaultCollapsed=false)=>SetFolded(key,!IsFolded(key,defaultCollapsed));
 public void ResetFolds(){(S.Fold??=[]).Clear();Save();}
 internal static void PersistPreferences(string prefPath,params (string key,string value)[] updates){
  if(updates.Length==0)return;
  lock(Atomic.Gate){
   Layout.Check(prefPath);
   var raw=File.Exists(prefPath)?File.ReadAllText(prefPath,new System.Text.UTF8Encoding(false,true)).TrimStart('\uFEFF'):"";
   var nl=raw.Contains("\r\n")?"\r\n":"\n";
   var normalized=raw.Replace("\r\n","\n");
   var lines=normalized==""?new List<string>():normalized.TrimEnd('\n').Split('\n').ToList();
   foreach(var (key,value) in updates){
    bool updated=false;
    for(int i=0;i<lines.Count;i++){
     var t=lines[i].TrimStart();
     if(t.StartsWith('#')||!lines[i].Contains('='))continue;
     if(lines[i].Split('=',2)[0].Trim()==key){
      if(!updated){lines[i]=key+"="+value;updated=true;}
      else{lines.RemoveAt(i);i--;}
     }
    }
    if(!updated)lines.Add(key+"="+value);
   }
   var content=string.Join(nl,lines);
   if(!content.EndsWith(nl))content+=nl;
   Atomic.Text(prefPath,content);
  }
 }
 internal static void PersistPreference(string prefPath,string key,string value)=>PersistPreferences(prefPath,(key,value));
 public void SaveTheme(string theme){
  if(S.Day!=Date)S.Mode="";
  S.Day=Date;
  if(theme=="班次自动"){S.Theme="";return;}
  if(!Themes.Contains(theme))return;
  if(!Test)PersistPreference(Pref,"theme",theme);
  S.Theme=theme;
  Config["theme"]=theme;
 }
 public bool Visible(string text){
  var m=Regex.Matches(text,@"#(白1|白2|夜|下|休1|休2)(?!\d)");
  return m.Count==0||m.Any(x=>x.Groups[1].Value==Now);
 }
 public static bool Urgent(string text)=>text.Contains("#紧急")||text.StartsWith('!');
 public static Idea ParseIdea(string id,string text){
  var link=Regex.Match(text,@"https?://[^\s]+").Value;
  var price=Regex.Match(text,@"(?:[¥￥]\s*\d+(?:\.\d+)?|\d+(?:\.\d+)?元)").Value;
  return new(id,text,link,price);
 }
 public void Toggle(Job j){
  lock(SyncGate){
   if(j.Id.StartsWith("cloud:")){
    var row=S.Sync.Rows[j.Id[6..]];
    S.Sync.Edit(row with {done=!j.Done,updatedAt=Book.Now});
   }
   S.Jobs[S.Jobs.IndexOf(j)]=j with{Done=!j.Done};Save();
  }
 }
 public void Add(string text){
  lock(SyncGate){
   if(text.StartsWith("#同步 ")&&On("syncEnabled")){
    var value=text[4..].Trim();var row=new Row08(Guid.NewGuid().ToString(),Book.Now,false,"待办",value,false,"desktop");
    S.Sync.Edit(row);S.Jobs.Insert(0,new("cloud:"+row.id,value));Save();return;
   }
   if(string.IsNullOrWhiteSpace(text))return;
   var id=Guid.NewGuid().ToString("N");
   if(text.Contains("#折腾"))S.Ideas.Insert(0,ParseIdea(id,text));else S.Jobs.Insert(0,new(id,text.Trim()));
   Save();
  }
 }
 public void ConvertMail(Mail m){
  if(!CanConvert(m))return;
  lock(SyncGate){
   if(S.Read.Add(m.Id))S.Jobs.Insert(0,new(m.Id,"#紧急 "+m.Title));
   Save();
  }
 }
 public Mail[] Mailbox=[new("m1","team@example.invalid","确认交班培训时间"),new("m2","office@example.invalid","核对本周材料清单"),new("m3","news@example.invalid","本周工具更新")];
 public IEnumerable<Mail> Important=>Mailbox.Where(m=>Active(m)&&ImportantMail(m));
 public string PathOK(string p,bool folder=false,Func<string,FileAttributes>? getAttributes=null){
  if(!Regex.IsMatch(p,@"^[CDcd]:\\")||p.Contains('/')||p[2..].Contains(':')||List("blockedDrives").Contains(p[..1].ToUpperInvariant()))throw new IOException("仅允许本机 C/D 普通路径");
  var f=Path.GetFullPath(p);
  foreach(var seg in f[3..].Split('\\'))if(seg.EndsWith(' ')||seg.EndsWith('.'))throw new IOException();
  var cur=f[..3];
  var attrFn=getAttributes??File.GetAttributes;
  foreach(var part in f[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries)){
   cur=Path.Combine(cur,part);
   if(attrFn(cur).HasFlag(FileAttributes.ReparsePoint))throw new IOException("禁止重定向路径");
  }
  if(folder?!Directory.Exists(f):!File.Exists(f))throw new IOException("路径不可用");
  return f;
 }
 public Hub(bool test=false,bool safe=false){
  Safe=safe;if(!test)Mailbox=[];
  Test=test;
  Config=Settings.Load(this); if(!test)LoadState();
  else if(test){ S.Jobs=[new("demo1","#紧急 确认今日交接清单"),new("demo2","#休1 整理桌面设备"),new("demo3","复盘本周学习笔记")]; }
 }
 public void Swap(DateOnly day,string shift){
  if(!Cycle.Contains(shift)&&shift!="自动")throw new InvalidDataException();
  string key="shift."+day.ToString("yyyy-MM-dd");
  if(!Test){Layout.Check(Shifts);Atomic.Text(Shifts,(File.Exists(Shifts)?File.ReadAllText(Shifts):"")+Environment.NewLine+key+"="+shift+Environment.NewLine);}
  Config[key]=shift;
  if(day==Today)S.Day="";
  Save();
 }
}












