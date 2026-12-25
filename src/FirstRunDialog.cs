using System.Globalization;
using System.Windows.Automation;
using System.Windows.Input;

internal sealed class FirstRunSetupDialog:Window {
 readonly Hub h;
 readonly WeatherService weather;
 readonly TextBlock cityLabel;
 readonly CheckBox netCheck,hwCheck,aiCheck;
 string selectedCity;
 double selectedLat,selectedLon;

 internal bool Completed{get;private set;}
 internal bool SavedOnline{get;private set;}

 internal static void ApplySelection(
  Hub h,
  string city,
  double lat,
  double lon,
  bool allowNetwork,
  bool allowHardware,
  bool allowAiQuota){
  if(!string.IsNullOrWhiteSpace(city))h.UpdatePreference("weatherCity",city.Trim(),out _);
  h.UpdatePreference("weatherLat",lat.ToString("0.####",CultureInfo.InvariantCulture),out _);
  h.UpdatePreference("weatherLon",lon.ToString("0.####",CultureInfo.InvariantCulture),out _);
  var netState=allowNetwork?"allow":"deny";
  h.UpdatePreference("networkConsent",netState,out _);
  h.UpdatePreference("weatherConsent",netState,out _);
  h.UpdatePreference("hotSearchConsent",netState,out _);
  h.UpdatePreference("hardwareConsent",allowHardware?"allow":"deny",out _);
  h.UpdatePreference("aiQuotaConsent",allowAiQuota?"allow":"deny",out _);
  h.UpdatePreference("weatherRegionPrompted","true",out _);
  h.UpdatePreference("firstRunCompleted","true",out _);
 }

 internal FirstRunSetupDialog(Hub h,WeatherService? weatherService=null){
  this.h=h;
  if(!h.Test&&h.Get("firstRunCompleted","false")!="true"){
   var sysLang=I18n.DetectSystemLanguage();
   h.UpdatePreference("language",I18n.ToCode(sysLang),out _);
  }
  weather=weatherService??new WeatherService(h);
  var detected=WeatherService.DetectSystemDefaultCity();
  selectedCity=detected.Name;
  selectedLat=detected.Lat;
  selectedLon=detected.Lon;

  Title=I18n.T(h,"fr.title");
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
   Padding=new Thickness(20),
   Margin=new Thickness(12)
  };
  var stack=new StackPanel();
  card.Child=stack;
  stack.Children.Add(new TextBlock{
   Text=I18n.T(h,"fr.welcome"),
   Foreground=B(3),
   FontSize=18,
   FontWeight=FontWeights.Bold,
   Margin=new Thickness(0,0,0,4)
  });
  stack.Children.Add(new TextBlock{
   Text=I18n.T(h,"fr.subtitle"),
   Foreground=B(4),
   FontSize=12,
   TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,0,0,10)
  });
  var frLangRow=new WrapPanel{Margin=new Thickness(0,0,0,10)};
  AutomationProperties.SetAutomationId(frLangRow,"FirstRunLangBar");
  var curFrLang=I18n.ActiveLanguage(h);
  foreach(var lOpt in I18n.AllLanguages){
   var targetLang=lOpt;
   var lb=new Button{
    Content=I18n.DisplayName(targetLang),FontSize=11,
    Foreground=B(curFrLang==targetLang?1:5),Background=B(curFrLang==targetLang?5:6),
    BorderThickness=new Thickness(0),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,6,2),
    Cursor=Cursors.Hand,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()
   };
   lb.Click+=(_,_)=>{
    h.UpdatePreference("language",I18n.ToCode(targetLang),out _);
    Title=I18n.T(h,"fr.title");
   };
   frLangRow.Children.Add(lb);
  }
  stack.Children.Add(frLangRow);

  // 1) 天气地区
  var cityBox=new Border{
   Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),
   CornerRadius=new CornerRadius(12),Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,0,0,10)
  };
  var cityDock=new DockPanel();
  var switchCityBtn=new Button{
   Content=I18n.T(h,"fr.switchCity"),FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),
   Padding=new Thickness(10,5,10,5),Cursor=Cursors.Hand,FocusVisualStyle=null,
   Template=ThemeTokens.ButtonTemplate()
  };
  DockPanel.SetDock(switchCityBtn,Dock.Right);
  cityDock.Children.Add(switchCityBtn);
  var cityInfo=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  cityInfo.Children.Add(new TextBlock{Text=I18n.T(h,"fr.cityLabel"),Foreground=B(4),FontSize=11});
  cityLabel=new TextBlock{Text=$"{selectedCity} · {detected.Country}",Foreground=B(3),FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,0)};
  cityInfo.Children.Add(cityLabel);
  cityDock.Children.Add(cityInfo);
  cityBox.Child=cityDock;
  stack.Children.Add(cityBox);

  switchCityBtn.Click+=(_,_)=>{
   var picker=new CityPickerDialog(h,weather){Owner=this};
   if(picker.ShowDialog()==true&&picker.Saved){
    selectedCity=picker.SelectedCity;
    selectedLat=picker.SelectedLat;
    selectedLon=picker.SelectedLon;
    cityLabel.Text=selectedCity;
   }
  };

  Border MakeConsentItem(string title,string desc,string autoId,out CheckBox cb){
   var b=new Border{
    Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(12),Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,0,0,8)
   };
   cb=new CheckBox{
    Content=title,
    IsChecked=false,
    Foreground=B(3),
    FontSize=13,
    FontWeight=FontWeights.SemiBold,
    VerticalContentAlignment=VerticalAlignment.Center
   };
   AutomationProperties.SetAutomationId(cb,autoId);
   var inner=new StackPanel();
   inner.Children.Add(cb);
   inner.Children.Add(new TextBlock{Text=desc,Foreground=B(4),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(22,3,0,0)});
   b.Child=inner;
   return b;
  }

  // 2) 联网授权（默认不勾选）
  stack.Children.Add(MakeConsentItem(
   I18n.T(h,"fr.netTitle"),
   "控制天气拉取、启动自动刷新热搜三类资讯，以及设置内检查 GitHub 新版本。",
   "FirstRunNetworkCheck",out netCheck));

  // 3) 硬件读取授权（默认不勾选）
  stack.Children.Add(MakeConsentItem(
   I18n.T(h,"fr.hwTitle"),
   "控制 CPU / GPU / 内存 / 主板 BIOS / 网速只读采样（1500ms 周期，无提权写入）。",
   "FirstRunHardwareCheck",out hwCheck));

  // 4) 本地 AI 额度授权（默认不勾选）
  stack.Children.Add(MakeConsentItem(
   I18n.T(h,"fr.aiTitle"),
   "控制顶栏「AI 额度」只读探测（静默调用 agy usage --json 与非凭据状态，绝不读密钥）。",
   "FirstRunAiQuotaCheck",out aiCheck));

  var btnRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
  var offlineBtn=new Button{
   Content=I18n.T(h,"fr.offline"),FontSize=12,Foreground=B(5),Background=B(6),BorderThickness=new Thickness(0),
   Padding=new Thickness(14,7,14,7),Margin=new Thickness(0,0,8,0),Cursor=Cursors.Hand,
   IsCancel=true,FocusVisualStyle=null,Template=ThemeTokens.ButtonTemplate()
  };
  var saveBtn=new Button{
   Content=I18n.T(h,"fr.save"),FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=B(1),Background=B(5),BorderThickness=new Thickness(0),
   Padding=new Thickness(16,7,16,7),Cursor=Cursors.Hand,IsDefault=true,FocusVisualStyle=null,
   Template=ThemeTokens.ButtonTemplate()
  };
  AutomationProperties.SetAutomationId(offlineBtn,"FirstRunOfflineButton");
  AutomationProperties.SetAutomationId(saveBtn,"FirstRunSaveButton");

  offlineBtn.Click+=(_,_)=>{
   ApplySelection(h,selectedCity,selectedLat,selectedLon,false,false,false);
   Completed=true;
   SavedOnline=false;
   DialogResult=true;
   Close();
  };
  saveBtn.Click+=(_,_)=>{
   bool allowNet=netCheck.IsChecked==true;
   bool allowHw=hwCheck.IsChecked==true;
   bool allowAi=aiCheck.IsChecked==true;
   ApplySelection(h,selectedCity,selectedLat,selectedLon,allowNet,allowHw,allowAi);
   Completed=true;
   SavedOnline=allowNet;
   DialogResult=true;
   Close();
  };

  btnRow.Children.Add(offlineBtn);
  btnRow.Children.Add(saveBtn);
  stack.Children.Add(btnRow);
  Content=card;
 }
}
