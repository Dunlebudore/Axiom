using System.Net.Http.Json;
using System.Text.Json.Nodes;

partial class Connect(Hub h){
 static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=2097152};
 const string Memo="https://open.maimemo.com/open/api/v1/";

 public string Progress="尚未连接", Words="请配置本地 Token";
 public bool Behind;
 async Task<JsonNode> Json(string url,CancellationToken ct,string token="",object? body=null,bool post=false){
  if(h.Safe||h.Test)throw new InvalidOperationException();
  using var req=new HttpRequestMessage(post?HttpMethod.Post:HttpMethod.Get,new Uri(url));
  if(req.RequestUri!.Scheme!="https"||req.RequestUri.UserInfo!="")throw new InvalidDataException();
  if(token!=""){
   var secret=Settings.Secret(h,token,"SMART_BUTLER_MEMO_TOKEN").Trim();
   if(string.IsNullOrWhiteSpace(secret)||secret.Any(char.IsControl))throw new InvalidDataException();
   req.Headers.Authorization=new("Bearer",secret);
  }
  if(body!=null)req.Content=JsonContent.Create(body);
  using var resp=post?await http.SendAsync(req,ct):await Net.Get(http,req.RequestUri!,ct,req.Headers.Authorization);
  if(!resp.IsSuccessStatusCode)throw new InvalidOperationException("HTTP "+(int)resp.StatusCode);
  var root=JsonNode.Parse(await resp.Content.ReadAsStringAsync())??throw new InvalidDataException();
  if(root["success"]?.GetValue<bool>()==false)throw new InvalidDataException();
  return root["data"]??root;
 }
 Task<JsonNode> Study(CancellationToken ct,string path,object? body=null,bool post=true){
  if(!h.On("memo"))throw new InvalidOperationException("墨墨未启用");
  return Json(Memo+path,ct,"memoTokenPath",body,post);
 }
 async Task Learn(CancellationToken ct){
  var p=(await Study(ct,"study/get_study_progress"))["progress"]!;
  var done=(int)p["finished"]!;var total=(int)p["total"]!;
  Progress=$"今日  {done} / {total}"; Behind=done<total;
  var items=(await Study(ct,"study/get_today_items",new {limit=200}))["items"]!.AsArray();
  Words=string.Join("   ·   ",items.Where(x=>(string?)x!["first_response"]=="FORGET").Reverse().Take(6).Select(x=>(string?)x!["voc_spelling"]));
  if(Words=="")Words="今日暂无忘记记录";
 }
 public int Weight(string title)=>h.List("weights").Sum(w=>{var p=w.Split(':');return p.Length==2&&title.Contains(p[0],StringComparison.OrdinalIgnoreCase)&&int.TryParse(p[1],out var n)?Math.Clamp(n,-100,100):0;});
 internal readonly Commute Route=new(h,h.Test?null:Path.Combine(Layout.Cache,"commute.json"));
 internal readonly WallpaperConnector WallpaperControl=new(h);
 internal readonly UpdateChecker Updater=new(h);
 internal readonly HardwareConnector Hardware=new(h);
 internal readonly WechatInboxConnector WechatInbox=new(h);
 internal readonly MailConnector Mail=new(h);
 internal readonly HotSearchService HotSearch=new(h);
 internal readonly WeatherService WeatherBar=new(h);
 internal readonly NetworkSpeedMonitor NetRate=new();
 internal readonly AiQuotaService AiQuota=new(h);
 public Task Weather(bool manual)=>Route.Refresh(manual,DateTimeOffset.UtcNow);
 public string Forecast()=>Route.Summary();
 internal static bool ShouldPause(Hub h)=>(h.Mode=="游戏"&&h.On("wallpaperPauseInGame"))||(h.GPU&&h.On("pauseGPU"));
 internal bool Paused=>WallpaperControl.IsPaused;
 public void Wallpaper(){
  if(!h.On("wallpaperEnabled")||h.Test)return;
  WallpaperControl.RefreshAsync(Lifetime.Token).GetAwaiter().GetResult();
 }
}



