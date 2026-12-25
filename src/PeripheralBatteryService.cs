using System.Runtime.InteropServices;
using System.Text;
record Battery(string Name,int Percent,bool Connected=true,bool Charging=false){
 public string Brand{get;init;}=""; public bool IsCharging=>Charging; public bool IsStale{get;init;} public string Source{get;init;}="Windows HID"; public DateTimeOffset? SampleTime {get;init;}
 public Brush Ink(int threshold,Brush normal)=>Percent<=threshold?Brushes.Red:normal;
}
static partial class PeripheralBatteryService {
 internal const int PeripheralBatteryPollMs=45_000;
 internal const int LowBatteryThresholdPercent=20;
 internal static bool IsLowBatteryAlert(Battery b)=>
  b.Connected&&!b.IsStale&&!b.Charging&&b.Percent is >=0 and <LowBatteryThresholdPercent;

 // 三级优先级鼠标名称回退：1) BatteryHub 在线真实型号 2) 原生 HidD_GetProductString / DEVPKEY_Device_BusReportedDeviceDesc 3) HID-compliant mouse 保底
 internal static (string Name,int Tier) ResolveMouseNameThreeTier(
  Battery? batteryHubMouse,
  string? nativeBusOrHidName,
  string? fallbackDriverName=null,
  bool mouseDetected=false){
  if(batteryHubMouse is {Connected:true}
   &&!string.IsNullOrWhiteSpace(batteryHubMouse.Name)
   &&!NativeMouseNameProbe.IsGenericMouseName(batteryHubMouse.Name)){
   return (batteryHubMouse.Name.Trim(),1);
  }
  if(!string.IsNullOrWhiteSpace(nativeBusOrHidName)
   &&!NativeMouseNameProbe.IsGenericMouseName(nativeBusOrHidName)){
   return (nativeBusOrHidName.Trim(),2);
  }
  if(!string.IsNullOrWhiteSpace(fallbackDriverName))return (fallbackDriverName.Trim(),3);
  if(mouseDetected||batteryHubMouse!=null||!string.IsNullOrWhiteSpace(nativeBusOrHidName))return ("HID-compliant mouse",3);
  return ("",3);
 }

 [StructLayout(LayoutKind.Sequential)]struct Key(Guid guid,uint id){public Guid fmt=guid;public uint pid=id;}
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_Device_ID_List_SizeW(out uint size,string filter,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_Device_ID_ListW(string filter,[Out]char[] data,uint size,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_DevNode_PropertyW(uint node,ref Key key,out uint type,[Out]byte[] data,ref uint size,uint flags);
 [DllImport("kernel32.dll")]static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access,bool inherit,int id);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageNameW(Microsoft.Win32.SafeHandles.SafeProcessHandle process,int flags,StringBuilder path,ref int length);
 static byte[] Read(uint node,string guid,uint id,out uint type){
  var key=new Key(new Guid(guid),id);var buf=new byte[1024];uint len=1024;
  return CM_Get_DevNode_PropertyW(node,ref key,out type,buf,ref len,0)==0?buf[..(int)len]:[];
 }
 [DllImport("cfgmgr32.dll")]static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);
 public static string PropertyStatus {get;private set;}="not matched";
 public static string MouseHidStatus {get;private set;}="not detected";
 internal static bool IsVirtualCompositeMouseId(string? deviceId){
  if(string.IsNullOrWhiteSpace(deviceId))return false;
  return deviceId.Contains("VID_0C45&PID_8009&MI_01&COL04",StringComparison.OrdinalIgnoreCase)
   ||deviceId.Contains("RZVIRTUAL\\",StringComparison.OrdinalIgnoreCase);
 }
 internal static bool IsPhysicalMouseDevice(string? deviceId,string? name){
  if(IsVirtualCompositeMouseId(deviceId))return false;
  if(!string.IsNullOrWhiteSpace(deviceId)&&deviceId.Contains("VID_1532&PID_00BF",StringComparison.OrdinalIgnoreCase))return true;
  if(!string.IsNullOrWhiteSpace(name)
   &&Regex.IsMatch(name,@"\bmouse\b|鼠标|DeathAdder|Viper|Basilisk|Superlight|Pro\s*X",RegexOptions.IgnoreCase)
   &&!Regex.IsMatch(name,@"keyboard|键盘",RegexOptions.IgnoreCase))return true;
  return false;
 }
 static bool IsGenericMouseName(string name)=>
  name.Equals("HID-compliant mouse",StringComparison.OrdinalIgnoreCase)
  ||name.Equals("符合 HID 标准的鼠标",StringComparison.OrdinalIgnoreCase)
  ||name.Equals("USB Input Device",StringComparison.OrdinalIgnoreCase)
  ||name.Equals("USB 输入设备",StringComparison.OrdinalIgnoreCase);
 internal static string SelectMouseModel(IEnumerable<(string DeviceId,string Name)> candidates){
  var best=candidates
   .Where(c=>!IsVirtualCompositeMouseId(c.DeviceId)&&IsPhysicalMouseDevice(c.DeviceId,c.Name))
   .Select(c=>(DeviceId:c.DeviceId??"",Name:(c.Name??"").Trim()))
   .Where(c=>!string.IsNullOrWhiteSpace(c.Name)&&!c.Name.Any(char.IsControl))
   .OrderByDescending(c=>!IsGenericMouseName(c.Name))
   .ThenByDescending(c=>c.DeviceId.Contains("VID_1532&PID_00BF",StringComparison.OrdinalIgnoreCase)||c.Name.Contains("DeathAdder",StringComparison.OrdinalIgnoreCase))
   .ThenByDescending(c=>c.Name.Length)
   .FirstOrDefault();
  return best.Name??"";
 }
 internal static string DetectMouseModel(Func<IEnumerable<(string DeviceId,string Name)>>? source=null){
  try{return SelectMouseModel((source??EnumerateHidMouseCandidates)());}
  catch{return "";}
 }
 static IEnumerable<(string DeviceId,string Name)> EnumerateHidMouseCandidates(){
  foreach(var hidName in NativeMouseNameProbe.QueryHidProductStrings()){
   yield return ("HID\\PRODUCT",hidName);
  }
  foreach(var item in NativeMouseNameProbe.QueryBusReportedMouseCandidates(out _)){
   yield return item;
  }
  const uint flags=1|0x100;
  if(CM_Get_Device_ID_List_SizeW(out var size,"HID",flags)!=0||size is 0 or >1048576)yield break;
  var chars=new char[size];
  if(CM_Get_Device_ID_ListW("HID",chars,size,flags)!=0)yield break;
  foreach(var id in new string(chars).Split('\0',StringSplitOptions.RemoveEmptyEntries)){
   if(!id.StartsWith("HID\\",StringComparison.OrdinalIgnoreCase)||IsVirtualCompositeMouseId(id))continue;
   if(CM_Locate_DevNodeW(out var node,id,0)!=0)continue;
   uint cur=node;
   for(int i=0;i<4;i++){
    foreach(var key in new[]{("540b947e-8b40-45bc-a8a2-6a0b894cbda2",4u),("a45c254e-df1c-4efd-8020-67d146a850e0",14u),("a45c254e-df1c-4efd-8020-67d146a850e0",2u)}){
     var name=Encoding.Unicode.GetString(Read(cur,key.Item1,key.Item2,out _)).TrimEnd('\0').Trim();
     if(name.Length>0)yield return (id,name);
    }
    if(CM_Get_Parent(out var parent,cur,0)!=0)break;
    cur=parent;
   }
  }
 }
 static string Model(uint node){
  string generic="";
  for(int i=0;i<4;i++){
   foreach(var key in new[]{("540b947e-8b40-45bc-a8a2-6a0b894cbda2",4u),("a45c254e-df1c-4efd-8020-67d146a850e0",14u),("a45c254e-df1c-4efd-8020-67d146a850e0",2u)}){
    var name=Encoding.Unicode.GetString(Read(node,key.Item1,key.Item2,out _)).TrimEnd('\0').Trim();
    if(name.Length==0||name.Any(char.IsControl)||!IsPhysicalMouseDevice("",name))continue;
    if(!IsGenericMouseName(name))return name;
    if(generic=="")generic=name;
   }
   if(CM_Get_Parent(out var parent,node,0)!=0)break;
   node=parent;
  }
  return generic;
 }
 static IEnumerable<Battery> Windows(){
  MouseHidStatus="not detected";PropertyStatus="not matched";
  const uint flags=1|0x100; // CM_GETIDLIST_FILTER_ENUMERATOR | PRESENT
  foreach(var bus in new[]{"BTHENUM","BTHLEDEVICE","BTHLE","HID"}){
   if(CM_Get_Device_ID_List_SizeW(out var size,bus,flags)!=0||size is 0 or >1048576)continue;
   var chars=new char[size];if(CM_Get_Device_ID_ListW(bus,chars,size,flags)!=0)continue;
   foreach(var id in new string(chars).Split('\0',StringSplitOptions.RemoveEmptyEntries)){
    if(bus=="HID"&&IsVirtualCompositeMouseId(id))continue;
    if(!id.StartsWith(bus+"\\",StringComparison.OrdinalIgnoreCase)||CM_Locate_DevNodeW(out var node,id,0)!=0)continue;
    string exact="";
    if(bus=="HID"){
     exact=Model(node);
     if(exact!="")MouseHidStatus="wireless mouse identified";
    }
    var value=Read(node,"104ea319-6ee2-4701-bd47-8ddbf425bbe5",2,out var type);
    int pct=type switch{3 when value.Length==1=>value[0],7 when value.Length==4=>BitConverter.ToInt32(value),_=>-1};
    if(exact!=""&&PropertyStatus=="not matched")PropertyStatus="battery unavailable";
    if(pct is <0 or >100)continue;
    if(exact!=""&&PropertyStatus!="available")PropertyStatus="connection unconfirmed";
    var connected=Read(node,"78c34fc8-104a-4aca-9ea4-524d52996e57",55,out var kind);
    if(kind!=17||connected.Length!=1||connected[0]==0)continue;
    if(exact!="")PropertyStatus="available";
    const string device="a45c254e-df1c-4efd-8020-67d146a850e0";
    var name=Read(node,device,14,out _);if(name.Length<4)name=Read(node,device,2,out _);
    yield return new(exact.Length>0?exact:Encoding.Unicode.GetString(name).TrimEnd('\0'),pct);
   }
  }
 }
 internal static string MonitorPath(Hub h,string path){

  if(string.IsNullOrEmpty(path))throw new IOException();
  var exe=Path.GetFileName(path);
  if(char.ToUpperInvariant(path[0])!='D'||!(exe.Equals("BatteryHub.exe",StringComparison.OrdinalIgnoreCase)||exe.Equals("WirelessDeviceBatteryMonitor.exe",StringComparison.OrdinalIgnoreCase)))throw new IOException();
  return h.PathOK(path);
 }
 public static bool Running(Hub h){
  try{
   var exact=MonitorPath(h,h.Get("batteryMonitorExe"));
   foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exact))){
    using(p){using var handle=OpenProcess(0x1000,false,p.Id);if(handle.IsInvalid)continue;var buffer=new StringBuilder(1024);int n=1024;
     if(QueryFullProcessImageNameW(handle,0,buffer,ref n)&&buffer.ToString().Equals(exact,StringComparison.OrdinalIgnoreCase))return true;}
   }
  }catch{}
  return false;
 }
 public static Battery[] Poll(Func<IEnumerable<Battery>>? source=null){
  try{return (source??Windows)().Where(x=>x.Connected&&x.Percent is >=0 and <=100&&!string.IsNullOrWhiteSpace(x.Name)&&!x.Name.Any(char.IsControl))
   .OrderBy(x=>x.Percent).DistinctBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Take(8).ToArray();}
  catch{return [];}
 }
}
partial class Window09{
 WrapPanel badges=new();Battery[] accessories=[];long nextBattery;
 void ClearBatteryCache(){
  accessories=[];metrics=("","");nextBattery=0;power.ToolTip=null;ShowBattery();
 }
 async Task RefreshBattery(){
  if(h.Test)return;
  if(!h.On("hardware")||!h.HasValidHardwareConsent()){ClearBatteryCache();return;}
  if(Environment.TickCount64<nextBattery)return;
  nextBattery=Environment.TickCount64+PeripheralBatteryService.PeripheralBatteryPollMs;
  var sample=await Task.Run(()=>(PeripheralBatteryService.ReadForHub(h),PeripheralBatteryService.Running(h),LocalMetrics.Read(h.Get("blockedDrives"))));
  if(closedWindow||!h.On("hardware")||!h.HasValidHardwareConsent()){ClearBatteryCache();return;}
  accessories=sample.Item1;metrics=sample.Item3;
  power.ToolTip=sample.Item2?"独立监测工具运行中":null;ShowBattery();
 }
}





