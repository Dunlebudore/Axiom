using System.Security.Cryptography;
using System.Text;

internal sealed record TodoItem(string Id,string Text,bool Done=false,long CreatedAtUtc=0,long? RemindAtUtc=null,bool ReminderFired=false);

internal enum TodoFilter { All, Open, Done }

internal sealed class TodoStore {
 readonly Hub h;
 readonly string? pathOverride;
 readonly object gate=new();
 List<TodoItem> items=[];

 internal string StoragePath=>pathOverride??Path.Combine(Layout.Data,"todos.json");
 bool ShouldPersist=>!h.Test||pathOverride!=null;

 public TodoStore(Hub h,string? pathOverride=null){
  this.h=h;
  this.pathOverride=pathOverride;
  Load();
 }

 internal void Load(){
  lock(gate){
   if(!ShouldPersist){
    items=h.S.Jobs.Select(j=>new TodoItem(j.Id,j.Text,j.Done,DateTimeOffset.UtcNow.ToUnixTimeSeconds())).ToList();
    return;
   }
   try{
    var p=StoragePath;
    Layout.Check(p);
    if(!File.Exists(p)){
     items=[];
     return;
    }
    var raw=File.ReadAllText(p,new UTF8Encoding(false,true));
    var parsed=JsonSerializer.Deserialize<List<TodoItem>>(raw);
    items=parsed?.Where(x=>!string.IsNullOrWhiteSpace(x.Id)&&!string.IsNullOrWhiteSpace(x.Text)).Take(500).ToList()??[];
   }catch{
    Warn.Note("format");
    items=[];
   }
  }
 }

 void SaveLocked(){
  if(!ShouldPersist)return;
  try{
   var p=StoragePath;
   Layout.Check(p);
   var dir=Path.GetDirectoryName(p);
   if(!string.IsNullOrEmpty(dir))Layout.Ensure(dir);
   var json=JsonSerializer.Serialize(items,new JsonSerializerOptions{WriteIndented=true});
   Atomic.Text(p,json);
  }catch{
   Warn.Note("cache");
  }
 }

 internal TodoItem[] Snapshot(TodoFilter filter=TodoFilter.All){
  lock(gate){
   return filter switch{
    TodoFilter.Open=>items.Where(x=>!x.Done).ToArray(),
    TodoFilter.Done=>items.Where(x=>x.Done).ToArray(),
    _=>items.ToArray()
   };
  }
 }

 internal (int Open,int Done,int Total) Counts(){
  lock(gate){
   int done=items.Count(x=>x.Done);
   return (items.Count-done,done,items.Count);
  }
 }

 internal TodoItem? Add(string? rawText,long? remindAtUtc=null){
  var text=(rawText??"").Trim();
  if(text=="")return null;
  if(text.Length>300)text=text[..300];
  lock(gate){
   var item=new TodoItem(Guid.NewGuid().ToString("N"),text,false,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),remindAtUtc,false);
   items.Insert(0,item);
   SaveLocked();
   return item;
  }
 }

 internal static bool TryParseReminderInput(string? raw,DateTimeOffset nowLocal,out long remindAtUtc){
  remindAtUtc=0;
  var s=(raw??"").Trim();
  if(s==""||s=="不提醒")return false;
  if(s=="15分钟后"||s.Equals("+15m",StringComparison.OrdinalIgnoreCase)){remindAtUtc=nowLocal.AddMinutes(15).ToUnixTimeSeconds();return true;}
  if(s=="30分钟后"||s.Equals("+30m",StringComparison.OrdinalIgnoreCase)){remindAtUtc=nowLocal.AddMinutes(30).ToUnixTimeSeconds();return true;}
  if(s=="1小时后"||s.Equals("+1h",StringComparison.OrdinalIgnoreCase)){remindAtUtc=nowLocal.AddHours(1).ToUnixTimeSeconds();return true;}
  if(TimeSpan.TryParseExact(s,@"hh\:mm",System.Globalization.CultureInfo.InvariantCulture,out var hm)){
   var target=new DateTimeOffset(nowLocal.Year,nowLocal.Month,nowLocal.Day,hm.Hours,hm.Minutes,0,nowLocal.Offset);
   if(target<=nowLocal)target=target.AddDays(1);
   remindAtUtc=target.ToUnixTimeSeconds();
   return true;
  }
  if(DateTimeOffset.TryParseExact(s,"yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.AssumeLocal,out var exact)){
   remindAtUtc=exact.ToUnixTimeSeconds();
   return true;
  }
  return false;
 }

 internal TodoItem[] PopDueReminders(DateTimeOffset nowUtc){
  long nowUnix=nowUtc.ToUnixTimeSeconds();
  lock(gate){
   var due=new List<TodoItem>();
   bool changed=false;
   for(int i=0;i<items.Count;i++){
    var it=items[i];
    if(!it.Done&&!it.ReminderFired&&it.RemindAtUtc.HasValue&&it.RemindAtUtc.Value<=nowUnix){
     var updated=it with{ReminderFired=true};
     items[i]=updated;
     due.Add(updated);
     changed=true;
    }
   }
   if(changed)SaveLocked();
   return due.ToArray();
  }
 }

 internal bool Toggle(string id){
  lock(gate){
   var idx=items.FindIndex(x=>x.Id==id);
   if(idx<0)return false;
   var old=items[idx];
   items[idx]=old with{Done=!old.Done};
   SaveLocked();
   return true;
  }
 }

 internal bool Remove(string id){
  lock(gate){
   int removed=items.RemoveAll(x=>x.Id==id);
   if(removed>0)SaveLocked();
   return removed>0;
  }
 }

 internal int ClearCompleted(){
  lock(gate){
   int removed=items.RemoveAll(x=>x.Done);
   if(removed>0)SaveLocked();
   return removed;
  }
 }

 internal static readonly string[] MailTodoKeywords=["请于","截止","会议","回复","确认","提交","核对","审批","待办","安排","审阅","处理","紧急","完成","报送","反馈","todo","action","deadline","due","meeting"];

 internal static bool MatchesMailTodoKeyword(string? text){
  if(string.IsNullOrWhiteSpace(text))return false;
  return MailTodoKeywords.Any(k=>text.Contains(k,StringComparison.OrdinalIgnoreCase))
   ||Regex.IsMatch(text,@"请于.{1,24}前",RegexOptions.CultureInvariant);
 }

 internal static string[] ExtractActionItemsFromMailBody(string? subject,string? plainBody){
  var results=new List<string>();
  var seenNorm=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  void Consider(string raw){
   if(results.Count>=5)return;
   var s=Regex.Replace(raw.Trim(),@"^[\s\-\*\•·\d\.\)、]+","").Trim();
   if(s.Length<4)return;
   if(s.StartsWith(">")||s.StartsWith("From:",StringComparison.OrdinalIgnoreCase)||s.StartsWith("发件人:")||s.StartsWith("-----"))return;
   if(!MatchesMailTodoKeyword(s))return;
   if(s.Length>180)s=s[..180].TrimEnd()+"…";
   var norm=Regex.Replace(s,@"\s+"," ");
   if(seenNorm.Add(norm))results.Add(norm);
  }
  if(!string.IsNullOrWhiteSpace(plainBody)){
   var parts=Regex.Split(plainBody.Replace("\r\n","\n"),@"[\n。！？；;]+");
   foreach(var p in parts)Consider(p);
  }
  if(results.Count==0&&!string.IsNullOrWhiteSpace(subject))Consider(subject);
  return results.ToArray();
 }

 internal TodoItem[] UpsertMailBodyTodos(Mail mail,string? plainBody){
  if(mail==null)return [];
  var extracted=ExtractActionItemsFromMailBody(mail.Title,plainBody);
  if(extracted.Length==0)return [];
  var msgKey=(string.IsNullOrWhiteSpace(mail.MessageId)?mail.Id:mail.MessageId).Trim().ToLowerInvariant();
  if(msgKey=="")return [];
  var msgHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(msgKey))).ToLowerInvariant()[..12];
  lock(gate){
   var existing=items.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
   var added=new List<TodoItem>();
   long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
   foreach(var sentence in extracted){
    var norm=Regex.Replace(sentence.Trim(),@"\s+"," ").ToLowerInvariant();
    var cHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(norm))).ToLowerInvariant()[..16];
    var todoId=$"mailbody:{msgHash}:{cHash}";
    if(!existing.Add(todoId))continue;
    var text="[邮件] "+sentence;
    if(text.Length>300)text=text[..300];
    var item=new TodoItem(todoId,text,false,now);
    items.Insert(0,item);
    added.Add(item);
   }
   if(added.Count>0)SaveLocked();
   return added.ToArray();
  }
 }

 internal int UpsertMailKeywordTodos(IEnumerable<Mail> mails){
  if(mails==null)return 0;
  return UpsertMailSummaries(mails.Where(m=>m!=null&&MatchesMailTodoKeyword(m.Title)));
 }

 internal int UpsertMailSummaries(IEnumerable<Mail> mails){
  if(mails==null)return 0;
  lock(gate){
   var existing=items.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
   int added=0;
   long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
   foreach(var m in mails){
    if(m==null||string.IsNullOrWhiteSpace(m.Id)||string.IsNullOrWhiteSpace(m.Title))continue;
    var todoId="mail:"+m.Id.Trim();
    if(!existing.Add(todoId))continue;
    var text="[邮件] "+m.Title.Trim();
    if(text.Length>300)text=text[..300];
    items.Insert(0,new TodoItem(todoId,text,false,now));
    added++;
   }
   if(added>0)SaveLocked();
   return added;
  }
 }
}
