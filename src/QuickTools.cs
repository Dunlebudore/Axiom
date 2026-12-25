using System.Security.Cryptography;
using System.Text;
using System.Windows.Input;
using System.Windows.Media.Imaging;

internal sealed record TextAnalysisResult(
 int TotalChars,
 int NonSpaceChars,
 int CjkChars,
 int WordCount,
 int LineCount,
 int Utf8Bytes);

internal sealed record WorldClockItem(string City,string TimeText,string DateText,string OffsetText);

internal static class QuickToolsHelper {
 internal static TextAnalysisResult AnalyzeText(string? input){
  var text=input??"";
  if(text.Length==0)return new(0,0,0,0,0,0);
  int nonSpace=0,cjk=0;
  foreach(var ch in text){
   if(!char.IsWhiteSpace(ch))nonSpace++;
   if(ch is >= '\u4E00' and <= '\u9FFF')cjk++;
  }
  var words=Regex.Matches(text,@"[A-Za-z0-9_]+").Count+cjk;
  var lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n').Length;
  var bytes=Encoding.UTF8.GetByteCount(text);
  return new(text.Length,nonSpace,cjk,words,lines,bytes);
 }

 internal static string StripLineBreaks(string? input){
  if(string.IsNullOrEmpty(input))return "";
  return Regex.Replace(input.Replace("\r\n","\n").Replace('\r','\n'),@"\s*\n+\s*"," ").Trim();
 }

 internal static string StripFormatting(string? input){
  if(string.IsNullOrEmpty(input))return "";
  var s=input.Replace("\r\n","\n").Replace('\r','\n');
  s=Regex.Replace(s,@"<[^>]+>","");
  s=Regex.Replace(s,@"```[\s\S]*?```",m=>m.Value.Replace("```",""));
  s=Regex.Replace(s,@"[*_`#>~]+","");
  s=Regex.Replace(s,@"[ \t]+"," ");
  s=Regex.Replace(s,@"\n{3,}","\n\n");
  return s.Trim();
 }

 internal static WorldClockItem[] GetWorldClocks(DateTime? utcNow=null){
  var utc=DateTime.SpecifyKind(utcNow??DateTime.UtcNow,DateTimeKind.Utc);
  (string Label,string TzId)[] zones=[
   ("北京 / 上海","China Standard Time"),
   ("东京","Tokyo Standard Time"),
   ("新加坡","Singapore Standard Time"),
   ("伦敦","GMT Standard Time"),
   ("巴黎","Romance Standard Time"),
   ("纽约","Eastern Standard Time"),
   ("旧金山","Pacific Standard Time"),
   ("悉尼","AUS Eastern Standard Time"),
   ("UTC","UTC")
  ];
  var list=new List<WorldClockItem>();
  foreach(var (label,id) in zones){
   try{
    var tz=TimeZoneInfo.FindSystemTimeZoneById(id);
    var local=TimeZoneInfo.ConvertTimeFromUtc(utc,tz);
    var off=tz.GetUtcOffset(utc);
    var offStr=off==TimeSpan.Zero?"UTC+0":$"UTC{(off>=TimeSpan.Zero?"+":"")}{off.Hours:0}"+(off.Minutes!=0?$":{Math.Abs(off.Minutes):00}":"");
    list.Add(new(label,local.ToString("HH:mm:ss"),local.ToString("MM-dd ddd"),offStr));
   }catch{}
  }
  return list.ToArray();
 }

 internal static bool TryConvertUnit(string category,string from,string to,double value,out double result){
  result=0;
  if(!double.IsFinite(value))return false;
  if(category=="温度"){
   double c=from switch{"°C"=>value,"°F"=>(value-32)*5/9,"K"=>value-273.15,_=>double.NaN};
   if(double.IsNaN(c))return false;
   result=to switch{"°C"=>c,"°F"=>c*9/5+32,"K"=>c+273.15,_=>double.NaN};
   return double.IsFinite(result);
  }
  double Factor(string cat,string unit)=>(cat,unit) switch{
   ("长度","mm")=>0.001,("长度","cm")=>0.01,("长度","m")=>1,("长度","km")=>1000,("长度","in")=>0.0254,("长度","ft")=>0.3048,
   ("重量","g")=>0.001,("重量","kg")=>1,("重量","lb")=>0.45359237,("重量","oz")=>0.028349523125,
   ("数据","B")=>1,("数据","KB")=>1024,("数据","MB")=>1024d*1024,("数据","GB")=>1024d*1024*1024,("数据","TB")=>1024d*1024*1024*1024,
   _=>double.NaN
  };
  double f1=Factor(category,from);
  double f2=Factor(category,to);
  if(double.IsNaN(f1)||double.IsNaN(f2)||f2==0)return false;
  result=value*f1/f2;
  return double.IsFinite(result);
 }

 internal static (bool Ok,string Hash,string Error) ComputeFileSha256(string? rawPath){
  var trimmed=(rawPath??"").Trim();
  if(trimmed=="")return (false,"","请输入本机 C:/D: 文件路径");
  if(trimmed.StartsWith(@"\\",StringComparison.Ordinal)||trimmed.Contains('/')||!Regex.IsMatch(trimmed,@"^[CDcd]:\\"))
   return (false,"","仅允许本机 C:/D: 普通文件路径（已拦截 UNC/非授权盘符）");
  if(trimmed[..1].ToUpperInvariant() is "F" or "G")return (false,"","禁止访问 F:/G: 盘");
  if(trimmed[2..].Contains(':'))return (false,"","禁止 NTFS 备用数据流（ADS）");
  foreach(var seg in trimmed[3..].Split('\\')){
   if(seg is "." or ".."||(seg.Length>0&&(seg.EndsWith(' ')||seg.EndsWith('.'))))return (false,"","路径包含非法段");
  }
  try{
   var full=System.IO.Path.GetFullPath(trimmed);
   if(!File.Exists(full))return (false,"","文件不存在");
   var cur=full[..3];
   foreach(var part in full[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries)){
    cur=System.IO.Path.Combine(cur,part);
    if(File.GetAttributes(cur).HasFlag(FileAttributes.ReparsePoint))return (false,"","禁止重定向路径");
   }
   using var fs=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
   var hash=SHA256.HashData(fs);
   return (true,Convert.ToHexString(hash),"");
  }catch{
   return (false,"","读取或校验文件失败");
  }
 }
}

internal sealed class QuickToolboxWindow:Window {
 readonly Hub h;

 internal QuickToolboxWindow(Hub h){
  this.h=h;
  Title="随手工具箱 · 源节点";
  Icon=Brand.LoadWindowIcon();
  Width=600;
  Height=540;
  MinWidth=480;
  MinHeight=440;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var tabs=new TabControl{Margin=new Thickness(12),Background=B(2),BorderBrush=B(8),BorderThickness=new Thickness(1)};

  Button ToolBtn(Panel parent,string label,Action click,bool main=false){
   var b=new Button{Content=label,FontSize=12,Foreground=B(main?1:5),Background=B(main?5:6),BorderThickness=new Thickness(0),Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,6,0),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
   b.Click+=(_,_)=>click();
   parent.Children.Add(b);
   return b;
  }

  // Tab 1: 字数统计
  var countPanel=new DockPanel{Margin=new Thickness(12)};
  var countSummary=new TextBlock{Text="字符 0 · 非空 0 · 中文 0 · 词数 0 · 行数 0 · UTF-8 0 B",Foreground=B(3),FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8),TextWrapping=TextWrapping.Wrap};
  DockPanel.SetDock(countSummary,Dock.Top);
  countPanel.Children.Add(countSummary);
  var countBox=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8),FontSize=13,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  countBox.TextChanged+=(_,_)=>{
   var r=QuickToolsHelper.AnalyzeText(countBox.Text);
   countSummary.Text=$"字符 {r.TotalChars} · 非空 {r.NonSpaceChars} · 中文 {r.CjkChars} · 词数 {r.WordCount} · 行数 {r.LineCount} · UTF-8 {r.Utf8Bytes} B";
  };
  countPanel.Children.Add(countBox);
  tabs.Items.Add(new TabItem{Header="字数统计",Content=countPanel});

  // Tab 2: 去格式 / 去换行
  var cleanPanel=new DockPanel{Margin=new Thickness(12)};
  var cleanBtns=new WrapPanel{Margin=new Thickness(0,8,0,0)};
  DockPanel.SetDock(cleanBtns,Dock.Bottom);
  var cleanBox=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8),FontSize=13,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var cleanMsg=new TextBlock{Text="",Foreground=B(4),FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
  ToolBtn(cleanBtns,"去换行合并",()=>{cleanBox.Text=QuickToolsHelper.StripLineBreaks(cleanBox.Text);cleanMsg.Text="已合并换行";});
  ToolBtn(cleanBtns,"去格式符号",()=>{cleanBox.Text=QuickToolsHelper.StripFormatting(cleanBox.Text);cleanMsg.Text="已清除常见标记";});
  ToolBtn(cleanBtns,"复制结果",()=>{if(!h.Test)Clipboard.SetText(cleanBox.Text);cleanMsg.Text="已复制到剪贴板";});
  ToolBtn(cleanBtns,"清空",()=>{cleanBox.Text="";cleanMsg.Text="";});
  cleanBtns.Children.Add(cleanMsg);
  cleanPanel.Children.Add(cleanBtns);
  cleanPanel.Children.Add(cleanBox);
  tabs.Items.Add(new TabItem{Header="去格式/换行",Content=cleanPanel});

  // Tab 3: 纯本地离线二维码
  var qrPanel=new DockPanel{Margin=new Thickness(12)};
  var qrTop=new DockPanel{Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(qrTop,Dock.Top);
  var qrBtnRow=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(qrBtnRow,Dock.Right);
  var qrInput=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8,5,8,5),FontSize=12,Margin=new Thickness(0,0,6,0),ToolTip="输入网址或文本（纯本地生成，不联网，上限 271 字节）"};
  var qrStatus=new TextBlock{Text="纯本地 ISO/IEC 18004 离线编码，不发送任何数据。",Foreground=B(4),FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,6,0,0)};
  DockPanel.SetDock(qrStatus,Dock.Bottom);
  var qrImg=new Image{Stretch=Stretch.Uniform,Width=270,Height=270,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var qrFrame=new Border{Background=Brushes.White,CornerRadius=new CornerRadius(12),Padding=new Thickness(10),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Child=qrImg};
  void RenderQr(){
   if(OfflineQrEncoder.TryEncode(qrInput.Text,out var mat,out var err)&&mat!=null){
    qrImg.Source=OfflineQrEncoder.RenderBitmap(mat,6,4);
    qrStatus.Text=$"已生成 V{mat.Version}（{mat.Size}×{mat.Size} 模块 · 离线）";
    qrStatus.Foreground=B(4);
   }else{qrImg.Source=null;qrStatus.Text=err;qrStatus.Foreground=B(7);}
  }
  ToolBtn(qrBtnRow,"生成二维码",RenderQr,true);
  qrTop.Children.Add(qrBtnRow);
  qrTop.Children.Add(qrInput);
  qrInput.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;RenderQr();}};
  qrPanel.Children.Add(qrTop);
  qrPanel.Children.Add(qrStatus);
  qrPanel.Children.Add(qrFrame);
  tabs.Items.Add(new TabItem{Header="离线二维码",Content=qrPanel});

  // Tab 4: 多时区对照
  var tzPanel=new DockPanel{Margin=new Thickness(12)};
  var tzTop=new DockPanel{Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(tzTop,Dock.Top);
  var tzList=new StackPanel();
  void FillClocks(){
   tzList.Children.Clear();
   foreach(var c in QuickToolsHelper.GetWorldClocks()){
    var bd=new Border{Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,0,5)};
    var d=new DockPanel();
    var tVal=new TextBlock{Text=$"{c.TimeText}  ({c.DateText})",Foreground=B(3),FontSize=14,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center};
    System.Windows.Documents.Typography.SetNumeralAlignment(tVal,FontNumeralAlignment.Tabular);
    DockPanel.SetDock(tVal,Dock.Right);
    d.Children.Add(tVal);
    d.Children.Add(new TextBlock{Text=$"{c.City}  ·  {c.OffsetText}",Foreground=B(3),FontSize=13,VerticalAlignment=VerticalAlignment.Center});
    bd.Child=d;
    tzList.Children.Add(bd);
   }
  }
  var tzBtnBox=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(tzBtnBox,Dock.Right);
  ToolBtn(tzBtnBox,"刷新",FillClocks);
  tzTop.Children.Add(tzBtnBox);
  tzTop.Children.Add(new TextBlock{Text="全球常用城市实时时区对照（原生 TimeZoneInfo）",Foreground=B(4),FontSize=12,VerticalAlignment=VerticalAlignment.Center});
  tzPanel.Children.Add(tzTop);
  tzPanel.Children.Add(new ScrollViewer{Content=tzList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  FillClocks();
  tabs.Items.Add(new TabItem{Header="多时区对照",Content=tzPanel});

  // Tab 5: 离线极速 OCR（Windows.Media.Ocr）
  var ocrPanel=new DockPanel{Margin=new Thickness(12)};
  var ocrTop=new WrapPanel{Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(ocrTop,Dock.Top);
  var ocrStatus=new TextBlock{Text="调用 Windows 内置 OCR 离线识别，支持粘贴截图或选择 C:/D: 本地图片。",Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
  DockPanel.SetDock(ocrStatus,Dock.Bottom);
  var ocrOut=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8),FontSize=13,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  async Task RunOcrFileAsync(string path){
   ocrStatus.Text="识别中…";
   var res=await NativeOcr.RecognizeAsync(path,Lifetime.Token);
   ocrOut.Text=res.Text;
   ocrStatus.Text=res.Message;
   ocrStatus.Foreground=B(res.Success?4:7);
  }
  ToolBtn(ocrTop,"选择图片提字…",()=>{
   var dlg=new Microsoft.Win32.OpenFileDialog{Title="选择本地图片（仅 C/D）",Filter="图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true,DereferenceLinks=false};
   if(dlg.ShowDialog(this)==true)_=RunOcrFileAsync(dlg.FileName);
  },true);
  ToolBtn(ocrTop,"粘贴截图提字",()=>{
   if(h.Test)return;
   if(!Clipboard.ContainsImage()){ocrStatus.Text="剪贴板中没有截图图片";return;}
   var img=Clipboard.GetImage();
   if(img==null){ocrStatus.Text="无法读取剪贴板图片";return;}
   var tmp=System.IO.Path.Combine(System.IO.Path.GetTempPath(),$"axiom-ocr-{Guid.NewGuid():N}.png");
   try{
    using(var fs=File.Create(tmp)){var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));enc.Save(fs);}
    _=Dispatcher.InvokeAsync(async()=>{
     try{await RunOcrFileAsync(tmp);}
     finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
    });
   }catch{ocrStatus.Text="保存临时截图失败";}
  });
  ToolBtn(ocrTop,"复制结果",()=>{if(!h.Test)Clipboard.SetText(ocrOut.Text);ocrStatus.Text="已复制识别文字";});
  ocrPanel.Children.Add(ocrTop);
  ocrPanel.Children.Add(ocrStatus);
  ocrPanel.Children.Add(ocrOut);
  tabs.Items.Add(new TabItem{Header="离线 OCR",Content=ocrPanel});

  // Tab 6: 单位换算 & 文件 SHA-256 校验（仅 C:/D:）
  var utilStack=new StackPanel{Margin=new Thickness(12)};
  utilStack.Children.Add(new TextBlock{Text="单位换算",Foreground=B(3),FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
  var unitCats=new Dictionary<string,string[]>{
   ["长度"]=["mm","cm","m","km","in","ft"],
   ["重量"]=["g","kg","lb","oz"],
   ["温度"]=["°C","°F","K"],
   ["数据"]=["B","KB","MB","GB","TB"]
  };
  var catCombo=new ComboBox{Width=90,Margin=new Thickness(0,0,6,0)};
  foreach(var k in unitCats.Keys)catCombo.Items.Add(k);
  var fromCombo=new ComboBox{Width=72,Margin=new Thickness(0,0,6,0)};
  var toCombo=new ComboBox{Width=72,Margin=new Thickness(0,0,6,0)};
  var valBox=new TextBox{Text="1",Width=100,Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(6,4,6,4),Margin=new Thickness(0,0,8,0)};
  var convResult=new TextBlock{Text="--",Foreground=B(3),FontSize=14,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center};
  void FillUnits(){
   var cat=catCombo.SelectedItem?.ToString()??"长度";
   var units=unitCats[cat];
   fromCombo.Items.Clear();toCombo.Items.Clear();
   foreach(var u in units){fromCombo.Items.Add(u);toCombo.Items.Add(u);}
   fromCombo.SelectedIndex=0;toCombo.SelectedIndex=Math.Min(1,units.Length-1);
  }
  void DoConvert(){
   var cat=catCombo.SelectedItem?.ToString()??"长度";
   var f=fromCombo.SelectedItem?.ToString()??"";
   var t=toCombo.SelectedItem?.ToString()??"";
   if(double.TryParse(valBox.Text.Trim(),out var v)&&QuickToolsHelper.TryConvertUnit(cat,f,t,v,out var res)){
    convResult.Text=$"= {res:0.######} {t}";
   }else convResult.Text="--";
  }
  catCombo.SelectedIndex=0;FillUnits();DoConvert();
  catCombo.SelectionChanged+=(_,_)=>{FillUnits();DoConvert();};
  fromCombo.SelectionChanged+=(_,_)=>DoConvert();
  toCombo.SelectionChanged+=(_,_)=>DoConvert();
  valBox.TextChanged+=(_,_)=>DoConvert();
  var unitRow=new WrapPanel{Margin=new Thickness(0,0,0,14)};
  unitRow.Children.Add(catCombo);unitRow.Children.Add(valBox);unitRow.Children.Add(fromCombo);
  unitRow.Children.Add(new TextBlock{Text="→",Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});
  unitRow.Children.Add(toCombo);unitRow.Children.Add(convResult);
  utilStack.Children.Add(unitRow);

  utilStack.Children.Add(new Border{Height=1,Background=B(8),Margin=new Thickness(0,4,0,12)});
  utilStack.Children.Add(new TextBlock{Text="文件 SHA-256 只读校验（仅限 C:/D: 普通文件）",Foreground=B(3),FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
  var shaDock=new DockPanel{Margin=new Thickness(0,0,0,6)};
  var shaBtns=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(shaBtns,Dock.Right);
  var shaPath=new TextBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,5,7,5),FontSize=12,Margin=new Thickness(0,0,6,0)};
  var shaOut=new TextBox{IsReadOnly=true,Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(8,6,8,6),FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)};
  var shaStatus=new TextBlock{Text="",Foreground=B(4),FontSize=11};
  void RunHash(){
   var (ok,hash,err)=QuickToolsHelper.ComputeFileSha256(shaPath.Text);
   if(ok){shaOut.Text=hash;shaStatus.Text="校验完成（只读流式计算）";shaStatus.Foreground=B(4);}
   else{shaOut.Text="";shaStatus.Text=err;shaStatus.Foreground=B(7);}
  }
  ToolBtn(shaBtns,"选择文件…",()=>{
   var dlg=new Microsoft.Win32.OpenFileDialog{Title="选择本地文件（仅 C/D）",CheckFileExists=true,DereferenceLinks=false};
   if(dlg.ShowDialog(this)==true){shaPath.Text=dlg.FileName;RunHash();}
  });
  ToolBtn(shaBtns,"计算",RunHash,true);
  shaDock.Children.Add(shaBtns);
  shaDock.Children.Add(shaPath);
  utilStack.Children.Add(shaDock);
  utilStack.Children.Add(shaOut);
  var shaFoot=new WrapPanel();
  ToolBtn(shaFoot,"复制哈希",()=>{if(!h.Test&&!string.IsNullOrEmpty(shaOut.Text)){Clipboard.SetText(shaOut.Text);shaStatus.Text="已复制 SHA-256";}});
  shaFoot.Children.Add(shaStatus);
  utilStack.Children.Add(shaFoot);
  tabs.Items.Add(new TabItem{Header="换算/SHA-256",Content=utilStack});

  Content=tabs;
 }
}
