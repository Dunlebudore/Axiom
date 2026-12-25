using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

internal record Frame(
 long Tick,
 bool Elevated,
 string? Cpu=null,
 float? CpuLoad=null,
 float? CpuTemp=null,
 float? Watts=null,
 string? Gpu=null,
 float? GpuLoad=null,
 float? GpuTemp=null,
 float? Vram=null,
 string? Board=null,
 float? BoardTemp=null,
 float? Fan=null,
 int Fans=0,
 string? BoardVendor=null,
 string? BiosVendor=null,
 string? BiosVersion=null,
 string? BiosDate=null,
 string? BoardReason=null,
 string? BiosReason=null,
 string? CpuReason=null,
 string? GpuReason=null,
 string? RamKind=null,
 float? RamTemp=null,
 string? RamReason=null,
 string? MouseName=null) {
 internal const int Seconds=10;
 internal const int SampleIntervalMs=1500;
 internal const string ReasonOk="OK";
 internal const string ReasonPartial="PARTIAL";
 internal const string ReasonFirmwareNotExposed="FIRMWARE_NOT_EXPOSED";
 internal const string ReasonStdNoTemp="STD_NO_TEMP";
 internal const string ReasonEmpty="EMPTY";
 internal const string ReasonAccessDenied="ACCESS_DENIED";
 internal const string ReasonWmiUnavailable="WMI_UNAVAILABLE";

 public bool Fresh(long now)=>Tick<=now&&now-Tick<=30000&&Tick>=0;
 public static bool Admin=>new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

 internal static string? CleanFirmwareField(string? raw){
  if(string.IsNullOrWhiteSpace(raw))return null;
  var s=raw.Trim();
  if(s.Any(char.IsControl))return null;
  if(s.Equals("Default string",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("To be filled by O.E.M.",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("System Product Name",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("System manufacturer",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("None",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("N/A",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("Unknown",StringComparison.OrdinalIgnoreCase))return null;
  return s;
 }

 internal static string FormatFirmwareValue(string? raw,bool annotateNotExposed=true){
  var clean=CleanFirmwareField(raw);
  if(clean!=null)return clean;
  return annotateNotExposed?"-- (固件未暴露)":"--";
 }

 internal static bool IsVirtualGpuName(string? name){
  if(string.IsNullOrWhiteSpace(name))return true;
  return Regex.IsMatch(name,@"OrayIddDriver|Parsec|Virtual|Indirect\s*Display|Microsoft\s*Basic\s*Display|spacedesk|RDP|Citrix|IddSample|Meta\s*Virtual|Sunshine|TeamViewer|AnyDesk",RegexOptions.IgnoreCase);
 }

 internal static string? SelectPhysicalGpu(IEnumerable<string?> names){
  static int Rank(string s){
   if(Regex.IsMatch(s,@"NVIDIA|GeForce|RTX|GTX|Quadro",RegexOptions.IgnoreCase))return 300;
   if(Regex.IsMatch(s,@"Radeon\s*(RX|PRO)|AMD.*(RX|PRO)",RegexOptions.IgnoreCase))return 250;
   if(Regex.IsMatch(s,@"Intel.*Arc",RegexOptions.IgnoreCase))return 200;
   if(Regex.IsMatch(s,@"AMD|Radeon",RegexOptions.IgnoreCase))return 120;
   if(Regex.IsMatch(s,@"Intel",RegexOptions.IgnoreCase))return 100;
   return 50;
  }
  return names
   .Select(CleanFirmwareField)
   .Where(n=>n!=null&&!IsVirtualGpuName(n))
   .Select(n=>n!)
   .OrderByDescending(Rank)
   .ThenByDescending(n=>n.Length)
   .FirstOrDefault();
 }

 internal static string ShortenModel(string? raw,int maxLen=20){
  var s=CleanFirmwareField(raw);
  if(s==null)return "";
  s=Regex.Replace(s,@"^(NVIDIA\s+GeForce|NVIDIA|AMD\s+Radeon|AMD|Intel\(R\)|Intel)\s+","",RegexOptions.IgnoreCase);
  s=Regex.Replace(s,@"\s+\d+-Core\s+Processor$","",RegexOptions.IgnoreCase);
  s=Regex.Replace(s,@"\s+Processor$","",RegexOptions.IgnoreCase).Trim();
  return s.Length>maxLen?s[..maxLen].TrimEnd():s;
 }

 internal static string? FormatDmtfDate(string? dmtf){
  if(string.IsNullOrWhiteSpace(dmtf))return null;
  var s=dmtf.Trim();
  if(s.Length>=8&&DateTime.TryParseExact(s[..8],"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt)){
   return dt.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
  }
  return null;
 }

 internal static string? MapSmbiosMemoryType(int smbiosType)=>smbiosType switch{
  24=>"DDR3",
  26=>"DDR4",
  29=>"LPDDR3",
  30=>"LPDDR4",
  34=>"DDR5",
  35=>"LPDDR5",
  _=>null
 };

 [DllImport("kernel32.dll")] internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint id);
 [DllImport("kernel32.dll")] internal static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
}

internal static class NativeMouseNameProbe {
 static readonly Guid GuidDevinterfaceHid=new("4D1E55B2-F16F-11CF-88CB-001111000030");
 static readonly Guid PkeyBusReportedGuid=new("540b947e-8b40-45bc-a8a2-6a0b894cbda2");
 static readonly Guid PkeyDeviceGuid=new("a45c254e-df1c-4efd-8020-67d146a850e0");

 [StructLayout(LayoutKind.Sequential)]
 struct DevPropKey(Guid fmt,uint pid) { public Guid fmt=fmt; public uint pid=pid; }

 [StructLayout(LayoutKind.Sequential)]
 struct HidCaps {
  public ushort Usage;
  public ushort UsagePage;
  public ushort InputReportByteLength;
  public ushort OutputReportByteLength;
  public ushort FeatureReportByteLength;
  [MarshalAs(UnmanagedType.ByValArray,SizeConst=17)] public ushort[] Reserved;
  public ushort NumberLinkCollectionNodes;
  public ushort NumberInputButtonCaps;
  public ushort NumberInputValueCaps;
  public ushort NumberInputDataIndices;
  public ushort NumberOutputButtonCaps;
  public ushort NumberOutputValueCaps;
  public ushort NumberOutputDataIndices;
  public ushort NumberFeatureButtonCaps;
  public ushort NumberFeatureValueCaps;
  public ushort NumberFeatureDataIndices;
 }

 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_Interface_List_SizeW(out uint len,ref Guid interfaceClassGuid,string? deviceId,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_Interface_ListW(ref Guid interfaceClassGuid,string? deviceId,[Out] char[] buffer,uint bufferLen,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_ID_List_SizeW(out uint size,string filter,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_ID_ListW(string filter,[Out] char[] data,uint size,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_DevNode_PropertyW(uint node,ref DevPropKey key,out uint type,[Out] byte[] data,ref uint size,uint flags);
 [DllImport("cfgmgr32.dll")] static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);

 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern SafeFileHandle CreateFileW(string lpFileName,uint dwDesiredAccess,uint dwShareMode,IntPtr lpSecurityAttributes,uint dwCreationDisposition,uint dwFlagsAndAttributes,IntPtr hTemplateFile);

 [DllImport("hid.dll",SetLastError=true)] static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject,out IntPtr preparsedData);
 [DllImport("hid.dll",SetLastError=true)] static extern bool HidD_FreePreparsedData(IntPtr preparsedData);
 [DllImport("hid.dll",SetLastError=true)] static extern int HidP_GetCaps(IntPtr preparsedData,out HidCaps capabilities);
 [DllImport("hid.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool HidD_GetProductString(SafeFileHandle hidDeviceObject,[Out] byte[] buffer,uint bufferLength);

 internal static bool IsVirtualCompositeMouseId(string? deviceId){
  if(string.IsNullOrWhiteSpace(deviceId))return false;
  return deviceId.Contains("VID_0C45&PID_8009&MI_01&COL04",StringComparison.OrdinalIgnoreCase)
   ||deviceId.Contains("RZVIRTUAL\\",StringComparison.OrdinalIgnoreCase);
 }

 internal static bool IsGenericMouseName(string? name){
  if(string.IsNullOrWhiteSpace(name))return true;
  var s=name.Trim();
  return s.Equals("HID-compliant mouse",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("符合 HID 标准的鼠标",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("USB Input Device",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("USB 输入设备",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("USB Composite Device",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("USB Root Hub",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("Generic USB Hub",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("HID-compliant vendor-defined device",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("符合 HID 标准的供应商定义设备",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("HID-compliant system controller",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("HID-compliant consumer control device",StringComparison.OrdinalIgnoreCase)
   ||s.Equals("Mouse",StringComparison.OrdinalIgnoreCase);
 }

 static bool IsKeyboardOrHubNoise(string name)=>
  Regex.IsMatch(name,@"\b(keyboard|root\s*hub|generic\s*usb\s*hub|host\s*controller|receiver\s*hub|composite\s*device)\b|键盘|根集线器",RegexOptions.IgnoreCase);

 static string ReadPropString(uint node,Guid fmt,uint pid){
  var key=new DevPropKey(fmt,pid);
  var buf=new byte[1024];
  uint len=(uint)buf.Length;
  if(CM_Get_DevNode_PropertyW(node,ref key,out var propType,buf,ref len,0)!=0||len<2)return "";
  // DEVPROP_TYPE_STRING = 0x12 (18)
  if(propType!=18)return "";
  var s=System.Text.Encoding.Unicode.GetString(buf,0,(int)len).TrimEnd('\0').Trim();
  return s.Any(char.IsControl)?"":s;
 }

 internal static string[] QueryHidProductStrings(){
  var found=new List<string>();
  try{
   var guid=GuidDevinterfaceHid;
   // CM_GET_DEVICE_INTERFACE_LIST_PRESENT = 0
   if(CM_Get_Device_Interface_List_SizeW(out uint size,ref guid,null,0)!=0||size is 0 or >1048576)return [];
   var buf=new char[size];
   if(CM_Get_Device_Interface_ListW(ref guid,null,buf,size,0)!=0)return [];
   var paths=new string(buf).Split('\0',StringSplitOptions.RemoveEmptyEntries);
   foreach(var path in paths){
    if(IsVirtualCompositeMouseId(path))continue;
    using var handle=CreateFileW(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero);
    if(handle.IsInvalid)continue;
    IntPtr preparsed=IntPtr.Zero;
    bool isMouse=false;
    try{
     if(HidD_GetPreparsedData(handle,out preparsed)&&preparsed!=IntPtr.Zero){
      if(HidP_GetCaps(preparsed,out var caps)==0x00110000&&caps.UsagePage==0x0001&&caps.Usage==0x0002){
       isMouse=true;
      }
     }
    }finally{
     if(preparsed!=IntPtr.Zero)HidD_FreePreparsedData(preparsed);
    }
    if(!isMouse)continue;
    var strBuf=new byte[512];
    if(!HidD_GetProductString(handle,strBuf,(uint)strBuf.Length))continue;
    int nul=strBuf.Length;
    for(int i=0;i+1<strBuf.Length;i+=2){
     if(strBuf[i]==0&&strBuf[i+1]==0){nul=i;break;}
    }
    var name=System.Text.Encoding.Unicode.GetString(strBuf,0,nul).Trim();
    if(name.Length==0||name.Any(char.IsControl)||IsGenericMouseName(name)||IsKeyboardOrHubNoise(name))continue;
    if(!found.Contains(name,StringComparer.OrdinalIgnoreCase))found.Add(name);
   }
  }catch{}
  return found.ToArray();
 }

 internal static (string DeviceId,string Name)[] QueryBusReportedMouseCandidates(out bool sawAnyMouse){
  sawAnyMouse=false;
  var list=new List<(string DeviceId,string Name)>();
  try{
   const uint flags=1|0x100; // CM_GETIDLIST_FILTER_ENUMERATOR | PRESENT
   if(CM_Get_Device_ID_List_SizeW(out uint size,"HID",flags)!=0||size is 0 or >1048576)return [];
   var chars=new char[size];
   if(CM_Get_Device_ID_ListW("HID",chars,size,flags)!=0)return [];
   foreach(var id in new string(chars).Split('\0',StringSplitOptions.RemoveEmptyEntries)){
    if(!id.StartsWith("HID\\",StringComparison.OrdinalIgnoreCase)||IsVirtualCompositeMouseId(id))continue;
    if(CM_Locate_DevNodeW(out uint node,id,0)!=0)continue;
    var devClass=ReadPropString(node,PkeyDeviceGuid,9);
    var desc=ReadPropString(node,PkeyDeviceGuid,2);
    var friendly=ReadPropString(node,PkeyDeviceGuid,14);
    bool isMouseNode=devClass.Equals("Mouse",StringComparison.OrdinalIgnoreCase)
     ||Regex.IsMatch(desc,@"\bmouse\b|鼠标|DeathAdder|Viper|Basilisk|Superlight|Pro\s*X",RegexOptions.IgnoreCase)
     ||Regex.IsMatch(friendly,@"\bmouse\b|鼠标|DeathAdder|Viper|Basilisk|Superlight|Pro\s*X",RegexOptions.IgnoreCase);
    if(!isMouseNode)continue;
    if(Regex.IsMatch(desc+" "+friendly,@"keyboard|键盘",RegexOptions.IgnoreCase))continue;
    sawAnyMouse=true;
    uint cur=node;
    for(int depth=0;depth<5;depth++){
     var bus=ReadPropString(cur,PkeyBusReportedGuid,4);
     if(bus.Length>0&&!IsKeyboardOrHubNoise(bus))list.Add((id,bus));
     var fn=ReadPropString(cur,PkeyDeviceGuid,14);
     if(fn.Length>0&&!IsKeyboardOrHubNoise(fn))list.Add((id,fn));
     if(CM_Get_Parent(out uint parent,cur,0)!=0)break;
     cur=parent;
    }
   }
  }catch{}
  return list.ToArray();
 }

 internal static string QueryBestNativeMouseName(out bool sawAnyMouse){
  sawAnyMouse=false;
  try{
   var hidNames=QueryHidProductStrings();
   if(hidNames.Length>0){
    sawAnyMouse=true;
    var preferred=hidNames
     .OrderByDescending(n=>Regex.IsMatch(n,@"DeathAdder|Viper|Basilisk|Superlight|Pro\s*X|Razer|Logitech|G\s*Pro|鼠标|Mouse",RegexOptions.IgnoreCase))
     .ThenByDescending(n=>n.Length)
     .First();
    return preferred;
   }
  }catch{}
  var busCandidates=QueryBusReportedMouseCandidates(out var sawBus);
  sawAnyMouse=sawBus;
  var best=busCandidates
   .Select(c=>c.Name.Trim())
   .Where(n=>n.Length>0&&!IsGenericMouseName(n)&&!IsKeyboardOrHubNoise(n))
   .OrderByDescending(n=>Regex.IsMatch(n,@"DeathAdder|Viper|Basilisk|Superlight|Pro\s*X|Razer|Logitech|G\s*Pro|鼠标|Mouse",RegexOptions.IgnoreCase))
   .ThenByDescending(n=>n.Length)
   .FirstOrDefault();
  return best??"";
 }
}
