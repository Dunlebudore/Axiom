using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;

interface IBatteryProvider { Battery[] Read(Hub h); }
sealed class BatteryHubProvider:IBatteryProvider {
 public Battery[] Read(Hub h)=>PeripheralBatteryService.Snapshot(h);
}
sealed class WindowsProvider:IBatteryProvider {
 public Battery[] Read(Hub h)=>PeripheralBatteryService.Poll();
}

static partial class PeripheralBatteryService {
 internal static Battery[] ReadForHub(Hub h)=>Collect(h,new BatteryHubProvider(),new WindowsProvider());
 internal static Battery[] Collect(Hub h,params IBatteryProvider[] providers){
  var rows=new Dictionary<string,Battery>(StringComparer.OrdinalIgnoreCase);
  foreach(var p in providers)try{
   foreach(var b in p.Read(h))if(b.Connected&&(!b.IsStale||b.SampleTime.HasValue)&&b.Percent is >=0 and <=100)
    {var key=Regex.IsMatch(b.Name,@"\bmouse\b|鼠标",RegexOptions.IgnoreCase)?"MOUSE":b.Name;if(!rows.TryGetValue(key,out var old)||old.IsStale&&!b.IsStale)rows[key]=b;}
  }catch{}
  return rows.Values.ToArray();
 }
 sealed class Fixture:IBatteryProvider {
  public Battery[] Read(Hub h)=>[new("Keyboard",12,true,true){Brand="Demo",Source="test"},new("Pad",90){IsStale=true}];
 }
 internal static void HardwareChecks(Hub h,Action<bool,string> check){
  using var pipe=PipeLink.Listen(Guid.NewGuid().ToString("N"));
  check(PipeLink.IsPrivate(pipe),"inbound pipe protected current SID only");
  var frame=new Frame(100,false);
  check(frame.Fresh(30100)&&!frame.Fresh(30101)&&!frame.Fresh(99),"heartbeat expiry");
  check(LocalMetrics.Roots("F;G").Select(x=>x[0]).SequenceEqual("CD")&&LocalMetrics.Roots("D;F;G").Single()[0]=='C'&&!LocalMetrics.Roots("C;D").Any(),"disk allowlist minus blocks");
  check(Collect(h,new Fixture(),new Fixture()) is [{Name:"Keyboard",Brand:"Demo",IsCharging:true,Percent:12,Source:"test",IsStale:false}],"provider stale filter and dedup");
  check(Frame.SampleIntervalMs==1500&&Sampler.PeriodMs(h)==1500&&!Frame.Admin,"1.5s normal hub");
 }
}

partial class Window09 {
 StackPanel core=new();
 (string ram,string disks) metrics=("","");
 string lastCore="";
 TextBlock? cpuChipVal,gpuChipVal,ramChipVal,netChipVal;
 TextBlock? detailBoardText,detailCoolingText,detailDisksText;
 NetworkRateSnapshot latestNetRate=new(null,null,"","INIT");
 internal string NetRateTextForCheck=>netChipVal?.Text??"";
 internal string CpuChipTextForCheck=>cpuChipVal?.Text??"";
 internal string GpuChipTextForCheck=>gpuChipVal?.Text??"";
 internal string RamChipTextForCheck=>ramChipVal?.Text??"";
 internal void ApplyFrameForCheck(Frame? f,string ramMetrics){
  metrics=(ramMetrics,metrics.disks);
  UpdateCoreFromFrame(f);
 }
 internal void ApplyNetRateForCheck(NetworkRateSnapshot snap){
  latestNetRate=snap;
  UpdateNetRateLocal();
 }
 void UpdateNetRateLocal(){
  if(netChipVal==null)return;
  var consent=h.HardwareConsent;
  if(consent=="deny"||(consent=="unset"&&!h.Test)){
   netChipVal.Text="↓ -- · ↑ --";
   netChipVal.ToolTip=consent=="deny"?"网络速率 · 已暂不读取":"网络速率 · 待授权读取";
   return;
  }
  netChipVal.Text=NetworkSpeedMonitor.FormatCompact(latestNetRate);
  var nic=string.IsNullOrWhiteSpace(latestNetRate.InterfaceName)?"--":latestNetRate.InterfaceName;
  netChipVal.ToolTip=$"独立只读网络速率（不归属 CPU）· 网卡 {nic} · 原因 {latestNetRate.Reason}";
 }

 static TextBlock TabularText(TextBlock tb){
  Typography.SetNumeralAlignment(tb,FontNumeralAlignment.Tabular);
  tb.FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
  tb.TextWrapping=TextWrapping.NoWrap;
  tb.TextTrimming=TextTrimming.CharacterEllipsis;
  if(tb.MinHeight<18)tb.MinHeight=18;
  return tb;
 }

 Border Chip(Panel p,string label,out TextBlock valTb){
  var sp=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var lbl=new TextBlock{Text=label,FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
  valTb=TabularText(new TextBlock{Text="--",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=B(3),VerticalAlignment=VerticalAlignment.Center});
  valTb.MinHeight=18;
  sp.Children.Add(lbl);
  sp.Children.Add(valTb);
  var border=new Border{
   Child=sp,
   Background=B(1),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   CornerRadius=new CornerRadius(10),
   Padding=new Thickness(9,4,9,4),
   Margin=new Thickness(0,2,6,2),
   VerticalAlignment=VerticalAlignment.Center
  };
  p.Children.Add(border);
  return border;
 }

 void BuildHardwareSummaryBar(StackPanel top){
  core=new StackPanel{Margin=new Thickness(0,4,0,2)};
  AutomationProperties.SetAutomationId(core,"HardwareSummaryBar");
  var shell=new Border{
   CornerRadius=new CornerRadius(ThemeTokens.HardwareRadius),
   Background=B(2),
   BorderBrush=B(8),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(12,8,12,8),
   Margin=new Thickness(0,0,0,4)
  };
  var shellStack=new StackPanel();
  shell.Child=shellStack;

  // 默认收起：单行紧凑 Tabular 摘要条
  var header=new DockPanel{LastChildFill=true};
  hardwareExpandBtn=new Button{
   Content=hardwareExpanded?I18n.T(h,"hw.collapse"):I18n.T(h,"hw.expand"),
   FontSize=12,
   FontWeight=FontWeights.Medium,
   Foreground=B(5),
   Background=B(6),
   BorderThickness=new Thickness(0),
   Padding=new Thickness(10,4,10,4),
   Margin=new Thickness(6,0,0,0),
   Cursor=Cursors.Hand,
   FocusVisualStyle=null,
   VerticalAlignment=VerticalAlignment.Center,
   Template=ThemeTokens.ButtonTemplate()
  };
  hardwareExpandBtn.Click+=(_,_)=>{
   hardwareExpanded=!hardwareExpanded;
   ApplyHardwareExpandLocal();
  };
  AutomationProperties.SetAutomationId(hardwareExpandBtn,"HardwareExpandButton");
  DockPanel.SetDock(hardwareExpandBtn,Dock.Right);
  header.Children.Add(hardwareExpandBtn);

  var summaryRow=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  Chip(summaryRow,I18n.T(h,"hw.cpu"),out cpuChipVal);
  Chip(summaryRow,I18n.T(h,"hw.gpu"),out gpuChipVal);
  Chip(summaryRow,I18n.T(h,"hw.ram"),out ramChipVal);

  // 显示器紧凑项
  var dispSp=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  dispSp.Children.Add(new TextBlock{Text=I18n.T(h,"hw.display"),FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)});
  displayMeta=TabularText(new TextBlock{Text=ShortDisplayLabel(displayInfo),FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=B(3),VerticalAlignment=VerticalAlignment.Center});
  displayMeta.MinHeight=18;
  dispSp.Children.Add(displayMeta);
  summaryRow.Children.Add(new Border{Child=dispSp,Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,2,6,2)});

  // 无线鼠标紧凑项（含内联电量胶囊）
  var mouseSp=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  mouseSp.Children.Add(new TextBlock{Text=I18n.T(h,"hw.mouse"),FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=B(4),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)});
  mouseModelText=TabularText(new TextBlock{Text=ShortMouseLabel(mouseModel),FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=B(3),VerticalAlignment=VerticalAlignment.Center});
  mouseModelText.MinHeight=18;
  mouseSlot=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  if(mouseSlot.Parent is Panel prevMouseParent)prevMouseParent.Children.Remove(mouseSlot);
  mouseSp.Children.Add(mouseModelText);
  mouseSp.Children.Add(mouseSlot);
  summaryRow.Children.Add(new Border{Child=mouseSp,Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(9,3,9,3),Margin=new Thickness(0,2,6,2)});

  header.Children.Add(summaryRow);
  shellStack.Children.Add(header);

  // 展开区：原地展示主板/BIOS 只读摘要 + 默认音频端点（置顶带"默认"徽标）
  hardwareDetailPanel=new StackPanel{
   Margin=new Thickness(0,10,0,2),
   Visibility=hardwareExpanded?Visibility.Visible:Visibility.Collapsed
  };
  AutomationProperties.SetAutomationId(hardwareDetailPanel,"HardwareDetailPanel");
  hardwareDetailPanel.Children.Add(new Border{Height=1,Background=B(8),Margin=new Thickness(0,0,0,8)});

  // 主板 / BIOS 只读摘要行
  var infoGrid=new UniformGrid{Columns=3,Margin=new Thickness(0,0,0,8)};
  var boardBox=new StackPanel{Margin=new Thickness(0,0,10,0)};
  T(boardBox,I18n.T(h,"hw.boardBios"),11,4,true).Margin=new Thickness(0,0,0,2);
  detailBoardText=TabularText(new TextBlock{Text="-- (固件未暴露)",FontSize=12,Foreground=B(3)});
  boardBox.Children.Add(detailBoardText);
  infoGrid.Children.Add(boardBox);

  var coolBox=new StackPanel{Margin=new Thickness(0,0,10,0)};
  T(coolBox,I18n.T(h,"hw.coolingPower"),11,4,true).Margin=new Thickness(0,0,0,2);
  var coolRow=new StackPanel{Orientation=Orientation.Horizontal};
  detailCoolingText=TabularText(new TextBlock{Text="--",FontSize=12,Foreground=B(3),Margin=new Thickness(0,0,8,0)});
  hardwarePowerLabel=TabularText(new TextBlock{Text=power.Text,FontSize=11,Foreground=B(4)});
  if(systemSlot.Parent is Panel prevSysParent)prevSysParent.Children.Remove(systemSlot);
  systemSlot.Margin=new Thickness(4,0,0,0);
  coolRow.Children.Add(detailCoolingText);
  coolRow.Children.Add(hardwarePowerLabel);
  coolRow.Children.Add(systemSlot);
  coolBox.Children.Add(coolRow);
  infoGrid.Children.Add(coolBox);

  var diskBox=new StackPanel();
  T(diskBox,I18n.T(h,"hw.disks"),11,4,true).Margin=new Thickness(0,0,0,2);
  detailDisksText=TabularText(new TextBlock{Text="--",FontSize=12,Foreground=B(3)});
  diskBox.Children.Add(detailDisksText);
  infoGrid.Children.Add(diskBox);

  hardwareDetailPanel.Children.Add(infoGrid);

  boardBiosSummaryLabel=TabularText(new TextBlock{Text=Diagnostics.FormatBoardBiosSummary(sampler.Current),FontSize=11,Foreground=B(4),Margin=new Thickness(0,0,0,8)});
  AutomationProperties.SetAutomationId(boardBiosSummaryLabel,"HardwareBoardBiosText");
  hardwareDetailPanel.Children.Add(boardBiosSummaryLabel);

  // 音频端点（置顶带"默认"徽标，保持现有只读可用展示不变）
  audioStripHost=new StackPanel();
  var audioGrid=new UniformGrid{Columns=2};
  Border MakeAudioRow(string roleLabel,out TextBlock metaOut,out Border badgeOut){
   var badgeColors=ThemeTokens.ResolveAccentBadge(h);
   var badgeText=new TextBlock{Text=I18n.T(h,"hw.audioDefault"),FontSize=10,FontWeight=FontWeights.SemiBold,Foreground=badgeColors.Fg,VerticalAlignment=VerticalAlignment.Center};
   badgeOut=new Border{Child=badgeText,Background=badgeColors.Bg,CornerRadius=new CornerRadius(5),Padding=new Thickness(5,1,5,1),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};
   metaOut=TabularText(new TextBlock{Text="--",Foreground=B(3),FontSize=12,FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center});
   metaOut.MinHeight=18;
   var row=new DockPanel{Margin=new Thickness(0,1,0,0)};
   DockPanel.SetDock(badgeOut,Dock.Left);
   row.Children.Add(badgeOut);
   row.Children.Add(metaOut);
   var inner=new StackPanel();
   inner.Children.Add(new TextBlock{Text=roleLabel,FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=B(4),Margin=new Thickness(0,0,0,2)});
   inner.Children.Add(row);
   return new Border{Child=inner,Background=B(1),BorderBrush=B(8),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,6,0)};
  }
  speakerCard=MakeAudioRow(I18n.T(h,"hw.audioOut"),out speakerMeta,out speakerDefaultBadge);
  micCard=MakeAudioRow(I18n.T(h,"hw.audioIn"),out micMeta,out micDefaultBadge);
  AutomationProperties.SetAutomationId(speakerCard,"AudioDefaultSpeaker");
  AutomationProperties.SetAutomationId(micCard,"AudioDefaultMic");
  audioGrid.Children.Add(speakerCard);
  audioGrid.Children.Add(micCard);
  audioStripHost.Children.Add(audioGrid);

  audioExtendedPanel=new StackPanel{Margin=new Thickness(2,5,0,0)};
  audioStripHost.Children.Add(audioExtendedPanel);
  hardwareDetailPanel.Children.Add(audioStripHost);

  // 其他外设电量胶囊（若有键盘/手柄等）
  batteryExtraHost=new StackPanel{Margin=new Thickness(0,6,0,0)};
  if(badges.Parent is Panel prevBadgesParent)prevBadgesParent.Children.Remove(badges);
  batteryExtraHost.Children.Add(badges);
  hardwareDetailPanel.Children.Add(batteryExtraHost);

  shellStack.Children.Add(hardwareDetailPanel);
  core.Children.Add(shell);
  top.Children.Add(core);

  UpdateDisplayCard();
  UpdateMouseCard();
  ShowBattery();
  UpdateAudioCards();
  UpdateNetRateLocal();
  lastCore="";
  UpdateCore();
 }

 void UpdateCore(){
  var consent=h.HardwareConsent;
  if(consent=="deny"){
   hardware.Text="硬件  ·  已暂不读取";
   var denyKey="deny|"+h.Get("eyeCareMode","false")+"|"+h.Get("themeMode","MonoBlackWhite");
   if(lastCore==denyKey&&cpuChipVal!=null)return;
   lastCore=denyKey;
   if(cpuChipVal!=null)cpuChipVal.Text="--  ·  已暂不读取";
   if(gpuChipVal!=null)gpuChipVal.Text="--  ·  已暂不读取";
   if(ramChipVal!=null)ramChipVal.Text="--  ·  已暂不读取";
   if(detailBoardText!=null)detailBoardText.Text="-- (已暂不读取)";
   if(detailCoolingText!=null)detailCoolingText.Text="--";
   if(detailDisksText!=null)detailDisksText.Text="--";
   if(boardBiosSummaryLabel!=null)boardBiosSummaryLabel.Text="主板/BIOS · 已暂不读取";
   UpdateNetRateLocal();
   return;
  }
  if(consent=="unset"&&!h.Test){
   var expiredNote=h.IsHardwareConsentExpired()?" · 已过期回退":"";
   hardware.Text="硬件  ·  待授权读取"+expiredNote;
   var unsetKey="unset|"+expiredNote+"|"+h.Get("eyeCareMode","false")+"|"+h.Get("themeMode","MonoBlackWhite");
   if(lastCore==unsetKey&&cpuChipVal!=null)return;
   lastCore=unsetKey;
   if(cpuChipVal!=null)cpuChipVal.Text="--  ·  待授权";
   if(gpuChipVal!=null)gpuChipVal.Text="--  ·  待授权";
   if(ramChipVal!=null)ramChipVal.Text="--  ·  待授权";
   if(detailBoardText!=null)detailBoardText.Text="-- (待授权)";
   if(detailCoolingText!=null)detailCoolingText.Text="--";
   if(detailDisksText!=null)detailDisksText.Text="--";
   if(boardBiosSummaryLabel!=null)boardBiosSummaryLabel.Text="主板/BIOS · 待授权读取"+expiredNote;
   UpdateNetRateLocal();
   return;
  }
  var f=sampler.Current;
  hardware.Text="硬件 · 1.5 s / "+(f==null?(api.Hardware.Degraded?"离线降级":(readings.Contains("stale")?"采样过期":"暂无读数")):f.Elevated?"增强采样":"标准采样")+(consent=="session"?" · 仅本次":"");
  var key=$"{f?.Tick}|{metrics}|{api.Hardware.Degraded}";
  if(lastCore==key&&cpuChipVal!=null)return;
  lastCore=key;
  UpdateCoreFromFrame(f);
  UpdateNetRateLocal();
 }

 void UpdateCoreFromFrame(Frame? f){
  static string ValOrDash(float? v,string unit)=>v.HasValue?v.Value.ToString("0.#")+unit:"--";
  static string AppendTemp(string baseText,float? temp)=>temp.HasValue?$"{baseText} · {temp.Value:0.#}°C":baseText;
  if(cpuChipVal!=null){
   var model=Frame.ShortenModel(f?.Cpu,18);
   cpuChipVal.Text=AppendTemp($"{(model==""?"--":model)} · {ValOrDash(f?.CpuLoad,"%")}",f?.CpuTemp);
   var cFull=Frame.FormatFirmwareValue(f?.Cpu,false);
   var cTempReason=f?.CpuTemp.HasValue==true?"OK":Frame.ReasonStdNoTemp;
   cpuChipVal.ToolTip=$"CPU：{cFull} · 占用 {ValOrDash(f?.CpuLoad,"%")} · 温度 {ValOrDash(f?.CpuTemp,"°C")} · 功耗 {ValOrDash(f?.Watts,"W")} · 原因 {f?.CpuReason??"NOT_SAMPLED"} / 温度 {cTempReason}";
  }
  if(gpuChipVal!=null){
   var model=Frame.ShortenModel(f?.Gpu,18);
   gpuChipVal.Text=AppendTemp($"{(model==""?"--":model)} · {ValOrDash(f?.GpuLoad,"%")}",f?.GpuTemp);
   var gFull=Frame.FormatFirmwareValue(f?.Gpu,false);
   var gTempReason=f?.GpuTemp.HasValue==true?"OK":Frame.ReasonStdNoTemp;
   gpuChipVal.ToolTip=$"GPU：{gFull} · 占用 {ValOrDash(f?.GpuLoad,"%")} · 温度 {ValOrDash(f?.GpuTemp,"°C")} · 显存 {ValOrDash(f?.Vram/1024,"GB")} · 原因 {f?.GpuReason??"NOT_SAMPLED"} / 温度 {gTempReason}";
  }
  if(ramChipVal!=null){
   var ramKind=Frame.CleanFirmwareField(f?.RamKind)??"内存";
   var pctMatch=Regex.Match(metrics.ram??"",@"(\d+(?:\.\d+)?)\s*%");
   var ramLoad=pctMatch.Success?pctMatch.Groups[1].Value+"%":"--";
   ramChipVal.Text=AppendTemp($"{ramKind} · {ramLoad}",f?.RamTemp);
   var ramUsage=string.IsNullOrWhiteSpace(metrics.ram)?"--":metrics.ram;
   var rReason=f?.RamReason??Frame.ReasonFirmwareNotExposed;
   var rTempReason=f?.RamTemp.HasValue==true?"OK":Frame.ReasonStdNoTemp;
   ramChipVal.ToolTip=$"内存：{ramUsage} · 种类 {ramKind}（{rReason}）· 缺项原因：{rTempReason}";
  }
  if(detailBoardText!=null){
   var bName=Frame.FormatFirmwareValue(f?.Board,false);
   var biosVer=Frame.FormatFirmwareValue(f?.BiosVersion,false);
   detailBoardText.Text=bName=="--"&&biosVer=="--"?"-- (固件未暴露)":$"{bName} · BIOS {biosVer}";
  }
  if(detailCoolingText!=null){
   static string JoinOrDash(params string[] fields){
    var s=string.Join(" · ",fields.Where(x=>!string.IsNullOrWhiteSpace(x)&&!string.Equals(x,"unavailable",StringComparison.OrdinalIgnoreCase)));
    return s==""?"--":s;
   }
   detailCoolingText.Text=JoinOrDash(f?.BoardTemp is {} bt?bt.ToString("0.#")+"°C":"",f?.Fan is {} fn?fn.ToString("0.#")+" RPM":"",f?.Fans>0?f.Fans+" 路":"");
  }
  if(detailDisksText!=null){
   detailDisksText.Text=string.IsNullOrWhiteSpace(metrics.disks)?"--":metrics.disks;
  }
  if(boardBiosSummaryLabel!=null){
   boardBiosSummaryLabel.Text=Diagnostics.FormatBoardBiosSummary(f);
  }
 }
}
