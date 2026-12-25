using System.Runtime.InteropServices;
using System.Windows.Interop;

internal sealed record HidDiagSnapshot(
 string LastReason,
 long DebouncedMergeCount,
 long RawEventCount,
 long DispatchedCount,
 bool Attached);

internal sealed class HidHotplugDebouncer : IDisposable {
 readonly Action onTriggered;
 readonly int debounceMs;
 readonly object gate = new();
 readonly System.Threading.Timer timer;
 bool disposed;
 bool pending;
 long rawEventCount;
 long mergedCount;
 long dispatchedCount;

 public long RawEventCount { get { lock (gate) return rawEventCount; } }
 public long MergedCount { get { lock (gate) return mergedCount; } }
 public long DispatchedCount { get { lock (gate) return dispatchedCount; } }

 public HidHotplugDebouncer(Action onTriggered, int debounceMs = HidHotplugWatcher.DefaultDebounceMs) {
  this.onTriggered = onTriggered;
  this.debounceMs = Math.Max(1, debounceMs);
  timer = new System.Threading.Timer(_ => OnTimer(), null, Timeout.Infinite, Timeout.Infinite);
 }

 public void Trigger() {
  lock (gate) {
   if (disposed) return;
   rawEventCount++;
   if (pending) mergedCount++;
   pending = true;
   timer.Change(debounceMs, Timeout.Infinite);
  }
 }

 void OnTimer() {
  lock (gate) {
   if (disposed) return;
   pending = false;
   dispatchedCount++;
  }
  try {
   onTriggered();
  } catch { }
 }

 public void Dispose() {
  lock (gate) {
   if (disposed) return;
   disposed = true;
   pending = false;
   timer.Change(Timeout.Infinite, Timeout.Infinite);
   timer.Dispose();
  }
 }
}

internal sealed class HidHotplugWatcher : IDisposable {
 internal const int DefaultDebounceMs = 300;
 internal const int WmDeviceChange = 0x0219;
 internal const int DbtDeviceArrival = 0x8000;
 internal const int DbtDeviceRemoveComplete = 0x8004;
 internal const int DbtDevNodesChanged = 0x0007;
 internal static readonly Guid GuidDevinterfaceHid = new("4D1E55B2-F16F-11CF-88CB-001111000030");

 readonly HwndSource source;
 readonly HidHotplugDebouncer debouncer;
 IntPtr notifyHandle;
 bool disposed;
 string lastReason = "未触发";

 HidHotplugWatcher(HwndSource source, HidHotplugDebouncer debouncer) {
  this.source = source;
  this.debouncer = debouncer;
 }

 internal static string DescribeReason(IntPtr wParam) => wParam.ToInt64() switch {
  DbtDeviceArrival => "设备接入 (0x8000)",
  DbtDeviceRemoveComplete => "设备移除 (0x8004)",
  DbtDevNodesChanged => "节点变更 (0x0007)",
  _ => "未触发"
 };

 internal HidDiagSnapshot GetDiagSnapshot() =>
  new(lastReason, debouncer.MergedCount, debouncer.RawEventCount, debouncer.DispatchedCount, !disposed);

 internal static bool IsRelevantDeviceChange(int msg, IntPtr wParam) =>
  msg == WmDeviceChange && wParam.ToInt64() is DbtDeviceArrival or DbtDeviceRemoveComplete or DbtDevNodesChanged;

 internal static HidHotplugWatcher? TryAttach(Window window, Action onTriggered, int debounceMs = DefaultDebounceMs) {
  try {
   var hwnd = new WindowInteropHelper(window).Handle;
   if (hwnd == IntPtr.Zero) return null;
   var source = HwndSource.FromHwnd(hwnd);
   if (source == null) return null;

   var debouncer = new HidHotplugDebouncer(onTriggered, debounceMs);
   var watcher = new HidHotplugWatcher(source, debouncer);
   source.AddHook(watcher.WndProc);

   var filter = new DEV_BROADCAST_DEVICEINTERFACE_W {
    dbcc_size = Marshal.SizeOf<DEV_BROADCAST_DEVICEINTERFACE_W>(),
    dbcc_devicetype = 5,
    dbcc_reserved = 0,
    dbcc_classguid = GuidDevinterfaceHid,
    dbcc_name = '\0'
   };
   watcher.notifyHandle = RegisterDeviceNotificationW(hwnd, ref filter, 0);
   return watcher;
  } catch {
   return null;
  }
 }

 IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
  if (IsRelevantDeviceChange(msg, wParam)) {
   lastReason = DescribeReason(wParam);
   debouncer.Trigger();
  }
  return IntPtr.Zero;
 }

 public void Dispose() {
  if (disposed) return;
  disposed = true;
  try { source.RemoveHook(WndProc); } catch { }
  try {
   if (notifyHandle != IntPtr.Zero) {
    UnregisterDeviceNotification(notifyHandle);
    notifyHandle = IntPtr.Zero;
   }
  } catch { }
  try { debouncer.Dispose(); } catch { }
 }

 [DllImport("user32.dll", CharSet = CharSet.Unicode)]
 static extern IntPtr RegisterDeviceNotificationW(IntPtr hRecipient, ref DEV_BROADCAST_DEVICEINTERFACE_W notificationFilter, uint flags);

 [DllImport("user32.dll")]
 static extern bool UnregisterDeviceNotification(IntPtr handle);

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DEV_BROADCAST_DEVICEINTERFACE_W {
  public int dbcc_size;
  public int dbcc_devicetype;
  public int dbcc_reserved;
  public Guid dbcc_classguid;
  public char dbcc_name;
 }
}
