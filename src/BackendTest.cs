using System.Net;
using System.Net.Http.Json;
sealed class Mock08:HttpMessageHandler{
 internal Row08[] items=[];internal bool delta;
 internal int writes,pages;
 internal bool fail;
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct){
  HttpResponseMessage Reply(object obj)=>new(HttpStatusCode.OK){Content=JsonContent.Create(obj)};
  if(r.Method==HttpMethod.Post&&r.Headers.GetValues("X-Butler").Single()!="1")throw new IOException();
  if(r.RequestUri!.AbsolutePath=="/api/login")return Reply(new Login08(Guid.NewGuid().ToString("N"),Book.Now+60000));
  if(r.Headers.Authorization?.Scheme!="Bearer")throw new IOException();
  if(r.Method==HttpMethod.Get){pages++;delta=r.RequestUri.Query.Contains("since=");bool first=!r.RequestUri.Query.Contains("cursor=");return Reply(new Page08(first?items:[],first?"next":null,Book.Now));}
  if(fail)throw new TaskCanceledException();
  var changes=(await r.Content!.ReadFromJsonAsync<Dictionary<string,Row08[]>>(ct))!["changes"];
  if(changes.Length>10)throw new Exception();
  writes++;return Reply(new Batch08(changes.Select(x=>new Ack08("written",x)).ToArray(),Book.Now));
 }
}
partial class Window09{
 internal void QuietTest(){
  Work("天气",()=>Task.FromException(new TaskCanceledException()),false).GetAwaiter().GetResult();
  if(!errors.ContainsKey("天气")||running.Count!=0)throw new Exception("silent failure");
  errors.Clear();Draw();
 }
}
static class BackendTest{
 internal static async Task Run(Action<bool,string> ok){
  var h=new Hub(true);var missing=Settings.Load(h,[]);
  ok(missing["weather"]=="false"&&missing["syncEnabled"]=="false"&&missing["AutoFetchEnabled"]=="false","defaults");
  var cfg=Settings.Load(h,["anchor=2026-02-31","shift.2026-01-01=X","weather=true","latitude=NaN","longitude=190","blockedDrives=C","wallpaperEnabled=true","wallpaperExe=Z:\\bad","memo=true","memoTokenPath=Z:\\bad","pwaOrigin=http://example.invalid","syncEnabled=true"]);
  ok(cfg["anchor"]==""&&cfg["shift.2026-01-01"]=="自动"&&cfg["weather"]=="false"&&cfg["wallpaperEnabled"]=="false"&&cfg["memo"]=="false"&&cfg["syncEnabled"]=="false"&&cfg["blockedDrives"]=="C;F;G","invalid fields");
  h.Config=Settings.Load(h,["cycle=白1;白2;夜;下;休1;休2","anchor=2026-01-01","weather=true","latitude=31","longitude=120","pauseGPU=true"]);
  h.S.Day=h.Date;h.S.Mode="游戏";
  ok(!h.Demo&&h.On("weather")&&Connect.ShouldPause(h)&&Sampler.PeriodMs(h)==1500,"reload + gaming");
  h.S.Mode="跑 AI";ok(Connect.ShouldPause(h)&&Sampler.PeriodMs(h)==1500,"AI");
  var sm=new Sampler();int calls=0;
  string[] Fake(){calls++;return ["cpu"];}
  await sm.Sample(true,10,Fake);await sm.Sample(true,10,Fake);ok(calls==1,"cache");
  await sm.Stop();ok((await sm.Sample(true,10,()=>throw new IOException())).Single()=="unavailable","sensor unavailable");
  ok((await sm.Sample(false,10,Fake)).Single()=="unavailable"&&calls==1,"stop");
  var badges=PeripheralBatteryService.Poll(()=>[new("mouse",15),new("headset",16),new("keyboard",3),new("bad",140),new("off",1,false)]);
  ok(badges.Length==3,"multi battery");
  ok(badges[1].Ink(15,Brushes.Green)==Brushes.Red&&badges[2].Ink(15,Brushes.Green)==Brushes.Green,"15 percent");
  ok(!PeripheralBatteryService.Running(h)&&PeripheralBatteryService.Poll(()=>[]).Length==0&&PeripheralBatteryService.Poll(()=>throw new IOException()).Length==0,"no peripheral or tool");
  var now=Book.Now;Row08 Item()=>new(Guid.NewGuid().ToString(),now,false,"待办","demo",false);
  var a=Item();var b=new Book();b.Edit(a);b.Merge(a with{updatedAt=now+2,text="new"});
  ok(b.Rows[a.id].text=="new"&&b.Pending.Count==0,"remote newer");
  b.Edit(a with{updatedAt=now+3});b.Merge(a);ok(b.Pending.Count==1,"concurrent local edit");
  ok(Book.Winner(a,a with{text="z"}).text=="z","tie");
  b.Merge(new(a.id,now+3,true));b.Merge(a with{updatedAt=now+4});
  ok(b.Retired.Contains(a.id)&&b.Rows[a.id].deleted&&b.Pending.Count==0,"retired");
  var stale=Item() with{updatedAt=now-Book.Month};b.Edit(stale);b.Reconcile(new(),now);
  ok(b.Held.ContainsKey(stale.id)&&b.Pending.Count==0,"expired queue");
  var server=new Mock08();using var http=new HttpClient(server);b=new();
  for(int i=0;i<11;i++)b.Edit(Item());
  var sync=new Kv08(http,new Uri("https://example.invalid"),b,()=>{});
  static string RandomInput()=>Guid.NewGuid().ToString("N");
  server.fail=true;try{await sync.Run(RandomInput);}catch(TaskCanceledException){}
  ok(b.Pending.Count==11&&server.writes==0,"timeout retention");
  server.fail=false;await sync.Run(RandomInput);
  ok(server.writes==2&&server.pages==4&&b.Pending.Count==0&&b.Confirmed.Count==11,"pagination + batching");
  await sync.Run(RandomInput);ok(server.writes==2&&b.Rows.Count==11,"no echo or inferred delete");
 }
}


