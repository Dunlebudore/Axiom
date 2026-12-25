using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Input;
using System.Windows.Threading;

internal sealed record WeatherCityPreset(string Name,string Country,string Aliases,double Lat,double Lon) {
 internal string DisplayLabel=>string.IsNullOrEmpty(Country)?Name:$"{Name} · {Country}";
}

internal sealed record WeatherSnapshot(
 string City,
 string Icon,
 double? TempC,
 string Sunrise,
 string Sunset,
 DateTimeOffset? FetchedAtUtc,
 bool FromCache) {
 internal string FormatInline(){
  if(!TempC.HasValue&&Sunrise=="--"&&Sunset=="--")return "--";
  var temp=TempC.HasValue?$"{TempC.Value:0.#}°C":"--";
  var sun=(Sunrise!="--"||Sunset!="--")?$" · 日出 {Sunrise} / 日落 {Sunset}":"";
  return $"{Icon} {temp}{sun}{(FromCache?" (缓存)":"")}";
 }
}

internal sealed class WeatherService {
 internal static readonly WeatherCityPreset[] Presets=[
  // 中国大陆
  new("北京","中国","beijing bj pek cn",39.9042,116.4074),
  new("上海","中国","shanghai sh sha pvg cn",31.2304,121.4737),
  new("广州","中国","guangzhou gz can canton cn",23.1291,113.2644),
  new("深圳","中国","shenzhen sz szx cn",22.5431,114.0579),
  new("杭州","中国","hangzhou hz hgh cn",30.2741,120.1551),
  new("成都","中国","chengdu cd ctu cn",30.5728,104.0668),
  new("南京","中国","nanjing nj nkg cn",32.0603,118.7969),
  new("武汉","中国","wuhan wh wuh cn",30.5928,114.3055),
  new("西安","中国","xian xi'an xa xiy cn",34.3416,108.9398),
  new("重庆","中国","chongqing cq ckg cn",29.4316,106.9123),
  new("苏州","中国","suzhou cn",31.2989,120.5853),
  new("天津","中国","tianjin tj tsn cn",39.3434,117.3616),
  new("厦门","中国","xiamen xm xmn cn",24.4798,118.0894),
  new("青岛","中国","qingdao qd tao cn",36.0671,120.3826),
  new("长沙","中国","changsha cs csx cn",28.2282,112.9388),
  new("郑州","中国","zhengzhou zz cgo cn",34.7466,113.6254),
  new("合肥","中国","hefei hf hfe cn",31.8206,117.2272),
  new("昆明","中国","kunming km kmg cn",25.0389,102.7183),
  new("哈尔滨","中国","harbin hrb cn",45.8038,126.5350),
  new("沈阳","中国","shenyang sy she cn",41.8057,123.4315),
  // 港澳台
  new("香港","中国香港","hong kong hk hkg",22.3193,114.1694),
  new("澳门","中国澳门","macau macao mo mfm",22.1987,113.5439),
  new("台北","中国台湾","taipei tw tpe",25.0330,121.5654),
  // 日韩与东南亚
  new("东京","日本","tokyo jp tyo hnd nrt",35.6762,139.6503),
  new("大阪","日本","osaka jp osa kix",34.6937,135.5023),
  new("首尔","韩国","seoul kr sel icn",37.5665,126.9780),
  new("釜山","韩国","busan kr pus",35.1796,129.0756),
  new("新加坡","新加坡","singapore sg sin",1.3521,103.8198),
  new("曼谷","泰国","bangkok th bkk",13.7563,100.5018),
  new("吉隆坡","马来西亚","kuala lumpur my kul",3.1390,101.6869),
  // 北美
  new("纽约","美国","new york nyc us jfk",40.7128,-74.0060),
  new("洛杉矶","美国","los angeles la us lax",34.0522,-118.2437),
  new("旧金山","美国","san francisco sf us sfo",37.7749,-122.4194),
  new("西雅图","美国","seattle us sea",47.6062,-122.3321),
  new("芝加哥","美国","chicago us ord",41.8781,-87.6298),
  new("多伦多","加拿大","toronto ca yyz",43.6532,-79.3832),
  new("温哥华","加拿大","vancouver ca yvr",49.2827,-123.1207),
  // 欧洲
  new("伦敦","英国","london gb uk lhr",51.5074,-0.1278),
  new("曼彻斯特","英国","manchester gb uk man",53.4808,-2.2426),
  new("巴黎","法国","paris fr cdg",48.8566,2.3522),
  new("柏林","德国","berlin de ber",52.5200,13.4050),
  new("慕尼黑","德国","munich muenchen de muc",48.1351,11.5820),
  new("法兰克福","德国","frankfurt de fra",50.1109,8.6821),
  new("阿姆斯特丹","荷兰","amsterdam nl ams",52.3676,4.9041),
  new("苏黎世","瑞士","zurich ch zrh",47.3769,8.5417),
  // 大洋洲
  new("悉尼","澳大利亚","sydney au syd",-33.8688,151.2093),
  new("墨尔本","澳大利亚","melbourne au mel",-37.8136,144.9631),
  new("奥克兰","新西兰","auckland nz akl",-36.8485,174.7633)
 ];

 static readonly HttpClient http=CreateClient();
 static HttpClient CreateClient(){
  HttpClientHandler? handler=null;
  try{
   handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
   var client=new HttpClient(handler,true){
    Timeout=Timeout.InfiniteTimeSpan,
    MaxResponseContentBufferSize=262144
   };
   handler=null;
   return client;
  }finally{handler?.Dispose();}
 }

 readonly Hub h;
 readonly string? cachePathOverride;
 readonly Func<double,double,CancellationToken,Task<string>>? fetcherOverride;
 readonly Func<string,CancellationToken,Task<string>>? geocoderOverride;
 readonly int timeoutMs;
 readonly object gate=new();
 WeatherSnapshot? latest;
 string statusText="未授权";
 ServiceRefreshState refreshState=ServiceRefreshState.Idle;
 DateTimeOffset? lastAttemptUtc;
 int active;

 internal string CachePath=>cachePathOverride??Path.Combine(Layout.Cache,"weather_bar.json");
 internal int TimeoutMs=>Math.Clamp(timeoutMs,3000,5000);
 internal WeatherSnapshot? Current{get{lock(gate)return latest;}}

 public WeatherService(
  Hub h,
  string? cachePathOverride=null,
  Func<double,double,CancellationToken,Task<string>>? fetcherOverride=null,
  int timeoutMs=4000,
  Func<string,CancellationToken,Task<string>>? geocoderOverride=null){
  this.h=h;
  this.cachePathOverride=cachePathOverride;
  this.fetcherOverride=fetcherOverride;
  this.geocoderOverride=geocoderOverride;
  this.timeoutMs=Math.Clamp(timeoutMs,3000,5000);
  LoadCache();
 }

 internal static WeatherCityPreset DetectSystemDefaultCity(RegionInfo? region=null,TimeZoneInfo? tz=null){
  string tzId="";
  string regCode="";
  try{tzId=(tz??TimeZoneInfo.Local).Id;}catch{}
  try{regCode=(region??RegionInfo.CurrentRegion).TwoLetterISORegionName.ToUpperInvariant();}catch{}

  string? targetName=tzId switch{
   "Tokyo Standard Time"=>"东京",
   "Korea Standard Time"=>"首尔",
   "Singapore Standard Time"=>"新加坡",
   "SE Asia Standard Time"=>"曼谷",
   "Taipei Standard Time"=>"台北",
   "GMT Standard Time"=>"伦敦",
   "Romance Standard Time"=>"巴黎",
   "W. Europe Standard Time"=>"柏林",
   "Eastern Standard Time"=>"纽约",
   "Pacific Standard Time"=>"旧金山",
   "Central Standard Time"=>"芝加哥",
   "AUS Eastern Standard Time"=>"悉尼",
   "New Zealand Standard Time"=>"奥克兰",
   _=>regCode switch{
    "HK"=>"香港",
    "MO"=>"澳门",
    "TW"=>"台北",
    "JP"=>"东京",
    "KR"=>"首尔",
    "SG"=>"新加坡",
    "TH"=>"曼谷",
    "MY"=>"吉隆坡",
    "GB"=>"伦敦",
    "FR"=>"巴黎",
    "DE"=>"柏林",
    "NL"=>"阿姆斯特丹",
    "CH"=>"苏黎世",
    "US"=>"纽约",
    "CA"=>"多伦多",
    "AU"=>"悉尼",
    "NZ"=>"奥克兰",
    _=>"上海"
   }
  };
  return Presets.FirstOrDefault(p=>p.Name==targetName)??Presets[1];
 }

 internal static WeatherCityPreset[] FilterOfflineCities(string? query){
  var q=(query??"").Trim();
  if(q=="")return Presets;
  return Presets
   .Where(p=>p.Name.Contains(q,StringComparison.OrdinalIgnoreCase)
    ||p.Country.Contains(q,StringComparison.OrdinalIgnoreCase)
    ||p.Aliases.Contains(q,StringComparison.OrdinalIgnoreCase))
   .ToArray();
 }

 internal static WeatherCityPreset[] ParseGeocodingJson(string? json){
  if(string.IsNullOrWhiteSpace(json))return [];
  try{
   var root=JsonNode.Parse(json);
   if(root?["results"] is not JsonArray arr)return [];
   var list=new List<WeatherCityPreset>();
   foreach(var elem in arr.Take(10)){
    if(elem is not JsonObject obj)continue;
    var name=obj["name"]?.ToString()?.Trim()??"";
    if(name==""||name.Length>40||name.Any(char.IsControl))continue;
    if(obj["latitude"] is not JsonValue lv||!lv.TryGetValue<double>(out var lat)||Math.Abs(lat)>90)continue;
    if(obj["longitude"] is not JsonValue lov||!lov.TryGetValue<double>(out var lon)||Math.Abs(lon)>180)continue;
    var country=obj["country"]?.ToString()?.Trim()??"";
    var admin1=obj["admin1"]?.ToString()?.Trim()??"";
    var meta=string.Join(" · ",new[]{country,admin1}.Where(s=>!string.IsNullOrEmpty(s)));
    list.Add(new WeatherCityPreset(name,meta,"",lat,lon));
   }
   return list.DistinctBy(x=>$"{x.Name}|{x.Country}").Take(8).ToArray();
  }catch{
   return [];
  }
 }

 internal async Task<(WeatherCityPreset[] Results,string Error)> SearchOnlineCitiesAsync(string query,CancellationToken ct){
  var q=(query??"").Trim();
  if(q.Length==0)return ([],"");
  if(q.Length>60||q.Any(char.IsControl))return ([],"关键词无效");
  if(h.Safe)return ([],"安全模式已暂停联网检索");
  if(h.Get("weatherConsent","unset")!="allow")return ([],"未授权联网检索");
  using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
  deadline.CancelAfter(TimeoutMs);
  try{
   string json;
   if(geocoderOverride!=null){
    json=await geocoderOverride(q,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
   }else{
    if(h.Test)return ([],"测试模式零外网");
    var url=$"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(q)}&count=8&language=zh&format=json";
    using var reply=await Net.Get(http,new Uri(url),deadline.Token).ConfigureAwait(false);
    reply.EnsureSuccessStatusCode();
    json=await reply.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
   }
   var rows=ParseGeocodingJson(json);
   return (rows,rows.Length==0?"未匹配到城市":"");
  }catch{
   Warn.Note("external");
   return ([],"在线检索超时或不可达");
  }
 }

 internal static string WeatherIcon(int? code)=>code switch{
  0=>"☀",
  1 or 2=>"⛅",
  3=>"☁",
  45 or 48=>"🌫",
  51 or 53 or 55 or 56 or 57 or 61 or 63 or 65 or 66 or 67 or 80 or 81 or 82=>"🌧",
  71 or 73 or 75 or 77 or 85 or 86=>"❄",
  95 or 96 or 99=>"⛈",
  _=>"☁"
 };

 static string ParseHhMm(string? raw){
  if(string.IsNullOrWhiteSpace(raw))return "--";
  var tIdx=raw.IndexOf('T');
  if(tIdx>=0&&tIdx+6<=raw.Length){
   var hhmm=raw.Substring(tIdx+1,5);
   if(Regex.IsMatch(hhmm,@"^\d{2}:\d{2}$"))return hhmm;
  }
  return "--";
 }

 internal static WeatherSnapshot? ParseOpenMeteo(string json,string city,DateTimeOffset nowUtc,bool fromCache=false){
  try{
   var root=JsonNode.Parse(json);
   if(root==null)return null;
   var cur=root["current"];
   double? temp=cur?["temperature_2m"]?.GetValue<double>();
   if(temp.HasValue&&(!double.IsFinite(temp.Value)||temp.Value is <-100 or >70))temp=null;
   int? code=cur?["weather_code"]?.GetValue<int>();
   var daily=root["daily"];
   string sunrise=ParseHhMm(daily?["sunrise"]?[0]?.GetValue<string>());
   string sunset=ParseHhMm(daily?["sunset"]?[0]?.GetValue<string>());
   if(!temp.HasValue&&sunrise=="--"&&sunset=="--")return null;
   return new WeatherSnapshot(city,WeatherIcon(code),temp,sunrise,sunset,nowUtc,fromCache);
  }catch{
   return null;
  }
 }

 void LoadCache(){
  if(h.Test&&cachePathOverride==null)return;
  try{
   var p=CachePath;
   Layout.Check(p);
   if(!File.Exists(p))return;
   var runtime=Hub.CacheRead(p);
   if(string.IsNullOrWhiteSpace(runtime.Forecast))return;
   var parsed=JsonSerializer.Deserialize<WeatherSnapshot>(runtime.Forecast);
   if(parsed!=null&&string.Equals(parsed.City,h.Get("weatherCity","上海"),StringComparison.OrdinalIgnoreCase)){
    lock(gate){
     latest=parsed with{FromCache=true};
     statusText="离线缓存中";
     refreshState=ServiceRefreshState.Degraded;
    }
   }
  }catch{Warn.Note("cache");}
 }

 void SaveCache(WeatherSnapshot snap){
  if(h.Test&&cachePathOverride==null)return;
  try{
   var p=CachePath;
   Layout.Check(p);
   var dir=Path.GetDirectoryName(p);
   if(!string.IsNullOrEmpty(dir))Layout.Ensure(dir);
   Hub.CacheWrite(p,JsonSerializer.SerializeToUtf8Bytes(new Hub.Runtime(Forecast:JsonSerializer.Serialize(snap with{FromCache=true}))));
  }catch{Warn.Note("cache");}
 }

 internal RefreshStatusInfo GetRefreshStatus(){
  lock(gate){
   if(h.Get("weatherConsent","unset")!="allow")return new(ServiceRefreshState.Idle,lastAttemptUtc,"未授权联网");
   return new(refreshState,latest?.FetchedAtUtc??lastAttemptUtc,statusText);
  }
 }

 internal string GetHealthStatus(){
  lock(gate){
   if(h.Get("weatherConsent","unset")!="allow")return "未授权联网";
   return statusText;
  }
 }

 internal string FormatDisplay(){
  lock(gate){
   if(latest!=null)return latest.FormatInline();
   return "--";
  }
 }

 internal async Task<WeatherSnapshot?> RefreshAsync(CancellationToken ct){
  if(h.Safe||h.Get("weatherConsent","unset")!="allow"){
   lock(gate){
    statusText=h.Safe?"安全启动静音":"未授权联网";
    refreshState=h.Safe?ServiceRefreshState.Degraded:ServiceRefreshState.Idle;
    return latest;
   }
  }
  if(!double.TryParse(h.Get("weatherLat","31.23"),NumberStyles.Float,CultureInfo.InvariantCulture,out var lat)||Math.Abs(lat)>90)return null;
  if(!double.TryParse(h.Get("weatherLon","121.47"),NumberStyles.Float,CultureInfo.InvariantCulture,out var lon)||Math.Abs(lon)>180)return null;
  var city=h.Get("weatherCity","上海");
  if(Interlocked.Exchange(ref active,1)!=0)return Current;
  lock(gate){refreshState=ServiceRefreshState.Refreshing;}
  CancellationTokenSource? deadline=null;
  try{
   deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(TimeoutMs);
   string rawJson;
   if(fetcherOverride!=null){
    rawJson=await fetcherOverride(lat,lon,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
   }else{
    if(h.Test)return Current;
    var url=FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,weather_code&daily=sunrise,sunset&timezone=auto&forecast_days=1");
    using var reply=await Net.Get(http,new Uri(url),deadline.Token).ConfigureAwait(false);
    reply.EnsureSuccessStatusCode();
    rawJson=await reply.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
   }
   var now=DateTimeOffset.UtcNow;
   var snap=ParseOpenMeteo(rawJson,city,now,false);
   if(snap!=null){
    lock(gate){
     latest=snap;
     lastAttemptUtc=now;
     statusText="已更新";
     refreshState=ServiceRefreshState.Ready;
    }
    SaveCache(snap);
    return snap;
   }
   lock(gate){
    lastAttemptUtc=now;
    statusText=latest!=null?"离线缓存中":"数据异常";
    refreshState=ServiceRefreshState.Degraded;
   }
  }catch{
   Warn.Note("external");
   lock(gate){
    lastAttemptUtc=DateTimeOffset.UtcNow;
    statusText=latest!=null?"离线缓存中":"超时/不可达";
    refreshState=ServiceRefreshState.Degraded;
   }
  }finally{
   deadline?.Dispose();
   Volatile.Write(ref active,0);
  }
  return Current;
 }
}

sealed class NetworkConsentDialog:Window {
 public bool Approved{get;private set;}

 public NetworkConsentDialog(Hub h,string title,string heading,string detail,string confirmLabel="同意并开启"){
  Title=title;
  Icon=Brand.LoadWindowIcon();
  Width=460;
  SizeToContent=SizeToContent.Height;
  ResizeMode=ResizeMode.NoResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var card=new Border{
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(18),
   Margin=new Thickness(12)
  };
  var stack=new StackPanel();
  card.Child=stack;
  stack.Children.Add(new TextBlock{Text=heading,Foreground=B(3),FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
  stack.Children.Add(new TextBlock{Text=detail,Foreground=B(4),FontSize=13,LineHeight=20,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)});

  var btnRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var cancelBtn=new Button{
   Content="取消",
   FontSize=13,
   FontWeight=FontWeights.Medium,
   Foreground=B(1),
   Background=B(5),
   BorderThickness=new Thickness(0),
   Padding=new Thickness(14,6,14,6),
   Margin=new Thickness(0,0,8,0),
   Cursor=Cursors.Hand,
   IsDefault=true,
   IsCancel=true,
   FocusVisualStyle=null,
   Template=ThemeTokens.ButtonTemplate()
  };
  var okBtn=new Button{
   Content=confirmLabel,
   FontSize=13,
   FontWeight=FontWeights.Medium,
   Foreground=B(5),
   Background=B(6),
   BorderThickness=new Thickness(0),
   Padding=new Thickness(14,6,14,6),
   Cursor=Cursors.Hand,
   FocusVisualStyle=null,
   Template=ThemeTokens.ButtonTemplate()
  };
  cancelBtn.Click+=(_,_)=>{Approved=false;DialogResult=false;Close();};
  okBtn.Click+=(_,_)=>{Approved=true;DialogResult=true;Close();};
  btnRow.Children.Add(cancelBtn);
  btnRow.Children.Add(okBtn);
  stack.Children.Add(btnRow);
  Content=card;
  Loaded+=(_,_)=>cancelBtn.Focus();
 }

 internal static bool Prompt(Hub h,Window? owner,string title,string heading,string detail,string confirmLabel="同意并开启"){
  if(h.Test||h.Safe)return false;
  var dlg=new NetworkConsentDialog(h,title,heading,detail,confirmLabel);
  if(owner!=null)dlg.Owner=owner;
  dlg.ShowDialog();
  return dlg.Approved;
 }
}

sealed class WeatherRegionPromptDialog:Window {
 internal bool SwitchRequested{get;private set;}

 internal WeatherRegionPromptDialog(Hub h,string detectedCity,string country){
  Title="确认天气地区 · 源节点";
  Icon=Brand.LoadWindowIcon();
  Width=420;
  SizeToContent=SizeToContent.Height;
  ResizeMode=ResizeMode.NoResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var card=new Border{
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(18),
   Margin=new Thickness(12)
  };
  var stack=new StackPanel();
  card.Child=stack;
  stack.Children.Add(new TextBlock{Text=$"已按系统区域匹配天气地区：{detectedCity}",Foreground=B(3),FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
  stack.Children.Add(new TextBlock{Text=$"当前识别为「{detectedCity} · {country}」。是否需要切换为其他城市/地区？（确认后将记住选择不再打扰）",Foreground=B(4),FontSize=12,LineHeight=19,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)});

  var btnRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var keepBtn=new Button{Content="保持当前",FontSize=12,FontWeight=FontWeights.Medium,Foreground=B(1),Background=B(5),BorderThickness=new Thickness(0),Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0),Cursor=Cursors.Hand,IsDefault=true,IsCancel=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  var switchBtn=new Button{Content="切换地区",FontSize=12,FontWeight=FontWeights.Medium,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(12,6,12,6),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  keepBtn.Click+=(_,_)=>{SwitchRequested=false;DialogResult=true;Close();};
  switchBtn.Click+=(_,_)=>{SwitchRequested=true;DialogResult=true;Close();};
  btnRow.Children.Add(keepBtn);
  btnRow.Children.Add(switchBtn);
  stack.Children.Add(btnRow);
  Content=card;
 }
}

sealed class CityPickerDialog:Window {
 public string SelectedCity{get;private set;}
 public double SelectedLat{get;private set;}
 public double SelectedLon{get;private set;}
 public bool Saved{get;private set;}

 readonly Hub h;
 readonly WeatherService weather;
 readonly TextBox searchBox,cityBox,latBox,lonBox;
 readonly WrapPanel listPanel;
 readonly TextBlock onlineStatus;
 readonly DispatcherTimer debounceTimer=new(){Interval=TimeSpan.FromMilliseconds(300)};
 int searchSeq;

 public CityPickerDialog(Hub h,WeatherService? weatherService=null){
  this.h=h;
  weather=weatherService??new WeatherService(h);
  Title="选择全球天气地区 · 源节点";
  Icon=Brand.LoadWindowIcon();
  Width=500;
  SizeToContent=SizeToContent.Height;
  ResizeMode=ResizeMode.NoResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  SelectedCity=h.Get("weatherCity","上海");
  SelectedLat=double.TryParse(h.Get("weatherLat","31.23"),NumberStyles.Float,CultureInfo.InvariantCulture,out var l)?l:31.23;
  SelectedLon=double.TryParse(h.Get("weatherLon","121.47"),NumberStyles.Float,CultureInfo.InvariantCulture,out var lo)?lo:121.47;

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var card=new Border{
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(16),
   Margin=new Thickness(12)
  };
  var stack=new StackPanel();
  card.Child=stack;
  stack.Children.Add(new TextBlock{Text="全球地区检索（离线内置城市即时过滤 + 可选联网模糊搜索）",Foreground=B(3),FontSize=13,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});

  var searchDock=new DockPanel{Margin=new Thickness(0,0,0,4)};
  var onlineBtn=new Button{Content="联网检索",FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(10,5,10,5),Margin=new Thickness(6,0,0,0),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  DockPanel.SetDock(onlineBtn,Dock.Right);
  searchDock.Children.Add(onlineBtn);
  searchBox=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8,5,8,5),FontSize=12,ToolTip="输入中文/英文/机场码/国家过滤（如 东京、tokyo、伦敦、纽约）"};
  searchDock.Children.Add(searchBox);
  stack.Children.Add(searchDock);

  onlineStatus=new TextBlock{Text="输入关键词即时过滤离线库；联网模糊检索需授权（300ms 防抖）。",Foreground=B(4),FontSize=11,Margin=new Thickness(0,0,0,6),TextWrapping=TextWrapping.Wrap};
  stack.Children.Add(onlineStatus);

  listPanel=new WrapPanel();
  var scroller=new ScrollViewer{Content=listPanel,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,8)};
  stack.Children.Add(scroller);

  cityBox=new TextBox{Text=SelectedCity,Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),FontSize=12,Margin=new Thickness(0,2,0,4)};
  latBox=new TextBox{Text=SelectedLat.ToString("0.####",CultureInfo.InvariantCulture),Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),FontSize=12,Width=120,Margin=new Thickness(0,2,8,4)};
  lonBox=new TextBox{Text=SelectedLon.ToString("0.####",CultureInfo.InvariantCulture),Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),FontSize=12,Width=120,Margin=new Thickness(0,2,0,4)};

  void FillCities(WeatherCityPreset[] cities){
   listPanel.Children.Clear();
   foreach(var p in cities.Take(36)){
    var preset=p;
    var b=new Button{
     Content=preset.DisplayLabel,
     FontSize=11,
     Foreground=B(5),
     Background=B(6),
     BorderThickness=new Thickness(0),
     Padding=new Thickness(8,4,8,4),
     Margin=new Thickness(0,0,5,5),
     Cursor=Cursors.Hand,
     FocusVisualStyle=null,
     Template=ThemeTokens.ButtonTemplate()
    };
    b.Click+=(_,_)=>{
     cityBox.Text=preset.Name;
     latBox.Text=preset.Lat.ToString("0.####",CultureInfo.InvariantCulture);
     lonBox.Text=preset.Lon.ToString("0.####",CultureInfo.InvariantCulture);
    };
    listPanel.Children.Add(b);
   }
  }

  async Task RunOnlineSearchAsync(bool promptConsent){
   var q=searchBox.Text.Trim();
   if(q=="")return;
   if(h.Get("weatherConsent","unset")!="allow"){
    if(!promptConsent)return;
    bool ok=NetworkConsentDialog.Prompt(
     h,this,
     "地理编码联网确认 · 源节点",
     "是否允许联网模糊检索城市坐标？",
     $"仅向 Open-Meteo 地理编码接口发送关键词「{q}」（超时 3–5 秒，不上传硬件或个人数据）。取消则继续使用离线城市库。",
     "同意并检索");
    if(!h.UpdatePreference("weatherConsent",ok?"allow":"deny",out _))return;
    if(!ok){onlineStatus.Text="已取消联网检索，继续使用离线城市库。";return;}
   }
   int seq=Interlocked.Increment(ref searchSeq);
   onlineStatus.Text="在线模糊检索中…";
   var (rows,err)=await weather.SearchOnlineCitiesAsync(q,Lifetime.Token);
   if(seq!=Volatile.Read(ref searchSeq))return;
   if(rows.Length>0){
    var merged=WeatherService.FilterOfflineCities(q).Concat(rows).DistinctBy(x=>$"{x.Name}|{x.Lat:0.0}").ToArray();
    FillCities(merged);
    onlineStatus.Text=$"已合并 {rows.Length} 个在线匹配结果。";
   }else{
    onlineStatus.Text=err==""?"在线未命中，保留离线匹配结果。":$"在线降级：{err}";
   }
  }

  FillCities(WeatherService.Presets);
  searchBox.TextChanged+=(_,_)=>{
   var filtered=WeatherService.FilterOfflineCities(searchBox.Text);
   FillCities(filtered);
   debounceTimer.Stop();
   if(h.Get("weatherConsent","unset")=="allow"&&searchBox.Text.Trim().Length>=2)debounceTimer.Start();
  };
  debounceTimer.Tick+=(_,_)=>{
   debounceTimer.Stop();
   _=RunOnlineSearchAsync(false);
  };
  onlineBtn.Click+=(_,_)=>_=RunOnlineSearchAsync(true);
  Closed+=(_,_)=>debounceTimer.Stop();

  stack.Children.Add(new TextBlock{Text="已选城市名称",Foreground=B(4),FontSize=11});
  stack.Children.Add(cityBox);
  var coordRow=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,2,0,8)};
  coordRow.Children.Add(new TextBlock{Text="纬度 ",Foreground=B(4),FontSize=11,VerticalAlignment=VerticalAlignment.Center});
  coordRow.Children.Add(latBox);
  coordRow.Children.Add(new TextBlock{Text="经度 ",Foreground=B(4),FontSize=11,VerticalAlignment=VerticalAlignment.Center});
  coordRow.Children.Add(lonBox);
  stack.Children.Add(coordRow);

  var errTb=new TextBlock{Text="",Foreground=B(7),FontSize=11,Margin=new Thickness(0,0,0,6)};
  stack.Children.Add(errTb);

  var btnRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var cancelBtn=new Button{Content="取消",FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,8,0),Cursor=Cursors.Hand,IsCancel=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  var saveBtn=new Button{Content="保存地区",FontSize=12,FontWeight=FontWeights.Medium,Foreground=B(1),Background=B(5),BorderThickness=new Thickness(0),Padding=new Thickness(12,5,12,5),Cursor=Cursors.Hand,IsDefault=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  cancelBtn.Click+=(_,_)=>{Saved=false;DialogResult=false;Close();};
  saveBtn.Click+=(_,_)=>{
   var name=cityBox.Text.Trim();
   if(name.Length is 0 or >40||name.Any(char.IsControl)){errTb.Text="城市名称须为 1–40 字";return;}
   if(!double.TryParse(latBox.Text.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var la)||Math.Abs(la)>90){errTb.Text="纬度范围须为 -90..90";return;}
   if(!double.TryParse(lonBox.Text.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var lo)||Math.Abs(lo)>180){errTb.Text="经度范围须为 -180..180";return;}
   SelectedCity=name;SelectedLat=la;SelectedLon=lo;Saved=true;DialogResult=true;Close();
  };
  btnRow.Children.Add(cancelBtn);
  btnRow.Children.Add(saveBtn);
  stack.Children.Add(btnRow);
  Content=card;
 }
}
