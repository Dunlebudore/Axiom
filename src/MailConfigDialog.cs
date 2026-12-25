using System.Windows.Automation;
using System.Windows.Input;

sealed class MailConfigDialog:Window {
 public bool Saved{get;private set;}
 public string ResultMessage{get;private set;}="";
 readonly Hub h;
 readonly MailConnector mail;
 string selectedProvider;
 string selectedProtocol;
 readonly ComboBox protoCombo;
 readonly TextBox addrBox,hostBox,portBox;
 readonly CheckBox sslCheck;
 readonly PasswordBox secretBox;
 readonly TextBlock protoHintLabel,msgLabel;

 internal string SelectedProviderForCheck=>selectedProvider;
 internal string SelectedProtocolForCheck=>selectedProtocol;
 internal string HostTextForCheck=>hostBox.Text;
 internal int PortForCheck=>int.TryParse(portBox.Text.Trim(),out var p)?p:0;
 internal string ProtocolHintTextForCheck=>protoHintLabel.Text;

 internal void SelectProtocolForCheck(string protocol){
  var idx=protocol.ToUpperInvariant() switch{"POP3"=>1,"SMTP"=>2,_=>0};
  protoCombo.SelectedIndex=idx;
 }

 public MailConfigDialog(Hub h,MailConnector mail,string? initialProvider=null){
  this.h=h;
  this.mail=mail;
  var cur=mail.CurrentConfig();
  selectedProvider=!string.IsNullOrWhiteSpace(initialProvider)&&MailPresets.Providers.Contains(initialProvider)
   ?initialProvider
   :cur.Provider;
  selectedProtocol=MailPresets.Protocols.Contains(cur.Protocol)?cur.Protocol:"IMAP";

  var preset=MailPresets.ForProviderProtocol(selectedProvider,selectedProtocol);
  var initHost=!string.IsNullOrWhiteSpace(initialProvider)&&preset.Host!=""
   ?preset.Host
   :cur.ImapHost;
  var initPort=!string.IsNullOrWhiteSpace(initialProvider)&&preset.Host!=""
   ?preset.Port
   :cur.ImapPort;
  var initSsl=!string.IsNullOrWhiteSpace(initialProvider)&&preset.Host!=""
   ?preset.UseSsl
   :cur.UseSsl;

  Title=$"邮箱账号配置 · {selectedProvider}";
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
  stack.Children.Add(new TextBlock{Text="配置只读邮箱账号占位",Foreground=B(3),FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
  stack.Children.Add(new TextBlock{Text="授权码仅通过本机 DPAPI 加密存储占位，绝不写入明文或日志；支持手动编辑 Host / 端口。",Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});

  addrBox=new TextBox{Text=cur.Address,Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,5,7,5),FontSize=12,Margin=new Thickness(0,2,0,6)};
  hostBox=new TextBox{Text=initHost,Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,5,7,5),FontSize=12,Margin=new Thickness(0,2,0,6)};
  portBox=new TextBox{Text=initPort.ToString(),Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,5,7,5),FontSize=12,Width=90,Margin=new Thickness(0,2,10,6)};
  sslCheck=new CheckBox{Content="启用 SSL/TLS",IsChecked=initSsl,Foreground=B(3),VerticalAlignment=VerticalAlignment.Center};
  secretBox=new PasswordBox{Background=B(1),Foreground=B(3),BorderBrush=B(8),BorderThickness=new Thickness(1),Padding=new Thickness(7,5,7,5),FontSize=12,Margin=new Thickness(0,2,0,8)};
  msgLabel=new TextBlock{Text="",Foreground=B(7),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
  protoHintLabel=new TextBlock{Text="",Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6),Visibility=Visibility.Collapsed};
  AutomationProperties.SetAutomationId(protoHintLabel,"MailProtocolHintText");

  protoCombo=new ComboBox{FontSize=12,Margin=new Thickness(0,2,0,4)};
  protoCombo.Items.Add("IMAP（推荐）");
  protoCombo.Items.Add("POP3");
  protoCombo.Items.Add("SMTP");
  AutomationProperties.SetAutomationId(protoCombo,"MailProtocolCombo");
  protoCombo.SelectedIndex=selectedProtocol switch{"POP3"=>1,"SMTP"=>2,_=>0};

  void ApplyProtocolUi(bool applyPreset){
   selectedProtocol=protoCombo.SelectedIndex switch{1=>"POP3",2=>"SMTP",_=>"IMAP"};
   if(applyPreset){
    var p=MailPresets.ForProviderProtocol(selectedProvider,selectedProtocol);
    if(p.Host!="")hostBox.Text=p.Host;
    portBox.Text=p.Port.ToString();
    sslCheck.IsChecked=p.UseSsl;
   }
   if(selectedProtocol=="SMTP"){
    protoHintLabel.Text="SMTP 仅用于发件，拉取收件箱请选择 IMAP 或 POP3";
    protoHintLabel.Visibility=Visibility.Visible;
   }else{
    protoHintLabel.Text="";
    protoHintLabel.Visibility=Visibility.Collapsed;
   }
  }
  protoCombo.SelectionChanged+=(_,_)=>ApplyProtocolUi(true);

  var provRow=new WrapPanel{Margin=new Thickness(0,0,0,8)};
  var provBtns=new Dictionary<string,Button>();
  void SelectProvider(string prov){
   selectedProvider=prov;
   ApplyProtocolUi(true);
   Title=$"邮箱账号配置 · {prov}";
   foreach(var (k,btn) in provBtns){
    btn.Foreground=B(k==selectedProvider?1:5);
    btn.Background=B(k==selectedProvider?5:6);
   }
  }
  foreach(var prov in MailPresets.Providers){
   var pName=prov;
   var b=new Button{
    Content=pName,
    FontSize=12,
    FontWeight=FontWeights.Medium,
    Foreground=B(pName==selectedProvider?1:5),
    Background=B(pName==selectedProvider?5:6),
    BorderThickness=new Thickness(0),
    Padding=new Thickness(10,4,10,4),
    Margin=new Thickness(0,0,6,4),
    Cursor=Cursors.Hand,
    FocusVisualStyle=null,
    Template=ThemeTokens.ButtonTemplate()
   };
   b.Click+=(_,_)=>SelectProvider(pName);
   provBtns[pName]=b;
   provRow.Children.Add(b);
  }
  stack.Children.Add(provRow);

  stack.Children.Add(new TextBlock{Text="协议（自动联动默认服务器与 SSL 端口）",Foreground=B(4),FontSize=11});
  stack.Children.Add(protoCombo);
  stack.Children.Add(protoHintLabel);
  ApplyProtocolUi(false);

  stack.Children.Add(new TextBlock{Text="邮箱地址",Foreground=B(4),FontSize=11});
  stack.Children.Add(addrBox);
  stack.Children.Add(new TextBlock{Text="主机 (Host)",Foreground=B(4),FontSize=11});
  stack.Children.Add(hostBox);
  var portRow=new StackPanel{Orientation=Orientation.Horizontal};
  portRow.Children.Add(new TextBlock{Text="端口 (Port) ",Foreground=B(4),FontSize=11,VerticalAlignment=VerticalAlignment.Center});
  portRow.Children.Add(portBox);
  portRow.Children.Add(sslCheck);
  stack.Children.Add(portRow);
  stack.Children.Add(new TextBlock{Text="授权码 / 应用密码（可选，DPAPI 加密占位）",Foreground=B(4),FontSize=11});
  stack.Children.Add(secretBox);
  stack.Children.Add(msgLabel);

  var btnDock=new DockPanel();
  var clearBtn=new Button{Content="清除凭据",FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(10,5,10,5),Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  clearBtn.Click+=(_,_)=>{
   if(mail.ClearCredentialPlaceholder(out var err)){
    msgLabel.Text=err==""?"已清除本机凭据占位":err;
    ResultMessage=msgLabel.Text;
   }
  };
  DockPanel.SetDock(clearBtn,Dock.Left);
  btnDock.Children.Add(clearBtn);

  var rightBtns=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var cancelBtn=new Button{Content="取消",FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,8,0),Cursor=Cursors.Hand,IsCancel=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  var saveBtn=new Button{Content="保存",FontSize=12,FontWeight=FontWeights.Medium,Foreground=B(1),Background=B(5),BorderThickness=new Thickness(0),Padding=new Thickness(14,5,14,5),Cursor=Cursors.Hand,IsDefault=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()};
  cancelBtn.Click+=(_,_)=>{Saved=false;DialogResult=false;Close();};
  saveBtn.Click+=(_,_)=>{
   int port=int.TryParse(portBox.Text.Trim(),out var p)?p:0;
   if(mail.ApplyConfig(selectedProvider,addrBox.Text,hostBox.Text,port,sslCheck.IsChecked==true,secretBox.Password,out var msg,selectedProtocol)){
    secretBox.Clear();
    Saved=true;
    ResultMessage=msg;
    DialogResult=true;
    Close();
   }else{
    msgLabel.Text=msg;
   }
  };
  rightBtns.Children.Add(cancelBtn);
  rightBtns.Children.Add(saveBtn);
  btnDock.Children.Add(rightBtns);
  stack.Children.Add(btnDock);
  Content=card;
 }
}
