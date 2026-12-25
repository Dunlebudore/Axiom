using System.Text;
using System.Text.Json.Serialization;
using System.Net.Http.Headers;
using System.Net;
record Row08(string id,long updatedAt,bool deleted,string? kind=null,string? text=null,bool? done=null,string? source=null);
record Page08(Row08[] items,string? cursor,long serverTime);
record Ack08(string status,Row08 item);
record Batch08(Ack08[] results,long serverTime);
record Login08(string token,long expiresAt);
class Book {
 public Dictionary<string,Row08> Rows {get;set;}=new(); public Dictionary<string,Row08> Pending {get;set;}=new(); public Dictionary<string,Row08> Confirmed {get;set;}=new(); public Dictionary<string,Row08> Held {get;set;}=new();
 public HashSet<string> Retired {get;set;}=[];
 [JsonIgnore] public Dictionary<string,Row08> InFlight {get;}=new();
 [JsonIgnore] public Dictionary<string,Row08> Dispatched {get;}=new();
 internal Book CloneState(){
  var copy=new Book{
   Rows=new(Rows),
   Pending=new(Pending),
   Confirmed=new(Confirmed),
   Held=new(Held),
   Retired=new(Retired),
   FullAt=FullAt,
   Last=Last,
   Origin=Origin
  };
  foreach(var (k,v) in InFlight)copy.InFlight[k]=v;
  foreach(var (k,v) in Dispatched)copy.Dispatched[k]=v;
  return copy;
 }
 internal void CopyFrom(Book other){
  Rows=new(other.Rows);
  Pending=new(other.Pending);
  Confirmed=new(other.Confirmed);
  Held=new(other.Held);
  Retired=new(other.Retired);
  FullAt=other.FullAt;
  Last=other.Last;
  Origin=other.Origin;
 }
 public long FullAt {get;set;}
 public long Last {get;set;}
 public string Origin {get;set;}="";
 public const long Month=2592000000L;
 public static long Now=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
 public static readonly JsonSerializerOptions Wire=new(){DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
 public static void Validate(Row08 r){
  if(r.updatedAt>Book.Now+120000||r.source is not (null or "pwa" or "wechat" or "desktop")||!Regex.IsMatch(r.id,"^[a-f0-9]{8}-[a-f0-9]{4}-4[a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}$")||r.updatedAt<=0||
   (r.deleted?r.kind!=null||r.text!=null||r.done!=null:r.kind is not ("待办" or "记一下" or "需求" or "折腾")||string.IsNullOrWhiteSpace(r.text)||r.done==null)||
   JsonSerializer.SerializeToUtf8Bytes(r,Wire).Length>900)throw new InvalidDataException();
 }
 public static Row08 Winner(Row08 x,Row08 y){
  if(x.id!=y.id)throw new InvalidDataException();
  if(x.deleted!=y.deleted)return x.deleted?x:y;
  if(x.updatedAt!=y.updatedAt)return x.updatedAt>y.updatedAt?x:y;
  string Quote(string value)=>"\""+Regex.Replace(value,"[\\x00-\\x1f\"\\\\]",m=>m.Value[0] switch{'\n'=>"\\n",'\t'=>"\\t",'\r'=>"\\r",'\b'=>"\\b",'\f'=>"\\f",'\\'=>"\\\\",'"'=>"\\\"",var c=>$"\\u{(int)c:x4}"})+"\"";
  string Tie(Row08 r)=>r.deleted?"":$"[{Quote(r.kind!)},{Quote(r.text!)},{(r.done==true?"true":"false")}]";
  return string.CompareOrdinal(Tie(x),Tie(y))>=0?x:y;
 }
 public void Edit(Row08 r){
  Validate(r);
  if(Retired.Contains(r.id)||Held.ContainsKey(r.id))throw new InvalidOperationException("已退休或待对账");
  if(Rows.TryGetValue(r.id,out var old)&&Winner(old,r)==old)return;
  Rows[r.id]=Pending[r.id]=r;
  if(r.deleted){Retired.Add(r.id);Confirmed.Remove(r.id);}
 }
 public void Merge(Row08 r){
  Validate(r);
  if(Retired.Contains(r.id)&&!r.deleted)return;
  if(r.deleted){Retired.Add(r.id);Held.Remove(r.id);Pending.Remove(r.id);InFlight.Remove(r.id);Dispatched.Remove(r.id);}
  if(!Confirmed.TryGetValue(r.id,out var was)||Winner(was,r)==r)Confirmed[r.id]=r;
  var winner=Rows.TryGetValue(r.id,out var old)?Winner(old,r):r;
  Rows[r.id]=winner;
  if(r==winner)Pending.Remove(r.id);
  if(Dispatched.TryGetValue(r.id,out var disp)&&Confirmed.TryGetValue(r.id,out var conf)&&Winner(conf,disp)==conf)Dispatched.Remove(r.id);
 }
 public void Reconcile(Dictionary<string,Row08> remote,long now){
  foreach(var r in remote.Values)Merge(r);
  foreach(var r in Pending.Values.ToArray()){
   if(r.updatedAt<=now-Month||r.updatedAt>now+60000||(!remote.ContainsKey(r.id)&&Last!=0&&Last<=now-Month)){
    Held[r.id]=r;Pending.Remove(r.id);
   }
  }
  foreach(var r in Rows.Values.Where(x=>x.deleted&&x.updatedAt<=now-Month).ToArray()){Rows.Remove(r.id);Confirmed.Remove(r.id);}
  foreach(var (id,disp) in Dispatched.ToArray()){
   if(InFlight.ContainsKey(id))continue;
   if(Retired.Contains(id)&&(!Pending.TryGetValue(id,out var pt)||!pt.deleted))Dispatched.Remove(id);
   else if(!Pending.TryGetValue(id,out var p)||p!=disp||(Confirmed.TryGetValue(id,out var c)&&Winner(c,disp)==c))Dispatched.Remove(id);
  }
 }
}
static class Net {
 public static HttpClient Client(){
  HttpClientHandler? handler=null;
  try{
   handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
   var client=new HttpClient(handler,true){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=2097152};
   handler=null;
   return client;
  }finally{handler?.Dispose();}
 }
 public static async Task<HttpResponseMessage> Get(HttpClient http,Uri u,CancellationToken ct,AuthenticationHeaderValue? auth=null){
  using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);ct=linked.Token;
  for(int i=0;;i++){
   using var req=new HttpRequestMessage(HttpMethod.Get,u);req.Headers.Authorization=auth;
   try{
    var res=await http.SendAsync(req,ct);
    if(i==2||(int)res.StatusCode<500||res.Headers.RetryAfter!=null)return res;
    res.Dispose();
   }catch(Exception e)when(i<2&&!ct.IsCancellationRequested&&e is HttpRequestException or TaskCanceledException){}
   await Task.Delay((180<<i)+Random.Shared.Next(120),ct);
  }
 }
}
sealed class Kv08(HttpClient http,Uri origin,Book book,Action save,object? syncGate=null){
 readonly object gate=syncGate??new();
 string? token; CancellationToken cancel;
 async Task<T> Send<T>(string path,object? body=null){
  using var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,new Uri(origin,path));
  if(token!=null)req.Headers.Authorization=new("Bearer",token);
  if(body!=null){
   var bytes=JsonSerializer.SerializeToUtf8Bytes(body,Book.Wire);if(bytes.Length>16384)throw new InvalidDataException();
   req.Headers.Add("X-Butler","1");req.Content=new ByteArrayContent(bytes);req.Content.Headers.ContentType=new("application/json");
  }
  using var res=await http.SendAsync(req,cancel);
  if(!res.IsSuccessStatusCode)throw new HttpRequestException("sync",null,res.StatusCode);
  return JsonSerializer.Deserialize<T>(await res.Content.ReadAsByteArrayAsync(cancel))??throw new InvalidDataException();
 }
 public async Task<string> Run(Func<string> credential,CancellationToken ct=default,bool bearer=false){
  using var link=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);cancel=link.Token;
  string currentOrigin;
  lock(gate)currentOrigin=book.Origin;
  if(origin.Scheme!="https"||origin.UserInfo!=""||origin.PathAndQuery!="/"||origin.Fragment!=""||!origin.IsDefaultPort||
    (currentOrigin!=""&&currentOrigin!=origin.AbsoluteUri))throw new InvalidDataException();
  var pass=credential();if(pass.Trim().Length<16)throw new InvalidDataException();
  try{
   if(bearer)token=pass;else{
   var login=await Send<Login08>("/api/login",new {client="desktop",password=pass});
   if(login.expiresAt<=Book.Now||string.IsNullOrEmpty(login.token))throw new InvalidDataException();
   token=login.token;}
   bool delta;
   long lastMark;
   lock(gate){
    delta=book.Last>0&&book.FullAt>0&&Book.Now-book.FullAt<86400000&&book.Pending.Count==0;
    lastMark=book.Last;
   }
   long watermark=0;
   var remote=new Dictionary<string,Row08>();string? cursor=null;long now=0;
   for(int i=0;i<100;i++){
    var query=new List<string>();
    if(delta)query.Add("since="+Math.Max(0,lastMark-120000));
    if(cursor!=null)query.Add("cursor="+Uri.EscapeDataString(cursor));
    var page=await Send<Page08>("/api/tasks"+(query.Count==0?"":"?"+string.Join("&",query)));
    if(i==0)watermark=page.serverTime;
    now=page.serverTime;if(Math.Abs(now-Book.Now)>60000)throw new InvalidDataException();
    foreach(var raw in page.items){
     Book.Validate(raw);
     Row08 r=raw;
     if(raw.source==null&&!raw.deleted){
      lock(gate){
       if(book.Rows.TryGetValue(raw.id,out var local))r=raw with{source=local.source};
      }
     }
     remote[r.id]=remote.TryGetValue(r.id,out var old)?Book.Winner(old,r):r;
    }
    cursor=page.cursor;if(cursor==null)break;
   }
   if(cursor!=null)throw new InvalidDataException();
   cancel.ThrowIfCancellationRequested();
   Row08[] pendingAll;
   lock(gate){
    book.Origin=origin.AbsoluteUri;book.Reconcile(remote,now);save();
    pendingAll=book.Pending.Values.ToArray();
   }
   int written=0,conflicts=0;
   foreach(var batch in pendingAll.Chunk(10)){
    Row08[] changes;
    lock(gate){
     changes=batch.Where(r=>(!book.Retired.Contains(r.id)||r.deleted)&&!book.Held.ContainsKey(r.id)&&book.Pending.TryGetValue(r.id,out var cur)&&cur==r).ToArray();
     if(changes.Length==0)continue;
     foreach(var r in changes){
      book.InFlight[r.id]=r;
      book.Dispatched[r.id]=r;
     }
    }
    try{
     var reply=await Send<Batch08>("/api/sync",new{changes});
     cancel.ThrowIfCancellationRequested();
     if(reply.results.Length!=changes.Length)throw new InvalidDataException();
     var validated=new Ack08[changes.Length];
     for(int i=0;i<changes.Length;i++){
      var a=reply.results[i];
      if(a.item.source==null&&a.status!="conflict")a=a with{item=a.item with{source=changes[i].source}};
      if(a.item.id!=changes[i].id||a.status is not ("written" or "conflict" or "unchanged")||(a.status!="conflict"&&a.item!=changes[i]))throw new InvalidDataException();
      Book.Validate(a.item);
      validated[i]=a;
     }
     lock(gate){
      cancel.ThrowIfCancellationRequested();
      foreach(var a in validated){
       book.Merge(a.item);if(a.status=="written")written++;if(a.status=="conflict")conflicts++;
      }
      save();
     }
    }finally{
     lock(gate){
      foreach(var r in changes){
       if(book.InFlight.TryGetValue(r.id,out var cur)&&cur==r)book.InFlight.Remove(r.id);
      }
     }
    }
   }
   lock(gate){
    book.Last=watermark;if(!delta)book.FullAt=watermark;save();
    return $"拉取 {remote.Count} · 写入 {written} · 冲突回执 {conflicts} · 待发 {book.Pending.Count} · 隔离 {book.Held.Count}";
   }
  }finally{token=null;}
 }
}


