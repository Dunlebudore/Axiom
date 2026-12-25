using System.Net;
using System.Security.Cryptography;
using System.Text;

internal sealed record MailBodyDocument(
 string MailId,
 string MessageId,
 string From,
 string Subject,
 string DateText,
 string PlainTextBody,
 bool FromHtmlFallback,
 DateTimeOffset CachedAtUtc);

internal static class MailMimeParser {
 internal static string StripHtmlToPlainText(string? html){
  if(string.IsNullOrWhiteSpace(html))return "";
  var s=html;
  // 移除注释与所有危险/远程资源标签（绝不执行脚本或加载外部图片）
  s=Regex.Replace(s,@"<!--[\s\S]*?-->","",RegexOptions.CultureInvariant);
  s=Regex.Replace(s,@"<\s*(script|style|iframe|object|embed|noscript|svg|head)\b[^>]*>[\s\S]*?<\s*/\s*\1\s*>","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  s=Regex.Replace(s,@"<\s*(img|link|meta|script|style|iframe|object|embed|svg)\b[^>]*/?\s*>","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  // 块级标签转换行
  s=Regex.Replace(s,@"<\s*br\s*/?\s*>","\n",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  s=Regex.Replace(s,@"<\s*/\s*(p|div|li|tr|h[1-6]|blockquote|section|article)\s*>","\n",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  s=Regex.Replace(s,@"<\s*li\b[^>]*>","• ",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  // 剥离剩余所有 HTML 标签
  s=Regex.Replace(s,@"<[^>]+>","",RegexOptions.CultureInvariant);
  s=WebUtility.HtmlDecode(s);
  s=s.Replace("\r\n","\n").Replace('\r','\n');
  s=Regex.Replace(s,@"[ \t\f\v]+\n","\n");
  s=Regex.Replace(s,@"\n{3,}","\n\n");
  return s.Trim();
 }

 static (Dictionary<string,string> Headers,string Body) SplitHeadersAndBody(string raw){
  var normalized=raw.Replace("\r\n","\n").Replace('\r','\n');
  int sep=normalized.IndexOf("\n\n",StringComparison.Ordinal);
  string headerBlock=sep>=0?normalized[..sep]:normalized;
  string bodyBlock=sep>=0?normalized[(sep+2)..]:"";
  var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  string? lastKey=null;
  foreach(var line in headerBlock.Split('\n')){
   if((line.StartsWith(' ')||line.StartsWith('\t'))&&lastKey!=null){
    headers[lastKey]=headers[lastKey]+" "+line.Trim();
    continue;
   }
   int colon=line.IndexOf(':');
   if(colon<=0)continue;
   var key=line[..colon].Trim();
   var val=line[(colon+1)..].Trim();
   lastKey=key;
   if(!headers.ContainsKey(key))headers[key]=val;
  }
  return (headers,bodyBlock);
 }

 static Encoding ResolveCharset(string? contentType){
  if(!string.IsNullOrWhiteSpace(contentType)){
   var m=Regex.Match(contentType,@"charset\s*=\s*""?([A-Za-z0-9_\-]+)""?",RegexOptions.IgnoreCase);
   if(m.Success){
    var name=m.Groups[1].Value.Trim();
    try{
     Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
     return Encoding.GetEncoding(name);
    }catch{}
   }
  }
  return Encoding.UTF8;
 }

 static string DecodeTransferBody(string rawBody,string? transferEncoding,string? contentType){
  var cte=(transferEncoding??"").Trim().ToLowerInvariant();
  var enc=ResolveCharset(contentType);
  try{
   if(cte=="base64"){
    var clean=Regex.Replace(rawBody,@"\s+","");
    return enc.GetString(Convert.FromBase64String(clean));
   }
   if(cte=="quoted-printable"){
    var unfolded=Regex.Replace(rawBody,@"=\n","");
    var bytes=new List<byte>(unfolded.Length);
    for(int i=0;i<unfolded.Length;i++){
     if(unfolded[i]=='='&&i+2<unfolded.Length&&byte.TryParse(unfolded.AsSpan(i+1,2),System.Globalization.NumberStyles.HexNumber,null,out var b)){
      bytes.Add(b);
      i+=2;
     }else{
      bytes.Add((byte)unfolded[i]);
     }
    }
    return enc.GetString(bytes.ToArray());
   }
  }catch{}
  return rawBody.Trim();
 }

 static void CollectParts(string rawEntity,List<string> plainParts,List<string> htmlParts,int depth){
  if(depth>4||string.IsNullOrWhiteSpace(rawEntity))return;
  var (headers,body)=SplitHeadersAndBody(rawEntity);
  var ct=headers.GetValueOrDefault("Content-Type","text/plain; charset=utf-8");
  var cte=headers.GetValueOrDefault("Content-Transfer-Encoding","");
  if(ct.StartsWith("multipart/",StringComparison.OrdinalIgnoreCase)){
   var bm=Regex.Match(ct,@"boundary\s*=\s*(?:""([^""]+)""|([^;\s]+))",RegexOptions.IgnoreCase);
   if(bm.Success){
    var boundary=bm.Groups[1].Success?bm.Groups[1].Value:bm.Groups[2].Value;
    var marker="--"+boundary;
    var segments=body.Split(marker,StringSplitOptions.None);
    for(int i=1;i<segments.Length;i++){
     var seg=segments[i];
     if(seg.StartsWith("--",StringComparison.Ordinal))break;
     if(seg.StartsWith('\n'))seg=seg[1..];
     CollectParts(seg,plainParts,htmlParts,depth+1);
    }
    return;
   }
  }
  var disp=headers.GetValueOrDefault("Content-Disposition","");
  if(disp.StartsWith("attachment",StringComparison.OrdinalIgnoreCase))return;
  var decoded=DecodeTransferBody(body,cte,ct);
  if(ct.StartsWith("text/html",StringComparison.OrdinalIgnoreCase)){
   if(!string.IsNullOrWhiteSpace(decoded))htmlParts.Add(decoded);
  }else if(ct.StartsWith("text/plain",StringComparison.OrdinalIgnoreCase)||!ct.Contains('/')){
   if(!string.IsNullOrWhiteSpace(decoded))plainParts.Add(decoded.Trim());
  }
 }

 internal static (string PlainText,bool FromHtmlFallback,string MessageId) ParseRawMessage(string? rawMime){
  if(string.IsNullOrWhiteSpace(rawMime))return ("",false,"");
  var (rootHeaders,_)=SplitHeadersAndBody(rawMime);
  var msgId=rootHeaders.GetValueOrDefault("Message-ID","").Trim().Trim('<','>');
  var plainParts=new List<string>();
  var htmlParts=new List<string>();
  CollectParts(rawMime,plainParts,htmlParts,0);
  if(plainParts.Count>0){
   var text=string.Join("\n\n",plainParts).Replace("\r\n","\n").Trim();
   if(text.Length>65536)text=text[..65536]+"\n…（内容过长已截断）";
   return (text,false,msgId);
  }
  if(htmlParts.Count>0){
   var text=StripHtmlToPlainText(string.Join("\n",htmlParts));
   if(text.Length>65536)text=text[..65536]+"\n…（内容过长已截断）";
   return (text,true,msgId);
  }
  var (_,fallbackBody)=SplitHeadersAndBody(rawMime);
  var trimmed=fallbackBody.Replace("\r\n","\n").Trim();
  if(trimmed.Length>65536)trimmed=trimmed[..65536]+"\n…（内容过长已截断）";
  return (trimmed,false,msgId);
 }
}

internal sealed class MailBodyCache {
 readonly string? dirOverride;
 readonly bool persistToDisk;
 readonly Dictionary<string,MailBodyDocument> mem=new(StringComparer.OrdinalIgnoreCase);
 readonly object gate=new();

 internal string CacheDir=>dirOverride??Path.Combine(Layout.Data,"mail_cache");

 internal MailBodyCache(bool persistToDisk,string? dirOverride=null){
  this.persistToDisk=persistToDisk;
  this.dirOverride=dirOverride;
 }

 internal static string ComputeCacheKey(string mailId,string? messageId){
  var raw=!string.IsNullOrWhiteSpace(messageId)?messageId.Trim():(mailId??"").Trim();
  return raw.ToLowerInvariant();
 }

 string FilePathForKey(string cacheKey){
  var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey))).ToLowerInvariant()[..32];
  return Path.Combine(CacheDir,hash+".dpapi");
 }

 internal bool Save(MailBodyDocument doc,out string error){
  error="";
  var key=ComputeCacheKey(doc.MailId,doc.MessageId);
  if(key==""){error="缓存键为空";return false;}
  lock(gate){
   mem[key]=doc;
   if(!persistToDisk)return true;
   byte[]? plain=null;
   try{
    var path=FilePathForKey(key);
    Layout.Check(path);
    Layout.Ensure(CacheDir);
    plain=JsonSerializer.SerializeToUtf8Bytes(doc);
    var cipher=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
    Atomic.Write(path,cipher);
    return true;
   }catch{
    error="本地 DPAPI 邮件缓存写入失败";
    Warn.Note("cache");
    return false;
   }finally{
    if(plain!=null)CryptographicOperations.ZeroMemory(plain);
   }
  }
 }

 internal MailBodyDocument? TryLoad(string mailId,string? messageId=null){
  var key=ComputeCacheKey(mailId,messageId);
  if(key=="")return null;
  lock(gate){
   if(mem.TryGetValue(key,out var cached))return cached;
   if(!persistToDisk)return null;
   byte[]? plain=null;
   try{
    var path=FilePathForKey(key);
    Layout.Check(path);
    if(!File.Exists(path))return null;
    var cipher=File.ReadAllBytes(path);
    plain=ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
    var doc=JsonSerializer.Deserialize<MailBodyDocument>(plain);
    if(doc!=null)mem[key]=doc;
    return doc;
   }catch{
    Warn.Note("cache");
    return null;
   }finally{
    if(plain!=null)CryptographicOperations.ZeroMemory(plain);
   }
  }
 }
}
