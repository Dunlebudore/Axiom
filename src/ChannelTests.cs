using System.Text;
using System.Security.Cryptography;
sealed partial class History101{
 internal static void Rehearse120(Action<bool,string> check){
  if(!Layout.Lab)throw new InvalidOperationException();
  var root=Path.Combine(Layout.Evidence,"ledger-"+Guid.NewGuid().ToString("N"));Layout.Ensure(root);
  var dbfile=Path.Combine(root,"history-v1.sqlite");
  if(sqlite3_open_v2(dbfile,out var db,6,IntPtr.Zero)!=0)throw new IOException();
  try{if(sqlite3_exec(db,"CREATE TABLE cache(account TEXT,payload BLOB);INSERT INTO cache VALUES('demo',X'01');",(_,_,_,_)=>0,IntPtr.Zero,IntPtr.Zero)!=0)throw new IOException();}
  finally{sqlite3_close(db);}
  void Write(string name,object value)=>File.WriteAllBytes(Path.Combine(root,name),ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(value),null,DataProtectionScope.CurrentUser));
  string id=new('b',64),active=new('a',64);
  var header=new {Mail=new{time="2026-12-24 08:00",who="demo",subject="模拟交接"},Tag="待我判断"};
  Write("desk38-v1.dpapi",new {Rows=new Dictionary<string,object>{{id,header},{active,header}}});
  Write("decisions-v1.bin",new Records{Tasks={{id,new Choice("done",Book.Now)}}});
  Write("notice36-v1.dpapi",new{Format=1,Enabled=true,Seen=new Dictionary<string,long>()});
  string Digest()=>string.Join("",Directory.GetFiles(root).Order().Select(p=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))));
  var before=Digest();var h=new Hub(true);h.Config["localMailNotice"]="true";
  h.Attach(ReadHistory(h,root));h.Reserve(()=>{});
  check(h.History?.Choices==1&&!h.Active(h.Mailbox.Single(m=>m.Id==id)),"legacy decisions remain closed");
  h.ConvertMail(h.Mailbox.Single(m=>m.Id==active));h.Attach(ReadHistory(h,root));h.ConvertMail(h.Mailbox.Single(m=>m.Id==active));
  check(h.Reserve(()=>{})==0&&h.S.Jobs.Count(j=>j.Id==active)==1&&h.Mailbox.Length==2,"repeat import no activation");
  check(Digest()==before,"immutable SQLite and DPAPI fingerprints");
 }
}
static class ChannelTests{
 internal static async Task Run(Action<bool,string> check){
  History101.Rehearse120(check);
  var h=new Hub(true);var api=new Connect(h);
  check(!api.Cloud.IsEnabled&&!api.Vocabulary.IsEnabled&&api.Sources("games").Length==0,"no credentials silent");
  var now=DateTimeOffset.UtcNow;int calls=0;
  var id=Guid.NewGuid().ToString("N");
  async Task<string[]> Fetch(CancellationToken ct){
   calls++;if(calls==2)await Task.Delay(3000,ct);
   if(calls is 3 or 4)throw new IOException();
   return api.Titles(Encoding.UTF8.GetBytes("<rss version='2.0'><channel><title>demo</title><item><title>标题</title><link>https://example.invalid/story</link><pubDate>Tue, 01 Dec 2020 10:00:00 GMT</pubDate></item></channel></rss>"),"example.invalid");
  }
  IConnector Build()=>new Channel120(id,()=>true,Fetch,true,()=>now,120);
  var channel=Build();await channel.RefreshAsync(default);
  check(((Channel120)channel).Rows is ["标题"],"RSS parse and cache");
  for(int i=0;i<3;i++){now=now.AddSeconds(15);await channel.RefreshAsync(default);}
  channel=Build();now=now.AddMinutes(29);await channel.RefreshAsync(default);
  check(calls==4&&channel.GetHealthStatus()=="离线缓存中"&&((Channel120)channel).Rows is ["标题"],"RSS timeout + breaker + offline restart");
  now=now.AddMinutes(1);await channel.RefreshAsync(default);
  check(calls==5&&channel.GetHealthStatus()=="已缓存","connector recovery");
  await channel.RefreshAsync(new CancellationToken(true));check(calls==5,"cancelled no dispatch");
  var server=new Mock08();using var client=new HttpClient(server);
  var book=h.S.Sync;var kv=new Kv08(client,new Uri("https://example.invalid"),book,h.ProjectCloud);
  Task<string> Pull()=>kv.Run(()=>Guid.NewGuid().ToString("N"),default,true);
  var row=new Row08(Guid.NewGuid().ToString(),Book.Now-500000,false,"需求","演示",false,"wechat");
  server.items=[row];await Pull();
  server.items=[row with{updatedAt=Book.Now,text="新版"}];await Pull();
  check(server.delta&&h.Demands() is [{source:"wechat",content:"新版",status:"open"}],"incremental demand projection");
  server.items=[new(row.id,Book.Now,true)];await Pull();server.items=[row];await Pull();
  check(h.Demands().Length==0&&book.Retired.Contains(row.id),"remote tombstone blocks replay");
  server.items=[];book.Edit(new(Guid.NewGuid().ToString(),Book.Now,false,"需求","队列",false,"desktop"));
  server.fail=true;try{await Pull();}catch(TaskCanceledException){}
  var file=Path.Combine(Layout.Cache,"test-"+id+".json");
  Hub.CacheWrite(file,JsonSerializer.SerializeToUtf8Bytes(new Hub.Runtime(Forecast:JsonSerializer.Serialize(book))));
  var restored=JsonSerializer.Deserialize<Book>(Hub.CacheRead(file).Forecast)!;
  check(restored.Pending.Count==1&&!File.ReadAllText(file).Contains("队列"),"encrypted queue restart");
  server.fail=false;await new Kv08(client,new Uri("https://example.invalid"),restored,()=>{}).Run(()=>Guid.NewGuid().ToString("N"),default,true);
  check(restored.Pending.Count==0&&server.writes==1,"retry acknowledged once");
 }
}
