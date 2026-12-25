// Read-only validation extracted from v0.7 shared LocalLedger, MailNotice and Decisions42.
using System.Security.Cryptography;
record Rule42(int Rank=0,DateOnly? Due=null,DateOnly? Hold=null){
    [System.Text.Json.Serialization.JsonIgnore] internal bool Valid=>Rank is >=0 and <=3&&Due!=DateOnly.MinValue&&Hold!=DateOnly.MinValue;
}
record Event42(DateTimeOffset At,string Op,string Id,Rule42? Before=null,Rule42? After=null,string? From=null,string? To=null,string[]? Members=null);
record Pending42(int File,string Old,string New,Event42 Change);
record Journal42(int Version,Dictionary<string,Rule42> Rules,Event42[] Events,Pending42? Pending=null,string Seal=""){
    internal static readonly string[] Ops=["优先级","期限","暂缓","恢复","撤销设置","新建","完成","删除","关联","取消关联","撤销关联","撤销完成","建立待办","完成待办","撤销待办","待回复","无需回复","已回复","撤销回复","重要","普通","忽略","撤销分类","批量重要","批量普通","批量忽略","撤销批量","邮件期限","提醒时段"];
    static bool Key(string k)=>k.Length is 32 or 64&&k.All(char.IsAsciiHexDigitLower);
    static bool Flag(string? s)=>s==null||Key(s)||s is "" or "待办" or "已完成" or "待回复" or "已回复" or "无需回复" or "重要" or "普通" or "忽略" or "历史" or "已有待办" or "已延期" or "待我判断";
    static bool ValidEvent(Event42 e)=>e.At!=default&&Ops.Contains(e.Op)&&Key(e.Id)&&Flag(e.From)&&Flag(e.To)&&(e.Members==null||e.Members.Length is >=2 and <=50000&&e.Members.All(Key))&&e.Before?.Valid!=false&&e.After?.Valid!=false;
    internal bool Valid()=>Seal.Length is 0 or 64&&Seal.All(char.IsAsciiHexDigitUpper)&&Version==1&&Rules.Count<=50000&&Rules.All(p=>Key(p.Key)&&p.Value.Valid)&&Events.Length<=500&&Events.All(ValidEvent)&&
        (Pending==null||Pending.File is >=0 and <=3&&ValidEvent(Pending.Change)&&Pending.Old.Length is 0 or 64&&Pending.New.Length==64&&Pending.New.All(char.IsAsciiHexDigitUpper)&&Pending.Old.All(char.IsAsciiHexDigitUpper));
    internal Journal42 Add(Event42 e)=>this with{Events=Events.Prepend(e).Take(500).ToArray(),Pending=null};
}
sealed partial class History101 {private sealed record Choice(string Value,long Until);
    private sealed record Migration(string Source,int Version,long Until,string Result);
    private sealed record Change(string Kind,long Time);
    private sealed class Records
    {
        public List<DateTimeOffset> Commits {get;set;}=[];
        public DateTimeOffset? ChangedUtc {get;set;}
        public int Version {get;set;}=1;
        public Dictionary<string,Migration> Migrations {get;set;}=new();
        public Dictionary<string,Choice> Tasks {get;set;}=new();
        public Dictionary<string,Change> Unseen {get;set;}=new();
    }
    private static bool Id(string k)=>Regex.IsMatch(k,@"\A[a-f0-9]{64}\z");
    private static Records Decode(byte[] bytes)
    {
        using var doc=JsonDocument.Parse(bytes);
        static void Unique(JsonElement x){
            if(x.ValueKind!=JsonValueKind.Object)return;
            var keys=new HashSet<string>();
            foreach(var p in x.EnumerateObject()){
                if(!keys.Add(p.Name))throw new InvalidDataException();
                Unique(p.Value);
            }
        }
        var root=doc.RootElement;
        Unique(root);
        if(root.GetProperty("Version").GetInt32()!=1 ||
           root.GetProperty("Tasks").ValueKind!=JsonValueKind.Object ||
           root.GetProperty("Unseen").ValueKind!=JsonValueKind.Object)throw new InvalidDataException();
        var obj=JsonSerializer.Deserialize<Records>(bytes,new JsonSerializerOptions{
            UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        })!;
        if(obj.Migrations==null||obj.Migrations.Count>10000||
            obj.Migrations.Any(p=>!Id(p.Key)||p.Value is not {Source:"brief-check-v1",Version:1,Until:>0 and <=253402300799999,Result:"imported" or "conflict" or "duplicate"})||
            obj.Commits is not {Count:<=1024}||obj.Tasks.Count>10000||obj.Unseen.Count>10000||
            obj.Tasks.Any(x=>!Id(x.Key)||x.Value is null||x.Value.Until is <=0 or >253402300799999 ||
                x.Value.Value is not ("done" or "open" or "later" or "ignore" or "confirm"))||
            obj.Unseen.Any(x=>!Id(x.Key)||x.Value is null||x.Value.Time is <=0 or >253402300799999 ||
                x.Value.Kind is not ("new" or "flags")))throw new InvalidDataException();
        return obj;
    }
    private sealed record Settings(int Format,bool Enabled,Dictionary<string,long> Seen);
    private static Settings Notices(byte[] bytes){
        if(bytes.Length is <1 or >1048576)throw new InvalidDataException();
        var plain=Plain(bytes);
        Settings cfg;
        try{
            using var doc=JsonDocument.Parse(plain);
            var root=doc.RootElement;
            if(root.EnumerateObject().Count()!=3)throw new InvalidDataException();
            _=root.GetProperty("Enabled").GetBoolean();
            cfg=JsonSerializer.Deserialize<Settings>(plain,new JsonSerializerOptions{UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow})??throw new InvalidDataException();
            if(cfg.Seen==null||root.GetProperty("Seen").EnumerateObject().Count()!=cfg.Seen.Count)throw new InvalidDataException();
        }finally{CryptographicOperations.ZeroMemory(plain);}
        if(cfg.Format!=1||cfg.Seen.Count>10000||cfg.Seen.Any(p=>!Id(p.Key)||p.Value<=0))throw new InvalidDataException();
        return cfg;
    }
    }
record Plan40(Dictionary<string,DateOnly> Dates,int Start,int End){
    internal bool Valid()=>Dates!=null&&Start is >=0 and <1440&&End is >=0 and <1440&&
        Dates.All(x=>x.Key.Length==64&&x.Key.All(char.IsAsciiHexDigitLower)&&x.Value!=default);
}
