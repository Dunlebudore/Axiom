using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

sealed class WechatInboxConnector:IConnector {
 internal const int MaxFileBytes=512*1024;
 internal const int MaxFilesPerScan=64;
 internal const int MaxItemsPerScan=200;

 readonly Hub h;
 readonly Func<DateTimeOffset> clock;
 readonly int timeoutMs;
 readonly Func<CancellationToken,Task<(Row08[] rows,int skippedOversize)>>? scanner;
 int active;
 int failures;
 DateTimeOffset resumeAt;

 public string Id=>"wechat-inbox";
 public bool IsEnabled=>!h.Safe&&!string.IsNullOrWhiteSpace(h.Get("wechatBotImportDir"));
 public int LastImportedCount{get;private set;}
 public int LastDedupSkippedCount{get;private set;}
 public int SkippedOversizeCount{get;private set;}
 public int Failures=>failures;
 public long LastDurationMs{get;private set;}
 public string LastReason{get;private set;}="未触发";

 public WechatInboxConnector(
  Hub h,
  Func<DateTimeOffset>? clock=null,
  int timeoutMs=5000,
  Func<CancellationToken,Task<(Row08[] rows,int skippedOversize)>>? scanner=null){
  this.h=h;
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
  this.timeoutMs=timeoutMs;
  this.scanner=scanner;
 }

 public string GetHealthStatus(){
  if(!IsEnabled)return "未配置目录（已静音禁用）";
  if(Volatile.Read(ref active)!=0)return "导入中";
  if(failures>=3&&clock()<resumeAt)return "熔断冷却中";
  if(failures>0)return "导入异常（已降级）";
  return LastImportedCount>0?$"已导入 {LastImportedCount} 条":"就绪（本地目录）";
 }

 static string DeterministicId(string? explicitId,long ts,string content){
  var seed=string.IsNullOrWhiteSpace(explicitId)?$"{ts}|{content}":explicitId.Trim();
  var bytes=SHA256.HashData(Encoding.UTF8.GetBytes("wx:"+seed));
  bytes[6]=(byte)((bytes[6]&0x0F)|0x40);
  bytes[8]=(byte)((bytes[8]&0x3F)|0x80);
  var hex=Convert.ToHexString(bytes.AsSpan(0,16)).ToLowerInvariant();
  return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
 }

 static long ParseTimestamp(JsonNode? node,long fallback){
  if(node==null)return fallback;
  if(node is JsonValue val){
   if(val.TryGetValue<long>(out var ms)&&ms>0)return ms;
   if(val.TryGetValue<string>(out var text)&&DateTimeOffset.TryParse(text,out var dto))return dto.ToUnixTimeMilliseconds();
  }
  return fallback;
 }

 static bool ParseDone(JsonObject obj){
  if(obj["done"] is JsonValue dv&&dv.TryGetValue<bool>(out var b))return b;
  var status=(string?)obj["status"];
  return string.Equals(status,"done",StringComparison.OrdinalIgnoreCase);
 }

 static string SanitizeText(string text){
  if(string.IsNullOrEmpty(text))return "";
  var s=Regex.Replace(text,@"(?i)\bBearer\s+\S+","Bearer [REDACTED]");
  s=Regex.Replace(s,@"(?i)\b(password|passwd|secret|token|apikey|api_key)\s*[:=]\s*\S+","$1=[REDACTED]");
  s=Regex.Replace(s,@"(?i)\bCookie\s*:\s*[^;\r\n]+","Cookie: [REDACTED]");
  return s;
 }

 static IEnumerable<Row08> ParseObject(JsonObject obj,long fallbackTs){
  var text=((string?)obj["content"]??(string?)obj["text"]??"").Trim();
  if(text.Length==0)yield break;
  text=SanitizeText(text);
  if(text.Length>240)text=text[..240];
  var ts=ParseTimestamp(obj["timestamp"],fallbackTs);
  var done=ParseDone(obj);
  var id=DeterministicId((string?)obj["id"],ts,text);
  var row=new Row08(id,ts,false,"需求",text,done,"wechat");
  while(text.Length>1&&JsonSerializer.SerializeToUtf8Bytes(row,Book.Wire).Length>900){
   text=text[..(text.Length/2)];
   row=row with{text=text};
  }
  yield return row;
 }

 static IEnumerable<Row08> ParseFileContent(string ext,string raw,long fallbackTs){
  if(ext.Equals(".jsonl",StringComparison.OrdinalIgnoreCase)){
   foreach(var line in raw.Split('\n')){
    var t=line.Trim();
    if(t.Length==0)continue;
    JsonNode? node;
    try{node=JsonNode.Parse(t);}catch{continue;}
    if(node is JsonObject obj){
     foreach(var row in ParseObject(obj,fallbackTs))yield return row;
    }
   }
   yield break;
  }
  JsonNode? root;
  try{root=JsonNode.Parse(raw);}catch{yield break;}
  if(root is JsonObject single){
   foreach(var row in ParseObject(single,fallbackTs))yield return row;
  }else if(root is JsonArray arr){
   foreach(var item in arr){
    if(item is JsonObject obj){
     foreach(var row in ParseObject(obj,fallbackTs))yield return row;
    }
   }
  }
 }

 public async Task RefreshAsync(CancellationToken ct){
  if(!IsEnabled){LastReason="未配置目录";return;}
  if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
  if(clock()<resumeAt){LastReason="熔断冷却";return;}
  if(Interlocked.Exchange(ref active,1)!=0)return;
  var sw=Stopwatch.StartNew();
  try{
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(timeoutMs);
   try{
    var scanResult=await (scanner!=null?scanner(deadline.Token):Task.Run(()=>ScanIsolated(deadline.Token),deadline.Token)).WaitAsync(deadline.Token).ConfigureAwait(false);
    deadline.Token.ThrowIfCancellationRequested();
    int imported=0;
    int dedupSkipped=0;
    bool changed=false;
    lock(h.SyncGate){
     deadline.Token.ThrowIfCancellationRequested();
     var staged=h.S.Sync.CloneState();
     foreach(var row in scanResult.rows){
      deadline.Token.ThrowIfCancellationRequested();
      Book.Validate(row);
      var existed=staged.Rows.TryGetValue(row.id,out var prev);
      staged.Merge(row);
      var after=staged.Rows.TryGetValue(row.id,out var curr);
      if(!existed&&after){
       imported++;
       changed=true;
      }else if(existed&&after&&prev!=null&&curr!=null&&prev!=curr){
       changed=true;
      }else if(existed){
       dedupSkipped++;
      }
     }
     deadline.Token.ThrowIfCancellationRequested();
     var backup=h.S.Sync.CloneState();
     try{
      h.S.Sync.CopyFrom(staged);
      if(changed)h.ProjectCloud();
      LastImportedCount=imported;
      LastDedupSkippedCount=dedupSkipped;
      SkippedOversizeCount=scanResult.skippedOversize;
      failures=0;
      resumeAt=default;
      LastReason=h.DemandCacheDirty?"正常（需求缓存待重建）":"正常";
     }catch{
      h.S.Sync.CopyFrom(backup);
      throw;
     }
    }
   }catch{
    if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
    var fail=FailurePolicy.Next(failures,clock());
    failures=fail.n;
    resumeAt=fail.resume;
    LastReason=failures>=3?"熔断冷却":"目录读取或校验失败";
    Warn.Note("external");
   }
  }finally{sw.Stop();LastDurationMs=sw.ElapsedMilliseconds;Volatile.Write(ref active,0);}
 }

 (Row08[] rows,int skippedOversize) ScanIsolated(CancellationToken ct){
  var dir=h.PathOK(h.Get("wechatBotImportDir"),true);
  var files=Directory.EnumerateFiles(dir,"*.*",SearchOption.TopDirectoryOnly)
   .Where(f=>{
    var ext=Path.GetExtension(f);
    return ext.Equals(".json",StringComparison.OrdinalIgnoreCase)||ext.Equals(".jsonl",StringComparison.OrdinalIgnoreCase);
   })
   .OrderByDescending(File.GetLastWriteTimeUtc)
   .Take(MaxFilesPerScan)
   .ToArray();

  var staged=new Dictionary<string,Row08>(StringComparer.Ordinal);
  int skipped=0;
  long fallbackTs=Book.Now;
  var utf8=new UTF8Encoding(false,true);

  foreach(var file in files){
   ct.ThrowIfCancellationRequested();
   string checkedFile;
   try{checkedFile=h.PathOK(file,false);}catch{continue;}
   var info=new FileInfo(checkedFile);
   if(info.Length<=0)continue;
   if(info.Length>MaxFileBytes){skipped++;continue;}
   string raw;
   try{raw=File.ReadAllText(checkedFile,utf8).TrimStart('\uFEFF');}catch{continue;}
   foreach(var row in ParseFileContent(info.Extension,raw,fallbackTs)){
    ct.ThrowIfCancellationRequested();
    if(staged.TryGetValue(row.id,out var prev)){
     staged[row.id]=Book.Winner(prev,row);
    }else if(staged.Count<MaxItemsPerScan){
     staged[row.id]=row;
    }
   }
  }
  return (staged.Values.ToArray(),skipped);
 }
}
