using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;

internal enum MailConnectionState { Unconfigured, ConfiguredReadOnly, Checking, Connected, Failed }

internal sealed record MailAccountConfig(
 string Provider,
 string Address,
 string ImapHost,
 int ImapPort,
 bool UseSsl,
 bool HasCredential,
 string Protocol="IMAP") {
 internal bool IsConfigured=>
  !string.IsNullOrWhiteSpace(Address)
  &&!string.IsNullOrWhiteSpace(ImapHost)
  &&ImapPort is >=1 and <=65535;
}

internal static class MailPresets {
 internal static readonly string[] Providers=["Gmail","163","QQ","Custom"];
 internal static readonly string[] Protocols=["IMAP","POP3","SMTP"];

 internal static (string Host,int Port,bool UseSsl) ForProviderProtocol(string provider,string protocol){
  var proto=(protocol??"IMAP").Trim().ToUpperInvariant();
  return (provider,proto) switch{
   ("163","IMAP")=>("imap.163.com",993,true),
   ("163","POP3")=>("pop.163.com",995,true),
   ("163","SMTP")=>("smtp.163.com",465,true),
   ("Gmail","IMAP")=>("imap.gmail.com",993,true),
   ("Gmail","POP3")=>("pop.gmail.com",995,true),
   ("Gmail","SMTP")=>("smtp.gmail.com",465,true),
   ("QQ","IMAP")=>("imap.qq.com",993,true),
   ("QQ","POP3")=>("pop.qq.com",995,true),
   ("QQ","SMTP")=>("smtp.qq.com",465,true),
   _=>("",proto switch{"POP3"=>995,"SMTP"=>465,_=>993},true)
  };
 }

 internal static (string Host,int Port,bool UseSsl) ForProvider(string provider)=>
  ForProviderProtocol(provider,"IMAP");
}

internal sealed class MailConnector:IConnector {
 readonly Hub h;
 readonly Func<MailAccountConfig,CancellationToken,Task<Mail[]>>? fetcher;
 readonly Func<MailAccountConfig,Mail,CancellationToken,Task<string?>>? rawBodyFetcher;
 readonly Func<DateTimeOffset> clock;
 readonly string? credDirOverride;
 readonly int timeoutMs;
 bool memoryCredentialSet;
 int active;
 int failures;
 DateTimeOffset resumeAt;

 internal MailBodyCache BodyCache{get;}
 internal MailConnectionState State{get;private set;}=MailConnectionState.Unconfigured;
 internal string LastStatusMessage{get;private set;}="未配置 · 只读回退";
 internal string LastReason{get;private set;}="未配置账号";
 internal Mail[] CachedMessages{get;private set;}=[];
 internal DateTimeOffset? LastCheckedAt{get;private set;}

 public string Id=>"mail";
 public bool IsEnabled=>!h.Safe&&CurrentConfig().IsConfigured;

 public MailConnector(
  Hub h,
  Func<MailAccountConfig,CancellationToken,Task<Mail[]>>? fetcher=null,
  Func<DateTimeOffset>? clock=null,
  string? credDirOverride=null,
  int timeoutMs=4500,
  Func<MailAccountConfig,Mail,CancellationToken,Task<string?>>? rawBodyFetcher=null,
  string? mailCacheDirOverride=null){
  this.h=h;
  this.fetcher=fetcher;
  this.rawBodyFetcher=rawBodyFetcher;
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
  this.credDirOverride=credDirOverride;
  this.timeoutMs=Math.Clamp(timeoutMs,1000,10000);
  BodyCache=new MailBodyCache(!h.Test||mailCacheDirOverride!=null,mailCacheDirOverride);
  SyncInitialState();
 }

 string CredentialPath{
  get{
   var dir=credDirOverride??Path.Combine(Layout.Data,"credentials");
   return Path.Combine(dir,"mail-secret.dpapi");
  }
 }

 bool HasStoredCredential(){
  if(h.Test&&credDirOverride==null)return memoryCredentialSet;
  try{
   var p=CredentialPath;
   Layout.Check(p);
   return File.Exists(p)||memoryCredentialSet;
  }catch{return false;}
 }

 byte[]? ReadStoredCredentialBytes(){
  if(h.Test&&credDirOverride==null)return null;
  try{
   var p=CredentialPath;
   Layout.Check(p);
   if(!File.Exists(p))return null;
   var cipher=File.ReadAllBytes(p);
   return ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
  }catch{
   return null;
  }
 }

 internal MailAccountConfig CurrentConfig(){
  var provider=h.Get("mailProvider","Gmail");
  if(!MailPresets.Providers.Contains(provider))provider="Gmail";
  var protocol=h.Get("mailProtocol","IMAP").ToUpperInvariant();
  if(!MailPresets.Protocols.Contains(protocol))protocol="IMAP";
  var address=h.Get("mailAddress","").Trim();
  var host=h.Get("mailImapHost","").Trim();
  if(host==""&&provider!="Custom")host=MailPresets.ForProviderProtocol(provider,protocol).Host;
  int port=int.TryParse(h.Get("mailImapPort",""),out var p)&&p is >=1 and <=65535?p:MailPresets.ForProviderProtocol(provider,protocol).Port;
  bool useSsl=h.Get("mailUseSsl","true")!="false";
  return new MailAccountConfig(provider,address,host,port,useSsl,HasStoredCredential(),protocol);
 }

 void SyncInitialState(){
  var cfg=CurrentConfig();
  if(!cfg.IsConfigured){
   State=MailConnectionState.Unconfigured;
   LastStatusMessage="未配置 · 只读回退";
   LastReason="未填写邮箱与服务器";
  }else{
   State=MailConnectionState.ConfiguredReadOnly;
   LastStatusMessage=$"已配置 ({cfg.Provider}) · 只读待检";
   LastReason=cfg.HasCredential?"凭据已加密占位":"未存授权码（仅占位）";
  }
 }

 internal static bool ValidateConfig(MailAccountConfig cfg,out string reason){
  reason="";
  if(!MailPresets.Providers.Contains(cfg.Provider)){reason="邮箱类型不支持";return false;}
  var addr=(cfg.Address??"").Trim();
  if(addr==""||addr.Length>120||addr.Any(char.IsControl)||!Regex.IsMatch(addr,@"^[^@\s]+@[^@\s]+\.[^@\s]+$")){
   reason="请输入合法邮箱地址";
   return false;
  }
  var host=(cfg.ImapHost??"").Trim();
  if(host==""||host.Length>120||host.Any(char.IsControl)||Uri.CheckHostName(host)!=UriHostNameType.Dns||host.Equals("localhost",StringComparison.OrdinalIgnoreCase)){
   reason="IMAP 主机须为合法 DNS 域名";
   return false;
  }
  if(cfg.ImapPort is <1 or >65535){reason="IMAP 端口须在 1–65535 之间";return false;}
  return true;
 }

 internal static string DecodeMimeHeader(string raw){
  if(string.IsNullOrWhiteSpace(raw))return "";
  var decoded=Regex.Replace(raw,@"=\?([^?]+)\?([BQqb])\?([^?]+)\?=",m=>{
   try{
    var cs=m.Groups[1].Value.Trim();
    var enc=cs.Equals("gb2312",StringComparison.OrdinalIgnoreCase)||cs.Equals("gbk",StringComparison.OrdinalIgnoreCase)
     ?Encoding.GetEncoding("utf-8")
     :Encoding.GetEncoding(cs);
    var mode=m.Groups[2].Value.ToUpperInvariant();
    var data=m.Groups[3].Value;
    if(mode=="B"){
     return enc.GetString(Convert.FromBase64String(data));
    }
    var bytes=new List<byte>();
    for(int i=0;i<data.Length;i++){
     if(data[i]=='_')bytes.Add((byte)' ');
     else if(data[i]=='='&&i+2<data.Length&&byte.TryParse(data.AsSpan(i+1,2),System.Globalization.NumberStyles.HexNumber,null,out var b)){
      bytes.Add(b);
      i+=2;
     }else bytes.Add((byte)data[i]);
    }
    return enc.GetString(bytes.ToArray());
   }catch{
    return m.Value;
   }
  });
  return Regex.Replace(decoded,@"\s+"," ").Trim();
 }

 static string EscapeImapString(string s)=>
  "\""+s.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";

 static async Task<List<string>> ReadImapResponseAsync(StreamReader reader,string tag,CancellationToken ct){
  var lines=new List<string>();
  while(true){
   var line=await reader.ReadLineAsync(ct).ConfigureAwait(false);
   if(line==null)throw new IOException("连接已断开");
   lines.Add(line);
   if(line.StartsWith(tag+" ",StringComparison.Ordinal))return lines;
   if(lines.Count>500)throw new InvalidDataException("响应过大");
  }
 }

 async Task<Mail[]> FetchImapReadOnlyAsync(MailAccountConfig cfg,byte[] secretBytes,CancellationToken ct){
  var secret=Encoding.UTF8.GetString(secretBytes);
  try{
   using var tcp=new TcpClient();
   await tcp.ConnectAsync(cfg.ImapHost,cfg.ImapPort,ct).ConfigureAwait(false);
   using Stream baseStream=tcp.GetStream();
   Stream activeStream=baseStream;
   SslStream? ssl=null;
   try{
    if(cfg.UseSsl){
     ssl=new SslStream(baseStream,leaveInnerStreamOpen:false);
     await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=cfg.ImapHost},ct).ConfigureAwait(false);
     activeStream=ssl;
    }
    using var reader=new StreamReader(activeStream,Encoding.UTF8,detectEncodingFromByteOrderMarks:false,bufferSize:4096,leaveOpen:true);
    using var writer=new StreamWriter(activeStream,new UTF8Encoding(false),bufferSize:1024,leaveOpen:true){NewLine="\r\n",AutoFlush=true};
    var greeting=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(string.IsNullOrEmpty(greeting)||!greeting.StartsWith("* OK",StringComparison.OrdinalIgnoreCase))
     throw new InvalidOperationException("服务器未就绪");

    if(cfg.Provider=="163"||cfg.ImapHost.Contains("163.com",StringComparison.OrdinalIgnoreCase)){
     await writer.WriteLineAsync("A00 ID (\"name\" \"Axiom\" \"version\" \"1.0.0\")").ConfigureAwait(false);
     _=await ReadImapResponseAsync(reader,"A00",ct).ConfigureAwait(false);
    }

    await writer.WriteLineAsync($"A01 LOGIN {EscapeImapString(cfg.Address)} {EscapeImapString(secret)}").ConfigureAwait(false);
    var loginResp=await ReadImapResponseAsync(reader,"A01",ct).ConfigureAwait(false);
    if(!loginResp[^1].StartsWith("A01 OK",StringComparison.OrdinalIgnoreCase))
     throw new AuthenticationException("认证失败");

    // 严格只读：使用 EXAMINE 而非 SELECT
    await writer.WriteLineAsync("A02 EXAMINE INBOX").ConfigureAwait(false);
    var exResp=await ReadImapResponseAsync(reader,"A02",ct).ConfigureAwait(false);
    int total=0;
    foreach(var line in exResp){
     var m=Regex.Match(line,@"^\*\s+(\d+)\s+EXISTS\b",RegexOptions.IgnoreCase);
     if(m.Success&&int.TryParse(m.Groups[1].Value,out var n))total=n;
    }
    if(total<=0){
     await writer.WriteLineAsync("A09 LOGOUT").ConfigureAwait(false);
     return [];
    }
    int start=Math.Max(1,total-7);
    await writer.WriteLineAsync($"A03 FETCH {start}:{total} (BODY.PEEK[HEADER.FIELDS (FROM SUBJECT DATE MESSAGE-ID)])").ConfigureAwait(false);
    var fetchResp=await ReadImapResponseAsync(reader,"A03",ct).ConfigureAwait(false);
    try{await writer.WriteLineAsync("A09 LOGOUT").ConfigureAwait(false);}catch{}

    var list=new List<Mail>();
    string curId="",curFrom="",curSub="",curMsgId="",curDate="";
    void Flush(){
     if(curId!=""&&(curSub!=""||curFrom!="")){
      var cleanSub=DecodeMimeHeader(curSub);
      var cleanFrom=DecodeMimeHeader(curFrom);
      list.Add(new Mail(curId,cleanFrom==""?"未知发件人":cleanFrom,cleanSub==""?"（无主题）":cleanSub){
       MessageId=curMsgId.Trim().Trim('<','>'),
       DateText=curDate.Trim()
      });
     }
     curId="";curFrom="";curSub="";curMsgId="";curDate="";
    }
    foreach(var line in fetchResp){
     var fm=Regex.Match(line,@"^\*\s+(\d+)\s+FETCH\b",RegexOptions.IgnoreCase);
     if(fm.Success){Flush();curId="imap-"+fm.Groups[1].Value;continue;}
     if(line.StartsWith("From:",StringComparison.OrdinalIgnoreCase))curFrom=line[5..].Trim();
     else if(line.StartsWith("Subject:",StringComparison.OrdinalIgnoreCase))curSub=line[8..].Trim();
     else if(line.StartsWith("Message-ID:",StringComparison.OrdinalIgnoreCase))curMsgId=line[11..].Trim();
     else if(line.StartsWith("Date:",StringComparison.OrdinalIgnoreCase))curDate=line[5..].Trim();
    }
    Flush();
    list.Reverse();
    return list.Take(8).ToArray();
   }finally{
    ssl?.Dispose();
   }
  }finally{
   secret="";
  }
 }

 internal bool SaveCredentialPlaceholder(string? secret,out string error){
  error="";
  if(string.IsNullOrWhiteSpace(secret)){
   error="授权码/密码为空，未写入";
   return false;
  }
  if(secret.Length>512||secret.Any(char.IsControl)){
   error="凭据格式无效";
   return false;
  }
  if(h.Test&&credDirOverride==null){
   memoryCredentialSet=true;
   SyncInitialState();
   return true;
  }
  var clear=Encoding.UTF8.GetBytes(secret.Trim());
  try{
   var target=CredentialPath;
   Layout.Check(target);
   var dir=Path.GetDirectoryName(target)!;
   Layout.Ensure(dir);
   var cipher=ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser);
   Atomic.Write(target,cipher);
   memoryCredentialSet=true;
   SyncInitialState();
   return true;
  }catch{
   Warn.Note("preferences");
   error="本地安全存储写入失败（已拒绝明文落盘）";
   return false;
  }finally{
   CryptographicOperations.ZeroMemory(clear);
  }
 }

 internal bool ClearCredentialPlaceholder(out string error){
  error="";
  memoryCredentialSet=false;
  if(h.Test&&credDirOverride==null){
   SyncInitialState();
   return true;
  }
  try{
   var target=CredentialPath;
   Layout.Check(target);
   if(File.Exists(target))File.Delete(target);
   SyncInitialState();
   return true;
  }catch{
   error="清除凭据占位失败";
   return false;
  }
 }

 async Task<Mail[]> FetchPop3ReadOnlyAsync(MailAccountConfig cfg,byte[] secretBytes,CancellationToken ct){
  var secret=Encoding.UTF8.GetString(secretBytes);
  try{
   using var tcp=new TcpClient();
   await tcp.ConnectAsync(cfg.ImapHost,cfg.ImapPort,ct).ConfigureAwait(false);
   using Stream baseStream=tcp.GetStream();
   Stream activeStream=baseStream;
   SslStream? ssl=null;
   try{
    if(cfg.UseSsl){
     ssl=new SslStream(baseStream,leaveInnerStreamOpen:false);
     await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=cfg.ImapHost},ct).ConfigureAwait(false);
     activeStream=ssl;
    }
    using var reader=new StreamReader(activeStream,Encoding.UTF8,detectEncodingFromByteOrderMarks:false,bufferSize:4096,leaveOpen:true);
    using var writer=new StreamWriter(activeStream,new UTF8Encoding(false),bufferSize:1024,leaveOpen:true){NewLine="\r\n",AutoFlush=true};
    var greet=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(string.IsNullOrEmpty(greet)||!greet.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("POP3 未就绪");
    await writer.WriteLineAsync($"USER {cfg.Address}").ConfigureAwait(false);
    var uResp=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(uResp==null||!uResp.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new AuthenticationException("认证失败");
    await writer.WriteLineAsync($"PASS {secret}").ConfigureAwait(false);
    var pResp=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(pResp==null||!pResp.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new AuthenticationException("认证失败");
    await writer.WriteLineAsync("STAT").ConfigureAwait(false);
    var stResp=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    int total=0;
    var sm=Regex.Match(stResp??"",@"^\+OK\s+(\d+)",RegexOptions.IgnoreCase);
    if(sm.Success&&int.TryParse(sm.Groups[1].Value,out var n))total=n;
    var list=new List<Mail>();
    int start=Math.Max(1,total-7);
    for(int idx=total;idx>=start&&idx>=1;idx--){
     await writer.WriteLineAsync($"TOP {idx} 0").ConfigureAwait(false);
     string from="",sub="",msgId="",dateText="";
     while(true){
      var line=await reader.ReadLineAsync(ct).ConfigureAwait(false);
      if(line==null||line==".")break;
      if(line.StartsWith("From:",StringComparison.OrdinalIgnoreCase))from=line[5..].Trim();
      else if(line.StartsWith("Subject:",StringComparison.OrdinalIgnoreCase))sub=line[8..].Trim();
      else if(line.StartsWith("Message-ID:",StringComparison.OrdinalIgnoreCase))msgId=line[11..].Trim();
      else if(line.StartsWith("Date:",StringComparison.OrdinalIgnoreCase))dateText=line[5..].Trim();
     }
     var cleanSub=DecodeMimeHeader(sub);
     var cleanFrom=DecodeMimeHeader(from);
     if(cleanSub!=""||cleanFrom!="")list.Add(new Mail($"pop3-{idx}",cleanFrom==""?"未知发件人":cleanFrom,cleanSub==""?"（无主题）":cleanSub){
      MessageId=msgId.Trim().Trim('<','>'),
      DateText=dateText.Trim()
     });
    }
    try{await writer.WriteLineAsync("QUIT").ConfigureAwait(false);}catch{}
    return list.ToArray();
   }finally{ssl?.Dispose();}
  }finally{secret="";}
 }

 async Task<string> FetchImapRawBodyAsync(MailAccountConfig cfg,int seq,byte[] secretBytes,CancellationToken ct){
  var secret=Encoding.UTF8.GetString(secretBytes);
  try{
   using var tcp=new TcpClient();
   await tcp.ConnectAsync(cfg.ImapHost,cfg.ImapPort,ct).ConfigureAwait(false);
   using Stream baseStream=tcp.GetStream();
   Stream activeStream=baseStream;
   SslStream? ssl=null;
   try{
    if(cfg.UseSsl){
     ssl=new SslStream(baseStream,leaveInnerStreamOpen:false);
     await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=cfg.ImapHost},ct).ConfigureAwait(false);
     activeStream=ssl;
    }
    using var reader=new StreamReader(activeStream,Encoding.UTF8,detectEncodingFromByteOrderMarks:false,bufferSize:4096,leaveOpen:true);
    using var writer=new StreamWriter(activeStream,new UTF8Encoding(false),bufferSize:1024,leaveOpen:true){NewLine="\r\n",AutoFlush=true};
    var greet=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(string.IsNullOrEmpty(greet)||!greet.StartsWith("* OK",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("服务器未就绪");
    if(cfg.Provider=="163"||cfg.ImapHost.Contains("163.com",StringComparison.OrdinalIgnoreCase)){
     await writer.WriteLineAsync("B00 ID (\"name\" \"Axiom\" \"version\" \"1.0.0\")").ConfigureAwait(false);
     _=await ReadImapResponseAsync(reader,"B00",ct).ConfigureAwait(false);
    }
    await writer.WriteLineAsync($"B01 LOGIN {EscapeImapString(cfg.Address)} {EscapeImapString(secret)}").ConfigureAwait(false);
    var loginResp=await ReadImapResponseAsync(reader,"B01",ct).ConfigureAwait(false);
    if(!loginResp[^1].StartsWith("B01 OK",StringComparison.OrdinalIgnoreCase))throw new AuthenticationException("认证失败");
    await writer.WriteLineAsync("B02 EXAMINE INBOX").ConfigureAwait(false);
    _=await ReadImapResponseAsync(reader,"B02",ct).ConfigureAwait(false);
    await writer.WriteLineAsync($"B03 FETCH {seq} (BODY.PEEK[])").ConfigureAwait(false);
    var sb=new StringBuilder();
    const int MaxChars=524288;
    while(true){
     var line=await reader.ReadLineAsync(ct).ConfigureAwait(false);
     if(line==null)break;
     if(line.StartsWith("B03 ",StringComparison.Ordinal))break;
     if(line.StartsWith("* ",StringComparison.OrdinalIgnoreCase)&&line.Contains("FETCH",StringComparison.OrdinalIgnoreCase))continue;
     if(line==")")continue;
     if(sb.Length<MaxChars)sb.AppendLine(line);
    }
    try{await writer.WriteLineAsync("B09 LOGOUT").ConfigureAwait(false);}catch{}
    return sb.ToString();
   }finally{ssl?.Dispose();}
  }finally{secret="";}
 }

 async Task<string> FetchPop3RawBodyAsync(MailAccountConfig cfg,int seq,byte[] secretBytes,CancellationToken ct){
  var secret=Encoding.UTF8.GetString(secretBytes);
  try{
   using var tcp=new TcpClient();
   await tcp.ConnectAsync(cfg.ImapHost,cfg.ImapPort,ct).ConfigureAwait(false);
   using Stream baseStream=tcp.GetStream();
   Stream activeStream=baseStream;
   SslStream? ssl=null;
   try{
    if(cfg.UseSsl){
     ssl=new SslStream(baseStream,leaveInnerStreamOpen:false);
     await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=cfg.ImapHost},ct).ConfigureAwait(false);
     activeStream=ssl;
    }
    using var reader=new StreamReader(activeStream,Encoding.UTF8,detectEncodingFromByteOrderMarks:false,bufferSize:4096,leaveOpen:true);
    using var writer=new StreamWriter(activeStream,new UTF8Encoding(false),bufferSize:1024,leaveOpen:true){NewLine="\r\n",AutoFlush=true};
    var greet=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(string.IsNullOrEmpty(greet)||!greet.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("POP3 未就绪");
    await writer.WriteLineAsync($"USER {cfg.Address}").ConfigureAwait(false);
    var uResp=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(uResp==null||!uResp.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new AuthenticationException("认证失败");
    await writer.WriteLineAsync($"PASS {secret}").ConfigureAwait(false);
    var pResp=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(pResp==null||!pResp.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new AuthenticationException("认证失败");
    await writer.WriteLineAsync($"RETR {seq}").ConfigureAwait(false);
    var rResp=await reader.ReadLineAsync(ct).ConfigureAwait(false);
    if(rResp==null||!rResp.StartsWith("+OK",StringComparison.OrdinalIgnoreCase))throw new IOException("读取正文失败");
    var sb=new StringBuilder();
    const int MaxChars=524288;
    while(true){
     var line=await reader.ReadLineAsync(ct).ConfigureAwait(false);
     if(line==null||line==".")break;
     if(line.StartsWith("..",StringComparison.Ordinal))line=line[1..];
     if(sb.Length<MaxChars)sb.AppendLine(line);
    }
    try{await writer.WriteLineAsync("QUIT").ConfigureAwait(false);}catch{}
    return sb.ToString();
   }finally{ssl?.Dispose();}
  }finally{secret="";}
 }

 internal async Task<(MailBodyDocument? Doc,bool FromCache,string Error)> FetchMailBodyAsync(Mail mail,CancellationToken ct){
  if(mail==null)return (null,false,"无效邮件");
  var cached=BodyCache.TryLoad(mail.Id,mail.MessageId);
  if(cached!=null)return (cached,true,"");
  if(h.Safe)return (null,false,"安全模式禁止拉取正文");
  var cfg=CurrentConfig();
  if(cfg.Protocol=="SMTP"&&rawBodyFetcher==null)return (null,false,"SMTP 仅用于发件，拉取正文请选择 IMAP 或 POP3");
  try{
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(Math.Max(timeoutMs,6000));
   string? raw=null;
   if(rawBodyFetcher!=null){
    raw=await rawBodyFetcher(cfg,mail,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
   }else{
    if(h.Test)return (null,false,"离线测试模式无远程正文");
    var m=Regex.Match(mail.Id,@"^(imap|pop3)-(\d+)$",RegexOptions.IgnoreCase);
    if(!m.Success||!int.TryParse(m.Groups[2].Value,out var seq)||seq<=0)return (null,false,"本地占位邮件无远端正文");
    var secretBytes=ReadStoredCredentialBytes();
    if(secretBytes is not {Length:>0})return (null,false,"未配置授权码，无法按需拉取正文");
    try{
     raw=m.Groups[1].Value.Equals("pop3",StringComparison.OrdinalIgnoreCase)
      ?await FetchPop3RawBodyAsync(cfg,seq,secretBytes,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false)
      :await FetchImapRawBodyAsync(cfg,seq,secretBytes,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
    }finally{
     CryptographicOperations.ZeroMemory(secretBytes);
    }
   }
   if(string.IsNullOrWhiteSpace(raw))return (null,false,"正文为空或服务器未返回内容");
   var (plainText,fromHtml,parsedMsgId)=MailMimeParser.ParseRawMessage(raw);
   var finalMsgId=!string.IsNullOrWhiteSpace(mail.MessageId)?mail.MessageId:parsedMsgId;
   var doc=new MailBodyDocument(mail.Id,finalMsgId,mail.From,mail.Title,mail.DateText,plainText,fromHtml,clock());
   BodyCache.Save(doc,out _);
   return (doc,false,"");
  }catch(AuthenticationException){
   return (null,false,"认证失败，请核对邮箱与授权码");
  }catch(OperationCanceledException){
   return (null,false,"拉取正文超时");
  }catch{
   Warn.Note("external");
   return (null,false,"拉取正文失败，请检查网络与协议配置");
  }
 }

 internal bool ApplyConfig(string provider,string address,string host,int port,bool useSsl,string? optionalSecret,out string message,string protocol="IMAP"){
  var normProto=MailPresets.Protocols.Contains((protocol??"").ToUpperInvariant())?(protocol??"IMAP").ToUpperInvariant():"IMAP";
  var trimmedHost=string.IsNullOrWhiteSpace(host)&&provider!="Custom"?MailPresets.ForProviderProtocol(provider,normProto).Host:host.Trim();
  var cfg=new MailAccountConfig(provider,address.Trim(),trimmedHost,port,useSsl,HasStoredCredential(),normProto);
  if(!ValidateConfig(cfg,out message))return false;
  if(!h.UpdatePreference("mailProvider",cfg.Provider,out message))return false;
  if(!h.UpdatePreference("mailProtocol",cfg.Protocol,out message))return false;
  if(!h.UpdatePreference("mailAddress",cfg.Address,out message))return false;
  if(!h.UpdatePreference("mailImapHost",cfg.ImapHost,out message))return false;
  if(!h.UpdatePreference("mailImapPort",cfg.ImapPort.ToString(),out message))return false;
  if(!h.UpdatePreference("mailUseSsl",cfg.UseSsl?"true":"false",out message))return false;
  if(!string.IsNullOrWhiteSpace(optionalSecret)){
   if(!SaveCredentialPlaceholder(optionalSecret,out message))return false;
  }
  SyncInitialState();
  message=$"已保存 {cfg.Provider} ({cfg.Protocol}) 配置（{(HasStoredCredential()?"凭据已安全占位":"未填授权码")}）";
  return true;
 }

 public string GetHealthStatus()=>State switch{
  MailConnectionState.Unconfigured=>"未配置 · 只读回退",
  MailConnectionState.ConfiguredReadOnly=>"已配置 · 只读待检",
  MailConnectionState.Checking=>"刷新中…",
  MailConnectionState.Connected=>"已连接 · 只读就绪",
  MailConnectionState.Failed=>"连接失败 · 只读回退",
  _=>"--"
 };

 internal RefreshStatusInfo GetRefreshStatus()=>State switch{
  MailConnectionState.Checking=>new(ServiceRefreshState.Refreshing,LastCheckedAt,""),
  MailConnectionState.Connected=>new(ServiceRefreshState.Ready,LastCheckedAt,$"{CachedMessages.Length} 封"),
  MailConnectionState.Failed=>new(ServiceRefreshState.Degraded,LastCheckedAt,LastReason),
  _=>new(ServiceRefreshState.Idle,LastCheckedAt,LastReason)
 };

 string Stamp()=>clock().ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss");

 public async Task RefreshAsync(CancellationToken ct){
  if(h.Safe){
   State=MailConnectionState.ConfiguredReadOnly;
   LastCheckedAt=clock();
   LastStatusMessage=$"安全模式 · 只读回退 · {Stamp()}";
   LastReason="安全启动禁止外部连接";
   return;
  }
  var cfg=CurrentConfig();
  if(!cfg.IsConfigured){
   State=MailConnectionState.Unconfigured;
   LastCheckedAt=clock();
   LastStatusMessage=$"未配置 · 请点击 Gmail/163 配置 · {Stamp()}";
   LastReason="未配置账号";
   return;
  }
  if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
  if(clock()<resumeAt){
   State=MailConnectionState.Failed;
   LastCheckedAt=clock();
   LastStatusMessage=$"熔断冷却 · 只读回退 · {Stamp()}";
   LastReason="熔断冷却中";
   return;
  }
  if(Interlocked.Exchange(ref active,1)!=0)return;
  State=MailConnectionState.Checking;
  LastStatusMessage="刷新中…";
  try{
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(timeoutMs);
   if(fetcher!=null){
    var rows=await fetcher(cfg,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
    CachedMessages=rows??[];
    State=MailConnectionState.Connected;
    failures=0;
    resumeAt=default;
    LastCheckedAt=clock();
    LastStatusMessage=$"已更新 · {CachedMessages.Length} 封只读 · {Stamp()}";
    LastReason="正常";
    return;
   }
   if(h.Test){
    State=MailConnectionState.ConfiguredReadOnly;
    LastCheckedAt=clock();
    LastStatusMessage=$"离线测试 · 只读回退 · {Stamp()}";
    LastReason="测试模式零外网";
    return;
   }
   var secretBytes=ReadStoredCredentialBytes();
   if(cfg.Protocol=="SMTP"&&fetcher==null){
    State=MailConnectionState.ConfiguredReadOnly;
    LastCheckedAt=clock();
    LastStatusMessage=$"SMTP 仅用于发件，拉取收件箱请选择 IMAP 或 POP3 · {Stamp()}";
    LastReason="SMTP 不支持拉取收件箱";
    return;
   }
   if(secretBytes is {Length:>0}){
    try{
     var rows=cfg.Protocol=="POP3"
      ?await FetchPop3ReadOnlyAsync(cfg,secretBytes,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false)
      :await FetchImapReadOnlyAsync(cfg,secretBytes,deadline.Token).WaitAsync(deadline.Token).ConfigureAwait(false);
     CachedMessages=rows;
     State=MailConnectionState.Connected;
     failures=0;
     resumeAt=default;
     LastCheckedAt=clock();
     LastStatusMessage=$"已更新 ({cfg.Protocol}) · {CachedMessages.Length} 封只读 · {Stamp()}";
     LastReason=$"{cfg.Protocol} 只读拉取成功";
     return;
    }finally{
     CryptographicOperations.ZeroMemory(secretBytes);
    }
   }
   using var tcp=new TcpClient();
   await tcp.ConnectAsync(cfg.ImapHost,cfg.ImapPort,deadline.Token).ConfigureAwait(false);
   State=MailConnectionState.Connected;
   failures=0;
   resumeAt=default;
   LastCheckedAt=clock();
   LastStatusMessage=$"端口可达 ({cfg.ImapHost}:{cfg.ImapPort}) · 未填授权码（0 封） · {Stamp()}";
   LastReason="未存授权码（仅连通性检查）";
  }catch(Exception ex){
   if(ct.IsCancellationRequested||Lifetime.Token.IsCancellationRequested)return;
   string reason=ex switch{
    AuthenticationException=>"认证失败，请核对邮箱与授权码",
    OperationCanceledException=>"请求超时",
    SocketException=>"服务器不可达或端口被拒",
    IOException=>"TLS/连接异常",
    _=>"连接失败"
   };
   var fail=FailurePolicy.Next(failures,clock());
   failures=fail.n;
   resumeAt=fail.resume;
   State=MailConnectionState.Failed;
   LastCheckedAt=clock();
   LastStatusMessage=failures>=3
    ?$"熔断冷却（{reason}）· 只读回退 · {Stamp()}"
    :$"刷新失败（{reason}）· 只读回退 · {Stamp()}";
   LastReason=reason;
   Warn.Note("external");
  }finally{
   Volatile.Write(ref active,0);
  }
 }
}
