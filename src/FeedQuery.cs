using System.Text;

internal sealed record FeedItem(string Id,string Tab,string Title,string Source,string Status,long Timestamp,bool IsPending=false);

static class FeedQuery {
 internal static FeedItem[] Filter(IEnumerable<FeedItem> items,string keyword,string statusFilter){
  var kw=(keyword??"").Trim();
  var st=string.IsNullOrWhiteSpace(statusFilter)?"all":statusFilter.Trim().ToLowerInvariant();
  return items.Where(item=>{
   if(st!="all"&&!string.Equals(item.Status,st,StringComparison.OrdinalIgnoreCase)&&!(st=="pending"&&item.IsPending))return false;
   if(kw.Length==0)return true;
   return item.Title.Contains(kw,StringComparison.OrdinalIgnoreCase)||item.Source.Contains(kw,StringComparison.OrdinalIgnoreCase);
  }).ToArray();
 }

 internal static string StatusLabel(string status)=>status switch{
  "held"=>"待核对",
  "pending"=>"待发",
  "done"=>"已处理",
  _=>"待处理"
 };

 internal static string StatusLabel(FeedItem item)=>item.Status=="done"&&item.IsPending?"已处理 · 待发":StatusLabel(item.Status);

 internal static string SourceLabel(string source)=>source switch{
  "desktop"=>"桌面",
  "wechat"=>"微信",
  "pwa"=>"手机",
  "news"=>"热搜资讯",
  "games"=>"游戏资讯",
  _=>source
 };

 internal static string FormatMarkdown(FeedItem item)=>
  $"- [{StatusLabel(item)}] ({SourceLabel(item.Source)}) {item.Title}";

 internal static string ExportSnapshot(Hub h,string tab,FeedItem[] items,string keyword,string statusFilter){
  var rawDir=h.Get("feedExportDir");
  if(string.IsNullOrWhiteSpace(rawDir))throw new InvalidOperationException("未配置导出目录 feedExportDir");
  var dir=h.PathOK(rawDir,true);
  var safeTab=tab is "news" or "games" or "demands"?tab:"feed";
  var stamp=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("yyyyMMdd-HHmmss");
  var file=Path.Combine(dir,$"feed-{safeTab}-{stamp}.md");
  var sb=new StringBuilder();
  sb.AppendLine($"# Axiom 信息流归档快照 · {safeTab}");
  sb.AppendLine($"导出时间：{DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)):yyyy-MM-dd HH:mm:ss}（北京时间）");
  if(!string.IsNullOrWhiteSpace(keyword))sb.AppendLine($"关键词：{keyword.Trim()}");
  if(!string.IsNullOrWhiteSpace(statusFilter)&&statusFilter!="all")sb.AppendLine($"状态筛选：{StatusLabel(statusFilter)}");
  sb.AppendLine();
  if(items.Length==0)sb.AppendLine("（无匹配条目）");
  else foreach(var item in items)sb.AppendLine(FormatMarkdown(item));
  Atomic.Text(file,sb.ToString());
  return file;
 }
}
