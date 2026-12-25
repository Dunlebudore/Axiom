using System.Windows.Automation;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

internal enum IntroStage {
 Ignite=1,
 Expand=2,
 Form=3,
 InterfaceReady=4,
 Completed=5
}

internal enum IntroAssetStatus {
 BuiltInDefault,
 CustomImageReady,
 PathBlocked,
 NotFound,
 UnsupportedFormat,
 FileTooLarge
}

internal sealed record IntroAssetValidation(
 IntroAssetStatus Status,
 string ResolvedPath,
 string Reason,
 bool UseBuiltInFallback);

internal static class IntroSplash {
 internal const long MaxCustomAssetBytes=8L*1024*1024;
 internal const int Stage1EndMs=420;
 internal const int Stage2EndMs=920;
 internal const int Stage3EndMs=1480;
 internal const int Stage4EndMs=2000;

 static readonly string[] AllowedExtensions=[".png",".jpg",".jpeg",".bmp"];
 static readonly string[] PreferredFileNames=["intro.png","intro.jpg","intro.jpeg","intro.bmp"];

 internal static IntroAssetValidation ValidateCustomAsset(
  Hub h,
  string? rawPath,
  Func<string,FileAttributes>? attrOverride=null){
  var trimmed=(rawPath??"").Trim();
  if(trimmed=="")
   return new(IntroAssetStatus.BuiltInDefault,"","内置四段式动画",true);

  if(trimmed.StartsWith(@"\\",StringComparison.Ordinal)||trimmed.Contains('/'))
   return new(IntroAssetStatus.PathBlocked,"","仅允许本机 C/D 普通路径（已拦截 UNC/斜杠）",true);

  if(!Regex.IsMatch(trimmed,@"^[CDcd]:\\"))
   return new(IntroAssetStatus.PathBlocked,"","仅允许本机 C/D 盘路径（已拦截非授权盘符）",true);

  var drive=trimmed[..1].ToUpperInvariant();
  if(drive is "F" or "G"||h.List("blockedDrives").Contains(drive,StringComparer.OrdinalIgnoreCase))
   return new(IntroAssetStatus.PathBlocked,"",$"盘符 {drive}: 已屏蔽",true);

  if(trimmed[2..].Contains(':'))
   return new(IntroAssetStatus.PathBlocked,"","禁止 NTFS 备用数据流（ADS）",true);

  if(trimmed.IndexOfAny(System.IO.Path.GetInvalidPathChars())>=0)
   return new(IntroAssetStatus.PathBlocked,"","路径包含非法字符",true);

  foreach(var rawSeg in trimmed[3..].Split('\\')){
   if(rawSeg is "." or "..")
    return new(IntroAssetStatus.PathBlocked,"","禁止相对跳转段（./..）",true);
   if(rawSeg.Length>0&&(rawSeg.EndsWith(' ')||rawSeg.EndsWith('.')))
    return new(IntroAssetStatus.PathBlocked,"","禁止末尾空格或点号段",true);
  }

  string full;
  try{
   full=System.IO.Path.GetFullPath(trimmed);
  }catch{
   return new(IntroAssetStatus.PathBlocked,"","路径规范化失败",true);
  }

  if(!Regex.IsMatch(full,@"^[CDcd]:\\")||full[2..].Contains(':'))
   return new(IntroAssetStatus.PathBlocked,"","仅允许本机 C/D 普通路径",true);

  var normDrive=full[..1].ToUpperInvariant();
  if(normDrive is "F" or "G"||h.List("blockedDrives").Contains(normDrive,StringComparer.OrdinalIgnoreCase))
   return new(IntroAssetStatus.PathBlocked,"",$"盘符 {normDrive}: 已屏蔽",true);

  foreach(var seg in full[3..].Split('\\')){
   if(seg.Length>0&&(seg.EndsWith(' ')||seg.EndsWith('.')))
    return new(IntroAssetStatus.PathBlocked,"","禁止末尾空格或点号段",true);
  }

  var cur=full[..3];
  var parts=full[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries);
  if(attrOverride!=null){
   foreach(var part in parts){
    cur=System.IO.Path.Combine(cur,part);
    try{
     if(attrOverride(cur).HasFlag(FileAttributes.ReparsePoint))
      return new(IntroAssetStatus.PathBlocked,"","禁止重定向路径（ReparsePoint）",true);
    }catch(FileNotFoundException){
     return new(IntroAssetStatus.NotFound,"","自定义素材不存在，已回退内置动画",true);
    }catch(DirectoryNotFoundException){
     return new(IntroAssetStatus.NotFound,"","自定义素材目录不存在，已回退内置动画",true);
    }catch{
     return new(IntroAssetStatus.PathBlocked,"","路径属性校验失败",true);
    }
   }
  }else{
   foreach(var part in parts){
    cur=System.IO.Path.Combine(cur,part);
    if(!File.Exists(cur)&&!Directory.Exists(cur))
     return new(IntroAssetStatus.NotFound,"","自定义素材不存在，已回退内置动画",true);
    try{
     if(File.GetAttributes(cur).HasFlag(FileAttributes.ReparsePoint))
      return new(IntroAssetStatus.PathBlocked,"","禁止重定向路径（ReparsePoint）",true);
    }catch{
     return new(IntroAssetStatus.PathBlocked,"","路径属性校验失败",true);
    }
   }
  }

  string targetFile=full;
  if(attrOverride==null&&Directory.Exists(full)){
   string? picked=null;
   try{
    var files=Directory.EnumerateFiles(full)
     .Where(p=>{
      try{return !File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint);}
      catch{return false;}
     }).ToArray();
    foreach(var pref in PreferredFileNames){
     picked=files.FirstOrDefault(f=>string.Equals(System.IO.Path.GetFileName(f),pref,StringComparison.OrdinalIgnoreCase));
     if(picked!=null)break;
    }
    picked??=files
     .Where(f=>AllowedExtensions.Contains(System.IO.Path.GetExtension(f),StringComparer.OrdinalIgnoreCase))
     .OrderBy(f=>f,StringComparer.OrdinalIgnoreCase)
     .FirstOrDefault();
   }catch{
    return new(IntroAssetStatus.NotFound,"","目录不可读，已回退内置动画",true);
   }
   if(picked==null)
    return new(IntroAssetStatus.NotFound,"","目录内未找到可用图片（png/jpg/bmp），已回退内置动画",true);
   targetFile=picked;
  }else if(attrOverride==null&&!File.Exists(full)){
   return new(IntroAssetStatus.NotFound,"","自定义素材不存在，已回退内置动画",true);
  }

  var ext=System.IO.Path.GetExtension(targetFile);
  if(!AllowedExtensions.Contains(ext,StringComparer.OrdinalIgnoreCase))
   return new(IntroAssetStatus.UnsupportedFormat,"",$"不支持格式 {ext}（仅支持 png/jpg/jpeg/bmp）",true);

  if(attrOverride==null){
   long len;
   try{len=new FileInfo(targetFile).Length;}
   catch{return new(IntroAssetStatus.NotFound,"","无法读取素材大小，已回退内置动画",true);}
   if(len is <=0 or >MaxCustomAssetBytes)
    return new(IntroAssetStatus.FileTooLarge,"",$"素材大小超限（须在 1 B–8 MB，实际 {len} B）",true);
  }

  return new(IntroAssetStatus.CustomImageReady,targetFile,"自定义素材就绪",false);
 }

 internal static BitmapImage? TryLoadCustomBitmap(string path){
  if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return null;
  try{
   using var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
   var bmp=new BitmapImage();
   bmp.BeginInit();
   bmp.CacheOption=BitmapCacheOption.OnLoad;
   bmp.StreamSource=fs;
   bmp.EndInit();
   bmp.Freeze();
   return bmp;
  }catch{
   return null;
  }
 }

 internal static string FormatStatusText(IntroAssetValidation v)=>
  $"{v.Status} · {v.Reason}";
}

internal sealed class IntroAssetImportDialog:Window {
 readonly Hub h;
 readonly TextBox pathBox;
 readonly TextBlock statusText;

 internal bool Saved{get;private set;}
 internal string ResultPath{get;private set;}="";

 internal IntroAssetValidation ValidateInputForCheck(string raw)=>
  IntroSplash.ValidateCustomAsset(h,raw);

 internal IntroAssetImportDialog(Hub hub){
  h=hub;
  Title="导入自定义开场素材 · 源节点";
  Icon=Brand.LoadWindowIcon();
  Width=470;
  SizeToContent=SizeToContent.Height;
  ResizeMode=ResizeMode.NoResize;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FontFamily=new FontFamily("Microsoft YaHei UI");
  Background=ThemeTokens.ResolveBackground(h);

  Brush B(int i)=>ThemeTokens.ResolveBrush(h,i);
  var card=new Border{
   CornerRadius=new CornerRadius(ThemeTokens.CardRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(18),
   Margin=new Thickness(12)
  };
  var stack=new StackPanel();
  card.Child=stack;
  stack.Children.Add(new TextBlock{Text="自定义开场素材（只读导入）",Foreground=B(3),FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
  stack.Children.Add(new TextBlock{Text="仅允许本机 C:\\ 或 D:\\ 普通图片（png / jpg / jpeg / bmp，≤ 8 MB）；已拦截 F:/G:、UNC、ADS 与重解析点。取消或校验失败自动回退内置四段式动画。",Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});

  var cur=h.Get("introCustomPath","");
  var curV=IntroSplash.ValidateCustomAsset(h,cur);
  statusText=new TextBlock{Text=$"当前：{IntroSplash.FormatStatusText(curV)}",Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8)};

  var pickDock=new DockPanel{Margin=new Thickness(0,2,0,4)};
  var pickBtn=new Button{
   Content="选择图片…",
   FontSize=12,
   Foreground=B(5),
   Background=B(6),
   BorderThickness=new Thickness(0),
   Padding=new Thickness(10,5,10,5),
   Margin=new Thickness(6,0,0,0),
   Cursor=System.Windows.Input.Cursors.Hand,
   FocusVisualStyle=null,
   Template=ThemeTokens.ButtonTemplate()
  };
  DockPanel.SetDock(pickBtn,Dock.Right);
  pickDock.Children.Add(pickBtn);
  pathBox=new TextBox{
   Text=cur,
   Background=B(1),
   Foreground=B(3),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(7,5,7,5),
   FontSize=12,
   VerticalContentAlignment=VerticalAlignment.Center
  };
  AutomationProperties.SetAutomationId(pathBox,"IntroImportPathBox");
  pickDock.Children.Add(pathBox);
  stack.Children.Add(new TextBlock{Text="素材路径（留空恢复内置动画）",Foreground=B(4),FontSize=11});
  stack.Children.Add(pickDock);
  stack.Children.Add(statusText);

  pickBtn.Click+=(_,_)=>{
   var dlg=new Microsoft.Win32.OpenFileDialog{
    Title="选择开场素材图片（仅 C/D 本地）",
    Filter="图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
    CheckFileExists=true,
    DereferenceLinks=false
   };
   if(dlg.ShowDialog(this)==true){
    pathBox.Text=dlg.FileName;
    var v=IntroSplash.ValidateCustomAsset(h,dlg.FileName);
    statusText.Text=$"校验：{IntroSplash.FormatStatusText(v)}";
    statusText.Foreground=B(v.Status is IntroAssetStatus.PathBlocked or IntroAssetStatus.UnsupportedFormat or IntroAssetStatus.FileTooLarge?7:4);
   }
  };

  var btnDock=new DockPanel();
  var resetBtn=new Button{Content="恢复内置动画",FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(10,5,10,5),Cursor=System.Windows.Input.Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  resetBtn.Click+=(_,_)=>{
   pathBox.Text="";
   statusText.Text="已切换为内置四段式动画（点击确定保存）";
   statusText.Foreground=B(4);
  };
  DockPanel.SetDock(resetBtn,Dock.Left);
  btnDock.Children.Add(resetBtn);

  var rightBtns=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var cancelBtn=new Button{Content="取消",FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,8,0),Cursor=System.Windows.Input.Cursors.Hand,IsCancel=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  var okBtn=new Button{Content="确定导入",FontSize=12,FontWeight=FontWeights.Medium,Foreground=B(1),Background=B(5),BorderThickness=new Thickness(0),Padding=new Thickness(14,5,14,5),Cursor=System.Windows.Input.Cursors.Hand,IsDefault=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  cancelBtn.Click+=(_,_)=>{Saved=false;DialogResult=false;Close();};
  okBtn.Click+=(_,_)=>{
   var raw=(pathBox.Text??"").Trim();
   var v=IntroSplash.ValidateCustomAsset(h,raw);
   if(v.Status is IntroAssetStatus.PathBlocked or IntroAssetStatus.UnsupportedFormat or IntroAssetStatus.FileTooLarge){
    statusText.Text=$"已拦截：{v.Reason}（未保存，仍回退内置动画）";
    statusText.Foreground=B(7);
    return;
   }
   ResultPath=v.Status==IntroAssetStatus.CustomImageReady?v.ResolvedPath:raw;
   Saved=true;
   DialogResult=true;
   Close();
  };
  rightBtns.Children.Add(cancelBtn);
  rightBtns.Children.Add(okBtn);
  btnDock.Children.Add(rightBtns);
  stack.Children.Add(btnDock);
  Content=card;
 }
}

internal sealed class IntroOverlayController {
 readonly Hub h;
 readonly Grid root;
 readonly DispatcherTimer timer=new();
 readonly Stopwatch watch=new();
 readonly Ellipse igniteDot;
 readonly ScaleTransform igniteScale;
 readonly Ellipse ringOuter;
 readonly ScaleTransform ringOuterScale;
 readonly Ellipse ringInner;
 readonly ScaleTransform ringInnerScale;
 readonly Rectangle axisH;
 readonly Rectangle axisV;
 readonly ScaleTransform axisHScale;
 readonly ScaleTransform axisVScale;
 readonly Border nodeFrame;
 readonly ScaleTransform nodeScale;
 readonly RotateTransform nodeRotate;
 readonly StackPanel brandBlock;
 readonly Border customFrame;
 readonly Image customImage;
 readonly TextBlock stageLabel;
 readonly TextBlock skipHint;

 bool fadingOut;

 internal Grid Root=>root;
 internal IntroStage CurrentStage{get;private set;}=IntroStage.Completed;
 internal bool IsActive=>CurrentStage!=IntroStage.Completed&&root.Visibility==Visibility.Visible;
 internal IntroAssetValidation LastAssetValidation{get;private set;}=
  new(IntroAssetStatus.BuiltInDefault,"","内置四段式动画",true);

 internal IntroOverlayController(Hub hub){
  h=hub;
  var pal=ThemeTokens.ResolveForHub(h);
  var bgColor=pal.Swatches[0];
  var fgMain=new SolidColorBrush(pal.Swatches[3]);
  var fgSub=new SolidColorBrush(pal.Swatches[4]);
  var accent=new SolidColorBrush(pal.Swatches[5]);
  var lineBrush=new SolidColorBrush(Color.FromArgb(110,pal.Swatches[4].R,pal.Swatches[4].G,pal.Swatches[4].B));
  var ringBrush=new SolidColorBrush(Color.FromArgb(150,pal.Swatches[5].R,pal.Swatches[5].G,pal.Swatches[5].B));

  root=new Grid{
   Background=new SolidColorBrush(bgColor),
   Visibility=Visibility.Collapsed,
   IsHitTestVisible=false,
   Opacity=0
  };
  Panel.SetZIndex(root,100);
  AutomationProperties.SetAutomationId(root,"IntroOverlayPanel");
  root.MouseLeftButtonDown+=(_,e)=>{
   if(IsActive){
    Skip();
    e.Handled=true;
   }
  };

  var stageCanvas=new Grid{
   Width=380,
   Height=380,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center
  };

  // Axes (02 Expand)
  axisHScale=new ScaleTransform(0.05,1);
  axisH=new Rectangle{
   Width=290,Height=1,Fill=lineBrush,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=axisHScale,
   Opacity=0
  };
  axisVScale=new ScaleTransform(1,0.05);
  axisV=new Rectangle{
   Width=1,Height=290,Fill=lineBrush,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=axisVScale,
   Opacity=0
  };

  // Concentric rings (02 Expand)
  ringOuterScale=new ScaleTransform(0.2,0.2);
  ringOuter=new Ellipse{
   Width=260,Height=260,Stroke=lineBrush,StrokeThickness=1,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=ringOuterScale,
   Opacity=0
  };
  ringInnerScale=new ScaleTransform(0.2,0.2);
  ringInner=new Ellipse{
   Width=176,Height=176,Stroke=ringBrush,StrokeThickness=1.5,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=ringInnerScale,
   Opacity=0
  };

  // Geometric node frame (03 Form)
  nodeScale=new ScaleTransform(0.6,0.6);
  nodeRotate=new RotateTransform(45);
  var nodeGroup=new TransformGroup();
  nodeGroup.Children.Add(nodeScale);
  nodeGroup.Children.Add(nodeRotate);
  nodeFrame=new Border{
   Width=94,Height=94,
   BorderBrush=accent,
   BorderThickness=new Thickness(1.6),
   CornerRadius=new CornerRadius(14),
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=nodeGroup,
   Opacity=0
  };

  // Optional custom image slot (shown only when validated & decoded)
  customImage=new Image{Stretch=Stretch.UniformToFill};
  customFrame=new Border{
   Width=112,Height=112,
   CornerRadius=new CornerRadius(18),
   BorderBrush=accent,
   BorderThickness=new Thickness(1.5),
   ClipToBounds=true,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   Visibility=Visibility.Collapsed,
   Opacity=0,
   Child=customImage
  };

  // Origin dot (01 Ignite)
  igniteScale=new ScaleTransform(0.25,0.25);
  igniteDot=new Ellipse{
   Width=14,Height=14,Fill=accent,
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Center,
   RenderTransformOrigin=new Point(0.5,0.5),
   RenderTransform=igniteScale,
   Opacity=0
  };

  // Brand lockup (03 Form / 04 Interface Ready)
  brandBlock=new StackPanel{
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(0,0,0,18),
   Opacity=0
  };
  brandBlock.Children.Add(new TextBlock{
   Text="源节点",
   FontSize=24,
   FontWeight=FontWeights.Bold,
   Foreground=fgMain,
   HorizontalAlignment=HorizontalAlignment.Center
  });
  brandBlock.Children.Add(new TextBlock{
   Text="A X I O M",
   FontSize=11,
   FontWeight=FontWeights.SemiBold,
   Foreground=fgSub,
   HorizontalAlignment=HorizontalAlignment.Center,
   Margin=new Thickness(0,2,0,0)
  });

  stageCanvas.Children.Add(axisH);
  stageCanvas.Children.Add(axisV);
  stageCanvas.Children.Add(ringOuter);
  stageCanvas.Children.Add(ringInner);
  stageCanvas.Children.Add(nodeFrame);
  stageCanvas.Children.Add(customFrame);
  stageCanvas.Children.Add(igniteDot);
  stageCanvas.Children.Add(brandBlock);
  root.Children.Add(stageCanvas);

  // Stage label & skip hint anchored bottom
  var bottomStack=new StackPanel{
   HorizontalAlignment=HorizontalAlignment.Center,
   VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(0,0,0,34)
  };
  stageLabel=new TextBlock{
   Text="01 · IGNITE",
   FontSize=12,
   FontWeight=FontWeights.SemiBold,
   Foreground=fgSub,
   HorizontalAlignment=HorizontalAlignment.Center
  };
  AutomationProperties.SetAutomationId(stageLabel,"IntroStageText");
  skipHint=new TextBlock{
   Text="按 Esc 或点击任意处跳过",
   FontSize=11,
   Foreground=fgSub,
   Opacity=0.72,
   HorizontalAlignment=HorizontalAlignment.Center,
   Margin=new Thickness(0,6,0,0)
  };
  bottomStack.Children.Add(stageLabel);
  bottomStack.Children.Add(skipHint);
  root.Children.Add(bottomStack);

  timer.Interval=TimeSpan.FromMilliseconds(20);
  timer.Tick+=(_,_)=>OnTick();
 }

 void ApplyThemeColors(){
  var pal=ThemeTokens.ResolveForHub(h);
  root.Background=new SolidColorBrush(pal.Swatches[0]);
  var fgMain=new SolidColorBrush(pal.Swatches[3]);
  var fgSub=new SolidColorBrush(pal.Swatches[4]);
  var accent=new SolidColorBrush(pal.Swatches[5]);
  var lineBrush=new SolidColorBrush(Color.FromArgb(110,pal.Swatches[4].R,pal.Swatches[4].G,pal.Swatches[4].B));
  var ringBrush=new SolidColorBrush(Color.FromArgb(150,pal.Swatches[5].R,pal.Swatches[5].G,pal.Swatches[5].B));
  axisH.Fill=lineBrush;
  axisV.Fill=lineBrush;
  ringOuter.Stroke=lineBrush;
  ringInner.Stroke=ringBrush;
  nodeFrame.BorderBrush=accent;
  customFrame.BorderBrush=accent;
  igniteDot.Fill=accent;
  stageLabel.Foreground=fgSub;
  skipHint.Foreground=fgSub;
  if(brandBlock.Children.Count>=2){
   if(brandBlock.Children[0] is TextBlock t0)t0.Foreground=fgMain;
   if(brandBlock.Children[1] is TextBlock t1)t1.Foreground=fgSub;
  }
 }

 void PrepareAssetSlot(){
  var v=IntroSplash.ValidateCustomAsset(h,h.Get("introCustomPath",""));
  LastAssetValidation=v;
  if(!v.UseBuiltInFallback&&v.Status==IntroAssetStatus.CustomImageReady){
   var bmp=IntroSplash.TryLoadCustomBitmap(v.ResolvedPath);
   if(bmp!=null){
    customImage.Source=bmp;
    customFrame.Visibility=Visibility.Visible;
    return;
   }
   LastAssetValidation=new(IntroAssetStatus.UnsupportedFormat,"","图片解码失败，已回退内置动画",true);
  }
  customImage.Source=null;
  customFrame.Visibility=Visibility.Collapsed;
 }

 internal void Start(){
  ApplyThemeColors();
  PrepareAssetSlot();
  fadingOut=false;
  root.BeginAnimation(UIElement.OpacityProperty,null);
  root.Opacity=1;
  root.Visibility=Visibility.Visible;
  root.IsHitTestVisible=true;
  CurrentStage=IntroStage.Ignite;
  RenderStage(IntroStage.Ignite,0);
  watch.Restart();
  timer.Start();
 }

 internal void StepToStageForCheck(IntroStage stage){
  timer.Stop();
  watch.Reset();
  fadingOut=false;
  root.BeginAnimation(UIElement.OpacityProperty,null);
  if(stage==IntroStage.Completed){
   Skip();
   return;
  }
  ApplyThemeColors();
  root.Opacity=1;
  root.Visibility=Visibility.Visible;
  root.IsHitTestVisible=true;
  CurrentStage=stage;
  RenderStage(stage,1.0);
 }

 internal void Skip(){
  timer.Stop();
  watch.Reset();
  fadingOut=false;
  root.BeginAnimation(UIElement.OpacityProperty,null);
  root.Opacity=0;
  root.Visibility=Visibility.Collapsed;
  root.IsHitTestVisible=false;
  CurrentStage=IntroStage.Completed;
 }

 void OnTick(){
  long ms=watch.ElapsedMilliseconds;
  if(ms<IntroSplash.Stage1EndMs){
   CurrentStage=IntroStage.Ignite;
   RenderStage(IntroStage.Ignite,Math.Clamp(ms/(double)IntroSplash.Stage1EndMs,0,1));
  }else if(ms<IntroSplash.Stage2EndMs){
   CurrentStage=IntroStage.Expand;
   RenderStage(IntroStage.Expand,Math.Clamp((ms-IntroSplash.Stage1EndMs)/(double)(IntroSplash.Stage2EndMs-IntroSplash.Stage1EndMs),0,1));
  }else if(ms<IntroSplash.Stage3EndMs){
   CurrentStage=IntroStage.Form;
   RenderStage(IntroStage.Form,Math.Clamp((ms-IntroSplash.Stage2EndMs)/(double)(IntroSplash.Stage3EndMs-IntroSplash.Stage2EndMs),0,1));
  }else if(ms<IntroSplash.Stage4EndMs){
   CurrentStage=IntroStage.InterfaceReady;
   RenderStage(IntroStage.InterfaceReady,Math.Clamp((ms-IntroSplash.Stage3EndMs)/(double)(IntroSplash.Stage4EndMs-IntroSplash.Stage3EndMs),0,1));
   if(!fadingOut){
    fadingOut=true;
    var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(Math.Max(120,IntroSplash.Stage4EndMs-ms)));
    fade.Completed+=(_,_)=>{if(fadingOut)Skip();};
    root.BeginAnimation(UIElement.OpacityProperty,fade);
   }
  }else{
   Skip();
  }
 }

 void RenderStage(IntroStage stage,double progress){
  double p=Math.Clamp(progress,0,1);
  double ease=1-Math.Pow(1-p,3);
  switch(stage){
   case IntroStage.Ignite:
    stageLabel.Text="01 · IGNITE";
    igniteDot.Opacity=0.25+0.75*ease;
    double s1=0.25+0.75*ease;
    igniteScale.ScaleX=s1;igniteScale.ScaleY=s1;
    ringOuter.Opacity=0;ringInner.Opacity=0;
    axisH.Opacity=0;axisV.Opacity=0;
    nodeFrame.Opacity=0;customFrame.Opacity=0;brandBlock.Opacity=0;
    break;
   case IntroStage.Expand:
    stageLabel.Text="02 · EXPAND";
    igniteDot.Opacity=1;igniteScale.ScaleX=1;igniteScale.ScaleY=1;
    ringInner.Opacity=0.2+0.75*ease;
    double rIn=0.2+0.8*ease;ringInnerScale.ScaleX=rIn;ringInnerScale.ScaleY=rIn;
    ringOuter.Opacity=0.1+0.65*ease;
    double rOut=0.2+0.8*ease;ringOuterScale.ScaleX=rOut;ringOuterScale.ScaleY=rOut;
    axisH.Opacity=0.75*ease;axisV.Opacity=0.75*ease;
    axisHScale.ScaleX=0.05+0.95*ease;axisVScale.ScaleY=0.05+0.95*ease;
    nodeFrame.Opacity=0;customFrame.Opacity=0;brandBlock.Opacity=0;
    break;
   case IntroStage.Form:
    stageLabel.Text="03 · FORM";
    igniteDot.Opacity=1-0.65*ease;
    ringInner.Opacity=0.95;ringInnerScale.ScaleX=1;ringInnerScale.ScaleY=1;
    ringOuter.Opacity=0.75;ringOuterScale.ScaleX=1;ringOuterScale.ScaleY=1;
    axisH.Opacity=0.6;axisV.Opacity=0.6;
    axisHScale.ScaleX=1;axisVScale.ScaleY=1;
    nodeFrame.Opacity=ease;
    double ns=0.6+0.4*ease;nodeScale.ScaleX=ns;nodeScale.ScaleY=ns;
    nodeRotate.Angle=45*(1-ease);
    if(customFrame.Visibility==Visibility.Visible)customFrame.Opacity=ease;
    brandBlock.Opacity=ease;
    break;
   case IntroStage.InterfaceReady:
    stageLabel.Text="04 · INTERFACE READY";
    igniteDot.Opacity=0.35;
    ringInner.Opacity=0.85;ringInnerScale.ScaleX=1;ringInnerScale.ScaleY=1;
    ringOuter.Opacity=0.6;ringOuterScale.ScaleX=1;ringOuterScale.ScaleY=1;
    axisH.Opacity=0.45;axisV.Opacity=0.45;
    axisHScale.ScaleX=1;axisVScale.ScaleY=1;
    nodeFrame.Opacity=1;nodeScale.ScaleX=1;nodeScale.ScaleY=1;nodeRotate.Angle=0;
    if(customFrame.Visibility==Visibility.Visible)customFrame.Opacity=1;
    brandBlock.Opacity=1;
    break;
  }
 }
}
