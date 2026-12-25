using System.Runtime.InteropServices;

internal enum AudioFlow { Render = 0, Capture = 1 }

internal sealed record AudioEndpointInfo(string Id, string FriendlyName, AudioFlow Flow, bool IsDefault, bool IsActive = true);

internal sealed record AudioDiagSnapshot(
 string ComState,
 long DefaultSwitchCount,
 long CallbackCount,
 int ActiveRenderCount,
 int ActiveCaptureCount);

internal sealed record AudioSnapshot(
 string DefaultRenderName,
 string DefaultCaptureName,
 AudioEndpointInfo[] RenderEndpoints,
 AudioEndpointInfo[] CaptureEndpoints) {
 internal static readonly AudioSnapshot Empty = new("--", "--", [], []);
}

internal sealed class AudioEndpointWatcher : IDisposable {
 const int ClsctxInprocServer = 1;
 const int ERender = 0;
 const int ECapture = 1;
 const int EConsole = 0;
 const uint DeviceStateActive = 1;
 const uint StgmRead = 0;
 const ushort VtLpwstr = 31;

 static readonly PROPERTYKEY PkeyDeviceFriendlyName = new() {
  fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
  pid = 14
 };

 readonly IMMDeviceEnumerator enumerator;
 readonly NotificationClient client;
 readonly HidHotplugDebouncer debouncer;
 bool disposed;
 string comState = "未启动";
 long defaultSwitchCount;
 long callbackCount;
 int activeRenderCount;
 int activeCaptureCount;

 AudioEndpointWatcher(IMMDeviceEnumerator enumerator, NotificationClient client, HidHotplugDebouncer debouncer) {
  this.enumerator = enumerator;
  this.client = client;
  this.debouncer = debouncer;
  comState = "已注册";
 }

 internal void UpdateCounts(AudioSnapshot snap) {
  Volatile.Write(ref activeRenderCount, snap.RenderEndpoints.Count(e => e.IsActive));
  Volatile.Write(ref activeCaptureCount, snap.CaptureEndpoints.Count(e => e.IsActive));
 }

 internal void RecordDefaultSwitchForCheck() => Interlocked.Increment(ref defaultSwitchCount);

 internal AudioDiagSnapshot GetDiagSnapshot() => new(
  comState,
  Interlocked.Read(ref defaultSwitchCount),
  Interlocked.Read(ref callbackCount),
  Volatile.Read(ref activeRenderCount),
  Volatile.Read(ref activeCaptureCount));

 internal static string FormatEndpointLabel(string? name) =>
  string.IsNullOrWhiteSpace(name) ? "--" : name.Trim();

 internal static AudioSnapshot BuildSnapshot(
  IEnumerable<AudioEndpointInfo> endpoints,
  string? defaultRenderId = null,
  string? defaultCaptureId = null) {
  var valid = endpoints
   .Where(e => !string.IsNullOrWhiteSpace(e.FriendlyName) && !e.FriendlyName.Any(char.IsControl))
   .Select(e => e with { FriendlyName = e.FriendlyName.Trim() })
   .ToArray();

  var render = valid
   .Where(e => e.Flow == AudioFlow.Render)
   .Select(e => defaultRenderId != null
    ? e with { IsDefault = string.Equals(e.Id, defaultRenderId, StringComparison.OrdinalIgnoreCase) }
    : e)
   .OrderByDescending(e => e.IsDefault)
   .ThenByDescending(e => e.IsActive)
   .ToArray();

  var capture = valid
   .Where(e => e.Flow == AudioFlow.Capture)
   .Select(e => defaultCaptureId != null
    ? e with { IsDefault = string.Equals(e.Id, defaultCaptureId, StringComparison.OrdinalIgnoreCase) }
    : e)
   .OrderByDescending(e => e.IsDefault)
   .ThenByDescending(e => e.IsActive)
   .ToArray();

  string renderName = FormatEndpointLabel(render.FirstOrDefault(e => e.IsDefault)?.FriendlyName);
  string captureName = FormatEndpointLabel(capture.FirstOrDefault(e => e.IsDefault)?.FriendlyName);
  return new AudioSnapshot(renderName, captureName, render, capture);
 }

 internal static string FormatEndpointTooltip(string roleLabel, string defaultName, AudioEndpointInfo[] endpoints) {
  if (endpoints.Length == 0 && (string.IsNullOrWhiteSpace(defaultName) || defaultName == "--")) {
   return $"{roleLabel} · 暂无可用音频端点";
  }
  string defLabel = FormatEndpointLabel(defaultName);
  if (endpoints.Length == 0) {
   return $"{roleLabel} · 默认: {defLabel}";
  }
  string list = string.Join(", ", endpoints.Select(e => e.FriendlyName));
  return $"{roleLabel} · 默认: {defLabel} · 共 {endpoints.Length} 个活动端点: {list}";
 }

 internal static AudioSnapshot QuerySnapshot(Func<AudioSnapshot>? source = null) {
  try {
   return (source ?? EnumerateNative)();
  } catch {
   return AudioSnapshot.Empty;
  }
 }

 static AudioSnapshot EnumerateNative() {
  IMMDeviceEnumerator? enumerator = null;
  try {
   enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
   string? defaultRenderId = GetDefaultEndpointId(enumerator, ERender);
   string? defaultCaptureId = GetDefaultEndpointId(enumerator, ECapture);

   var all = new List<AudioEndpointInfo>();
   CollectFlow(enumerator, ERender, AudioFlow.Render, defaultRenderId, all);
   CollectFlow(enumerator, ECapture, AudioFlow.Capture, defaultCaptureId, all);
   return BuildSnapshot(all, defaultRenderId, defaultCaptureId);
  } finally {
   if (enumerator != null) {
    try { Marshal.ReleaseComObject(enumerator); } catch { }
   }
  }
 }

 static string? GetDefaultEndpointId(IMMDeviceEnumerator enumerator, int dataFlow) {
  IMMDevice? dev = null;
  try {
   if (enumerator.GetDefaultAudioEndpoint(dataFlow, EConsole, out dev) != 0 || dev == null) return null;
   if (dev.GetId(out var id) != 0) return null;
   return id;
  } finally {
   if (dev != null) {
    try { Marshal.ReleaseComObject(dev); } catch { }
   }
  }
 }

 static void CollectFlow(
  IMMDeviceEnumerator enumerator,
  int dataFlow,
  AudioFlow flow,
  string? defaultId,
  List<AudioEndpointInfo> target) {
  IMMDeviceCollection? collection = null;
  try {
   if (enumerator.EnumAudioEndpoints(dataFlow, DeviceStateActive, out collection) != 0 || collection == null) return;
   if (collection.GetCount(out var count) != 0) return;

   for (uint i = 0; i < count; i++) {
    IMMDevice? device = null;
    IPropertyStore? store = null;
    try {
     if (collection.Item(i, out device) != 0 || device == null) continue;
     if (device.GetId(out var id) != 0 || string.IsNullOrWhiteSpace(id)) continue;
     if (device.OpenPropertyStore(StgmRead, out store) != 0 || store == null) continue;

     var key = PkeyDeviceFriendlyName;
     var pv = default(PROPVARIANT);
     string friendly = "";
     try {
      if (store.GetValue(ref key, out pv) == 0 && pv.vt == VtLpwstr && pv.ptr != IntPtr.Zero) {
       friendly = Marshal.PtrToStringUni(pv.ptr) ?? "";
      }
     } finally {
      try { PropVariantClear(ref pv); } catch { }
     }

     if (!string.IsNullOrWhiteSpace(friendly)) {
      bool isDef = defaultId != null && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
      target.Add(new AudioEndpointInfo(id, friendly, flow, isDef));
     }
    } finally {
     if (store != null) {
      try { Marshal.ReleaseComObject(store); } catch { }
     }
     if (device != null) {
      try { Marshal.ReleaseComObject(device); } catch { }
     }
    }
   }
  } finally {
   if (collection != null) {
    try { Marshal.ReleaseComObject(collection); } catch { }
   }
  }
 }

 internal static AudioEndpointWatcher? TryStart(Action onChanged, int debounceMs = HidHotplugWatcher.DefaultDebounceMs) {
  IMMDeviceEnumerator? enumerator = null;
  HidHotplugDebouncer? debouncer = null;
  AudioEndpointWatcher? watcher = null;
  try {
   enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
   debouncer = new HidHotplugDebouncer(onChanged, debounceMs);
   var client = new NotificationClient(debouncer, () => watcher?.OnAnyCallback(), () => watcher?.OnDefaultChangedCallback());
   if (enumerator.RegisterEndpointNotificationCallback(client) != 0) {
    debouncer.Dispose();
    Marshal.ReleaseComObject(enumerator);
    return null;
   }
   watcher = new AudioEndpointWatcher(enumerator, client, debouncer);
   return watcher;
  } catch {
   try { debouncer?.Dispose(); } catch { }
   if (enumerator != null) {
    try { Marshal.ReleaseComObject(enumerator); } catch { }
   }
   return null;
  }
 }

 void OnAnyCallback() => Interlocked.Increment(ref callbackCount);
 void OnDefaultChangedCallback() {
  Interlocked.Increment(ref callbackCount);
  Interlocked.Increment(ref defaultSwitchCount);
 }

 public void Dispose() {
  if (disposed) return;
  disposed = true;
  comState = "已释放";
  try { enumerator.UnregisterEndpointNotificationCallback(client); } catch { }
  try { debouncer.Dispose(); } catch { }
  try { Marshal.ReleaseComObject(enumerator); } catch { }
 }

 sealed class NotificationClient : IMMNotificationClient {
  readonly HidHotplugDebouncer debouncer;
  readonly Action onAny;
  readonly Action onDefault;
  public NotificationClient(HidHotplugDebouncer debouncer, Action onAny, Action onDefault) {
   this.debouncer = debouncer;
   this.onAny = onAny;
   this.onDefault = onDefault;
  }
  public int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState) { onAny(); debouncer.Trigger(); return 0; }
  public int OnDeviceAdded(string pwstrDeviceId) { onAny(); debouncer.Trigger(); return 0; }
  public int OnDeviceRemoved(string pwstrDeviceId) { onAny(); debouncer.Trigger(); return 0; }
  public int OnDefaultDeviceChanged(int flow, int role, string? pwstrDefaultDeviceId) { onDefault(); debouncer.Trigger(); return 0; }
  public int OnPropertyValueChanged(string pwstrDeviceId, PROPERTYKEY key) { onAny(); debouncer.Trigger(); return 0; }
 }

 [DllImport("ole32.dll")]
 static extern int PropVariantClear(ref PROPVARIANT pvar);

 [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
 class MMDeviceEnumeratorComObject { }

 [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IMMDeviceEnumerator {
  [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection? ppDevices);
  [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? ppEndpoint);
  [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice? ppDevice);
  [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient pClient);
  [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient pClient);
 }

 [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IMMDeviceCollection {
  [PreserveSig] int GetCount(out uint pcDevices);
  [PreserveSig] int Item(uint nDevice, out IMMDevice? ppDevice);
 }

 [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IMMDevice {
  [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);
  [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore? ppProperties);
  [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? ppstrId);
  [PreserveSig] int GetState(out uint pdwState);
 }

 [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IPropertyStore {
  [PreserveSig] int GetCount(out uint cProps);
  [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
  [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
 }

 [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IMMNotificationClient {
  [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, uint dwNewState);
  [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
  [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
  [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? pwstrDefaultDeviceId);
  [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, PROPERTYKEY key);
 }

 [StructLayout(LayoutKind.Sequential)]
 struct PROPERTYKEY {
  public Guid fmtid;
  public uint pid;
 }

 [StructLayout(LayoutKind.Explicit, Size = 24)]
 struct PROPVARIANT {
  [FieldOffset(0)] public ushort vt;
  [FieldOffset(8)] public IntPtr ptr;
 }
}
