sealed class ConsentDialog:Window {
 public string Decision{get;private set;}="deny";
 internal FrameworkElement Surface{get;}

 public ConsentDialog(Hub h){
  Title="硬件信息读取授权 · 源节点 (Axiom)";
  Icon=Brand.LoadWindowIcon();
  Width=500;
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
   Padding=new Thickness(20)
  };
  var stack=new StackPanel();
  card.Child=stack;
  stack.Children.Add(new TextBlock{
   Text="是否允许读取本机硬件信息？",
   Foreground=B(3),
   FontSize=17,
   FontWeight=FontWeights.SemiBold,
   Margin=new Thickness(0,0,0,10)
  });
  stack.Children.Add(new TextBlock{
   Text="读取范围：仅限本机只读温度、负载、内存/磁盘可用空间与外设电量。\n隐私边界：严禁读取密码、Cookie、Token 与聊天明文；\n屏蔽盘符（F/G）零探测；零上传、不提权，受限指标降级为 \"--\"。",
   Foreground=B(4),
   FontSize=13,
   LineHeight=21,
   TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,0,0,10)
  });
  stack.Children.Add(new TextBlock{
   Text=$"当前授权状态：{h.HardwareConsentStatusText()}  ·  有效期：{h.HardwareConsentExpiryText()}",
   Foreground=B(5),
   FontSize=12,
   FontWeight=FontWeights.Medium,
   TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,0,0,6)
  });
  stack.Children.Add(new TextBlock{
   Text="授权说明：「仅本次会话」仅驻留内存、重启清零；「长期允许」默认留空即长期有效，若配置了 UTC 过期时间，到期或格式异常将自动回退待授权。之后可在「设置与关于」随时撤回或重置。",
   Foreground=B(4),
   FontSize=12,
   LineHeight=18,
   TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,0,0,14)
  });

  var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  Button MakeBtn(string text,bool main,Action onClick){
   var b=new Button{
    Content=text,
    FontSize=13,
    FontWeight=FontWeights.Medium,
    Foreground=B(main?1:5),
    Background=B(main?5:6),
    BorderThickness=new Thickness(0),
    Padding=new Thickness(12,7,12,7),
    Margin=new Thickness(6,0,0,0),
    Cursor=System.Windows.Input.Cursors.Hand,
    FocusVisualStyle=null,
    Template=ThemeTokens.ButtonTemplate()
   };
   b.Click+=(_,_)=>onClick();
   return b;
  }
  row.Children.Add(MakeBtn("暂不读取",false,()=>{Decision="deny";DialogResult=false;Close();}));
  row.Children.Add(MakeBtn("仅本次会话",false,()=>{Decision="session";DialogResult=true;Close();}));
  row.Children.Add(MakeBtn("长期允许",true,()=>{Decision="allow";DialogResult=true;Close();}));
  stack.Children.Add(row);

  Surface=new Border{
   Background=ThemeTokens.ResolveBackground(h),
   Padding=new Thickness(14),
   Child=card
  };
  Content=Surface;
 }

 internal static string ApplyDecision(Hub h,string rawDecision,out string error){
  var decision=rawDecision switch{"allow"=>"allow","session"=>"session",_=>"deny"};
  _=h.TrySetHardwareConsent(decision,out error);
  return h.HardwareConsent;
 }

 internal static string PromptIfNeeded(Hub h,Window? owner)=>PromptIfNeeded(h,owner,out _);

 internal static string PromptIfNeeded(Hub h,Window? owner,out string error){
  error="";
  var current=h.HardwareConsent;
  if(h.Test||h.Safe||!h.On("hardware")||current!="unset")return current;
  var dlg=new ConsentDialog(h);
  if(owner!=null)dlg.Owner=owner;
  dlg.ShowDialog();
  var next=ApplyDecision(h,dlg.Decision,out error);
  if(!string.IsNullOrEmpty(error)&&!h.Test){
   MessageBox.Show(owner,error,"硬件读取授权 · 保存未完成",MessageBoxButton.OK,MessageBoxImage.Warning);
  }
  return next;
 }
}
