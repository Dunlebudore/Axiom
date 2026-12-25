using System.Net;
using System.ServiceModel.Syndication;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;

internal sealed record HotTopic(
 string Id,
 string Title,
 string Source,
 string Url="",
 string HotScore="",
 string Summary="",
 string TranslatedTitle="",
 bool IsForeignFallback=false);

internal interface IHotSearchSource {
 string Id {get;}
 string DisplayName {get;}
 string Category {get;}
 Task<HotTopic[]> FetchAsync(CancellationToken ct);
}

internal sealed record HotFeedSourceSpec(string Name,string Type,string Url);

internal sealed record HotFeedsConfig(
 int TimeoutMs,
 Dictionary<string,HotFeedSourceSpec[]> Categories,
 int MaxItems=10) {
 internal static HotFeedsConfig Empty=>new(4000,new(StringComparer.OrdinalIgnoreCase),10);
 internal static HotFeedsConfig BuiltInDefaults=>new(4000,new(StringComparer.OrdinalIgnoreCase){
  [HotSearchService.CatHot]=[
   new HotFeedSourceSpec("IT之家热榜","rss","https://www.ithome.com/rss/"),
   new HotFeedSourceSpec("中新网滚动","rss","https://www.chinanews.com.cn/rss/scroll-news.xml"),
   new HotFeedSourceSpec("少数派","rss","https://sspai.com/feed")
  ],
  [HotSearchService.CatGame]=[
   new HotFeedSourceSpec("机核网 · 游戏资讯","rss","https://www.gcores.com/rss"),
   new HotFeedSourceSpec("游研社 · 游戏资讯","rss","https://www.yystv.cn/rss/feed"),
   new HotFeedSourceSpec("小黑盒（可配置源）","json","https://api.xiaoheihe.cn/bbs/app/feeds/news?offset=0&limit=10")
  ],
  [HotSearchService.CatAi]=[
   new HotFeedSourceSpec("机器之心 · AI","rss","https://www.jiqizhixin.com/rss"),
   new HotFeedSourceSpec("量子位 · AI","rss","https://www.qbitai.com/feed"),
   new HotFeedSourceSpec("HN · AI 聚合","json","https://hn.algolia.com/api/v1/search_by_date?query=AI&tags=story&hitsPerPage=10")
  ]
 },10);
}

internal sealed class HotSearchService {
 internal const int MaxItemsPerCategory=10;
 internal const string CatHot="hot";
 internal const string CatGame="game";
 internal const string CatAi="ai";
 internal static readonly (string Key,string Label)[] CategoryTabs=[
  (CatHot,"热搜资讯"),
  (CatGame,"游戏资讯"),
  (CatAi,"AI 资讯")
 ];

 static readonly HttpClient http=CreateHttpClient();

 static HttpClient CreateHttpClient(){
  HttpClientHandler? handler=null;
  try{
   handler=new HttpClientHandler{
    AllowAutoRedirect=true,
    MaxAutomaticRedirections=3,
    UseCookies=false,
    AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
   };
   var client=new HttpClient(handler,true){
    Timeout=Timeout.InfiniteTimeSpan,
    MaxResponseContentBufferSize=3145728
   };
   client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; SourceNodeAxiom/1.0.0)");
   client.DefaultRequestHeaders.Accept.ParseAdd("application/rss+xml, application/xml, application/json, text/xml;q=0.9, */*;q=0.5");
   handler=null;
   return client;
  }finally{
   handler?.Dispose();
  }
 }

 readonly Hub h;
 readonly string? configPathOverride;
 readonly string? cachePathOverride;
 readonly Func<string,HotFeedSourceSpec,CancellationToken,Task<HotTopic[]>>? fetcherOverride;
 readonly Func<string,CancellationToken,Task<string?>>? translatorOverride;
 readonly Dictionary<string,HotTopic[]> itemsByCategory=new(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,string> statusByCategory=new(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,string> emptyReasonByCategory=new(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,bool> offlineByCategory=new(StringComparer.OrdinalIgnoreCase);
 readonly object gate=new();
 HotFeedsConfig config=HotFeedsConfig.BuiltInDefaults;

 internal string ConfigPath=>configPathOverride??Path.Combine(Layout.Data,"hot_feeds.json");
 internal string CachePath=>cachePathOverride??Path.Combine(Layout.Cache,"hot_feeds_cache.json");
 internal int TimeoutMs=>Math.Clamp(config.TimeoutMs,3000,5000);
 internal int MaxItems{get{lock(gate)return Math.Clamp(config.MaxItems,1,MaxItemsPerCategory);}}
 internal int LastConfiguredSourceCount{get{lock(gate)return config.Categories.Values.Sum(v=>v.Length);}}

 public HotSearchService(
  Hub h,
  string? configPathOverride=null,
  string? cachePathOverride=null,
  Func<string,HotFeedSourceSpec,CancellationToken,Task<HotTopic[]>>? fetcherOverride=null,
  Func<string,CancellationToken,Task<string?>>? translatorOverride=null){
  this.h=h;
  this.configPathOverride=configPathOverride;
  this.cachePathOverride=cachePathOverride;
  this.fetcherOverride=fetcherOverride;
  this.translatorOverride=translatorOverride;
  foreach(var (k,_) in CategoryTabs){
   itemsByCategory[k]=[];
   statusByCategory[k]="--";
   emptyReasonByCategory[k]="";
   offlineByCategory[k]=true;
  }
  ReloadConfig();
  LoadCache();
 }

 internal static bool IsValidSourceUrl(string? url,out Uri? parsed){
  parsed=null;
  if(string.IsNullOrWhiteSpace(url))return false;
  if(!Uri.TryCreate(url.Trim(),UriKind.Absolute,out var u))return false;
  if(u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo!=""||u.IsLoopback||u.HostNameType!=UriHostNameType.Dns||u.Fragment!="")return false;
  parsed=u;
  return true;
 }

 internal static bool TryValidateExternalUrl(string? url,out Uri? safeUri){
  safeUri=null;
  if(string.IsNullOrWhiteSpace(url))return false;
  var s=url.Trim();
  if(s.Any(char.IsControl))return false;
  if(!Uri.TryCreate(s,UriKind.Absolute,out var u))return false;
  if(u.Scheme is not ("https" or "http"))return false;
  if(u.UserInfo!=""||u.IsLoopback||u.HostNameType!=UriHostNameType.Dns)return false;
  safeUri=u;
  return true;
 }

 internal static string StripHtmlAndTrim(string? raw,int maxLen=140){
  if(string.IsNullOrWhiteSpace(raw))return "";
  var s=Regex.Replace(raw,@"<[^>]+>"," ");
  s=WebUtility.HtmlDecode(s);
  s=Regex.Replace(s,@"\s+"," ").Trim();
  s=new string(s.Where(c=>!char.IsControl(c)).ToArray());
  return s.Length>maxLen?s[..maxLen].TrimEnd()+"…":s;
 }

 internal static bool NeedsChineseTranslation(string? text){
  if(string.IsNullOrWhiteSpace(text))return false;
  int cjk=0,latin=0;
  foreach(var ch in text){
   if(ch is >= '\u4E00' and <= '\u9FFF')cjk++;
   else if(ch is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z'))latin++;
  }
  return latin>=8&&cjk==0;
 }

 internal static HotFeedsConfig ParseConfigJson(string rawJson){
  try{
   using var doc=JsonDocument.Parse(rawJson,new JsonDocumentOptions{MaxDepth=8});
   var root=doc.RootElement;
   int timeout=4000;
   if(root.TryGetProperty("timeoutMs",out var tProp)&&tProp.ValueKind==JsonValueKind.Number&&tProp.TryGetInt32(out var ms)){
    timeout=Math.Clamp(ms,3000,5000);
   }
   int maxItems=MaxItemsPerCategory;
   if(root.TryGetProperty("maxItems",out var mProp)&&mProp.ValueKind==JsonValueKind.Number&&mProp.TryGetInt32(out var mi)){
    maxItems=Math.Clamp(mi,1,MaxItemsPerCategory);
   }
   var map=new Dictionary<string,HotFeedSourceSpec[]>(StringComparer.OrdinalIgnoreCase);
   if(root.TryGetProperty("categories",out var cats)&&cats.ValueKind==JsonValueKind.Object){
    foreach(var prop in cats.EnumerateObject()){
     var key=prop.Name.Trim().ToLowerInvariant();
     if(key is not (CatHot or CatGame or CatAi))continue;
     if(prop.Value.ValueKind!=JsonValueKind.Array)continue;
     var list=new List<HotFeedSourceSpec>();
     foreach(var item in prop.Value.EnumerateArray().Take(12)){
      if(item.ValueKind!=JsonValueKind.Object)continue;
      var name=item.TryGetProperty("name",out var n)&&n.ValueKind==JsonValueKind.String?n.GetString()?.Trim()??"":"";
      var type=item.TryGetProperty("type",out var tp)&&tp.ValueKind==JsonValueKind.String?tp.GetString()?.Trim().ToLowerInvariant()??"rss":"rss";
      var url=item.TryGetProperty("url",out var u)&&u.ValueKind==JsonValueKind.String?u.GetString()?.Trim()??"":"";
      if(name==""||name.Any(char.IsControl)||type is not ("rss" or "json")||!IsValidSourceUrl(url,out _))continue;
      list.Add(new HotFeedSourceSpec(name,type,url));
     }
     map[key]=list.ToArray();
    }
   }
   return new HotFeedsConfig(timeout,map,maxItems);
  }catch{
   return HotFeedsConfig.Empty;
  }
 }

 internal void ReloadConfig(){
  HotFeedsConfig loaded=HotFeedsConfig.BuiltInDefaults;
  try{
   if(!h.Test||configPathOverride!=null){
    var p=ConfigPath;
    Layout.Check(p);
    if(File.Exists(p)){
     var text=File.ReadAllText(p,new UTF8Encoding(false,true));
     loaded=ParseConfigJson(text);
    }
   }
  }catch{
   Warn.Note("format");
   loaded=HotFeedsConfig.BuiltInDefaults;
  }
  lock(gate){config=loaded;}
 }

 void LoadCache(){
  if(h.Test&&cachePathOverride==null)return;
  try{
   var p=CachePath;
   Layout.Check(p);
   if(!File.Exists(p))return;
   var runtime=Hub.CacheRead(p);
   if(string.IsNullOrWhiteSpace(runtime.Forecast))return;
   var parsed=JsonSerializer.Deserialize<Dictionary<string,HotTopic[]>>(runtime.Forecast);
   if(parsed==null)return;
   lock(gate){
    int limit=Math.Clamp(config.MaxItems,1,MaxItemsPerCategory);
    foreach(var (k,_) in CategoryTabs){
     if(parsed.TryGetValue(k,out var rows)&&rows is {Length:>0}){
      itemsByCategory[k]=rows.Take(limit).ToArray();
      statusByCategory[k]=$"本地缓存 · {itemsByCategory[k].Length} 条";
      offlineByCategory[k]=true;
     }
    }
   }
  }catch{
   Warn.Note("cache");
  }
 }

 void SaveCacheLocked(){
  if(h.Test&&cachePathOverride==null)return;
  try{
   var p=CachePath;
   Layout.Check(p);
   var dir=Path.GetDirectoryName(p);
   if(!string.IsNullOrEmpty(dir))Layout.Ensure(dir);
   var json=JsonSerializer.Serialize(itemsByCategory);
   Hub.CacheWrite(p,JsonSerializer.SerializeToUtf8Bytes(new Hub.Runtime(Forecast:json)));
  }catch{
   Warn.Note("cache");
  }
 }

 internal static HotTopic[] ParseRssTopics(byte[] raw,string fallbackSource,int maxItems=MaxItemsPerCategory){
  if(raw.Length is <=0 or >3145728)return [];
  int limit=Math.Clamp(maxItems,1,MaxItemsPerCategory);
  try{
   using var input=new MemoryStream(raw);
   using var xml=XmlReader.Create(input,new XmlReaderSettings{
    DtdProcessing=DtdProcessing.Prohibit,
    XmlResolver=null,
    MaxCharactersInDocument=3145728
   });
   var feed=SyndicationFeed.Load(xml);
   if(feed==null)return [];
   var list=new List<HotTopic>();
   int idx=0;
   foreach(var item in feed.Items.Take(limit*2)){
    var title=StripHtmlAndTrim(item.Title?.Text,160);
    if(title=="")continue;
    var link=item.Links.FirstOrDefault(l=>l.RelationshipType=="alternate"||l.RelationshipType==null)?.Uri?.AbsoluteUri??"";
    if(!TryValidateExternalUrl(link,out _))link="";
    var summary=StripHtmlAndTrim(item.Summary?.Text??(item.Content as TextSyndicationContent)?.Text,140);
    list.Add(new HotTopic($"{fallbackSource}:{idx++}",title,fallbackSource,link,"",summary));
   }
   return list.DistinctBy(x=>x.Title,StringComparer.OrdinalIgnoreCase).Take(limit).ToArray();
  }catch{
   return [];
  }
 }

 internal static HotTopic[] ParseJsonTopics(byte[] raw,string fallbackSource,int maxItems=MaxItemsPerCategory){
  if(raw.Length is <=0 or >3145728)return [];
  int limit=Math.Clamp(maxItems,1,MaxItemsPerCategory);
  try{
   var node=JsonNode.Parse(raw);
   JsonArray? arr=node as JsonArray;
   if(arr==null&&node is JsonObject obj){
    arr=obj["data"] as JsonArray
     ??obj["items"] as JsonArray
     ??obj["hits"] as JsonArray
     ??obj["articles"] as JsonArray
     ??(obj["result"] as JsonObject)?["links"] as JsonArray;
   }
   if(arr==null)return [];
   var list=new List<HotTopic>();
   int idx=0;
   foreach(var elem in arr.Take(limit*2)){
    if(elem is not JsonObject item)continue;
    var title=(item["title"]?.ToString()??item["name"]?.ToString()??"").Trim();
    if(title.Length==0||title.Any(char.IsControl))continue;
    if(title.Length>160)title=title[..160];
    var url=(item["url"]?.ToString()??item["link"]?.ToString()??item["link_url"]?.ToString()??item["share_url"]?.ToString()??"").Trim();
    if(!TryValidateExternalUrl(url,out _))url="";
    var score=(item["hot"]?.ToString()??item["hotValue"]?.ToString()??item["score"]?.ToString()??item["points"]?.ToString()??"").Trim();
    if(score.Length>24||score.Any(char.IsControl))score="";
    var src=(item["source"]?.ToString()??fallbackSource).Trim();
    if(src.Length==0||src.Any(char.IsControl))src=fallbackSource;
    var summary=StripHtmlAndTrim(item["summary"]?.ToString()??item["description"]?.ToString()??item["digest"]?.ToString()??item["excerpt"]?.ToString(),140);
    list.Add(new HotTopic($"{fallbackSource}:{idx++}",title,src,url,score,summary));
   }
   return list.DistinctBy(x=>x.Title,StringComparer.OrdinalIgnoreCase).Take(limit).ToArray();
  }catch{
   return [];
  }
 }

 internal HotTopic[] GetTopics(string category){
  var key=NormalizeCategory(category);
  lock(gate){return itemsByCategory.GetValueOrDefault(key,[]);}
 }

 internal string GetCategoryStatus(string category){
  var key=NormalizeCategory(category);
  lock(gate){return statusByCategory.GetValueOrDefault(key,"--");}
 }

 internal RefreshStatusInfo GetRefreshStatus(string category){
  var key=NormalizeCategory(category);
  lock(gate){
   var st=statusByCategory.GetValueOrDefault(key,"--");
   bool offline=offlineByCategory.GetValueOrDefault(key,true);
   int count=itemsByCategory.GetValueOrDefault(key,[]).Length;
   if(st.Contains("刷新中"))return new(ServiceRefreshState.Refreshing,null,"");
   if(!offline&&count>0)return new(ServiceRefreshState.Ready,null,st);
   if(offline&&count>0)return new(ServiceRefreshState.Degraded,null,"离线缓存");
   return new(ServiceRefreshState.Idle,null,st);
  }
 }

 internal string GetCategoryEmptyReason(string category){
  var key=NormalizeCategory(category);
  lock(gate){
   var saved=emptyReasonByCategory.GetValueOrDefault(key,"");
   if(!string.IsNullOrWhiteSpace(saved))return saved;
  }
  if(h.Safe)return "安全模式已暂停外部资讯拉取";
  if(!h.Test&&h.Get("hotSearchConsent","unset")!="allow")return "未开启热搜联网授权（请在底部「⋯ 设置」中开启）";
  return "暂无数据或接口未返回有效条目（可点击「刷新」重试，或在 data\\hot_feeds.json 自定义源）";
 }

 internal bool IsCategoryOffline(string category){
  var key=NormalizeCategory(category);
  lock(gate){return offlineByCategory.GetValueOrDefault(key,true);}
 }

 static string NormalizeCategory(string? category)=>category?.Trim().ToLowerInvariant() switch{
  CatGame=>CatGame,
  CatAi=>CatAi,
  _=>CatHot
 };

 internal HotFeedSourceSpec[] GetSources(string category){
  var key=NormalizeCategory(category);
  lock(gate){return config.Categories.GetValueOrDefault(key,[]);}
 }

 async Task<HotTopic[]> FetchOneAsync(string category,HotFeedSourceSpec spec,int maxItems,CancellationToken ct){
  if(fetcherOverride!=null){
   return await fetcherOverride(category,spec,ct).ConfigureAwait(false);
  }
  if(h.Safe||h.Test)throw new InvalidOperationException("offline");
  if(h.Get("hotSearchConsent","unset")!="allow")throw new InvalidOperationException("consent-required");
  if(!IsValidSourceUrl(spec.Url,out var uri)||uri==null)throw new InvalidDataException("invalid url");
  using var reply=await Net.Get(http,uri,ct).ConfigureAwait(false);
  var raw=await reply.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
  return spec.Type=="json"
   ?ParseJsonTopics(raw,spec.Name,maxItems)
   :ParseRssTopics(raw,spec.Name,maxItems);
 }

 async Task<(HotTopic[]? Rows,string? FailReason)> TryFetchOneWithTimeoutAsync(string category,HotFeedSourceSpec spec,int timeoutMs,int maxItems,CancellationToken ct){
  using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
  deadline.CancelAfter(timeoutMs);
  try{
   var rows=await FetchOneAsync(category,spec,maxItems,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
   return (rows,rows.Length==0?"源返回 0 条":null);
  }catch(InvalidOperationException ex)when(ex.Message=="consent-required"){
   return (null,"未授权联网");
  }catch(OperationCanceledException){
   Warn.Note("external");
   return (null,"请求超时");
  }catch{
   Warn.Note("external");
   return (null,"接口不可达或格式受限");
  }
 }

 async Task<HotTopic[]> EnrichAiTranslationAsync(HotTopic[] rows,CancellationToken ct){
  if(rows.Length==0)return rows;
  var result=new HotTopic[rows.Length];
  for(int i=0;i<rows.Length;i++){
   var item=rows[i];
   if(!NeedsChineseTranslation(item.Title)){
    result[i]=item;
    continue;
   }
   if(translatorOverride!=null){
    try{
     var translated=await translatorOverride(item.Title,ct).ConfigureAwait(false);
     if(!string.IsNullOrWhiteSpace(translated)){
      result[i]=item with{TranslatedTitle=translated.Trim(),IsForeignFallback=false};
      continue;
     }
    }catch{}
   }
   result[i]=item with{IsForeignFallback=true};
  }
  return result;
 }

 internal async Task<HotTopic[]> RefreshCategoryAsync(string category,CancellationToken ct){
  var key=NormalizeCategory(category);
  HotFeedSourceSpec[] sources;
  int timeout;
  int limit;
  lock(gate){
   sources=config.Categories.GetValueOrDefault(key,[]);
   timeout=Math.Clamp(config.TimeoutMs,3000,5000);
   limit=Math.Clamp(config.MaxItems,1,MaxItemsPerCategory);
  }
  if(h.Safe||sources.Length==0){
   lock(gate){
    offlineByCategory[key]=true;
    var cached=itemsByCategory.GetValueOrDefault(key,[]);
    statusByCategory[key]=cached.Length>0?$"离线缓存中 · {cached.Length} 条":"--";
    emptyReasonByCategory[key]=h.Safe?"安全模式已暂停外部资讯拉取":"未配置可用数据源（可在 data\\hot_feeds.json 添加源）";
    return cached;
   }
  }
  var collected=new List<HotTopic>();
  var reasons=new List<string>();
  bool anySuccess=false;
  foreach(var spec in sources){
   if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)break;
   var (rows,failReason)=await TryFetchOneWithTimeoutAsync(key,spec,timeout,limit,ct).ConfigureAwait(false);
   if(rows is {Length:>0}){
    collected.AddRange(rows);
    anySuccess=true;
   }else if(!string.IsNullOrWhiteSpace(failReason)){
    reasons.Add($"{spec.Name}:{failReason}");
   }
  }
  if(anySuccess){
   var merged=collected
    .Where(x=>!string.IsNullOrWhiteSpace(x.Title))
    .DistinctBy(x=>x.Title,StringComparer.OrdinalIgnoreCase)
    .Take(limit)
    .ToArray();
   if(key==CatAi){
    // 中文源优先排序，再保留英文聚合源（无翻译器时标记回退原文）
    merged=merged
     .OrderBy(x=>NeedsChineseTranslation(x.Title)?1:0)
     .ToArray();
    merged=await EnrichAiTranslationAsync(merged,ct).ConfigureAwait(false);
   }
   lock(gate){
    itemsByCategory[key]=merged;
    offlineByCategory[key]=false;
    statusByCategory[key]=$"已更新 · {merged.Length} 条";
    emptyReasonByCategory[key]="";
    SaveCacheLocked();
    return merged;
   }
  }
  lock(gate){
   offlineByCategory[key]=true;
   var fallback=itemsByCategory.GetValueOrDefault(key,[]);
   statusByCategory[key]=fallback.Length>0?$"离线缓存中 · {fallback.Length} 条":"--";
   emptyReasonByCategory[key]=reasons.Count>0
    ?$"本次拉取 0 条（{string.Join("；",reasons.Take(2))}），可在 data\\hot_feeds.json 自定义源"
    :"请求超时或网络不可达，无本地缓存";
   return fallback;
  }
 }

 internal Task RefreshAllCategoriesAsync(CancellationToken ct)=>
  Task.WhenAll(
   RefreshCategoryAsync(CatHot,ct),
   RefreshCategoryAsync(CatGame,ct),
   RefreshCategoryAsync(CatAi,ct));

 internal void SeedTopicsForTest(string category,HotTopic[] topics,string statusText){
  if(!h.Test)throw new InvalidOperationException();
  var key=NormalizeCategory(category);
  lock(gate){
   itemsByCategory[key]=topics;
   statusByCategory[key]=statusText;
   offlineByCategory[key]=false;
   emptyReasonByCategory[key]="";
  }
 }
}
