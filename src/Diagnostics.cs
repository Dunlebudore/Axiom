using System.Text;

internal sealed record DiagEntry(
 string Name,
 bool Enabled,
 string Status,
 string PathState,
 long DurationMs,
 string Counters,
 string Reason,
 string Delta="");

static class Diagnostics {
 sealed class DiagHistory{
  public Dictionary<string,DiagEntry>? Previous;
  public Dictionary<string,DiagEntry>? Baseline;
 }
 static readonly object CacheGate=new();
 static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Connect,DiagHistory> PrevCache=new();

 internal static string Sanitize(string text){
  if(string.IsNullOrEmpty(text))return "";
  var s=Regex.Replace(text,@"[A-Za-z]:\\[^\s;,""'|]+","<local-path>");
  s=Regex.Replace(s,@"(?i)Users\\[^\\\s;,""'|]+",@"Users\<user>");
  s=Regex.Replace(s,@"(?i)(token|secret|password|bearer|apikey)\s*[:=]\s*[^\s;,""'|]+","$1=<redacted>");
  return s;
 }

 static string PathState(Hub h,string key,bool folder){
  var raw=h.Get(key);
  if(string.IsNullOrWhiteSpace(raw))return "未配置";
  try{
   _=h.PathOK(raw,folder);
   return "校验通过";
  }catch{
   return "校验拦截";
  }
 }

 static bool SameSnapshot(DiagEntry[] raw,Dictionary<string,DiagEntry> baseline){
  if(raw.Length!=baseline.Count)return false;
  foreach(var e in raw){
   if(!baseline.TryGetValue(e.Name,out var b))return false;
   if(e.Enabled!=b.Enabled||e.Status!=b.Status||e.DurationMs!=b.DurationMs)return false;
  }
  return true;
 }

 static DiagEntry[] SnapshotRaw(Hub h,Connect api){
  var hw=api.Hardware;
  var wall=api.WallpaperControl;
  var wx=api.WechatInbox;
  var upd=api.Updater;
  return [
   new("Hardware",hw.IsEnabled,hw.GetHealthStatus(),$"授权={h.HardwareConsent}"+(h.HardwareConsent=="allow"&&h.Get("hardwareConsentExpiresAt")!=""?$"(到期 {h.Get("hardwareConsentExpiresAt")})":""),hw.LastDurationMs,$"失败={hw.Failures}",hw.LastReason),
   new("Wallpaper",wall.IsEnabled,wall.GetHealthStatus(),PathState(h,"wallpaperExe",false),wall.LastDurationMs,$"失败={wall.Failures}",wall.LastReason),
   new("WechatInbox",wx.IsEnabled,wx.GetHealthStatus(),PathState(h,"wechatBotImportDir",true),wx.LastDurationMs,$"导入={wx.LastImportedCount}/去重={wx.LastDedupSkippedCount}/超限={wx.SkippedOversizeCount}",wx.LastReason),
   new("UpdateCheck",upd.IsEnabled,upd.GetHealthStatus(),string.IsNullOrWhiteSpace(h.Get("updateRepo"))?"未配置":"格式通过",upd.LastDurationMs,$"失败={upd.Failures}",upd.LastReason)
  ];
 }

 internal static DiagEntry[] CompareWithPrevious(DiagEntry[] current,IReadOnlyDictionary<string,DiagEntry>? previous){
  var result=new DiagEntry[current.Length];
  for(int i=0;i<current.Length;i++){
   var cur=current[i];
   string delta;
   if(previous==null||!previous.TryGetValue(cur.Name,out var prev)){
    delta="首次采样";
   }else{
    long diff=cur.DurationMs-prev.DurationMs;
    string msPart=diff>0?$"Δ+{diff}ms":diff<0?$"Δ{diff}ms":"Δ0ms";
    var changes=new List<string>();
    if(cur.Enabled!=prev.Enabled)changes.Add($"启用:{(prev.Enabled?"启用":"停用")}→{(cur.Enabled?"启用":"停用")}");
    if(cur.Status!=prev.Status)changes.Add($"状态:{prev.Status}→{cur.Status}");
    if(diff==0&&changes.Count==0)delta="Δ0ms · 无变化";
    else delta=string.Join(" / ",new[]{msPart}.Concat(changes));
   }
   result[i]=cur with{Delta=delta};
  }
  return result;
 }

 internal static DiagEntry[] Collect(Hub h,Connect api){
  var raw=SnapshotRaw(h,api);
  lock(CacheGate){
   var hist=PrevCache.GetOrCreateValue(api);
   var enriched=CompareWithPrevious(raw,hist.Baseline);
   hist.Previous=hist.Baseline;
   hist.Baseline=enriched.ToDictionary(e=>e.Name);
   return enriched;
  }
 }

 internal static DiagEntry[] Inspect(Hub h,Connect api){
  var raw=SnapshotRaw(h,api);
  lock(CacheGate){
   var hist=PrevCache.GetOrCreateValue(api);
   if(hist.Baseline==null){
    var initial=CompareWithPrevious(raw,null);
    hist.Baseline=initial.ToDictionary(e=>e.Name);
    return initial;
   }
   return SameSnapshot(raw,hist.Baseline)
    ?CompareWithPrevious(raw,hist.Previous)
    :CompareWithPrevious(raw,hist.Baseline);
  }
 }

 internal static string FormatBoardBiosSummary(Frame? frame){
  if(frame==null)return "主板=-- (固件未暴露) | 厂商=-- (固件未暴露) | BIOS=-- (固件未暴露) | 日期=-- (固件未暴露) | 原因=NOT_SAMPLED";
  var board=Frame.FormatFirmwareValue(frame.Board);
  var bVendor=Frame.FormatFirmwareValue(frame.BoardVendor);
  var biosVer=Frame.FormatFirmwareValue(frame.BiosVersion);
  var biosDate=Frame.FormatFirmwareValue(frame.BiosDate);
  var br=string.IsNullOrWhiteSpace(frame.BoardReason)?Frame.ReasonFirmwareNotExposed:frame.BoardReason;
  var sr=string.IsNullOrWhiteSpace(frame.BiosReason)?Frame.ReasonFirmwareNotExposed:frame.BiosReason;
  return $"主板={board} | 厂商={bVendor} | BIOS={biosVer} | 日期={biosDate} | 原因=Board:{br}/BIOS:{sr}";
 }

 internal static string SummaryText(Hub h,Connect api,HidDiagSnapshot? hid=null,AudioDiagSnapshot? audio=null,PeripheralBatteryService.BatteryHubCheckResult? batteryHub=null){
  var sb=new StringBuilder();
  sb.AppendLine($"源节点 (Axiom) · Axiom v{Brand.Version} 诊断摘要（已脱敏） · 通道={Brand.Channel} · 主题={ThemeTokens.ParseThemeMode(h.Get("themeMode","MonoBlackWhite"))} · 硬件授权={h.HardwareConsent}");
  foreach(var e in Inspect(h,api)){
   sb.AppendLine($"- {e.Name}: {(e.Enabled?"启用":"停用")} | {e.Status} | {e.PathState} | {e.DurationMs}ms ({e.Delta}) | {e.Counters} | {e.Reason}");
  }
  var hidSnap=hid??new HidDiagSnapshot("未触发",0,0,0,false);
  var audioSnap=audio??new AudioDiagSnapshot("未启动",0,0,0,0);
  var bhSnap=batteryHub??PeripheralBatteryService.InspectReadOnly(h);
  sb.AppendLine($"- HidHotplug: 挂载={(hidSnap.Attached?"是":"否")} | 原因={hidSnap.LastReason} | 合并={hidSnap.DebouncedMergeCount} | 原始={hidSnap.RawEventCount} | 派发={hidSnap.DispatchedCount}");
  sb.AppendLine($"- AudioCOM: 状态={audioSnap.ComState} | 默认切换={audioSnap.DefaultSwitchCount} | 回调={audioSnap.CallbackCount} | 活动输出={audioSnap.ActiveRenderCount} | 活动输入={audioSnap.ActiveCaptureCount}");
  var updatedStr=bhSnap.UpdatedUtc?.ToOffset(TimeSpan.FromHours(8)).ToString("MM-dd HH:mm:ss")??"--";
  var ageStr=bhSnap.ReadingAgeSeconds.HasValue?$"{bhSnap.ReadingAgeSeconds.Value}s":"--";
  sb.AppendLine($"- BatteryHub: 状态码={bhSnap.StatusCode} | 进程={(bhSnap.ProcessRunning?"运行中":"未运行")} | 更新={updatedStr} | 读龄={ageStr} | {bhSnap.DisplayText}");
  sb.AppendLine($"- BoardBIOS: {FormatBoardBiosSummary(api.Hardware.CurrentFrame)}");
  var f=api.Hardware.CurrentFrame;
  var cMod=Frame.FormatFirmwareValue(f?.Cpu,false);
  var gMod=Frame.FormatFirmwareValue(f?.Gpu,false);
  sb.AppendLine($"- ComputeModels: CPU={cMod} ({f?.CpuReason??"NOT_SAMPLED"}) | GPU={gMod} ({f?.GpuReason??"NOT_SAMPLED"})");
  sb.AppendLine($"- Weather: 城市={h.Get("weatherCity","上海")} | 授权={h.Get("weatherConsent","unset")} | 状态={api.WeatherBar.GetHealthStatus()}");
  sb.AppendLine($"- Mail: 状态={api.Mail.GetHealthStatus()} | 原因={api.Mail.LastReason}");
  sb.AppendLine($"- HotSearch: 源数={api.HotSearch.LastConfiguredSourceCount} | 超时={api.HotSearch.TimeoutMs}ms | 热搜={api.HotSearch.GetCategoryStatus(HotSearchService.CatHot)} | 游戏={api.HotSearch.GetCategoryStatus(HotSearchService.CatGame)} | AI={api.HotSearch.GetCategoryStatus(HotSearchService.CatAi)}");
  var introV=IntroSplash.ValidateCustomAsset(h,h.Get("introCustomPath",""));
  sb.AppendLine($"- Intro: 启用={(h.Get("introAnimationEnabled","true")=="true"?"是":"否")} | 槽位={introV.Status} | 回退内置={(introV.UseBuiltInFallback?"是":"否")}");
  var netSnap=api.NetRate.Latest;
  sb.AppendLine($"- NetRate: {NetworkSpeedMonitor.FormatCompact(netSnap)} | 原因={netSnap.Reason} | 网卡={(string.IsNullOrEmpty(netSnap.InterfaceName)?"--":netSnap.InterfaceName)}");
  var aiSnap=api.AiQuota.Current;
  sb.AppendLine($"- AiQuota: 可用={(aiSnap.Available?"是":"否")} | 瓶颈={aiSnap.BottleneckLabel} | 状态={aiSnap.StateText}");
  return Sanitize(sb.ToString()).TrimEnd();
 }
}
