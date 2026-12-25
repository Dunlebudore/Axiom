using System.Text.Json.Nodes;

sealed class UpdateChecker:IConnector {
 static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
  Timeout=TimeSpan.FromSeconds(8),
  MaxResponseContentBufferSize=262144
 };
 readonly Hub h;
 readonly Func<CancellationToken,Task<string>>? fetcher;
 readonly Func<DateTimeOffset> clock;
 readonly int timeoutMs;
 readonly string currentVersion;
 int active;
 int failures;
 DateTimeOffset resumeAt;
 string statusText="未配置仓库（已静音禁用）";
 public string? LatestVersion{get;private set;}
 public string? ReleaseUrl{get;private set;}
 public string ReleaseNotes{get;private set;}="";
 public bool HasUpdate{get;private set;}
 public int Failures=>failures;
 public long LastDurationMs{get;private set;}
 public string LastReason{get;private set;}="未触发";

 public string Id=>"update";
 public bool IsEnabled=>!h.Safe&&!string.IsNullOrWhiteSpace(h.Get("updateRepo"));
 public string CurrentVersion=>currentVersion;
 public string GetHealthStatus()=>!IsEnabled?"未配置仓库（已静音禁用）":active!=0?"检查中":statusText;

 public UpdateChecker(
  Hub h,
  Func<CancellationToken,Task<string>>? fetcher=null,
  Func<DateTimeOffset>? clock=null,
  string? currentVersion=null,
  int timeoutMs=4500){
  this.h=h;
  this.fetcher=fetcher;
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
  this.timeoutMs=Math.Clamp(timeoutMs,3000,5000);
  this.currentVersion=NormalizeVersion(currentVersion??ReadAssemblyVersion());
  if(IsEnabled)statusText=$"待检查（当前 v{this.currentVersion}）";
 }

 internal string GetUserDisplayMessage()=>
  !IsEnabled?"未配置更新仓库（请在设置中填写 Owner/Repo）"
  :HasUpdate&&!string.IsNullOrEmpty(LatestVersion)?$"发现新版本 v{LatestVersion}"
  :statusText.StartsWith("已是最新",StringComparison.Ordinal)?"当前已是最新版本"
  :statusText;

 static string ReadAssemblyVersion(){
  var v=typeof(Hub).Assembly.GetName().Version;
  return v==null?Brand.SemVer:$"{v.Major}.{v.Minor}.{Math.Max(0,v.Build)}";
 }

 internal static string NormalizeVersion(string raw){
  var s=raw.Trim();
  if(s.StartsWith("v",StringComparison.OrdinalIgnoreCase))s=s[1..];
  var plus=s.IndexOf('+');if(plus>=0)s=s[..plus];
  var dash=s.IndexOf('-');if(dash>=0)s=s[..dash];
  return s;
 }

 internal static bool TryParseVersion(string raw,out Version? version){
  version=null;
  var norm=NormalizeVersion(raw);
  return Version.TryParse(norm,out version);
 }

 async Task<string> FetchReleaseJsonAsync(string repo,CancellationToken ct){
  if(h.Test&&fetcher==null)throw new InvalidOperationException("测试模式禁用外网请求");
  var uri=new Uri($"https://api.github.com/repos/{repo}/releases/latest");
  using var req=new HttpRequestMessage(HttpMethod.Get,uri);
  req.Headers.UserAgent.ParseAdd($"Axiom/{currentVersion}");
  req.Headers.Accept.ParseAdd("application/vnd.github+json");
  using var reply=await http.SendAsync(req,ct).ConfigureAwait(false);
  reply.EnsureSuccessStatusCode();
  return await reply.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
 }

 public async Task RefreshAsync(CancellationToken ct){
  if(!IsEnabled){
   statusText="未配置仓库（已静音禁用）";
   LastReason="未配置仓库";
   HasUpdate=false;
   LatestVersion=null;
   ReleaseUrl=null;
   return;
  }
  if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
  if(clock()<resumeAt){
   statusText="熔断冷却中";
   LastReason="熔断冷却";
   return;
  }
  if(Interlocked.Exchange(ref active,1)!=0)return;
  var sw=Stopwatch.StartNew();
  try{
   var repo=h.Get("updateRepo").Trim();
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(timeoutMs);
   try{
    var json=await (fetcher!=null?fetcher(deadline.Token):FetchReleaseJsonAsync(repo,deadline.Token)).WaitAsync(deadline.Token).ConfigureAwait(false);
    deadline.Token.ThrowIfCancellationRequested();
    var root=JsonNode.Parse(json)??throw new InvalidDataException();
    var tag=(string?)root["tag_name"]??throw new InvalidDataException();
    var html=(string?)root["html_url"]??"";
    if(html!=""&&(!Uri.TryCreate(html,UriKind.Absolute,out var url)||url.Scheme!="https"||!url.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase)))html="";
    var body=((string?)root["body"]??"").Trim();
    if(body.Length>500)body=body[..500]+"…";
    if(!TryParseVersion(tag,out var latest)||!TryParseVersion(currentVersion,out var current))throw new InvalidDataException();
    LatestVersion=NormalizeVersion(tag);
    ReleaseUrl=html;
    ReleaseNotes=body;
    HasUpdate=latest!>current!;
    failures=0;
    resumeAt=default;
    statusText=HasUpdate?$"发现新版本 v{LatestVersion}":$"已是最新 (v{currentVersion})";
    LastReason=HasUpdate?"检测到新版本":"已是最新";
   }catch{
    if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
    var fail=FailurePolicy.Next(failures,clock());
    failures=fail.n;
    resumeAt=fail.resume;
    statusText=failures>=3?"熔断冷却中":"离线/检查失败（已降级）";
    LastReason=failures>=3?"熔断冷却":"检查失败或离线";
    Warn.Note("external");
   }
  }finally{sw.Stop();LastDurationMs=sw.ElapsedMilliseconds;Volatile.Write(ref active,0);}
 }
}
