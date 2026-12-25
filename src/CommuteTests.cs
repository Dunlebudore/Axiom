static class CommuteTests{
 internal static string Example(DateOnly date){
  var time=Enumerable.Range(0,72).Select(n=>date.ToDateTime(TimeOnly.MinValue).AddHours(n).ToString("yyyy-MM-dd'T'HH:mm")).ToArray();
  var temperature_2m=Enumerable.Repeat(21d,72).ToArray();temperature_2m[32]=17;
  var precipitation_probability=Enumerable.Repeat(49,72).ToArray();precipitation_probability[17]=50;
  return JsonSerializer.Serialize(new{time,temperature_2m,precipitation_probability});
 }
 internal static async Task Run(Action<bool,string> ok){
  var h=new Hub(true){Today=new DateOnly(2026,12,24)};
  h.Config=Settings.Load(h,["anchor=2026-12-22","cycle=白1;白2;夜;下;休1;休2","hours.夜=17;08","hours.下=08","hours.白1=07;18","hours.白2=07;18","weather=true","latitude=31.23","longitude=121.47","rainPercent=50","dropC=4","shift.2026-12-25=夜"]);
  ok(h.Now=="夜"&&h.Shift(h.Today.AddDays(1))=="夜"&&h.Shift(h.Today.AddDays(2))=="休1","dated override does not drift");
  var file=Path.Combine(Layout.Cache,"weather-test-"+Guid.NewGuid().ToString("N")+".json");
  try{
   var route=new Commute(h,file);var clock=DateTimeOffset.UtcNow;
   int calls=0;var data=Example(h.Today);
   Task<string> Good(CancellationToken token){calls++;return Task.FromResult(data);}
   Task<string> Bad(CancellationToken token){calls++;throw new HttpRequestException();}
   await route.Refresh(false,clock,Good);await route.Refresh(false,clock,Good);
   ok(calls==1&&route.Trips(0).ToArray() is [{Rain:true,Cold:false},{Label:"次日08时",Cold:true,Rain:false}],"once and inclusive rain/drop thresholds");
   ok(route.Trips(1).Last().Text.Contains("21°")&&route.Summary().Contains("次日08时")&&route.Summary().Contains("带伞")&&route.Summary().Contains("降温"),"next shift overnight day three");
   ok(File.ReadAllText(file).Contains("schemaVersion")&&new Commute(h,file).Summary()==route.Summary(),"encrypted atomic forecast reload");
   await route.Refresh(true,clock,Bad);await route.Refresh(true,clock.AddSeconds(3),Good);
   ok(calls==2&&route.Offline&&route.Summary().Contains("带伞"),"offline stale fallback and backoff");
   await route.Refresh(true,clock.AddSeconds(6),async ct=>{calls++;await Task.Delay(5000,ct);return data;},20);
   await route.Refresh(true,clock.AddSeconds(20),Bad);
   route=new Commute(h,file);
   await route.Refresh(true,clock.AddSeconds(1819),Good);
   ok(calls==4&&route.Offline&&route.Summary().Contains("带伞"),"timeout and 3 failures persist 30 minute break");
   await route.Refresh(true,clock.AddSeconds(1820),Good);
   ok(calls==5&&!route.Offline,"half open recovery");
   await route.Refresh(true,clock.AddHours(1),_=>Task.FromResult("{}"));
   ok(route.Offline&&route.Trips(0).First().Rain,"invalid response retains cache");
   h.Config["longitude"]="120";ok(route.Trips(0).First().Text=="","different coordinates reject old cache");
   h.Config["anchor"]="";await route.Refresh(true,clock,Good);ok(calls==5,"demo never requests");
  }finally{File.Delete(file);}
 }
}
partial class Window09{
 internal void DemoCommute(){
  if(!h.Test)throw new InvalidOperationException();
  api.Route.DemoHours(CommuteTests.Example(h.Today));Draw();
 }
}

