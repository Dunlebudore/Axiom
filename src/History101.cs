using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text.Json.Nodes;
sealed partial class History101 {

 internal record Header(string Date,string From,string Title,string Tag,string Choice,string Task,string Reply,string Rule){
  public bool Closed=>Tag is "忽略" or "已完成" or "历史" or "已延期" || Choice is "ignore" or "done" or "later" || Task=="已完成"||Reply is "已回复" or "无需回复"||Rule.Contains("暂缓");
  public bool Assigned=>Choice is "open" or "confirm"||Task=="待办"||Tag=="已有待办"||Reply=="待回复";
  public string Status=>string.Join(" · ",new[]{Tag,Choice switch{"done"=>"已完成","ignore"=>"忽略","later"=>"已延期","open"=>"待办","confirm"=>"待确认",_=>""},Task,Reply,Rule}.Where(x=>x!="").Distinct());
 }
 internal readonly Dictionary<string,Header> Rows=[];
 internal readonly List<string> Independent=[];
 internal Dictionary<string,long> Seen=[];
 internal bool Enabled;
 internal int Choices,Accounts;
 internal bool Priority(string id)=>Rows[id].Tag=="重要"||Rows[id].Assigned;
 internal static byte[] Plain(byte[] raw)=>ProtectedData.Unprotect(raw,null,DataProtectionScope.CurrentUser);
 static T Protected<T>(string path,Func<byte[],T> read){
  var plain=Plain(File.ReadAllBytes(path));try{return read(plain);}finally{CryptographicOperations.ZeroMemory(plain);}
 }
 static T Object<T>(string file)=>Protected(file,b=>JsonSerializer.Deserialize<T>(b)??throw new InvalidDataException());
 record Mark(string Task,string Reply);
 [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string file,out IntPtr db,int flags,IntPtr vfs);
 [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
 [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,Callback cb,IntPtr arg,IntPtr msg);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Callback(IntPtr p,int columns,IntPtr values,IntPtr names);
 static int Cache(string path){
  if(new[]{"-wal","-journal","-shm"}.Any(s=>File.Exists(path+s)))throw new IOException();
  int rc=sqlite3_open_v2(new Uri(path).AbsoluteUri+"?immutable=1&mode=ro",out var db,65,IntPtr.Zero);
  try{
   if(rc!=0)throw new IOException();
   string? Scalar(string sql){
    string? result=null;
    if(sqlite3_exec(db,sql,(_,n,v,_)=>{if(n!=1||result!=null)return 1;result=Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(v));return 0;},IntPtr.Zero,IntPtr.Zero)!=0)throw new InvalidDataException();
    return result;
   }
   if(Scalar("PRAGMA integrity_check(1)")!="ok"||Scalar("SELECT count(*) FROM cache WHERE account IS NULL OR typeof(payload)!='blob' OR length(payload)=0")!="0")throw new InvalidDataException();
   var count=int.Parse(Scalar("SELECT count(*) FROM cache")!);
   if(count is <1 or >256)throw new InvalidDataException();return count;
  }finally{sqlite3_close(db);}
 }
 static History101 ReadHistory(Hub h,string dir){
  h.PathOK(dir,true);
  string FileAt(string name)=>h.PathOK(Path.Combine(dir,name));
  bool Has(string name)=>File.Exists(Path.Combine(dir,name));
  var result=new History101{Accounts=Cache(FileAt("history-v1.sqlite"))};
  var records=Protected(FileAt("decisions-v1.bin"),Decode);
  result.Choices=records.Tasks.Count;
  var notices=Notices(File.ReadAllBytes(FileAt("notice36-v1.dpapi")));
  result.Enabled=notices.Enabled;result.Seen=notices.Seen;
  var manual=Has("manual39-v1.dpapi")?Object<Dictionary<string,Mark>>(FileAt("manual39-v1.dpapi")):new();
  var plan=Has("plan40-v1.dpapi")?Object<Plan40>(FileAt("plan40-v1.dpapi")):new Plan40([],0,0);
  if(!plan.Valid()||manual.Any(x=>!Id(x.Key)||x.Value.Task is not ("" or "待办" or "已完成")||x.Value.Reply is not ("" or "待回复" or "已回复" or "无需回复")))throw new InvalidDataException();
  var rules=new Dictionary<string,Rule42>();
  if(Has("decisions42-v1.dpapi")){
   var journal=Object<Journal42>(FileAt("decisions42-v1.dpapi"));
   if(!journal.Valid()||journal.Pending!=null)throw new InvalidDataException();
   rules=journal.Rules;
  }
  string Rule(string key){
   var r=rules.GetValueOrDefault(key,new Rule42());
   if(r.Due==null&&plan.Dates.TryGetValue(key,out var due))r=r with{Due=due};
   return string.Join(" ",new[]{r.Rank>0?"优先级"+r.Rank:"",r.Due!=null?$"期限 {r.Due:yyyy-MM-dd}":"",r.Hold!=null?$"暂缓 {r.Hold:yyyy-MM-dd}":""}.Where(x=>x!=""));
  }
  if(Has("review41-v1.dpapi")){
   Protected(FileAt("review41-v1.dpapi"),raw=>{
    using var j=JsonDocument.Parse(raw);
    if(j.RootElement.GetProperty("Version").GetInt32()!=1)throw new InvalidDataException();
    foreach(var x in j.RootElement.GetProperty("Tasks").EnumerateObject()){
     result.Independent.Add((x.Value.GetProperty("Done").GetBoolean()?"已完成":"待办")+" · "+x.Value.GetProperty("Title").GetString()+" "+Rule(Guid.Parse(x.Name).ToString("N")));
    }return true;
   });
  }
  Protected(FileAt("desk38-v1.dpapi"),raw=>{
   using var doc=JsonDocument.Parse(raw);
   foreach(var p in doc.RootElement.GetProperty("Rows").EnumerateObject()){
    if(!Id(p.Name))throw new InvalidDataException();
    var mail=p.Value.GetProperty("Mail");
    string Field(string key)=>mail.GetProperty(key).GetString()??throw new InvalidDataException();
    var mark=manual.GetValueOrDefault(p.Name,new Mark("",""));
    var tag=p.Value.GetProperty("Tag").GetString()??throw new InvalidDataException();
    if(!DateTime.TryParseExact(Field("time"),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))throw new InvalidDataException();
    result.Rows.Add(p.Name,new(Field("time"),Field("who"),Field("subject"),tag,records.Tasks.GetValueOrDefault(p.Name)?.Value??"",mark.Task,mark.Reply,Rule(p.Name)));
   }
   return true;
  });
  return result;
 }
}
partial class Hub {
 internal History101? History;
 internal void Attach(History101 source){
  History=source;
  Mailbox=source.Rows.OrderByDescending(x=>x.Value.Date).Select(x=>new Mail(x.Key,x.Value.From,x.Value.Title)).ToArray();
 }
 internal bool ImportantMail(Mail m)=>History?.Priority(m.Id)==true||List("whitelist").Contains(m.From,StringComparer.OrdinalIgnoreCase);
 internal bool Active(Mail m)=>!S.Read.Contains(m.Id)&&(History==null||!History.Rows[m.Id].Closed);
 internal bool CanConvert(Mail m)=>Active(m)&&(History==null||!History.Rows[m.Id].Assigned);
}
partial class Window09 {
 void HistoryPanel(StackPanel p){
  if(h.History is not {} history)return;
  Fold(p,"archive07",$"历史与决定 · {history.Rows.Count} 封",sp=>{
   T(sp,$"只读 · {history.Choices} 条决定 · {history.Accounts} 份缓存",12,4);
   foreach(var t in history.Independent)T(sp,t);
   foreach(var m in h.Mailbox){
    var r=history.Rows[m.Id];T(sp,r.Title,14,3,true);T(sp,r.Date+"  "+r.From,12,4);
    T(sp,r.Status+(h.S.Read.Contains(m.Id)?" · 本地已读":""),12,5);
   }
  },true);
 }
}



