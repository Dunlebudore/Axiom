using System.Globalization;
using System.Text.Json.Nodes;

record HourPoint(double Celsius,int Rain);
record WeatherState(string Location="",string Attempt="",int Failures=0,DateTimeOffset Resume=default,Dictionary<string,HourPoint>? Hours=null);
record Journey(string Label,string Text,bool Rain,bool Cold);
sealed class Commute(Hub h,string? cache){
 WeatherState state=Load(cache);
 static WeatherState Load(string? file){
  if(file==null)return new();
  try{return JsonSerializer.Deserialize<WeatherState>(Hub.CacheRead(file).Forecast)??new();}
  catch{return new();}
 }
 void Save(){
  if(cache==null)return;
  try{Hub.CacheWrite(cache,JsonSerializer.SerializeToUtf8Bytes(new Hub.Runtime(Forecast:JsonSerializer.Serialize(state))));}
  catch{Warn.Note("cache");}
 }
 string Location=>h.Get("latitude")+"|"+h.Get("longitude");
 public bool Offline=>state.Location==Location&&state.Failures>0;
 static readonly HttpClient client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=262144};
 async Task<string> Fetch(CancellationToken token){
  if(h.Test||h.Safe)throw new InvalidOperationException();
  var lat=double.Parse(h.Get("latitude"),CultureInfo.InvariantCulture);
  var lon=double.Parse(h.Get("longitude"),CultureInfo.InvariantCulture);
  if(!(Math.Abs(lat)<=90&&Math.Abs(lon)<=180))throw new InvalidDataException();
  var url=FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&hourly=temperature_2m,precipitation_probability&timezone=Asia%2FShanghai&forecast_days=3");
  using var reply=await client.GetAsync(url,token);
  reply.EnsureSuccessStatusCode();
  return JsonNode.Parse(await reply.Content.ReadAsStringAsync(token))!["hourly"]!.ToJsonString();
 }
 internal static Dictionary<string,HourPoint> Parse(string json,DateOnly start){
  var j=JsonNode.Parse(json)!;
  var times=j["time"]!.AsArray();var t=j["temperature_2m"]!.AsArray();var r=j["precipitation_probability"]!.AsArray();
  if(times.Count!=72||t.Count!=72||r.Count!=72)throw new InvalidDataException();
  var map=new Dictionary<string,HourPoint>();
  for(int i=0;i<72;i++){
   var key=start.ToDateTime(TimeOnly.MinValue).AddHours(i).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture);
   if((string?)times[i]!=key||t[i]==null||r[i]==null)throw new InvalidDataException();
   double temp=(double)t[i]!;int rain=(int)r[i]!;
   if(temp is <-100 or >70||rain is <0 or >100)throw new InvalidDataException();
   map.Add(key,new(temp,rain));
  }
  return map;
 }
 internal async Task Refresh(bool manual,DateTimeOffset now,Func<CancellationToken,Task<string>>? source=null,int timeout=8000){
  if(!h.On("weather")||h.Demo||h.Test&&source==null)return;
  if(state.Location!=Location)state=new(Location);
  if(now<state.Resume||!manual&&state.Attempt==h.Date)return;
  using var deadline=CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
  deadline.CancelAfter(timeout);
  var day=h.Today;var place=Location;
  try{
   var json=await (source??Fetch)(deadline.Token).WaitAsync(deadline.Token);
   var hours=Parse(json,day);
   if(place!=Location||day!=h.Today||Lifetime.Token.IsCancellationRequested)return;
   state=new(place,h.Date,Hours:hours);
  }catch{
   if(Lifetime.Token.IsCancellationRequested||day!=h.Today||place!=Location)return;
   var fail=FailurePolicy.Next(state.Failures,source==null?DateTimeOffset.UtcNow:now);
   state=state with{Attempt=h.Date,Failures=fail.n,Resume=fail.resume};
   Warn.Note("external");
  }
  Save();
 }
 internal IEnumerable<Journey> Trips(int offset){
  var date=h.Today.AddDays(offset);var shift=h.Shift(date);
  int previous=-1;
  foreach(var value in h.List("hours."+shift)){
   if(!int.TryParse(value,out var hour)||hour is <0 or >23)continue;
   bool next=hour<previous;previous=hour;
   var when=date.AddDays(next?1:0).ToDateTime(new TimeOnly(hour,0));
   string label=(next?"次日":"")+hour.ToString("00")+"时";
   string Key(DateTime d)=>d.ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture);
   if(state.Location!=Location||state.Hours==null||!state.Hours.TryGetValue(Key(when),out var p)){
    yield return new(label,"",false,false);continue;
   }
   double drop=state.Hours.TryGetValue(Key(when.AddHours(-3)),out var earlier)?earlier.Celsius-p.Celsius:0;
   bool rain=p.Rain>=h.Num("rainPercent",50),cold=drop>=h.Num("dropC",4);
   yield return new(label,$"{p.Celsius:0.#}°  降水 {p.Rain}%"+(rain?" 带伞":"")+(cold?$" 降温 {drop:0.#}°":""),rain,cold);
  }
 }
 public string Summary(){
  var rows=Trips(0).ToArray();
  return (rows.Length==0?"今天没有排定通勤":string.Join("\n",rows.Select(x=>x.Label+" "+(x.Text==""?"暂无预报":x.Text))));
 }
 internal void DemoHours(string json)=>state=new(Location,h.Date,Hours:Parse(json,h.Today));
}
partial class Window09{
 void MemoCapsule(Panel row){
  var memo=api.Vocabulary;
  if(!memo.IsEnabled){
   if(h.On("memoPillHideWhenDisabled"))return;
   var offLine=new StackPanel{Orientation=Orientation.Horizontal};
   var offIcon=Stroke("M3 4 H9 Q11 4 11 6 V16 Q11 14 9 14 H3 Z M17 4 H11 Q9 4 9 6 V16 Q9 14 11 14 H17 Z",B(4),1.4);
   offIcon.Width=18;offIcon.Height=17;offIcon.VerticalAlignment=VerticalAlignment.Center;offLine.Children.Add(offIcon);
   T(offLine,"墨墨 · 未启用",12,4);
   row.Children.Add(new Border{Child=offLine,Padding=new Thickness(10,3,10,3),CornerRadius=new CornerRadius(ThemeTokens.PillRadius),Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1),Margin=new Thickness(3),ToolTip="墨墨背单词 · 未启用（可在 preferences.md 开启 memo=true 或设置 memoPillHideWhenDisabled=true 隐藏）"});
   return;
  }
  string label;int color;string tip;
  if(memo.Rows is [var day,var progress,var words,var behind]&&day==h.Date){
   label="墨墨 · "+progress.Replace("今日  ","");
   color=behind=="True"&&!h.Recovery?7:5;
   tip=$"墨墨背单词 · {memo.GetHealthStatus()}\n今日遗忘词：{words}\n点击手动刷新";
  }else{
   label="墨墨 · "+memo.GetHealthStatus();
   color=4;
   tip="墨墨背单词 · 点击手动刷新";
  }
  var line=new StackPanel{Orientation=Orientation.Horizontal};
  var icon=Stroke("M3 4 H9 Q11 4 11 6 V16 Q11 14 9 14 H3 Z M17 4 H11 Q9 4 9 6 V16 Q9 14 11 14 H17 Z",B(color),1.5);
  icon.Width=18;icon.Height=17;icon.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(icon);
  T(line,label,12,color,true);
  T(line,"↻",11,4);
  var pill=new Border{Child=line,Padding=new Thickness(10,3,10,3),CornerRadius=new CornerRadius(ThemeTokens.PillRadius),Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1),Margin=new Thickness(3),Cursor=System.Windows.Input.Cursors.Hand,ToolTip=tip};
  pill.MouseLeftButtonUp+=(_,_)=>_=Work("墨墨",()=>memo.RefreshAsync(Lifetime.Token));
  row.Children.Add(pill);
 }
 void CommuteBar(Panel top){
  var row=Row(top);
  for(int i=0;i<2;i++){
   var trips=api.Route.Trips(i).ToArray();
   var line=new StackPanel{Orientation=Orientation.Horizontal};
   var icon=Stroke(trips.Any(x=>x.Rain)?"M2 11 Q10 -5 18 11 H2 M10 4 V16 Q10 20 6 17":"M2 13 C-1 8 3 6 5 6 C8 -1 16 2 16 7 C22 7 22 14 17 14 H4 Z",B(5),1.6);
   icon.Width=20;icon.Height=18;icon.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(icon);
   TabularText(T(line,(i==0?"今日 ":"明日 ")+h.Shift(h.Today.AddDays(i)),12,5,true));
   if(trips.Length==0)TabularText(T(line,"无通勤",12,4));
   foreach(var x in trips)TabularText(T(line,x.Label+" "+x.Text,12,x.Rain||x.Cold?7:3,x.Rain||x.Cold));
   row.Children.Add(new Border{Child=line,Padding=new Thickness(10,3,10,3),CornerRadius=new CornerRadius(ThemeTokens.PillRadius),Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1),Margin=new Thickness(3),ToolTip="降温按通勤前 3 小时计算"});
  }
  if(api.Route.Offline)T(row,"离线缓存中",12,4);
  else if(h.Demo||!h.On("weather"))T(row,h.Test&&api.Route.Trips(0).Any(x=>x.Text!="")?"演示天气":"天气未启用",12,4);
  MemoCapsule(row);
 }
}


