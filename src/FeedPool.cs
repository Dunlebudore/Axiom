using System.Text;using System.Xml;using System.ServiceModel.Syndication;using System.Globalization;
record Feed06(string Host,string Organization,string Evidence,bool Independent=false);
record Fact06(string Title,string Link,DateTimeOffset Published,DateOnly? Event,Feed06 Source);
record Source061(Feed06 Info,Func<CancellationToken,Task<byte[]>> Fetch);
sealed class Rate061(TimeSpan delay):Exception {internal TimeSpan Delay=>delay;}
sealed class FeedPool061 {
    readonly Dictionary<string,DateTimeOffset> retry=new();
    readonly Dictionary<string,Fact06[]> cache=new();
    internal Dictionary<string,string> Status=new();
    internal static Fact06[] Parse(byte[] bytes,Feed06 source,DateTimeOffset now){
        if(bytes.Length>2097152)throw new InvalidDataException();
        using var input=new MemoryStream(bytes);
        using var xml=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2097152});
        var feed=SyndicationFeed.Load(xml)??throw new InvalidDataException();
        var rows=new List<Fact06>();
        foreach(var item in feed.Items.Take(100)){
            var link=item.Links.FirstOrDefault(l=>l.RelationshipType=="alternate"||l.RelationshipType==null)?.Uri;
            var title=item.Title?.Text.Trim();
            var at=item.PublishDate==default?item.LastUpdatedTime:item.PublishDate;
            if(link is not {IsAbsoluteUri:true}||link.Scheme!="https"||link.Host!=source.Host||link.UserInfo!=""||!link.IsDefaultPort||
                string.IsNullOrEmpty(title)||title.Length>320||title.Any(char.IsControl)||at==default||at>now)continue;
            rows.Add(new(title,link.AbsoluteUri,at,null,source));
        }
        if(rows.Count==0)throw new InvalidDataException();
        return rows.DistinctBy(x=>x.Link).ToArray();
    }
    internal async Task<Fact06[]> Refresh(DateTimeOffset now,params Source061[] sources){
        foreach(var s in sources){
            string id=s.Info.Organization;
            if(retry.GetValueOrDefault(id)>now){Status[id]="限流中";continue;}
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try{
                cache[id]=await Task.Run(async()=>Parse(await s.Fetch(stop.Token),s.Info,now),stop.Token).WaitAsync(stop.Token);
                Status[id]="正常";
            }catch(Rate061 ex){retry[id]=now.AddSeconds(Math.Clamp(ex.Delay.TotalSeconds,30,86400));Status[id]="限流中";}
            catch(Exception e)when(e is not OutOfMemoryException){Status[id]="源异常";}
        }
        return sources.SelectMany(s=>cache.GetValueOrDefault(s.Info.Organization)??[]).DistinctBy(x=>x.Link).OrderByDescending(x=>x.Published).ToArray();
    }
    internal static Source061 Demo(string name,string host,DateTimeOffset now,params string[] titles)=>
        new(new(host,name,"虚构演练"),_=>Task.FromResult(Encoding.UTF8.GetBytes("<rss version='2.0'><channel><title>Demo</title>"+
            string.Concat(titles.Select((t,i)=>$"<item><title>{System.Security.SecurityElement.Escape(t)}</title><link>https://{host}/event/{i}</link><pubDate>{now.AddMinutes(-15*i).ToString("R",CultureInfo.InvariantCulture)}</pubDate></item>"))+"</channel></rss>")));
}

