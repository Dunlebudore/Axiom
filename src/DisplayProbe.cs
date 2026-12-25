using System.Runtime.InteropServices;

internal sealed record DisplayInfo(
 string Name,
 string Adapter,
 int PhysicalWidth,
 int PhysicalHeight,
 int RefreshHz,
 int LogicalWidth,
 int LogicalHeight,
 int ScalePercent,
 bool IsVirtual,
 string MonitorDevicePath = "",
 string EdidCode = "",
 int EdidYear = 0);

static class DisplayProbe {
 const uint QdcOnlyActivePaths = 2;
 const uint MonitorDefaultToNearest = 2;
 const int MdtEffectiveDpi = 0;
 const int DeviceInfoSourceName = 1;
 const int DeviceInfoTargetName = 2;
 const int DeviceInfoAdapterName = 4;

 static readonly string[] VirtualTokens = [
  "OrayIddDriver",
  "Oray",
  "Indirect Display",
  "Virtual",
  "Parsec",
  "spacedesk",
  "Microsoft Basic Display"
 ];

 internal static bool IsVirtualDisplay(string? name, string? adapter, string? adapterDevicePath = null, string? monitorDevicePath = null) {
  static bool Matches(string? value) {
   if (string.IsNullOrWhiteSpace(value)) return false;
   foreach (var token in VirtualTokens) {
    if (value.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
   }
   return false;
  }
  return Matches(name) || Matches(adapter) || Matches(adapterDevicePath) || Matches(monitorDevicePath);
 }

 internal static string DecodeEdidManufacturer(ushort rawId) {
  ushort be = (ushort)((rawId >> 8) | (rawId << 8));
  int c1 = ((be >> 10) & 0x1F) + 64;
  int c2 = ((be >> 5) & 0x1F) + 64;
  int c3 = (be & 0x1F) + 64;
  if (c1 is < 'A' or > 'Z' || c2 is < 'A' or > 'Z' || c3 is < 'A' or > 'Z') return "";
  return new string([(char)c1, (char)c2, (char)c3]);
 }

 static bool IsGenericName(string? name) {
  if (string.IsNullOrWhiteSpace(name)) return true;
  var t = name.Trim();
  return t.Equals("本机显示", StringComparison.OrdinalIgnoreCase)
   || t.Equals("Generic PnP Monitor", StringComparison.OrdinalIgnoreCase)
   || t.Equals("通用即插即用监视器", StringComparison.OrdinalIgnoreCase);
 }

 internal static DisplayInfo? SelectPrimary(IEnumerable<DisplayInfo> displays) {
  return displays
   .Where(d => !d.IsVirtual && !IsVirtualDisplay(d.Name, d.Adapter, null, d.MonitorDevicePath) && d.PhysicalWidth > 0 && d.PhysicalHeight > 0)
   .OrderByDescending(d => !IsGenericName(d.Name))
   .ThenByDescending(d => (long)d.PhysicalWidth * d.PhysicalHeight)
   .ThenByDescending(d => d.RefreshHz)
   .FirstOrDefault();
 }

 internal static string FormatSummary(DisplayInfo? info) {
  if (info == null) return "--";
  var name = string.IsNullOrWhiteSpace(info.Name) ? "本机显示" : info.Name.Trim();
  return $"{name} · {info.PhysicalWidth}×{info.PhysicalHeight} @ {info.RefreshHz}Hz";
 }

 internal static string FormatTooltip(DisplayInfo? info) {
  if (info == null) return "显示器 · 暂无可用物理显示参数";
  var name = string.IsNullOrWhiteSpace(info.Name) ? "本机显示" : info.Name.Trim();
  var parts = new List<string> {
   $"{name} · {info.PhysicalWidth}×{info.PhysicalHeight} @ {info.RefreshHz}Hz"
  };
  if (info.LogicalWidth > 0) {
   parts.Add($"逻辑 {info.LogicalWidth}×{info.LogicalHeight} ({info.ScalePercent}% DPI)");
  }
  if (!string.IsNullOrWhiteSpace(info.Adapter)) {
   parts.Add(info.Adapter.Trim());
  }
  if (!string.IsNullOrWhiteSpace(info.EdidCode) || info.EdidYear > 0) {
   var edid = new List<string>();
   if (!string.IsNullOrWhiteSpace(info.EdidCode)) edid.Add($"Code={info.EdidCode}");
   if (info.EdidYear > 0) edid.Add($"Year={info.EdidYear}");
   parts.Add("EDID " + string.Join(" ", edid));
  }
  return string.Join(" · ", parts);
 }

 internal static DisplayInfo? QueryPrimary(Func<IEnumerable<DisplayInfo>>? source = null) {
  try {
   return SelectPrimary((source ?? EnumerateNative)());
  } catch {
   return null;
  }
 }

 static IEnumerable<DisplayInfo> EnumerateNative() {
  if (GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out var pathCount, out var modeCount) != 0 || pathCount == 0) {
   return [];
  }
  var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
  var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
  if (QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) {
   return [];
  }

  var result = new List<DisplayInfo>();
  for (int i = 0; i < pathCount; i++) {
   var path = paths[i];

   var sourceName = new DISPLAYCONFIG_SOURCE_DEVICE_NAME {
    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER {
     type = DeviceInfoSourceName,
     size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
     adapterId = path.sourceInfo.adapterId,
     id = path.sourceInfo.id
    }
   };
   bool hasSourceName = DisplayConfigGetDeviceInfo(ref sourceName) == 0;

   var targetName = new DISPLAYCONFIG_TARGET_DEVICE_NAME {
    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER {
     type = DeviceInfoTargetName,
     size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
     adapterId = path.targetInfo.adapterId,
     id = path.targetInfo.id
    }
   };
   bool hasTargetName = DisplayConfigGetDeviceInfo(ref targetName) == 0;

   var adapterName = new DISPLAYCONFIG_ADAPTER_NAME {
    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER {
     type = DeviceInfoAdapterName,
     size = (uint)Marshal.SizeOf<DISPLAYCONFIG_ADAPTER_NAME>(),
     adapterId = path.targetInfo.adapterId,
     id = 0
    }
   };
   bool hasAdapterName = DisplayConfigGetDeviceInfo(ref adapterName) == 0;

   string gdiName = hasSourceName ? (sourceName.viewGdiDeviceName ?? "").Trim() : "";
   string adapterString = "";
   if (!string.IsNullOrEmpty(gdiName)) {
    for (uint devIdx = 0; ; devIdx++) {
     var dd = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
     if (!EnumDisplayDevicesW(null, devIdx, ref dd, 0)) break;
     if (string.Equals(dd.DeviceName?.Trim(), gdiName, StringComparison.OrdinalIgnoreCase)) {
      adapterString = (dd.DeviceString ?? "").Trim();
      break;
     }
    }
   }

   bool hasTargetMode = path.targetInfo.modeInfoIdx < modeCount && modes[path.targetInfo.modeInfoIdx].infoType == 2;
   bool hasSourceMode = path.sourceInfo.modeInfoIdx < modeCount && modes[path.sourceInfo.modeInfoIdx].infoType == 1;

   int physW = 0, physH = 0;
   if (hasTargetMode) {
    var sig = modes[path.targetInfo.modeInfoIdx].targetMode.targetVideoSignalInfo;
    physW = (int)sig.activeSize.cx;
    physH = (int)sig.activeSize.cy;
   }
   if ((physW <= 0 || physH <= 0) && hasSourceMode) {
    var src = modes[path.sourceInfo.modeInfoIdx].sourceMode;
    physW = (int)src.width;
    physH = (int)src.height;
   }

   int refreshHz = path.targetInfo.refreshRate.Denominator > 0
    ? (int)Math.Floor((double)path.targetInfo.refreshRate.Numerator / path.targetInfo.refreshRate.Denominator)
    : 0;
   if (refreshHz <= 0 && hasTargetMode) {
    var vSync = modes[path.targetInfo.modeInfoIdx].targetMode.targetVideoSignalInfo.vSyncFreq;
    if (vSync.Denominator > 0) {
     refreshHz = (int)Math.Floor((double)vSync.Numerator / vSync.Denominator);
    }
   }

   uint dpiX = 96, dpiY = 96;
   var pt = hasSourceMode ? modes[path.sourceInfo.modeInfoIdx].sourceMode.position : default;
   var hmon = MonitorFromPoint(pt, MonitorDefaultToNearest);
   if (hmon != IntPtr.Zero && GetDpiForMonitor(hmon, MdtEffectiveDpi, out var dx, out var dy) == 0 && dx > 0 && dy > 0) {
    dpiX = dx;
    dpiY = dy;
   }
   int scalePercent = (int)Math.Round(dpiX * 100.0 / 96.0);
   int logicalW = physW > 0 ? (int)Math.Round(physW * 96.0 / dpiX) : 0;
   int logicalH = physH > 0 ? (int)Math.Round(physH * 96.0 / dpiY) : 0;

   string mfg = hasTargetName ? DecodeEdidManufacturer(targetName.edidManufactureId) : "";
   string friendly = hasTargetName ? (targetName.monitorFriendlyDeviceName ?? "").Trim() : "";
   string displayName;
   if (!string.IsNullOrEmpty(mfg) && !string.IsNullOrEmpty(friendly)) {
    displayName = friendly.StartsWith(mfg, StringComparison.OrdinalIgnoreCase) ? friendly : $"{mfg} {friendly}";
   } else if (!string.IsNullOrEmpty(friendly)) {
    displayName = friendly;
   } else if (!string.IsNullOrEmpty(mfg)) {
    displayName = mfg;
   } else {
    displayName = "";
   }

   string monPath = hasTargetName ? (targetName.monitorDevicePath ?? "").Trim() : "";
   string adpPath = hasAdapterName ? (adapterName.adapterDevicePath ?? "").Trim() : "";
   string edidCode = hasTargetName && targetName.edidProductCodeId > 0 ? targetName.edidProductCodeId.ToString("X4") : "";
   bool isVirtual = IsVirtualDisplay(displayName, adapterString, adpPath, monPath);

   result.Add(new DisplayInfo(
    displayName,
    adapterString,
    physW,
    physH,
    refreshHz,
    logicalW,
    logicalH,
    scalePercent,
    isVirtual,
    monPath,
    edidCode,
    0));
  }
  return result;
 }

 [DllImport("user32.dll")]
 static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

 [DllImport("user32.dll")]
 static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray, ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);

 [DllImport("user32.dll")]
 static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME requestPacket);

 [DllImport("user32.dll")]
 static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

 [DllImport("user32.dll")]
 static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_ADAPTER_NAME requestPacket);

 [DllImport("user32.dll", CharSet = CharSet.Unicode)]
 static extern bool EnumDisplayDevicesW(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICEW lpDisplayDevice, uint dwFlags);

 [DllImport("user32.dll")]
 static extern IntPtr MonitorFromPoint(POINTL pt, uint dwFlags);

 [DllImport("shcore.dll")]
 static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

 [StructLayout(LayoutKind.Sequential)]
 struct LUID {
  public uint LowPart;
  public int HighPart;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_RATIONAL {
  public uint Numerator;
  public uint Denominator;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_2DREGION {
  public uint cx;
  public uint cy;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct POINTL {
  public int x;
  public int y;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_PATH_SOURCE_INFO {
  public LUID adapterId;
  public uint id;
  public uint modeInfoIdx;
  public uint statusFlags;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_PATH_TARGET_INFO {
  public LUID adapterId;
  public uint id;
  public uint modeInfoIdx;
  public uint outputTechnology;
  public uint rotation;
  public uint scaling;
  public DISPLAYCONFIG_RATIONAL refreshRate;
  public uint scanLineOrdering;
  public int targetAvailable;
  public uint statusFlags;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_PATH_INFO {
  public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
  public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
  public uint flags;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_VIDEO_SIGNAL_INFO {
  public ulong pixelRate;
  public DISPLAYCONFIG_RATIONAL hSyncFreq;
  public DISPLAYCONFIG_RATIONAL vSyncFreq;
  public DISPLAYCONFIG_2DREGION activeSize;
  public DISPLAYCONFIG_2DREGION totalSize;
  public uint videoStandard;
  public uint scanLineOrdering;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_TARGET_MODE {
  public DISPLAYCONFIG_VIDEO_SIGNAL_INFO targetVideoSignalInfo;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_SOURCE_MODE {
  public uint width;
  public uint height;
  public uint pixelFormat;
  public POINTL position;
 }

 [StructLayout(LayoutKind.Explicit, Size = 64)]
 struct DISPLAYCONFIG_MODE_INFO {
  [FieldOffset(0)] public uint infoType;
  [FieldOffset(4)] public uint id;
  [FieldOffset(8)] public LUID adapterId;
  [FieldOffset(16)] public DISPLAYCONFIG_TARGET_MODE targetMode;
  [FieldOffset(16)] public DISPLAYCONFIG_SOURCE_MODE sourceMode;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct DISPLAYCONFIG_DEVICE_INFO_HEADER {
  public int type;
  public uint size;
  public LUID adapterId;
  public uint id;
 }

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DISPLAYCONFIG_SOURCE_DEVICE_NAME {
  public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
  public string viewGdiDeviceName;
 }

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DISPLAYCONFIG_TARGET_DEVICE_NAME {
  public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
  public uint flags;
  public uint outputTechnology;
  public ushort edidManufactureId;
  public ushort edidProductCodeId;
  public uint connectorInstance;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
  public string monitorFriendlyDeviceName;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
  public string monitorDevicePath;
 }

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DISPLAYCONFIG_ADAPTER_NAME {
  public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
  public string adapterDevicePath;
 }

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DISPLAY_DEVICEW {
  public int cb;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
  public string DeviceName;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
  public string DeviceString;
  public uint StateFlags;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
  public string DeviceID;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
  public string DeviceKey;
 }
}
