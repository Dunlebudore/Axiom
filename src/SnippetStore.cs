using System.Text;
using System.Windows.Input;

internal sealed record SnippetItem(string Id,string Title,string Content,long CreatedAtUtc=0);

internal sealed class SnippetStore {
 readonly Hub h;
 readonly string? pathOverride;
 readonly object gate=new();
 List<SnippetItem> items=[];

 internal string StoragePath=>pathOverride??Path.Combine(Layout.Data,"snippets.json");
 bool ShouldPersist=>!h.Test||pathOverride!=null;

 internal SnippetStore(Hub h,string? pathOverride=null){
  this.h=h;
  this.pathOverride=pathOverride;
  Load();
 }

 internal void Load(){
  lock(gate){
   if(!ShouldPersist){items=[];return;}
   try{
    var p=StoragePath;
    Layout.Check(p);
    if(!File.Exists(p)){items=[];return;}
    var raw=File.ReadAllText(p,new UTF8Encoding(false,true));
    var parsed=JsonSerializer.Deserialize<List<SnippetItem>>(raw);
    items=parsed?.Where(x=>!string.IsNullOrWhiteSpace(x.Id)&&!string.IsNullOrWhiteSpace(x.Content)).Take(200).ToList()??[];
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

 internal SnippetItem[] Search(string? query=null){
  var q=(query??"").Trim();
  lock(gate){
   if(q=="")return items.ToArray();
   return items
    .Where(x=>x.Title.Contains(q,StringComparison.OrdinalIgnoreCase)||x.Content.Contains(q,StringComparison.OrdinalIgnoreCase))
    .ToArray();
  }
 }

 internal SnippetItem? Add(string? title,string? content){
  var c=(content??"").Trim();
  if(c=="")return null;
  if(c.Length>2000)c=c[..2000];
  var t=(title??"").Trim();
  if(t=="")t=c.Length>20?c[..20]+"…":c;
  if(t.Length>60)t=t[..60];
  lock(gate){
   var item=new SnippetItem(Guid.NewGuid().ToString("N"),t,c,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
   items.Insert(0,item);
   SaveLocked();
   return item;
  }
 }

 internal bool Remove(string id){
  lock(gate){
   int n=items.RemoveAll(x=>x.Id==id);
   if(n>0)SaveLocked();
   return n>0;
  }
 }
}

internal sealed class SnippetBoardWindow:Window {
 readonly Hub h;
 readonly SnippetStore store;
 readonly TextBox searchBox,titleBox,contentBox;
 readonly StackPanel listPanel;
 readonly TextBlock hintLabel;

 internal SnippetBoardWindow(Hub h,SnippetStore store){
  this.h=h;
  this.store=store;
  Title="常用指令速贴板 · 源节点";
  Icon=Brand.LoadWindowIcon();
  Width=520;
  Height=560;
  MinWidth=420;
  MinHeight=420;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var root=new DockPanel{Margin=new Thickness(14)};

  var head=new StackPanel{Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(head,Dock.Top);
  head.Children.Add(new TextBlock{Text="常用指令速贴板（本地 JSON 持久化）",Foreground=B(3),FontSize=15,FontWeight=FontWeights.SemiBold});
  searchBox=new TextBox{Background=B(2),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8,5,8,5),FontSize=12,Margin=new Thickness(0,6,0,2),ToolTip="输入关键词过滤标题或内容"};
  head.Children.Add(searchBox);
  root.Children.Add(head);

  var addCard=new Border{
   Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1),
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),Padding=new Thickness(12),Margin=new Thickness(0,8,0,0)
  };
  DockPanel.SetDock(addCard,Dock.Bottom);
  var addStack=new StackPanel();
  titleBox=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),FontSize=12,Margin=new Thickness(0,2,0,4),ToolTip="标题（留空自动取正文前 20 字）"};
  contentBox=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,4,7,4),FontSize=12,Height=62,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  hintLabel=new TextBlock{Text="点击条目「复制」即可写入剪贴板。",Foreground=B(4),FontSize=11,VerticalAlignment=VerticalAlignment.Center};
  var addDock=new DockPanel{Margin=new Thickness(0,6,0,0)};
  var addBtn=new Button{Content="＋ 保存条目",FontSize=12,Foreground=B(1),Background=B(5),BorderThickness=new Thickness(0),Padding=new Thickness(12,5,12,5),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  DockPanel.SetDock(addBtn,Dock.Right);
  addDock.Children.Add(addBtn);
  addDock.Children.Add(hintLabel);
  addStack.Children.Add(new TextBlock{Text="标题（可选）",Foreground=B(4),FontSize=11});
  addStack.Children.Add(titleBox);
  addStack.Children.Add(new TextBlock{Text="指令 / 常用文本",Foreground=B(4),FontSize=11});
  addStack.Children.Add(contentBox);
  addStack.Children.Add(addDock);
  addCard.Child=addStack;
  root.Children.Add(addCard);

  listPanel=new StackPanel();
  var scroller=new ScrollViewer{Content=listPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  root.Children.Add(scroller);
  Content=root;

  void Refresh(){
   listPanel.Children.Clear();
   var rows=store.Search(searchBox.Text);
   if(rows.Length==0){
    listPanel.Children.Add(new TextBlock{Text="暂无匹配条目，可在下方新增常用指令。",Foreground=B(4),FontSize=12,Margin=new Thickness(4,12,4,4)});
    return;
   }
   foreach(var item in rows){
    var card=new Border{
     Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1),
     CornerRadius=new CornerRadius(12),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,6)
    };
    var dock=new DockPanel();
    var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    var copyBtn=new Button{Content="复制",FontSize=11,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(9,4,9,4),Margin=new Thickness(4,0,0,0),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
    var delBtn=new Button{Content="删除",FontSize=11,Foreground=B(7),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(6,4,6,4),Margin=new Thickness(2,0,0,0),Cursor=Cursors.Hand,FocusVisualStyle=null};
    copyBtn.Click+=(_,_)=>{
     if(!h.Test)Clipboard.SetText(item.Content);
     hintLabel.Text=$"已复制：{item.Title}";
    };
    delBtn.Click+=(_,_)=>{
     if(store.Remove(item.Id)){
      hintLabel.Text=$"已删除：{item.Title}";
      Refresh();
     }
    };
    actions.Children.Add(copyBtn);
    actions.Children.Add(delBtn);
    DockPanel.SetDock(actions,Dock.Right);
    dock.Children.Add(actions);

    var info=new StackPanel{Margin=new Thickness(0,0,8,0)};
    info.Children.Add(new TextBlock{Text=item.Title,Foreground=B(3),FontSize=13,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
    info.Children.Add(new TextBlock{Text=item.Content,Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,MaxHeight=42,TextTrimming=TextTrimming.CharacterEllipsis});
    dock.Children.Add(info);
    card.Child=dock;
    listPanel.Children.Add(card);
   }
  }

  searchBox.TextChanged+=(_,_)=>Refresh();
  addBtn.Click+=(_,_)=>{
   var added=store.Add(titleBox.Text,contentBox.Text);
   if(added!=null){
    titleBox.Text="";
    contentBox.Text="";
    hintLabel.Text=$"已保存：{added.Title}";
    Refresh();
   }else{
    hintLabel.Text="请先填写指令或文本内容。";
   }
  };
  Refresh();
 }
}
