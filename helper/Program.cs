using System.Diagnostics;
using System.IO.Pipes;
using System.Management;
using System.Security.Principal;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;

static class Program {
 readonly record struct HardwareStatic(
  string? CpuModel,
  string? GpuModel,
  string? BoardVendor,
  string? BoardProduct,
  string? BiosVendor,
  string? BiosVersion,
  string? BiosDate,
  string? RamKind,
  string CpuReason,
  string GpuReason,
  string BoardReason,
  string BiosReason,
  string RamReason,
  string? MouseName);

 static HardwareStatic QueryHardwareStaticOnce(){
  string? cpuModel=null,gpuModel=null,boardVendor=null,boardProduct=null,biosVendor=null,biosVersion=null,biosDate=null,ramKind=null;
  string cpuReason=Frame.ReasonEmpty,gpuReason=Frame.ReasonEmpty,boardReason=Frame.ReasonEmpty,biosReason=Frame.ReasonEmpty,ramReason=Frame.ReasonEmpty;

  try{
   var options=new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),Rewindable=false,ReturnImmediately=true};
   using var searcher=new ManagementObjectSearcher(@"root\cimv2","SELECT Name FROM Win32_Processor",options);
   using var results=searcher.Get();
   bool any=false;
   foreach(ManagementBaseObject obj in results){
    using(obj){
     any=true;
     cpuModel??=Frame.CleanFirmwareField(obj["Name"]?.ToString());
    }
   }
   cpuReason=!any?Frame.ReasonEmpty:cpuModel!=null?Frame.ReasonOk:Frame.ReasonFirmwareNotExposed;
  }catch(UnauthorizedAccessException){
   cpuReason=Frame.ReasonAccessDenied;
  }catch(ManagementException ex){
   cpuReason=ex.ErrorCode==ManagementStatus.AccessDenied?Frame.ReasonAccessDenied:Frame.ReasonWmiUnavailable;
  }catch{
   cpuReason=Frame.ReasonWmiUnavailable;
  }

  try{
   var options=new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),Rewindable=false,ReturnImmediately=true};
   using var searcher=new ManagementObjectSearcher(@"root\cimv2","SELECT Name FROM Win32_VideoController",options);
   using var results=searcher.Get();
   var gpus=new List<string?>();
   bool any=false;
   foreach(ManagementBaseObject obj in results){
    using(obj){
     any=true;
     gpus.Add(obj["Name"]?.ToString());
    }
   }
   gpuModel=Frame.SelectPhysicalGpu(gpus);
   gpuReason=!any?Frame.ReasonEmpty:gpuModel!=null?Frame.ReasonOk:Frame.ReasonFirmwareNotExposed;
  }catch(UnauthorizedAccessException){
   gpuReason=Frame.ReasonAccessDenied;
  }catch(ManagementException ex){
   gpuReason=ex.ErrorCode==ManagementStatus.AccessDenied?Frame.ReasonAccessDenied:Frame.ReasonWmiUnavailable;
  }catch{
   gpuReason=Frame.ReasonWmiUnavailable;
  }

  try{
   var options=new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),Rewindable=false,ReturnImmediately=true};
   using var searcher=new ManagementObjectSearcher(@"root\cimv2","SELECT Manufacturer, Product FROM Win32_BaseBoard",options);
   using var results=searcher.Get();
   bool any=false;
   foreach(ManagementBaseObject obj in results){
    using(obj){
     any=true;
     boardVendor??=Frame.CleanFirmwareField(obj["Manufacturer"]?.ToString());
     boardProduct??=Frame.CleanFirmwareField(obj["Product"]?.ToString());
    }
   }
   if(!any)boardReason=Frame.ReasonEmpty;
   else if(boardVendor!=null&&boardProduct!=null)boardReason=Frame.ReasonOk;
   else if(boardVendor!=null||boardProduct!=null)boardReason=Frame.ReasonPartial;
   else boardReason=Frame.ReasonFirmwareNotExposed;
  }catch(UnauthorizedAccessException){
   boardReason=Frame.ReasonAccessDenied;
  }catch(ManagementException ex){
   boardReason=ex.ErrorCode==ManagementStatus.AccessDenied?Frame.ReasonAccessDenied:Frame.ReasonWmiUnavailable;
  }catch{
   boardReason=Frame.ReasonWmiUnavailable;
  }

  try{
   var options=new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),Rewindable=false,ReturnImmediately=true};
   using var searcher=new ManagementObjectSearcher(@"root\cimv2","SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS",options);
   using var results=searcher.Get();
   bool any=false;
   foreach(ManagementBaseObject obj in results){
    using(obj){
     any=true;
     biosVendor??=Frame.CleanFirmwareField(obj["Manufacturer"]?.ToString());
     biosVersion??=Frame.CleanFirmwareField(obj["SMBIOSBIOSVersion"]?.ToString());
     biosDate??=Frame.FormatDmtfDate(obj["ReleaseDate"]?.ToString());
    }
   }
   if(!any)biosReason=Frame.ReasonEmpty;
   else if(biosVendor!=null&&biosVersion!=null&&biosDate!=null)biosReason=Frame.ReasonOk;
   else if(biosVendor!=null||biosVersion!=null||biosDate!=null)biosReason=Frame.ReasonPartial;
   else biosReason=Frame.ReasonFirmwareNotExposed;
  }catch(UnauthorizedAccessException){
   biosReason=Frame.ReasonAccessDenied;
  }catch(ManagementException ex){
   biosReason=ex.ErrorCode==ManagementStatus.AccessDenied?Frame.ReasonAccessDenied:Frame.ReasonWmiUnavailable;
  }catch{
   biosReason=Frame.ReasonWmiUnavailable;
  }

  try{
   var options=new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),Rewindable=false,ReturnImmediately=true};
   using var searcher=new ManagementObjectSearcher(@"root\cimv2","SELECT SMBIOSMemoryType, ConfiguredClockSpeed FROM Win32_PhysicalMemory",options);
   using var results=searcher.Get();
   bool any=false;
   string? memType=null;
   uint speed=0;
   foreach(ManagementBaseObject obj in results){
    using(obj){
     any=true;
     if(memType==null&&obj["SMBIOSMemoryType"] is {} rawType&&int.TryParse(rawType.ToString(),out var tCode)){
      memType=Frame.MapSmbiosMemoryType(tCode);
     }
     if(speed==0&&obj["ConfiguredClockSpeed"] is {} rawSpd&&uint.TryParse(rawSpd.ToString(),out var mhz)&&mhz>0){
      speed=mhz;
     }
    }
   }
   if(memType!=null&&speed>0){ramKind=$"{memType} {speed}";ramReason=Frame.ReasonOk;}
   else if(memType!=null){ramKind=memType;ramReason=Frame.ReasonPartial;}
   else if(speed>0){ramKind=$"RAM {speed}";ramReason=Frame.ReasonPartial;}
   else ramReason=!any?Frame.ReasonEmpty:Frame.ReasonFirmwareNotExposed;
  }catch(UnauthorizedAccessException){
   ramReason=Frame.ReasonAccessDenied;
  }catch(ManagementException ex){
   ramReason=ex.ErrorCode==ManagementStatus.AccessDenied?Frame.ReasonAccessDenied:Frame.ReasonWmiUnavailable;
  }catch{
   ramReason=Frame.ReasonWmiUnavailable;
  }

  string? mouseName=null;
  try{
   var detected=NativeMouseNameProbe.QueryBestNativeMouseName(out _);
   if(!string.IsNullOrWhiteSpace(detected))mouseName=detected;
  }catch{}

  return new HardwareStatic(cpuModel,gpuModel,boardVendor,boardProduct,biosVendor,biosVersion,biosDate,ramKind,cpuReason,gpuReason,boardReason,biosReason,ramReason,mouseName);
 }

 static IEnumerable<IHardware> Walk(IHardware hw){
  try{hw.Update();}catch{}
  yield return hw;
  foreach(var sub in hw.SubHardware)foreach(var item in Walk(sub))yield return item;
 }

 static Frame Read(Computer pc,HardwareStatic wmi){
  var all=pc.Hardware.SelectMany(Walk).ToArray();
  var cpu=all.FirstOrDefault(h=>h.HardwareType==HardwareType.Cpu);
  var gpu=all.Where(h=>h.HardwareType.ToString().StartsWith("Gpu")&&!Frame.IsVirtualGpuName(h.Name))
   .OrderByDescending(h=>h.HardwareType==HardwareType.GpuNvidia)
   .ThenByDescending(h=>h.HardwareType==HardwareType.GpuAmd)
   .FirstOrDefault();
  var board=all.FirstOrDefault(h=>h.HardwareType==HardwareType.Motherboard);
  static ISensor[] Sensors(IHardware? hw)=>hw?.Sensors.Where(s=>s.Value.HasValue&&float.IsFinite(s.Value.Value)&&s.Value>=0).ToArray()??[];
  static float? Value(IHardware? hw,SensorType type,params string[] names){
   var values=Sensors(hw).Where(s=>s.SensorType==type&&(type!=SensorType.Temperature||s.Value is >0 and <126)&&(type!=SensorType.Power||s.Value>0)&&(type!=SensorType.Load||s.Value<=100)).ToArray();
   foreach(var name in names)if(values.FirstOrDefault(s=>s.Name.Contains(name,StringComparison.OrdinalIgnoreCase)) is {} s)return s.Value;
   return null;
  }
  var controllers=all.Where(h=>h.HardwareType is HardwareType.SuperIO or HardwareType.Motherboard).ToArray();
  var fans=controllers.SelectMany(Sensors).Where(s=>s.SensorType==SensorType.Fan&&s.Value is >0 and <30000).OrderByDescending(s=>s.Name.Contains("CPU")).ToArray();
  var cpuName=Frame.CleanFirmwareField(cpu?.Name)??wmi.CpuModel;
  var gpuName=Frame.CleanFirmwareField(gpu?.Name)??wmi.GpuModel;
  var boardName=Frame.CleanFirmwareField(board?.Name)??wmi.BoardProduct;
  return new(
   Environment.TickCount64,
   Frame.Admin,
   cpuName,
   Value(cpu,SensorType.Load,"CPU Total"),
   Value(cpu,SensorType.Temperature,"Tctl/Tdie","CPU Package","Tdie","CPU Core","CCD"),
   Value(cpu,SensorType.Power,"CPU Package","PPT"),
   gpuName,
   Value(gpu,SensorType.Load,"GPU Core","D3D 3D","GPU Total"),
   Value(gpu,SensorType.Temperature,"GPU Core","GPU Temperature"),
   Value(gpu,SensorType.SmallData,"Memory Used","Dedicated Memory Used"),
   boardName,
   controllers.Select(x=>Value(x,SensorType.Temperature,"Motherboard","System","Mainboard")).FirstOrDefault(x=>x.HasValue),
   fans.FirstOrDefault()?.Value,
   fans.Length,
   wmi.BoardVendor,
   wmi.BiosVendor,
   wmi.BiosVersion,
   wmi.BiosDate,
   wmi.BoardReason,
   wmi.BiosReason,
   cpuName!=null?Frame.ReasonOk:wmi.CpuReason,
   gpuName!=null?Frame.ReasonOk:wmi.GpuReason,
   wmi.RamKind,
   null,
   wmi.RamReason,
   wmi.MouseName);
 }

 static async Task<int> Main(string[] args){
  if(args.Length!=2||!Guid.TryParseExact(args[0],"N",out _)||!int.TryParse(args[1],out var pid)||pid<=0)return 2;
  try{
   using var parent=Process.GetProcessById(pid);
   if(parent.SessionId!=Process.GetCurrentProcess().SessionId)return 3;
   using var pipe=new NamedPipeClientStream(".","HubSensors-"+args[0],PipeDirection.Out,PipeOptions.Asynchronous,TokenImpersonationLevel.Anonymous);
   await pipe.ConnectAsync(5000);
   if(!Frame.GetNamedPipeServerProcessId(pipe.SafePipeHandle,out var server)||server!=pid)return 4;
   var wmi=QueryHardwareStaticOnce();
   var pc=new Computer{IsStorageEnabled=false,IsCpuEnabled=true,IsGpuEnabled=true,IsMotherboardEnabled=true};
   try{
    pc.Open();
    using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(Frame.SampleIntervalMs));
    var ended=parent.WaitForExitAsync();
    while(!parent.HasExited){
     var json=JsonSerializer.SerializeToUtf8Bytes(Read(pc,wmi));
     using var deadline=new CancellationTokenSource(3000);
     await pipe.WriteAsync(json,deadline.Token);
     await pipe.WriteAsync(new byte[]{10},deadline.Token);
     if(await Task.WhenAny(timer.WaitForNextTickAsync().AsTask(),ended)==ended)break;
    }
   }finally{pc.Close();}
   return 0;
  }catch{return 5;}
 }
}
