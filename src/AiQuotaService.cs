using System.Text.Json.Nodes;

internal enum AiQuotaSeverity { Unavailable, Normal, Warning, Critical }

internal enum AiQuotaDiagCode {
 Ok,
 NotAuthorized,
 SafeMode,
 CustomPathBlocked,
 CustomPathNotFound,
 AgyNotFoundInPath,
 ProcessTimeout,
 ProcessNonZeroExit,
 InvalidJsonFormat,
 EmptyOutput,
 ReadError
}

internal sealed record AiQuotaDiagEntry(
 DateTimeOffset AtUtc,
 AiQuotaDiagCode Code,
 string Message,
 string Source);

internal sealed record AiModelQuotaItem(
 string Provider,
 string Model,
 double RemainingPercent,
 string ResetText="",
 string Detail="",
 string Window5h="",
 string Window7d="",
 string ResetCountdown="");

internal sealed record AiQuotaSnapshot(
 bool Available,
 double? BottleneckPercent,
 string BottleneckLabel,
 AiModelQuotaItem[] Items,
 DateTimeOffset? UpdatedAt,
 string StateText,
 string ErrorReason="",
 AiQuotaDiagCode LastDiagCode=AiQuotaDiagCode.Ok,
 string LastDiagDetail="") {
 internal static AiQuotaSnapshot Empty(string reason="未检测到本地额度环境",AiQuotaDiagCode code=AiQuotaDiagCode.AgyNotFoundInPath)=>
  new(false,null,"--",[],null,"--",reason,code,reason);
}

internal sealed class AiQuotaService {
 internal const int ManualCooldownSeconds=15;
 internal const int BackgroundPollMs=240_000;
 const int TimeoutMs=3000;
 readonly Hub h;
 readonly Func<CancellationToken,Task<string?>>? agyRunnerOverride;
 readonly Func<string?,CancellationToken,Task<(string? Json,AiQuotaDiagCode Code,string Reason)>>? detailedAgyRunnerOverride;
 readonly Func<string?>? codexReaderOverride;
 readonly Func<DateTimeOffset> clock;
 readonly object gate=new();
 readonly List<AiQuotaDiagEntry> diagLog=[];
 AiQuotaSnapshot latest=AiQuotaSnapshot.Empty();
 ServiceRefreshState refreshState=ServiceRefreshState.Idle;
 DateTimeOffset? lastManualAttemptUtc;
 int active;

 internal AiQuotaSnapshot Current{get{lock(gate)return latest;}}
 internal AiQuotaDiagEntry[] RecentDiagnostics{get{lock(gate)return diagLog.ToArray();}}
 internal static bool IsAuthorized(Hub h)=>h.Get("aiQuotaConsent","unset")=="allow";
 internal int CooldownRemainingSeconds(){
  lock(gate){
   if(!lastManualAttemptUtc.HasValue)return 0;
   var elapsed=(clock()-lastManualAttemptUtc.Value).TotalSeconds;
   return elapsed>=ManualCooldownSeconds?0:(int)Math.Ceiling(ManualCooldownSeconds-elapsed);
  }
 }

 void RecordDiag(AiQuotaDiagCode code,string message,string source){
  lock(gate){
   diagLog.Insert(0,new AiQuotaDiagEntry(clock(),code,message,source));
   if(diagLog.Count>6)diagLog.RemoveAt(diagLog.Count-1);
  }
 }

 internal string FormatDiagnosticsSummary(){
  lock(gate){
   if(diagLog.Count==0)return "暂无刷新记录（授权后点击「重试/刷新」查看诊断明细）";
   return string.Join("\n",diagLog.Take(4).Select(d=>
    $"{d.AtUtc.ToOffset(TimeSpan.FromHours(8)):HH:mm:ss} [{d.Code}] {d.Message}"));
  }
 }

 internal AiQuotaService(
  Hub h,
  Func<CancellationToken,Task<string?>>? agyRunnerOverride=null,
  Func<string?>? codexReaderOverride=null,
  Func<DateTimeOffset>? clock=null,
  Func<string?,CancellationToken,Task<(string? Json,AiQuotaDiagCode Code,string Reason)>>? detailedAgyRunnerOverride=null){
  this.h=h;
  this.agyRunnerOverride=agyRunnerOverride;
  this.detailedAgyRunnerOverride=detailedAgyRunnerOverride;
  this.codexReaderOverride=codexReaderOverride;
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
 }

 internal static bool IsForbiddenSecretFile(string fileName){
  var fn=(fileName??"").Trim().ToLowerInvariant();
  if(fn is "auth.json" or ".env" or "credentials.json" or "secrets.json" or "token.json" or "tokens.json")return true;
  if(fn.StartsWith(".env.",StringComparison.Ordinal))return true;
  if(fn.EndsWith(".dpapi",StringComparison.Ordinal)||fn.EndsWith(".key",StringComparison.Ordinal)||fn.EndsWith(".pem",StringComparison.Ordinal)||fn.EndsWith(".pfx",StringComparison.Ordinal))return true;
  if(fn.Contains("secret",StringComparison.Ordinal)||fn.Contains("password",StringComparison.Ordinal)||fn.Contains("token",StringComparison.Ordinal)||fn.Contains("credential",StringComparison.Ordinal))return true;
  return false;
 }

 internal static bool ValidateCustomPath(Hub h,string? rawPath,out string normalized,out string reason,out bool isStatusJson){
  normalized="";
  reason="";
  isStatusJson=false;
  var p=(rawPath??"").Trim().Trim('"');
  if(p=="")return true;
  if(p.Length>260||p.Any(char.IsControl)||p.IndexOfAny(['&','|',';','>','<','`'])>=0){
   reason="路径含非法字符";
   return false;
  }
  if(!Regex.IsMatch(p,@"^[CDcd]:\\")||p.Contains('/')||p[2..].Contains(':')){
   reason="仅允许本机 C:/D: 普通路径（严禁 F:/G:/UNC/ADS）";
   return false;
  }
  if(h.List("blockedDrives").Contains(p[..1].ToUpperInvariant())){
   reason="所在盘符已被策略拦截";
   return false;
  }
  var fileName=Path.GetFileName(p);
  if(IsForbiddenSecretFile(fileName)){
   reason="安全拦截：严禁读取凭据文件（auth.json / .env 等）";
   return false;
  }
  var ext=Path.GetExtension(p).ToLowerInvariant();
  if(ext is not (".exe" or ".cmd" or ".bat" or ".json")){
   reason="仅支持 .exe/.cmd/.bat 命令或 .json 只读状态文件";
   return false;
  }
  try{
   Layout.Check(p);
  }catch{
   reason="路径含重解析点或被安全策略拦截";
   return false;
  }
  isStatusJson=ext==".json";
  normalized=Path.GetFullPath(p);
  return true;
 }

 internal static AiQuotaSeverity Classify(double? remainingPercent){
  if(!remainingPercent.HasValue||!double.IsFinite(remainingPercent.Value))return AiQuotaSeverity.Unavailable;
  if(remainingPercent.Value<10)return AiQuotaSeverity.Critical;
  if(remainingPercent.Value<30)return AiQuotaSeverity.Warning;
  return AiQuotaSeverity.Normal;
 }

 internal static double? ExtractPercent(JsonObject obj){
  double? TryNum(string key){
   var n=obj[key];
   if(n==null)return null;
   if(n is JsonValue jv){
    if(jv.TryGetValue<double>(out var d)&&double.IsFinite(d))return d;
    if(jv.TryGetValue<string>(out var s)&&double.TryParse(s.Trim().TrimEnd('%'),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var pd)&&double.IsFinite(pd))return pd;
   }
   return null;
  }
  foreach(var remKey in new[]{"remainingPercent","remaining_percent","remainingPct","remaining_pct","leftPercent","percentRemaining"}){
   var v=TryNum(remKey);
   if(v.HasValue)return Math.Clamp(v.Value,0,100);
  }
  foreach(var fracKey in new[]{"remainingFraction","remaining_fraction"}){
   var v=TryNum(fracKey);
   if(v.HasValue)return Math.Clamp(v.Value<=1.0?v.Value*100:v.Value,0,100);
  }
  foreach(var usedKey in new[]{"usedPercent","used_percent","usedPct","utilization"}){
   var v=TryNum(usedKey);
   if(v.HasValue){
    double used=v.Value<=1.0&&usedKey=="utilization"?v.Value*100:v.Value;
    return Math.Clamp(100-used,0,100);
   }
  }
  var remCount=TryNum("remaining")??TryNum("available");
  var totalCount=TryNum("limit")??TryNum("total")??TryNum("quota");
  if(remCount.HasValue&&totalCount is >0)return Math.Clamp(remCount.Value/totalCount.Value*100,0,100);
  return null;
 }

 static void CollectItems(JsonNode? node,string provider,List<AiModelQuotaItem> output,int depth=0){
  if(node==null||depth>4||output.Count>=32)return;
  if(node is JsonArray arr){
   foreach(var el in arr)CollectItems(el,provider,output,depth+1);
   return;
  }
  if(node is JsonObject obj){
   var pct=ExtractPercent(obj);
   var model=(obj["model"]?.ToString()??obj["name"]?.ToString()??obj["id"]?.ToString()??obj["label"]?.ToString()??obj["displayName"]?.ToString()??"").Trim();
   if(pct.HasValue){
    var reset=(obj["resetAt"]?.ToString()??obj["reset_at"]?.ToString()??obj["resetTime"]?.ToString()??obj["resets_at"]?.ToString()??"").Trim();
    if(reset.Length>32)reset=reset[..32];
    var detail=(obj["detail"]?.ToString()??obj["window"]?.ToString()??"").Trim();
    if(detail.Length>64)detail=detail[..64];
    var w5h=(obj["window5h"]?.ToString()??obj["5h"]?.ToString()??(detail.Contains("5h",StringComparison.OrdinalIgnoreCase)?$"{pct.Value:0.#}%":"")).Trim();
    var w7d=(obj["window7d"]?.ToString()??obj["7d"]?.ToString()??(detail.Contains("7d",StringComparison.OrdinalIgnoreCase)?$"{pct.Value:0.#}%":"")).Trim();
    var countdown=FormatResetCountdown(reset,obj["reset_in_seconds"]?.ToString());
    output.Add(new AiModelQuotaItem(provider,string.IsNullOrEmpty(model)?provider:model,pct.Value,reset,detail,w5h,w7d,countdown));
    return;
   }
   foreach(var key in new[]{"models","quotas","buckets","limits","usage","items","data"}){
    if(obj[key]!=null)CollectItems(obj[key],provider,output,depth+1);
   }
   if(output.Count==0){
    foreach(var kv in obj){
     if(kv.Value is JsonObject child){
      var cpct=ExtractPercent(child);
      if(cpct.HasValue){
       var reset=(child["resetAt"]?.ToString()??child["reset_at"]?.ToString()??"").Trim();
       output.Add(new AiModelQuotaItem(provider,kv.Key,cpct.Value,reset,""));
      }
     }
    }
   }
  }
 }

 internal static AiModelQuotaItem[] ParseAgyUsageJson(string? json){
  if(string.IsNullOrWhiteSpace(json))return [];
  try{
   var root=JsonNode.Parse(json);
   var list=new List<AiModelQuotaItem>();
   CollectItems(root,"AGY",list);
   return list.OrderBy(x=>x.RemainingPercent).Take(20).ToArray();
  }catch{
   return [];
  }
 }

 internal static AiModelQuotaItem[] ParseCodexQuotaJson(string? json){
  if(string.IsNullOrWhiteSpace(json))return [];
  try{
   var root=JsonNode.Parse(json);
   var list=new List<AiModelQuotaItem>();
   CollectItems(root,"Codex",list);
   return list.OrderBy(x=>x.RemainingPercent).Take(20).ToArray();
  }catch{
   return [];
  }
 }

 static async Task<(string? Json,AiQuotaDiagCode Code,string Reason)> RunAgyUsageDetailedAsync(string? customExe,CancellationToken ct){
  string? agyExe;
  if(!string.IsNullOrWhiteSpace(customExe)){
   if(!File.Exists(customExe))return (null,AiQuotaDiagCode.CustomPathNotFound,$"自定义路径不存在：{Path.GetFileName(customExe)}");
   agyExe=customExe;
  }else{
   agyExe=FindExecutable("agy.exe")??FindExecutable("agy.cmd")??FindExecutable("agy.bat");
   if(agyExe==null)return (null,AiQuotaDiagCode.AgyNotFoundInPath,"未在 PATH 找到 agy（请在弹窗或设置中配置自定义命令/路径）");
  }
  using var proc=new Process{
   StartInfo=new ProcessStartInfo{
    FileName=agyExe,
    Arguments="usage --json",
    UseShellExecute=false,
    CreateNoWindow=true,
    RedirectStandardOutput=true,
    RedirectStandardError=true
   }
  };
  try{
   if(!proc.Start())return (null,AiQuotaDiagCode.ReadError,"无法启动 agy 进程");
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(TimeoutMs);
   var outTask=proc.StandardOutput.ReadToEndAsync(deadline.Token);
   var errTask=proc.StandardError.ReadToEndAsync(deadline.Token);
   await proc.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
   var stdout=await outTask.ConfigureAwait(false);
   _=await errTask.ConfigureAwait(false);
   if(proc.ExitCode!=0)return (null,AiQuotaDiagCode.ProcessNonZeroExit,$"进程退出码非零（exit={proc.ExitCode}）");
   if(string.IsNullOrWhiteSpace(stdout))return (null,AiQuotaDiagCode.EmptyOutput,"agy 输出为空");
   return (stdout,AiQuotaDiagCode.Ok,"");
  }catch(OperationCanceledException){
   try{if(!proc.HasExited)proc.Kill(true);}catch{}
   return (null,AiQuotaDiagCode.ProcessTimeout,"进程 3s 超时（agy usage --json 未在 3 秒内返回）");
  }catch{
   try{if(!proc.HasExited)proc.Kill(true);}catch{}
   return (null,AiQuotaDiagCode.ReadError,"调用 agy 进程失败");
  }
 }

 static (string? Json,AiQuotaDiagCode Code,string Reason) ReadCustomJsonStatusFile(string path){
  try{
   if(!File.Exists(path))return (null,AiQuotaDiagCode.CustomPathNotFound,$"自定义状态文件不存在：{Path.GetFileName(path)}");
   var info=new FileInfo(path);
   if(info.Length is <=0 or >262144)return (null,AiQuotaDiagCode.InvalidJsonFormat,"状态文件为空或超出 256 KB 限制");
   return (File.ReadAllText(path),AiQuotaDiagCode.Ok,"");
  }catch{
   return (null,AiQuotaDiagCode.ReadError,"读取自定义只读状态文件失败");
  }
 }

 static string? FindExecutable(string name){
  try{
   var pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
   foreach(var dir in pathEnv.Split(';',StringSplitOptions.RemoveEmptyEntries)){
    var d=dir.Trim();
    if(!Regex.IsMatch(d,@"^[CDcd]:\\"))continue;
    var candidate=Path.Combine(d,name);
    if(File.Exists(candidate))return candidate;
   }
  }catch{}
  return null;
 }

 static string? ReadCodexLocalNonSecretStatus(){
  // 严格只读且绝不读取 auth.json 或 .env；仅尝试非凭据版本/额度缓存文件
  try{
   var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
   if(string.IsNullOrWhiteSpace(profile)||!Regex.IsMatch(profile,@"^[CDcd]:\\"))return null;
   var candidate=Path.Combine(profile,".codex","quota_status.json");
   if(!File.Exists(candidate))return null;
   var info=new FileInfo(candidate);
   if(info.Length is <=0 or >262144)return null;
   return File.ReadAllText(candidate);
  }catch{
   return null;
  }
 }

 internal static string FormatResetCountdown(string? resetRaw,string? resetInSecondsRaw=null){
  if(!string.IsNullOrWhiteSpace(resetInSecondsRaw)&&double.TryParse(resetInSecondsRaw,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var sec)&&sec>0){
   var ts=TimeSpan.FromSeconds(sec);
   return ts.TotalDays>=1?$"{(int)ts.TotalDays}d {ts.Hours}h":ts.TotalHours>=1?$"{(int)ts.TotalHours}h {ts.Minutes}m":$"{Math.Max(1,ts.Minutes)}m";
  }
  if(!string.IsNullOrWhiteSpace(resetRaw)){
   if(DateTimeOffset.TryParse(resetRaw,out var dto)){
    var diff=dto-DateTimeOffset.UtcNow;
    if(diff>TimeSpan.Zero)return diff.TotalDays>=1?$"{(int)diff.TotalDays}d {diff.Hours}h":diff.TotalHours>=1?$"{(int)diff.TotalHours}h {diff.Minutes}m":$"{Math.Max(1,diff.Minutes)}m";
   }
   return resetRaw;
  }
  return "";
 }

 internal async Task<(AiQuotaSnapshot Snapshot,bool Throttled,int CooldownSeconds)> TryManualRefreshAsync(CancellationToken ct,bool enforceConsent=true){
  if(enforceConsent&&!IsAuthorized(h)){
   const string msg="未授权：未开启读取授权（请在「⋯ 设置」开启 AI 额度探测）";
   var denied=AiQuotaSnapshot.Empty(msg,AiQuotaDiagCode.NotAuthorized);
   RecordDiag(AiQuotaDiagCode.NotAuthorized,msg,"consent");
   lock(gate){latest=denied;refreshState=ServiceRefreshState.Idle;}
   return (denied,false,0);
  }
  var rem=CooldownRemainingSeconds();
  if(rem>0)return (Current,true,rem);
  lock(gate){lastManualAttemptUtc=clock();}
  var snap=await RefreshAsync(ct).ConfigureAwait(false);
  return (snap,false,0);
 }

 internal RefreshStatusInfo GetRefreshStatus(){
  lock(gate){
   return new RefreshStatusInfo(refreshState,latest.UpdatedAt,latest.ErrorReason);
  }
 }

 internal async Task<AiQuotaSnapshot> RefreshAsync(CancellationToken ct){
  if(h.Safe){
   const string msg="安全模式已暂停";
   RecordDiag(AiQuotaDiagCode.SafeMode,msg,"safe");
   lock(gate){
    refreshState=ServiceRefreshState.Degraded;
    latest=AiQuotaSnapshot.Empty(msg,AiQuotaDiagCode.SafeMode);
    return latest;
   }
  }
  if(Interlocked.Exchange(ref active,1)!=0)return Current;
  lock(gate){refreshState=ServiceRefreshState.Refreshing;}
  try{
   var merged=new List<AiModelQuotaItem>();
   var customRaw=h.Get("aiQuotaCustomPath","");
   string normCustom="";
   bool customIsJson=false;
   AiQuotaDiagCode agyCode=AiQuotaDiagCode.Ok;
   string agyReason="";
   string? agyRaw=null;

   if(!string.IsNullOrWhiteSpace(customRaw)){
    if(!ValidateCustomPath(h,customRaw,out normCustom,out var blockReason,out customIsJson)){
     agyCode=AiQuotaDiagCode.CustomPathBlocked;
     agyReason=blockReason;
    }
   }

   if(agyCode==AiQuotaDiagCode.Ok){
    if(detailedAgyRunnerOverride!=null){
     using var dl=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
     dl.CancelAfter(TimeoutMs);
     var res=await detailedAgyRunnerOverride(string.IsNullOrEmpty(normCustom)?null:normCustom,dl.Token).WaitAsync(dl.Token).ConfigureAwait(false);
     agyRaw=res.Json;agyCode=res.Code;agyReason=res.Reason;
    }else if(agyRunnerOverride!=null){
     using var dl=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
     dl.CancelAfter(TimeoutMs);
     agyRaw=await agyRunnerOverride(dl.Token).WaitAsync(dl.Token).ConfigureAwait(false);
     if(agyRaw==null){agyCode=AiQuotaDiagCode.AgyNotFoundInPath;agyReason="未在 PATH 找到 agy";}
    }else if(customIsJson){
     var res=ReadCustomJsonStatusFile(normCustom);
     agyRaw=res.Json;agyCode=res.Code;agyReason=res.Reason;
    }else if(!h.Test){
     var res=await RunAgyUsageDetailedAsync(string.IsNullOrEmpty(normCustom)?null:normCustom,ct).ConfigureAwait(false);
     agyRaw=res.Json;agyCode=res.Code;agyReason=res.Reason;
    }else{
     agyCode=AiQuotaDiagCode.AgyNotFoundInPath;
     agyReason="离线测试模式未探测外部 CLI";
    }
   }

   var agyItems=ParseAgyUsageJson(agyRaw);
   if(agyItems.Length==0&&!string.IsNullOrWhiteSpace(agyRaw)){
    agyCode=AiQuotaDiagCode.InvalidJsonFormat;
    agyReason="输出 JSON 格式不匹配（未解析到有效额度字段）";
   }
   merged.AddRange(agyItems);

   var codexRaw=codexReaderOverride!=null?codexReaderOverride():(h.Test?null:ReadCodexLocalNonSecretStatus());
   merged.AddRange(ParseCodexQuotaJson(codexRaw));

   var now=clock();
   if(merged.Count==0){
    var finalCode=agyCode==AiQuotaDiagCode.Ok?AiQuotaDiagCode.EmptyOutput:agyCode;
    var finalReason=string.IsNullOrWhiteSpace(agyReason)?"未检测到 agy/Codex 额度输出":agyReason;
    RecordDiag(finalCode,finalReason,string.IsNullOrEmpty(normCustom)?"PATH/codex":"custom");
    var empty=new AiQuotaSnapshot(false,null,"--",[],now,"--",finalReason,finalCode,finalReason);
    lock(gate){latest=empty;refreshState=ServiceRefreshState.Idle;return empty;}
   }
   var ordered=merged.OrderBy(x=>x.RemainingPercent).ToArray();
   var bottleneck=ordered[0];
   var okMsg=$"成功读取 {ordered.Length} 项额度（最低 {bottleneck.Provider} {bottleneck.RemainingPercent:0}%）";
   RecordDiag(AiQuotaDiagCode.Ok,okMsg,customIsJson?"custom-json":string.IsNullOrEmpty(normCustom)?"auto":"custom-cli");
   var snap=new AiQuotaSnapshot(
    true,
    bottleneck.RemainingPercent,
    $"{bottleneck.Provider} {bottleneck.RemainingPercent:0}%",
    ordered,
    now,
    $"已更新 {now.ToOffset(TimeSpan.FromHours(8)):HH:mm:ss}",
    "",
    AiQuotaDiagCode.Ok,
    okMsg);
   lock(gate){latest=snap;refreshState=ServiceRefreshState.Ready;return snap;}
  }catch(OperationCanceledException){
   var now=clock();
   const string msg="进程 3s 超时（agy usage --json 未在 3 秒内返回）";
   RecordDiag(AiQuotaDiagCode.ProcessTimeout,msg,"timeout");
   lock(gate){
    var prev=latest;
    refreshState=ServiceRefreshState.Degraded;
    latest=prev.Available
     ?prev with{StateText="降级（保留上次）",ErrorReason=msg,LastDiagCode=AiQuotaDiagCode.ProcessTimeout,LastDiagDetail=msg}
     :new AiQuotaSnapshot(false,null,"--",[],now,"--",msg,AiQuotaDiagCode.ProcessTimeout,msg);
    return latest;
   }
  }catch{
   var now=clock();
   const string msg="额度查询超时或解析失败";
   RecordDiag(AiQuotaDiagCode.ReadError,msg,"exception");
   lock(gate){
    var prev=latest;
    refreshState=ServiceRefreshState.Degraded;
    latest=prev.Available
     ?prev with{StateText="降级（保留上次）",ErrorReason=msg,LastDiagCode=AiQuotaDiagCode.ReadError,LastDiagDetail=msg}
     :new AiQuotaSnapshot(false,null,"--",[],now,"--",msg,AiQuotaDiagCode.ReadError,msg);
    return latest;
   }
  }finally{
   Volatile.Write(ref active,0);
  }
 }
}
