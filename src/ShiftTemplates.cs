using System.Text;

static class ShiftTemplates {
 internal static string[] ForShift(string shift)=>shift switch{
  "白1" or "白2"=>["#紧急 晨间交班要点核对","整理今日重点跟进事项","下班前记录遗留交接"],
  "夜"=>["#夜 核对夜班交接清单","#夜 准备次日晨间汇报","标记需白天跟进事项"],
  "下"=>["#紧急 仅保留今日必办项","补休安排与低负荷复盘"],
  "休1" or "休2"=>["#休1 整理本周笔记与灵感","规划下个工作周期重点","清理桌面与待办列表"],
  _=>["整理今日待办","记录交接要点"]
 };

 internal static string BuildHandoffSummary(Hub h,string forecast){
  var sb=new StringBuilder();
  sb.AppendLine($"# {h.Date} · {h.Now} 交接与复盘摘要{(h.Demo?"（演示）":"")}");
  if(!string.IsNullOrWhiteSpace(forecast)){
   sb.AppendLine();
   sb.AppendLine("## 通勤天气");
   sb.AppendLine(forecast.Trim());
  }
  var pending=h.S.Jobs.Where(j=>!j.Done&&h.Visible(j.Text)).OrderByDescending(j=>Hub.Urgent(j.Text)).ToArray();
  var done=h.S.Jobs.Where(j=>j.Done).Take(10).ToArray();
  sb.AppendLine();
  sb.AppendLine($"## 未完成事项（{pending.Length}）");
  if(pending.Length==0)sb.AppendLine("- 无");
  else foreach(var j in pending)sb.AppendLine("- [ ] "+j.Text);
  sb.AppendLine();
  sb.AppendLine($"## 已完成（近期 {done.Length}）");
  if(done.Length==0)sb.AppendLine("- 无");
  else foreach(var j in done)sb.AppendLine("- [x] "+j.Text);
  var openDemands=h.Demands().Where(d=>d.status!="done").Take(10).ToArray();
  sb.AppendLine();
  sb.AppendLine($"## 待处理需求（{openDemands.Length}）");
  if(openDemands.Length==0)sb.AppendLine("- 无");
  else foreach(var d in openDemands)sb.AppendLine($"- [{d.source}] {d.content}");
  return sb.ToString().TrimEnd();
 }
}
