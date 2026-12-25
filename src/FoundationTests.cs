using System.Text;
using System.Security.Cryptography;
static class FoundationTests {
 internal static void Run(Action<bool,string> ok){
  var dir=Path.Combine(Layout.Evidence,"fixture-"+Guid.NewGuid().ToString("N"));
  Layout.Ensure(dir);
  var pref=Path.Combine(dir,"preferences.md");
  var bak=Path.Combine(dir,"preferences.bak");
  var initial=Encoding.UTF8.GetBytes("# fixture\r\nconfigVersion=0\r\nunknown=x=y\r\nblockedDrives=F;G\r\nsitMinutes=91\r\nshift.2026-12-21=休1\r\n");
  Atomic.Write(pref,initial);
  Layout.Migrate(dir);
  var lines=File.ReadAllLines(pref);
  ok(lines.First()=="configVersion=1"&&File.ReadAllBytes(bak).SequenceEqual(initial),"config exact backup");
  ok(lines.Contains("unknown=x=y")&&lines.Contains("sitMinutes=91")&&lines.Contains("blockedDrives=F;G")&&lines.Contains("shift.2026-12-21=休1")&&lines.Count(x=>x.StartsWith("sitMinutes="))==1&&lines.Contains("gpuSeconds=10"),"config old values preserved");
  var result=File.ReadAllBytes(pref);Layout.Migrate(dir);
  ok(File.ReadAllBytes(pref).SequenceEqual(result)&&Layout.Template().Split('\n').Any(l=>l.Trim()=="blockedDrives="),"config idempotence and neutral template");
  Atomic.Text(pref,"configVersion=2\ncustom=on");bool refused=false;
  try{Layout.Migrate(dir);}catch(InvalidDataException){refused=true;}
  ok(refused&&File.ReadAllText(pref).Contains("custom=on"),"future version unchanged");
  string file=Path.Combine(dir,"runtime.json");
  Atomic.Text(file,"{\"schemaVersion\":99}");
  var empty=Hub.CacheRead(file);
  ok(empty.Forecast==""&&JsonDocument.Parse(File.ReadAllBytes(file)).RootElement.GetProperty("schemaVersion").GetInt32()==1,"schema mismatch rebuilt");
  Atomic.Text(file,"{");ok(Hub.CacheRead(file).WeatherDay=="","truncated cache rebuilt");
  var v=new Hub.Runtime(Forecast:"sample-forecast");
  Hub.CacheWrite(file,JsonSerializer.SerializeToUtf8Bytes(v));
  var previous=File.ReadAllBytes(file);
  try{Atomic.Write(file,[1,2,3],_=>throw new InvalidDataException());}catch(InvalidDataException){}
  ok(Hub.CacheRead(file).Forecast==v.Forecast&&File.ReadAllBytes(file).SequenceEqual(previous)&&!Directory.EnumerateFiles(dir,"*.tmp").Any(),"failed validation preserves cache");
  var when=new DateTimeOffset(2026,12,23,23,59,59,TimeSpan.Zero);
  Warn.Write(dir,"invalid-"+dir+" token="+Guid.NewGuid().ToString("N")+" 12.345,67.891",when);
  Warn.Write(dir,dir,when.AddSeconds(2));
  ok(File.ReadAllText(Path.Combine(dir,"hub-20261223.log")).Trim()=="23:59:59 invalid-setting"&&File.ReadAllText(Path.Combine(dir,"hub-20261224.log")).Trim()=="00:00:01 redacted","daily log allowlist");
 }
 internal static int StateCheck(){
  if(!Layout.Lab||!File.Exists(Path.Combine(Layout.Root,".fixture"))||File.Exists(Hub.Store))return 17;
  var h=new Hub(false,true);
  h.S.Jobs.Add(new Job("fixture","fixture"));
  h.S.NoticeKeys.Add("seen");h.S.Forecast="cache text";
  h.Save();
  var cipher=File.ReadAllBytes(Hub.Store);
  var cache=Path.Combine(Layout.Cache,"runtime.json");
  if(new Hub(false,true).S.Forecast!="cache text")return 18;
  h.S.Forecast="next";h.Save();
  if(!cipher.SequenceEqual(File.ReadAllBytes(Hub.Store)))return 19;
  Atomic.Text(cache,"{\"schemaVersion\":9}");
  var reloaded=new Hub(false,true);
  if(reloaded.S.Forecast!=""||reloaded.S.Jobs.Single().Id!="fixture"||!reloaded.S.NoticeKeys.Contains("seen")||!cipher.SequenceEqual(File.ReadAllBytes(Hub.Store)))return 20;
  using var rebuilt=JsonDocument.Parse(File.ReadAllBytes(cache));
  return rebuilt.RootElement.GetProperty("schemaVersion").GetInt32()==1?0:21;
 }
 internal static void ShutdownCheck(Action<bool,string> ok){
  var clock=Stopwatch.StartNew();int saves=0;
  Lifetime.Stop(()=>{if(Lifetime.Token.IsCancellationRequested)Interlocked.Increment(ref saves);});
  Lifetime.Stop(()=>Interlocked.Increment(ref saves));
  ok(saves==1&&clock.ElapsedMilliseconds<2000,"cancel before flush once");
 }
}


