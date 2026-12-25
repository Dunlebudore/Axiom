using System.Security.Cryptography;
using System.Text;
using System.Reflection;
using System.Text.Json.Serialization;

static class Layout {
 public static readonly string App=Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
 public static readonly string Root=Directory.GetParent(App)!.FullName;
 public static readonly string Data=Path.Combine(Root,"data"),Cache=Path.Combine(Data,"cache"),Logs=Path.Combine(Data,"logs"),Backup=Path.Combine(Root,"backup");
 public static readonly string Evidence=Path.Combine(Root,"offline","results");
 public static bool Lab=>File.Exists(Path.Combine(Root,".isolation"));
 public static void Check(string path){
  if(!Regex.IsMatch(path,@"^[CDcd]:\\")||path[2..].Contains(':'))throw new IOException();
  var current=path[..3];
  foreach(var seg in path[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries)){
   if(seg is "." or ".."||seg.EndsWith('.')||seg.EndsWith(' '))throw new IOException();
   current=Path.Combine(current,seg);
   try{if(File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))throw new IOException();}
   catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
  }
 }
 public static void Ensure(string dir){Check(dir);Directory.CreateDirectory(dir);Check(dir);}
 public static void Init(){
  Check(App);
  if(!Path.GetFileName(App).Equals("app",StringComparison.OrdinalIgnoreCase))throw new IOException();
  foreach(var dir in new[]{Data,Cache,Logs,Backup,Path.Combine(Data,"credentials")})Ensure(dir);
  if(Lab)Ensure(Evidence);
  Migrate(Data);
 }
 internal static string Template(){
  using var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("preferences.default.md")!;
  using var reader=new StreamReader(file);
  return reader.ReadToEnd();
 }
 internal static void Migrate(string dir){
  var pref=Path.Combine(dir,"preferences.md");
  Check(pref);
  string defaults=Template();
  if(!File.Exists(pref)){Atomic.Text(pref,defaults,false);return;}
  byte[] raw=File.ReadAllBytes(pref);
  var text=new UTF8Encoding(false,true).GetString(raw).TrimStart('\uFEFF');
  var lines=text.Replace("\r\n","\n").Split('\n').ToList();
  static string Key(string line)=>line.TrimStart().StartsWith('#')||!line.Contains('=')?"":line.Split('=',2)[0].Trim();
  var versions=lines.Where(l=>Key(l)=="configVersion").ToArray();
  if(versions.Length>1)throw new InvalidDataException();
  var templateKeys=defaults.Replace("\r\n","\n").Split('\n').Select(Key).Where(k=>k!="").ToHashSet(StringComparer.Ordinal);
  var existingKeys=lines.Select(Key).Where(k=>k!="").ToHashSet(StringComparer.Ordinal);
  bool missingKeys=templateKeys.Any(k=>!existingKeys.Contains(k));
  if(versions.Length==1){
   if(!int.TryParse(versions[0].Split('=',2)[1],out int current)||current<0||current>1)throw new InvalidDataException();
   if(current==1&&!missingKeys&&!lines.Any(l=>Key(l) is "sensorSeconds" or "gpuSeconds" && l.Split('=',2)[1].Trim()!="10")&&lines.Any(l=>Key(l)=="sensorSeconds"))return;
  }
  if(lines.Any(l=>Regex.IsMatch(l,@"(?i)^\s*[^#=]*(password|secret|token|bearer|apikey)\s*=\s*\S")))throw new InvalidDataException();
  var bak=Path.Combine(dir,"preferences.bak");Check(bak);
  if(File.Exists(bak)&&!File.ReadAllBytes(bak).AsSpan().SequenceEqual(raw))bak=Path.Combine(dir,"preferences."+Guid.NewGuid().ToString("N")+".bak");
  if(!File.Exists(bak))Atomic.Write(bak,raw,null,false);
  if(!File.ReadAllBytes(bak).AsSpan().SequenceEqual(raw))throw new IOException();
  lines.RemoveAll(l=>Key(l)=="configVersion");
  for(int i=0;i<lines.Count;i++)if(Key(lines[i]) is "sensorSeconds" or "gpuSeconds")lines[i]=Key(lines[i])+"=10";lines.Insert(0,"configVersion=1");
  var keys=lines.Select(Key).ToHashSet(StringComparer.Ordinal);
  foreach(var l in defaults.Replace("\r\n","\n").Split('\n'))if(Key(l)!=""&&keys.Add(Key(l)))lines.Add(l);
  var nl=text.Contains("\r\n")?"\r\n":"\n";
  if(!File.ReadAllBytes(pref).AsSpan().SequenceEqual(raw))throw new IOException();
  Atomic.Text(pref,string.Join(nl,lines)+nl);
 }
}
static class Atomic{
 internal static readonly object Gate=new();
 internal static void Text(string path,string text,bool replace=true)=>Write(path,Encoding.UTF8.GetBytes(text),null,replace);
 internal static void Write(string path,byte[] data,Action<byte[]>? validate=null,bool replace=true){
  lock(Gate){
   Layout.Check(path);
   var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    using(var f=File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(data);f.Flush(true);}
    var disk=File.ReadAllBytes(tmp);
    if(!disk.AsSpan().SequenceEqual(data))throw new IOException();
    validate?.Invoke(disk);
    Layout.Check(path);
    File.Move(tmp,path,replace);
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
 }
}
static class Warn{
 static readonly object Gate=new();
 internal static string? LogDirOverride;
 public static void Note(string code)=>Write(LogDirOverride??Layout.Logs,code,DateTimeOffset.Now);
 internal static void Write(string dir,string code,DateTimeOffset now){
  lock(Gate)try{
   var safe=code switch{
    "sensor" or "tick" or "stop" or "cache" or "format" or "preferences" or "external" or "wallpaper" or "drives" or "startup" or "shutdown" or "config"=>code,
    _ when code.StartsWith("invalid-")=>"invalid-setting",_=>"redacted"};
   var path=Path.Combine(dir,"hub-"+now.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture)+".log");
   Layout.Check(path);
   File.AppendAllText(path,now.ToString("HH:mm:ss")+" "+safe+Environment.NewLine);
  }catch{}
 }
}
static class Lifetime{
 internal static readonly CancellationTokenSource Source=new();
 public static CancellationToken Token=>Source.Token;
 static int ending;
 internal static void Stop(Action persist){
  if(Interlocked.Exchange(ref ending,1)!=0)return;
  var timer=Stopwatch.StartNew();
  var work=Task.Run(()=>{
   try{Source.Cancel();}catch{Warn.Note("stop");}
   try{persist();Warn.Note("shutdown");}catch{Warn.Note("stop");}
  });
  work.Wait(Math.Max(0,2000-(int)timer.ElapsedMilliseconds));
 }
}
partial class Hub {
 internal sealed record Cached(int schemaVersion,string payload);
 internal sealed record Runtime(string WeatherDay="",string WeatherKey="",string Forecast="",Dictionary<string,string[]>? Feeds=null);
 static byte[] Seal(byte[] bytes)=>ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
 static byte[] Open(byte[] bytes)=>ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
 static readonly JsonSerializerOptions DurableOptions=new(){TypeInfoResolver=new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver{
  Modifiers={type=>{if(type.Type==typeof(State))foreach(var prop in type.Properties)
     if(prop.Name is "WeatherDay" or "WeatherKey" or "Forecast" or "Feeds")prop.ShouldSerialize=(_,_)=>false;}}}};
 byte[]? durableHash,cacheHash;
 internal static void CacheWrite(string path,byte[] bytes){
  var record=new Cached(1,Convert.ToBase64String(Seal(bytes)));
  Atomic.Write(path,JsonSerializer.SerializeToUtf8Bytes(record),disk=>{
    var verified=DecodeCache(disk);
    if(!verified.AsSpan().SequenceEqual(bytes))throw new IOException();
  });
 }
 static byte[] DecodeCache(byte[] raw){
  var record=JsonSerializer.Deserialize<Cached>(raw)??throw new InvalidDataException();
  if(record.schemaVersion!=1)throw new InvalidDataException();
  return Open(Convert.FromBase64String(record.payload));
 }
 internal static Runtime CacheRead(string path){
  try{
   Layout.Check(path);
   if(!File.Exists(path))return new();
   return JsonSerializer.Deserialize<Runtime>(DecodeCache(File.ReadAllBytes(path)))??throw new InvalidDataException();
  }catch{
   Warn.Note("cache");
   try{CacheWrite(path,JsonSerializer.SerializeToUtf8Bytes(new Runtime()));}catch{}
   return new();
  }
 }
 static string CachePath=>Path.Combine(Layout.Cache,"runtime.json");
 internal void LoadState(){
  Layout.Check(Store);
  if(File.Exists(Store))S=JsonSerializer.Deserialize<State>(Open(File.ReadAllBytes(Store)))??throw new InvalidDataException();
  NormalizeState();
  var cache=CacheRead(CachePath);
  if(S.Sync.Rows.Count>0)try{SaveDemandCache();}catch{DemandCacheDirty=true;Warn.Note("cache");}
  S.Feeds=cache.Feeds??[];S.WeatherDay=cache.WeatherDay;S.WeatherKey=cache.WeatherKey;S.Forecast=cache.Forecast;
 }
 public void Save(){
  if(Test)return;
  lock(SyncGate){
   lock(Atomic.Gate){
    var durable=JsonSerializer.SerializeToUtf8Bytes(S,DurableOptions);
    var hash=SHA256.HashData(durable);
    if(!hash.AsSpan().SequenceEqual(durableHash)){
     Atomic.Write(Store,Seal(durable),b=>{if(!Open(b).AsSpan().SequenceEqual(durable))throw new IOException();});
     durableHash=hash;
    }
    try{
     var bytes=JsonSerializer.SerializeToUtf8Bytes(new Runtime(S.WeatherDay,S.WeatherKey,S.Forecast,S.Feeds));
     var digest=SHA256.HashData(bytes);
     if(!digest.AsSpan().SequenceEqual(cacheHash)){CacheWrite(CachePath,bytes);cacheHash=digest;}
    }catch{Warn.Note("cache");}
   }
  }
 }
}


