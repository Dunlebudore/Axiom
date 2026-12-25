using System.Security.Cryptography;
using System.Text;
interface IConnector{
 string Id{get;}
 bool IsEnabled{get;}
 Task RefreshAsync(CancellationToken ct);
 string GetHealthStatus();
}
static class FailurePolicy{
 internal static (int n,DateTimeOffset resume) Next(int old,DateTimeOffset now){
  int n=old>=3?1:old+1;
  return (n,now.AddSeconds(n==3?1800:n*5));
 }
}
record Snapshot120(int Failures=0,DateTimeOffset Resume=default,string[]? Values=null);
sealed class Channel120:IConnector{
 public string Id{get;}
 readonly Func<bool> enabled;
 readonly Func<CancellationToken,Task<string[]>> fetch;
 readonly string? file;
 readonly Func<DateTimeOffset> clock;
 readonly int timeout;
 Snapshot120 state=new();
 int active;
 public bool IsEnabled=>enabled();
 public string[] Rows=>state.Values??[];
 public string GetHealthStatus()=>!IsEnabled?"未启用":active!=0?"刷新中":state.Failures>0?"离线缓存中":state.Values==null?"待刷新":"已缓存";
 public Channel120(string id,Func<bool> enabled,Func<CancellationToken,Task<string[]>> fetch,bool persist,Func<DateTimeOffset>? clock=null,int timeout=8000){
  Id=id;this.enabled=enabled;this.fetch=fetch;this.clock=clock??(()=>DateTimeOffset.UtcNow);this.timeout=timeout;
  if(!persist)return;
  file=Path.Combine(Layout.Cache,"channel-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))+".json");
  try{var data=Hub.CacheRead(file).Forecast;if(data!="")state=JsonSerializer.Deserialize<Snapshot120>(data)??new();}catch{Warn.Note("cache");}
 }
 public async Task RefreshAsync(CancellationToken ct){
  if(!IsEnabled||ct.IsCancellationRequested||clock()<state.Resume||Interlocked.Exchange(ref active,1)!=0)return;
  try{
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(timeout);
   try{
    var rows=await fetch(deadline.Token).WaitAsync(deadline.Token);
    deadline.Token.ThrowIfCancellationRequested();
    state=new(Values:rows);
   }catch{
    if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
    var fail=FailurePolicy.Next(state.Failures,clock());
    state=state with{Failures=fail.n,Resume=fail.resume};Warn.Note("external");
   }
   if(file!=null)try{Hub.CacheWrite(file,JsonSerializer.SerializeToUtf8Bytes(new Hub.Runtime(Forecast:JsonSerializer.Serialize(state))));}catch{Warn.Note("cache");}
  }finally{Volatile.Write(ref active,0);}
 }
}
record Demand(string id,long timestamp,string content,string status,string source);
partial class Hub{
 internal Demand[] Demands(){
  lock(SyncGate){
   return S.Sync.Rows.Values.Where(x=>!x.deleted&&x.kind=="需求"&&!S.Sync.Held.ContainsKey(x.id))
    .OrderByDescending(x=>x.updatedAt).Select(x=>new Demand(x.id,x.updatedAt,x.text!,x.done==true?"done":"open",x.source??"pwa")).ToArray();
  }
 }
 string? demandSnapshot;
 public bool DemandCacheDirty{get;private set;}
 internal bool ForceDemandCacheInTest;
 internal Action? OnBeforeDemandCachePersist;
 internal void SaveDemandCache(){
  lock(SyncGate){
   if(Test&&!ForceDemandCacheInTest)return;
   var rows=JsonSerializer.Serialize(Demands());
   if(!DemandCacheDirty&&rows==demandSnapshot)return;
   OnBeforeDemandCachePersist?.Invoke();
   if(!Test)Hub.CacheWrite(Path.Combine(Layout.Cache,"demands.json"),JsonSerializer.SerializeToUtf8Bytes(new Runtime(Forecast:rows)));
   demandSnapshot=rows;
   DemandCacheDirty=false;
  }
 }
 internal Action? OnBeforeProjectPersist;
 internal void ProjectCloud(){
  lock(SyncGate){
   var book=S.Sync;
   var prevJobs=new List<Job>(S.Jobs);
   var prevIdeas=new List<Idea>(S.Ideas);
   var prevDemandSnap=demandSnapshot;
   try{
    S.Ideas.RemoveAll(x=>x.Id.StartsWith("cloud:"));S.Jobs.RemoveAll(x=>x.Id.StartsWith("cloud:"));
    foreach(var r in book.Rows.Values.Where(x=>!x.deleted&&!book.Held.ContainsKey(x.id))){
     if(r.kind=="折腾"){if(r.done==false)S.Ideas.Add(ParseIdea("cloud:"+r.id,r.text!));}
     else if(r.kind!="需求")S.Jobs.Add(new Job("cloud:"+r.id,r.text!,r.done==true));
    }
    OnBeforeProjectPersist?.Invoke();
    Save();
   }catch{
    S.Jobs=prevJobs;
    S.Ideas=prevIdeas;
    demandSnapshot=prevDemandSnap;
    throw;
   }
   try{
    SaveDemandCache();
   }catch{
    demandSnapshot=null;
    DemandCacheDirty=true;
    Warn.Note("cache");
   }
  }
 }
}
partial class Connect{
 readonly Dictionary<string,Channel120> channels=new();
 Channel120 Channel(string key,Func<bool> enabled,Func<CancellationToken,Task<string[]>> get){
  if(!channels.TryGetValue(key,out var channel))channels[key]=channel=new(key,enabled,get,!h.Test);
  return channel;
 }
 bool Credential(string key){
  try{
   var path=h.Get(key);
   if(path==""||!path.StartsWith(Path.Combine(Layout.Data,"credentials")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
   return File.Exists(h.PathOK(path));
  }catch{return false;}
 }
 internal Channel120 Cloud=>Channel("kv:"+h.Get("pwaOrigin"),()=>!h.Test&&h.On("syncEnabled")&&h.Get("pwaOrigin")!=""&&Credential("pwaBearerPath"),async ct=>{
  var sync=new Kv08(http,new Uri(h.Get("pwaOrigin")),h.S.Sync,h.ProjectCloud,h.SyncGate);
  return [await sync.Run(()=>Settings.Secret(h,"pwaBearerPath","").Trim(),ct,true)];
 });
 internal Channel120 Vocabulary=>Channel("memo:"+h.Get("memoTokenPath"),()=>!h.Test&&h.On("memo")&&Credential("memoTokenPath"),async ct=>{
  await Learn(ct);return [h.Date,Progress,Words,Behind.ToString()];
 });
 internal Channel120[] Sources(string key)=>h.List(key).Distinct().Take(12).Select(entry=>Channel(key+":"+entry,()=>!h.Test&&h.On(key+"Enabled"),async ct=>{
  var parts=entry.Split('|');
  if(parts.Length!=3||!Uri.TryCreate(parts[2],UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||uri.IsLoopback||uri.HostNameType!=UriHostNameType.Dns||uri.Fragment!="")throw new InvalidDataException();
  using var reply=await Net.Get(http,uri,ct);
  var raw=await reply.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(ct);
  return await Task.Run(()=>Titles(raw,parts[1]),ct);
 })).ToArray();
 internal string[] Titles(byte[] bytes,string host)=>FeedPool061.Parse(bytes,new(host,"rss","RSS"),DateTimeOffset.UtcNow).OrderByDescending(x=>Weight(x.Title)).ThenByDescending(x=>x.Published).Select(x=>x.Title).Distinct().Take(8).ToArray();
 internal async Task Feed(string key){
  var list=Sources(key).Where(x=>x.IsEnabled).ToArray();
  if(list.Length==0)return;
  await Task.WhenAll(list.Select(x=>x.RefreshAsync(Lifetime.Token)));
  h.S.Feeds[key]=list.SelectMany(x=>x.Rows).Distinct().OrderByDescending(Weight).Take(8).ToArray();h.Save();
 }
}

