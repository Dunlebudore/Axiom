using System.Net.NetworkInformation;

internal sealed record NetworkRateSnapshot(
 double? DownBytesPerSec,
 double? UpBytesPerSec,
 string InterfaceName,
 string Reason);

internal sealed class NetworkSpeedMonitor {
 readonly Func<(long Rx,long Tx,string Name)?> reader;
 readonly Func<long> clockMs;
 readonly object gate=new();
 long? lastRx;
 long? lastTx;
 long lastTick;
 string lastName="";

 internal NetworkRateSnapshot Latest{get{lock(gate)return latest;}}
 NetworkRateSnapshot latest=new(null,null,"","INIT");

 internal NetworkSpeedMonitor(
  Func<(long Rx,long Tx,string Name)?>? reader=null,
  Func<long>? clockMs=null){
  this.reader=reader??ReadActiveInterfaceTotals;
  this.clockMs=clockMs??(()=>Environment.TickCount64);
 }

 static readonly Regex VirtualNicRegex=new(
  @"vEthernet|Hyper-V|WSL|\bTAP\b|\bTUN\b|Virtual|Pseudo|Bluetooth|Wintun|Tailscale|ZeroTier|Npcap",
  RegexOptions.IgnoreCase|RegexOptions.Compiled);

 static (long Rx,long Tx,string Name)? ReadActiveInterfaceTotals(){
  try{
   var all=NetworkInterface.GetAllNetworkInterfaces()
    .Where(n=>n.OperationalStatus==OperationalStatus.Up
     &&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback
     &&n.NetworkInterfaceType!=NetworkInterfaceType.Tunnel)
    .ToArray();
   if(all.Length==0)return null;
   var physical=all
    .Where(n=>!VirtualNicRegex.IsMatch(n.Name)&&!VirtualNicRegex.IsMatch(n.Description))
    .ToArray();
   var chosen=physical.Length>0?physical:all;
   long rx=0,tx=0;
   string primary="";
   foreach(var nic in chosen){
    try{
     var stats=nic.GetIPv4Statistics();
     long r=Math.Max(0,stats.BytesReceived);
     long t=Math.Max(0,stats.BytesSent);
     if(primary==""&&(r>0||t>0))primary=nic.Name;
     rx+=r;
     tx+=t;
    }catch{}
   }
   if(primary=="")primary=chosen[0].Name;
   return (rx,tx,primary);
  }catch{
   return null;
  }
 }

 internal NetworkRateSnapshot Sample(){
  var reading=reader();
  var now=clockMs();
  lock(gate){
   if(reading is not {} cur){
    lastRx=null;
    lastTx=null;
    lastTick=now;
    lastName="";
    latest=new(null,null,"","NO_ACTIVE_NIC");
    return latest;
   }
   if(lastRx==null||lastTx==null||!string.Equals(lastName,cur.Name,StringComparison.Ordinal)||now<=lastTick){
    lastRx=cur.Rx;
    lastTx=cur.Tx;
    lastTick=now;
    lastName=cur.Name;
    latest=new(null,null,cur.Name,"INIT");
    return latest;
   }
   double dtSec=(now-lastTick)/1000d;
   long dRx=cur.Rx-lastRx.Value;
   long dTx=cur.Tx-lastTx.Value;
   lastRx=cur.Rx;
   lastTx=cur.Tx;
   lastTick=now;
   lastName=cur.Name;
   double down=dRx>=0?dRx/dtSec:0;
   double up=dTx>=0?dTx/dtSec:0;
   latest=new(down,up,cur.Name,"OK");
   return latest;
  }
 }

 internal static string FormatSpeed(double? bytesPerSec){
  if(!bytesPerSec.HasValue||!double.IsFinite(bytesPerSec.Value)||bytesPerSec.Value<0)return "--";
  double v=bytesPerSec.Value;
  if(v<1024)return $"{v:0} B/s";
  if(v<1024*1024)return $"{v/1024d:0.#} KB/s";
  if(v<1024d*1024*1024)return $"{v/(1024d*1024):0.##} MB/s";
  return $"{v/(1024d*1024*1024):0.##} GB/s";
 }

 internal static string FormatCompact(NetworkRateSnapshot snap)=>
  $"↓ {FormatSpeed(snap.DownBytesPerSec)} · ↑ {FormatSpeed(snap.UpBytesPerSec)}";
}
