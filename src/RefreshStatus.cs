internal enum ServiceRefreshState { Idle, Refreshing, Ready, Degraded }

internal sealed record RefreshStatusInfo(
 ServiceRefreshState State,
 DateTimeOffset? LastUpdatedAt,
 string Reason="") {
 internal string FormatBadge()=>State switch{
  ServiceRefreshState.Refreshing=>"刷新中…",
  ServiceRefreshState.Ready=>LastUpdatedAt.HasValue
   ?$"已更新 {LastUpdatedAt.Value.ToOffset(TimeSpan.FromHours(8)):HH:mm:ss}"
   :"已更新",
  ServiceRefreshState.Degraded=>LastUpdatedAt.HasValue
   ?$"降级（{(string.IsNullOrWhiteSpace(Reason)?"离线":Reason)}）· {LastUpdatedAt.Value.ToOffset(TimeSpan.FromHours(8)):HH:mm:ss}"
   :$"降级（{(string.IsNullOrWhiteSpace(Reason)?"离线":Reason)}）",
  _=>string.IsNullOrWhiteSpace(Reason)?"待刷新":Reason
 };
}
