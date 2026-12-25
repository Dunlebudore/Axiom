using System.Text;

static partial class PeripheralBatteryService {
 internal enum BatteryHubStatusCode { Ok, ExeNotFound, ProcessNotRunning, StatusFileMissing, StatusExpired, ParseFailed, PathBlocked }
 internal static string DefaultBatteryHubExe{
  get{
   var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.DoNotVerify);
   return string.IsNullOrWhiteSpace(local)?"":Path.Combine(local,"Programs","BatteryHub","BatteryHub.exe");
  }
 }
 internal sealed record BatteryHubCheckResult(
  string ExePath,
  bool ExeExists,
  bool ProcessRunning,
  string StatusJsonPath,
  bool StatusJsonExists,
  Battery? Snapshot,
  string DisplayText,
  BatteryHubStatusCode StatusCode=BatteryHubStatusCode.Ok,
  DateTimeOffset? UpdatedUtc=null,
  DateTimeOffset? LastReadingUtc=null,
  int? ReadingAgeSeconds=null,
  string Via="");
 internal static string ResolveBatteryHubExe(Hub h){
  var raw=h.Get("batteryMonitorExe");
  return string.IsNullOrWhiteSpace(raw)?DefaultBatteryHubExe:raw;
 }
 internal static string DefaultStatusJsonPath(){
  var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.DoNotVerify);
  if(!Regex.IsMatch(local,@"^[CD]:\\Users\\[^\\]+\\AppData\\Local$",RegexOptions.IgnoreCase))return "";
  return Path.Combine(local,"WirelessBattery","status.json");
 }
 internal static bool RunningPath(Hub h,string path){
  try{
   var exact=MonitorPath(h,path);
   foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exact))){
    using(p){using var handle=OpenProcess(0x1000,false,p.Id);if(handle.IsInvalid)continue;var buffer=new StringBuilder(1024);int n=1024;
     if(QueryFullProcessImageNameW(handle,0,buffer,ref n)&&buffer.ToString().Equals(exact,StringComparison.OrdinalIgnoreCase))return true;}
   }
  }catch{}
  return false;
 }
 static bool IsBlockedPathSyntax(Hub h,string p){
  if(string.IsNullOrWhiteSpace(p))return false;
  if(!Regex.IsMatch(p,@"^[CDcd]:\\")||p.Contains('/')||p[2..].Contains(':'))return true;
  return h.List("blockedDrives").Contains(p[..1].ToUpperInvariant());
 }
 internal static BatteryHubCheckResult InspectReadOnly(Hub h,string? exePathOverride=null,string? statusPathOverride=null,DateTimeOffset? nowUtc=null){
  string rawExe=exePathOverride??h.Get("batteryMonitorExe");
  if(string.IsNullOrWhiteSpace(rawExe))rawExe=DefaultBatteryHubExe;
  string validExe="";
  bool exeExists=false;
  bool running=false;
  bool exeBlocked=IsBlockedPathSyntax(h,rawExe);
  try{
   validExe=MonitorPath(h,rawExe);
   exeExists=File.Exists(validExe);
   if(exeExists)running=RunningPath(h,validExe);
  }catch(IOException ex){
   if(ex.Message is "仅允许本机 C/D 普通路径" or "禁止重定向路径")exeBlocked=true;
   validExe="";exeExists=false;running=false;
  }catch{validExe="";exeExists=false;running=false;}

  string rawStatus=statusPathOverride??DefaultStatusJsonPath();
  string validStatus="";
  bool statusExists=false;
  bool statusBlocked=IsBlockedPathSyntax(h,rawStatus);
  Battery? snap=null;
  BatteryHubStatusCode decodeFail=BatteryHubStatusCode.ParseFailed;
  DateTimeOffset? updatedUtc=null,lastReadingUtc=null;
  int? readingAgeSec=null;
  string via="";
  try{
   if(!string.IsNullOrWhiteSpace(rawStatus)){
    validStatus=h.PathOK(rawStatus);
    if(File.Exists(validStatus)){
     statusExists=true;
     using var stream=new FileStream(validStatus,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
     snap=DecodeHubDetailed(stream,nowUtc??DateTimeOffset.UtcNow,out decodeFail,out updatedUtc,out lastReadingUtc,out readingAgeSec,out via);
    }
   }
  }catch(IOException ex){
   if(ex.Message is "仅允许本机 C/D 普通路径" or "禁止重定向路径")statusBlocked=true;
   snap=null;
  }catch{snap=null;decodeFail=BatteryHubStatusCode.ParseFailed;}

  BatteryHubStatusCode code;
  if(snap!=null){
   code=!exeExists?BatteryHubStatusCode.ExeNotFound:(!running?BatteryHubStatusCode.ProcessNotRunning:BatteryHubStatusCode.Ok);
  }else if(statusBlocked||exeBlocked){
   code=BatteryHubStatusCode.PathBlocked;
  }else if(!statusExists){
   code=BatteryHubStatusCode.StatusFileMissing;
  }else{
   code=decodeFail;
  }

  string displayText=snap!=null
   ?(code==BatteryHubStatusCode.Ok
     ?$"BatteryHub 只读正常 · {snap.Name} {snap.Percent}%{(snap.IsCharging?" (充电)":"")} · 进程运行中"
     :$"BatteryHub [{code}] · {snap.Name} {snap.Percent}%{(snap.IsCharging?" (充电)":"")} · 进程{(running?"运行中":exeExists?"未运行":"未找到")}")
   :$"-- · BatteryHub [{code}] · {(exeExists?(running?"运行中":"已存在未运行"):"未找到")} · status.json {(statusExists?"无有效快照":"缺失")}";
  return new BatteryHubCheckResult(validExe,exeExists,running,validStatus,statusExists,snap,displayText,code,updatedUtc,lastReadingUtc,readingAgeSec,via);
 }
 internal static Battery? DecodeHub(Stream input,DateTimeOffset now)=>DecodeHubDetailed(input,now,out _,out _,out _,out _,out _);
 static Battery? DecodeHubDetailed(Stream input,DateTimeOffset now,out BatteryHubStatusCode failCode,out DateTimeOffset? updatedUtc,out DateTimeOffset? lastReadingUtc,out int? readingAgeSec,out string via){
  failCode=BatteryHubStatusCode.ParseFailed;
  updatedUtc=null;lastReadingUtc=null;readingAgeSec=null;via="";
  try{
   if(input.Length is <=0 or >65536)return null;
   using var doc=JsonDocument.Parse(input,new JsonDocumentOptions{MaxDepth=8});
   var root=doc.RootElement;
   if(root.GetProperty("version").GetInt32()!=1||root.GetProperty("source").GetString()!="snapshot")return null;
   var updated=root.GetProperty("updated").GetDateTimeOffset();
   updatedUtc=updated;
   if(updated>now.AddSeconds(30)||updated<now.AddMinutes(-5)){failCode=BatteryHubStatusCode.StatusExpired;return null;}
   var matches=root.GetProperty("devices").EnumerateArray().Where(d=>
    d.GetProperty("kind").GetString()=="mouse"&&
    !string.IsNullOrWhiteSpace(d.GetProperty("name").GetString())&&
    !string.IsNullOrWhiteSpace(d.GetProperty("via").GetString())&&
    d.GetProperty("live").GetBoolean()&&d.GetProperty("connected").GetBoolean()&&
    !d.GetProperty("asleep").GetBoolean()&&d.GetProperty("state").GetString()=="current").Take(2).ToArray();
   if(matches.Length!=1)return null;
   var mouse=matches[0];var pct=mouse.GetProperty("percent").GetInt32();
   var at=mouse.GetProperty("last_reading_at").GetDateTimeOffset();
   lastReadingUtc=at;
   via=mouse.GetProperty("via").GetString()??"";
   if(mouse.TryGetProperty("reading_age_seconds",out var ageProp)&&ageProp.ValueKind==JsonValueKind.Number&&ageProp.TryGetInt32(out var age))readingAgeSec=age;
   if(pct is <0 or >100||at>updated.AddSeconds(5))return null;
   failCode=BatteryHubStatusCode.Ok;
   return new Battery(mouse.GetProperty("name").GetString()!,pct,true,mouse.GetProperty("charging").GetBoolean()){Brand="Generic",Source="BatteryHub",SampleTime=at,IsStale=at<now.AddMinutes(-15)};
  }catch{return null;}
 }
 internal static Battery[] Snapshot(Hub h){
  Battery[] native=[];
  try{
   var exe=ResolveBatteryHubExe(h);
   if(!Path.GetFileName(exe).Equals("BatteryHub.exe",StringComparison.OrdinalIgnoreCase)||!RunningPath(h,exe))return native;
   var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.DoNotVerify);
   if(!Regex.IsMatch(local,@"^[CD]:\\Users\\[^\\]+\\AppData\\Local$",RegexOptions.IgnoreCase))return native;
   var file=h.PathOK(Path.Combine(local,"WirelessBattery","status.json"));
   using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
   var live=DecodeHub(stream,DateTimeOffset.UtcNow);
   if(live==null)return native;
   return [live];
  }catch{return native;}
 }
 internal static void TestHub(Action<bool,string> ok){
  var now=DateTimeOffset.UtcNow;
  var row=new{name="Wireless Mouse",kind="mouse",via="wireless receiver",connected=true,live=true,asleep=false,charging=true,state="current",percent=63,last_reading_at=now.AddMinutes(-2)};
  Battery? Read(object device,int offset=0,bool duplicate=false){
   var body=new{version=1,source="snapshot",updated=now.AddMinutes(offset),devices=duplicate?new[]{device,device}:new[]{device}};
   using var data=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(body));return DecodeHub(data,now);
  }
  ok(Read(row) is {Percent:63,Charging:true},"hub current");
  ok(Read(row,-6)==null&&Read(row with{last_reading_at=now.AddMinutes(-16)}) is {IsStale:true},"hub stale");
  ok(Read(row with{connected=false})==null&&Read(row with{live=false})==null&&Read(row with{asleep=true})==null,"hub inactive");
  ok(Read(row with{kind="keyboard"})==null&&Read(row,0,true)==null&&Read(row with{percent=101})==null,"hub mismatch");
  using var broken=new MemoryStream([123]);ok(DecodeHub(broken,now)==null,"hub partial file");
 }
}


