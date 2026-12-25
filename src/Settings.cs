using System.Globalization;
using System.Security.Cryptography;
using System.Text;
static class Settings {
 public static string Secret(Hub h,string field,string variable){
  var path=h.Get(field);
  if(path=="")return Environment.GetEnvironmentVariable(variable) is {Length:>0} value?value:throw new InvalidDataException();
  var secretPath=h.PathOK(path);
  if(!secretPath.StartsWith(Path.Combine(Layout.Data,"credentials")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException();
  var raw=File.ReadAllBytes(secretPath);
  var clear=ProtectedData.Unprotect(raw,null,DataProtectionScope.CurrentUser);
  try{return Encoding.UTF8.GetString(clear);}finally{CryptographicOperations.ZeroMemory(clear);}
 }
 public static Dictionary<string,string> Load(Hub h,string[]? lines=null){
  h.HardwareConsentFallbackNote="";
  var cfg=new Dictionary<string,string>();
  try{
   var local=Hub.Shifts;
   foreach(var raw in lines??File.ReadAllLines(h.PathOK(Hub.Pref),new UTF8Encoding(false,true)).Concat(File.Exists(local)?File.ReadAllLines(h.PathOK(local)).Where(x=>x.StartsWith("shift.")):Array.Empty<string>()).ToArray()){
    var line=raw.Trim();if(line==""||line.StartsWith('#'))continue;
    var p=line.Split('=',2);if(p.Length!=2||p[0].Trim()==""){Warn.Note("format");continue;}
    var key=p[0].Trim();var value=p[1].Trim();
    if(key.EndsWith("Path")||key.StartsWith("dir.")||key.StartsWith("wallpaper.")||key is "batteryMonitorExe" or "wallpaperExe" or "wechatBotImportDir" or "feedExportDir"){
     if(Regex.IsMatch(value,@"^%(LocalAppData|AppData|UserProfile)%\\",RegexOptions.IgnoreCase)){
      int end=value.IndexOf('%',1);
      value=(Environment.GetEnvironmentVariable(value[1..end])??"")+value[(end+1)..];
     }
     if(key is "accessPasswordPath" or "pwaBearerPath" or "memoTokenPath"&&value.StartsWith(@"credentials\",StringComparison.OrdinalIgnoreCase))value=Path.Combine(Layout.Data,value);
    }
    cfg[key]=value;
   }
  }catch{cfg.Clear();Warn.Note("preferences");}
  string V(string k)=>cfg.GetValueOrDefault(k,"");
  void Default(string k,string value=""){cfg[k]=value;Warn.Note("invalid-"+(k.StartsWith("shift.")?"shift":k.StartsWith("wallpaper.")?"wallpaper":k.StartsWith("hours.")?"hours":k.StartsWith("dir.")?"directory":k));}
  bool Date(string s)=>DateOnly.TryParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _);
  bool Coord(string k,int range)=>double.TryParse(V(k),NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&Math.Abs(n)<=range;
  if(V("anchor")!=""&&!Date(V("anchor")))Default("anchor");
  if(!cfg.ContainsKey("demoAnchor"))cfg["demoAnchor"]="2026-12-24";
  else if(!Date(V("demoAnchor")))Default("demoAnchor","2026-12-24");
  if(!cfg.ContainsKey("cycle"))cfg["cycle"]=string.Join(';',h.Cycle);
  else if(V("cycle")!=string.Join(';',h.Cycle)){Default("cycle",string.Join(';',h.Cycle));cfg["anchor"]="";}
  foreach(var k in cfg.Keys.Where(k=>k.StartsWith("shift.")).ToArray())
   if(!Date(k[6..])||(!h.Cycle.Contains(V(k))&&V(k)!="自动"))Default(k,"自动");
  cfg.TryAdd("syncEnabled","false");cfg["gpuSeconds"]="10";cfg["sensorSeconds"]="10";cfg.TryAdd("lowBattery","15");
  cfg.TryAdd("wallpaperPauseInGame","true");
  cfg.TryAdd("updateRepo","");
  cfg.TryAdd("wechatBotImportDir","");
  cfg.TryAdd("memoPillHideWhenDisabled","false");
  cfg.TryAdd("hardwareTimeoutMs","5000");
  cfg.TryAdd("hardwareConsent","unset");
  cfg.TryAdd("hardwareConsentExpiresAt","");
  cfg.TryAdd("feedExportDir","");
  cfg.TryAdd("shiftTemplatesEnabled","true");
  cfg.TryAdd("themeMode","MonoBlackWhite");
  cfg.TryAdd("displayTheme","Day");
  cfg.TryAdd("language","zh-CN");
  cfg.TryAdd("eyeCareMode","false");
  cfg.TryAdd("weatherRegionPrompted","false");
  cfg.TryAdd("globalHotkeyEnabled","true");
  cfg.TryAdd("firstRunCompleted","false");
  cfg.TryAdd("networkConsent","unset");
  cfg.TryAdd("aiQuotaConsent","unset");
  cfg.TryAdd("aiQuotaCustomPath","");
  cfg.TryAdd("mailProtocol","IMAP");
  cfg.TryAdd(ModuleVisibility.KeyCommuteBar,"true");
  cfg.TryAdd(ModuleVisibility.KeyHardwareCards,"true");
  cfg.TryAdd(ModuleVisibility.KeyAudioEndpoints,"true");
  cfg.TryAdd(ModuleVisibility.KeyPeripheralBattery,"true");
  cfg.TryAdd(ModuleVisibility.KeyDiagnosticsDetail,"false");
  cfg.TryAdd(ModuleVisibility.KeyExtendedLists,"false");
  cfg.TryAdd(ModuleVisibility.KeyMailModule,"true");
  cfg.TryAdd(ModuleVisibility.KeyTodoModule,"true");
  cfg.TryAdd(ModuleVisibility.KeyHotSearchModule,"true");
  cfg.TryAdd(ModuleVisibility.KeyBriefModule,"true");
  cfg.TryAdd("mailProvider","Gmail");
  cfg.TryAdd("mailAddress","");
  cfg.TryAdd("mailImapHost","imap.gmail.com");
  cfg.TryAdd("mailImapPort","993");
  cfg.TryAdd("mailUseSsl","true");
  cfg.TryAdd("weatherConsent","unset");
  cfg.TryAdd("hotSearchConsent","unset");
  cfg.TryAdd("weatherCity","上海");
  cfg.TryAdd("weatherLat","31.23");
  cfg.TryAdd("weatherLon","121.47");
  cfg.TryAdd("introAnimationEnabled","true");
  cfg.TryAdd("introCustomPath","");
  if(!h.Themes.Contains(V("theme")))cfg["theme"]=h.Themes[0];
  cfg["themeMode"]=ThemeTokens.ParseThemeMode(V("themeMode")).ToString();
  if(V("displayTheme") is not ("Day" or "Night" or "EyeCare"))Default("displayTheme",V("eyeCareMode")=="true"?"EyeCare":"Day");
  if(V("language") is not ("zh-CN" or "zh-TW" or "en-US" or "ja-JP"))Default("language","zh-CN");
  if(V("eyeCareMode") is not ("true" or "false"))Default("eyeCareMode","false");
  if(V("weatherRegionPrompted") is not ("true" or "false"))Default("weatherRegionPrompted","false");
  if(V("globalHotkeyEnabled") is not ("true" or "false"))Default("globalHotkeyEnabled","true");
  if(V("firstRunCompleted") is not ("true" or "false"))Default("firstRunCompleted","false");
  if(V("networkConsent") is not ("unset" or "allow" or "deny"))Default("networkConsent","unset");
  if(V("aiQuotaConsent") is not ("unset" or "allow" or "deny"))Default("aiQuotaConsent","unset");
  if(V("aiQuotaCustomPath")!=""){
   if(!AiQuotaService.ValidateCustomPath(h,V("aiQuotaCustomPath"),out var normAi,out _,out _))Default("aiQuotaCustomPath");
   else cfg["aiQuotaCustomPath"]=normAi;
  }
  if(V("mailProtocol") is not ("IMAP" or "POP3" or "SMTP"))Default("mailProtocol","IMAP");
  if(V("weatherConsent") is not ("unset" or "allow" or "deny"))Default("weatherConsent","unset");
  if(V("hotSearchConsent") is not ("unset" or "allow" or "deny"))Default("hotSearchConsent","unset");
  if(V("introAnimationEnabled") is not ("true" or "false"))Default("introAnimationEnabled","true");
  if(V("introCustomPath")!=""){
   var introV=IntroSplash.ValidateCustomAsset(h,V("introCustomPath"));
   if(introV.Status is IntroAssetStatus.PathBlocked or IntroAssetStatus.UnsupportedFormat or IntroAssetStatus.FileTooLarge)Default("introCustomPath");
   else if(introV.Status==IntroAssetStatus.CustomImageReady)cfg["introCustomPath"]=introV.ResolvedPath;
  }
  if(V("weatherCity").Length is 0 or >40||V("weatherCity").Any(char.IsControl))Default("weatherCity","上海");
  if(!double.TryParse(V("weatherLat"),NumberStyles.Float,CultureInfo.InvariantCulture,out var wl)||Math.Abs(wl)>90)Default("weatherLat","31.23");
  if(!double.TryParse(V("weatherLon"),NumberStyles.Float,CultureInfo.InvariantCulture,out var wlo)||Math.Abs(wlo)>180)Default("weatherLon","121.47");
  if(V("mailUseSsl") is not ("true" or "false"))Default("mailUseSsl","true");
  if(V("mailProvider") is not ("Gmail" or "163" or "QQ" or "Custom"))Default("mailProvider","Gmail");
  if(V("mailAddress")!=""&&(V("mailAddress").Length>120||V("mailAddress").Any(char.IsControl)||!Regex.IsMatch(V("mailAddress"),@"^[^@\s]+@[^@\s]+\.[^@\s]+$")))Default("mailAddress");
  if(V("mailImapHost")!=""&&(V("mailImapHost").Length>120||Uri.CheckHostName(V("mailImapHost"))!=UriHostNameType.Dns||V("mailImapHost").Equals("localhost",StringComparison.OrdinalIgnoreCase)))Default("mailImapHost","imap.gmail.com");
  if(!int.TryParse(V("mailImapPort"),out var mp)||mp is <1 or >65535)Default("mailImapPort","993");
  foreach(var k in new[]{"memo","hardware","weather","wallpaperEnabled","pauseGPU","syncEnabled"}){
   if(!cfg.ContainsKey(k))cfg[k]="false";
   else if(V(k) is not ("true" or "false"))Default(k,"false");
  }
  if(V("wallpaperPauseInGame") is not ("true" or "false"))Default("wallpaperPauseInGame","true");
  if(V("memoPillHideWhenDisabled") is not ("true" or "false"))Default("memoPillHideWhenDisabled","false");
  if(V("shiftTemplatesEnabled") is not ("true" or "false"))Default("shiftTemplatesEnabled","true");
  foreach(var (mk,def) in new[]{
   (ModuleVisibility.KeyCommuteBar,"true"),
   (ModuleVisibility.KeyHardwareCards,"true"),
   (ModuleVisibility.KeyAudioEndpoints,"true"),
   (ModuleVisibility.KeyPeripheralBattery,"true"),
   (ModuleVisibility.KeyDiagnosticsDetail,"false"),
   (ModuleVisibility.KeyExtendedLists,"false"),
   (ModuleVisibility.KeyMailModule,"true"),
   (ModuleVisibility.KeyTodoModule,"true"),
   (ModuleVisibility.KeyHotSearchModule,"true"),
   (ModuleVisibility.KeyBriefModule,"true")})
   if(V(mk) is not ("true" or "false"))Default(mk,def);
  if(V("hardwareConsent") is not ("unset" or "allow" or "deny"))Default("hardwareConsent","unset");
  if(V("hardwareConsentExpiresAt")!=""){
   if(!Hub.TryParseUtcIso8601(V("hardwareConsentExpiresAt"),out var expUtc)){
    Default("hardwareConsentExpiresAt","");
    if(V("hardwareConsent")=="allow"){Default("hardwareConsent","unset");h.HardwareConsentFallbackNote="invalid";}
   }else if(V("hardwareConsent")=="allow"&&expUtc<=h.UtcClock()){
    cfg["hardwareConsent"]="unset";
    cfg["hardwareConsentExpiresAt"]="";
    h.HardwareConsentFallbackNote="expired";
   }
  }
  if(V("updateRepo")!=""&&!Regex.IsMatch(V("updateRepo"),@"^[A-Za-z0-9_.-]{1,64}/[A-Za-z0-9_.-]{1,100}$"))Default("updateRepo");
  foreach(var k in h.Cycle.Select(c=>"hours."+c)){
   if(!cfg.ContainsKey(k))cfg[k]="";
   else if(V(k)!=""&&!Regex.IsMatch(V(k),@"^(?:[01]?\d|2[0-3])(?:;(?:[01]?\d|2[0-3]))?$"))Default(k);
  }
  foreach(var (key,min,max,d) in new[]{("lowBattery",0,100,15),("rainPercent",0,100,50),("dropC",1,30,4),("sitMinutes",1,240,50),("hardwareTimeoutMs",1000,15000,5000)}){
   if(!cfg.ContainsKey(key))cfg[key]=d.ToString();
   else if(!int.TryParse(V(key),out int n)||n<min||n>max)Default(key,d.ToString());
  }
  if(!Regex.IsMatch(V("city"),@"^[\p{L} .-]{0,50}$"))Default("city");
  if(!Coord("latitude",90)||!Coord("longitude",180)||V("anchor")==""){if(V("weather")=="true")Default("weather","false");cfg["latitude"]=cfg["longitude"]="";}
  var banned=V("blockedDrives").ToUpperInvariant().Split(';',StringSplitOptions.RemoveEmptyEntries);
  if(banned.Any(x=>!Regex.IsMatch(x,"^[A-Z]$")))Warn.Note("drives");
  cfg["blockedDrives"]=string.Join(';',banned.Where(x=>Regex.IsMatch(x,"^[A-Z]$")).Union(new[]{"F","G"}));
  foreach(var k in cfg.Keys.ToArray()){
   bool wall=k.StartsWith("wallpaper.");bool dir=k.StartsWith("dir.")||k is "wechatBotImportDir" or "feedExportDir";
   if(!wall&&!dir&&k is not ("wallpaperExe" or "memoTokenPath" or "pwaBearerPath" or "accessPasswordPath"))continue;
   if(V(k)=="")continue;
   if(wall&&Regex.IsMatch(V(k),@"^playlist:[\w .-]{1,80}$"))continue;
   try{
    if(cfg["blockedDrives"].Split(';').Contains(V(k)[..1].ToUpperInvariant()))throw new IOException();
    h.PathOK(V(k),dir);
    if(k=="wallpaperExe"){
     var exeName=Path.GetFileName(V(k));
     if(!exeName.Equals("wallpaper64.exe",StringComparison.OrdinalIgnoreCase)&&!exeName.Equals("wallpaper32.exe",StringComparison.OrdinalIgnoreCase))throw new IOException();
    }
   }catch{Default(k);if(k=="memoTokenPath")cfg["memo"]="false";if(k is "accessPasswordPath" or "pwaBearerPath")cfg["syncEnabled"]="false";}
  }
  if(V("wallpaperEnabled")=="true"&&V("wallpaperExe")=="")Default("wallpaperEnabled","false");
  if(!Uri.TryCreate(V("pwaOrigin"),UriKind.Absolute,out var u)||u.Scheme!="https"||u.UserInfo!=""||!u.IsDefaultPort||u.PathAndQuery!="/"||u.Fragment!=""||u.HostNameType!=UriHostNameType.Dns){
   if(V("syncEnabled")=="true"||V("pwaOrigin")!="")Default("pwaOrigin");cfg["syncEnabled"]="false";
  }
  if(V("batteryMonitorExe")!=""){
   try{cfg["batteryMonitorExe"]=PeripheralBatteryService.MonitorPath(h,V("batteryMonitorExe"));}
   catch{Default("batteryMonitorExe");}
  }
  foreach(var k in cfg.Keys.Where(k=>k.Contains("password",StringComparison.OrdinalIgnoreCase)||k.Contains("token",StringComparison.OrdinalIgnoreCase)||k.Contains("bearer",StringComparison.OrdinalIgnoreCase)).ToArray())
   if(k is not ("memoTokenPath" or "pwaBearerPath" or "accessPasswordPath"))cfg.Remove(k);
  if(V("pwaBearerPath")=="")cfg["syncEnabled"]="false";
  cfg["AutoFetchEnabled"]="false";return cfg;
 }
}








