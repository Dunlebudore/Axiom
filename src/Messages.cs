internal sealed record FeedUndoRowSnapshot(string Id,Row08 PreviousRow,Row08 AppliedRow,bool HadPending,Row08? PreviousPending);
internal sealed record FeedUndoEntry(string Summary,FeedUndoRowSnapshot[] Snapshots,DateTimeOffset ExpiresAtUtc);

internal sealed class FeedUndoController {
 readonly Func<DateTimeOffset> clock;
 readonly TimeSpan window;

 public FeedUndoController(Func<DateTimeOffset>? clock=null,TimeSpan? window=null){
  this.clock=clock??(()=>DateTimeOffset.UtcNow);
  this.window=window??TimeSpan.FromSeconds(8);
 }

 public DateTimeOffset Now()=>clock();
 public FeedUndoEntry? Current{get;private set;}

 public bool ExpireIfNeeded(Book? book=null){
  if(Current!=null&&clock()>=Current.ExpiresAtUtc){
   var expired=Current;
   Current=null;
   if(book!=null){
    foreach(var snap in expired.Snapshots){
     if(!book.InFlight.ContainsKey(snap.Id)&&book.Dispatched.TryGetValue(snap.Id,out var disp)&&disp==snap.AppliedRow){
      book.Dispatched.Remove(snap.Id);
     }
    }
   }
   return true;
  }
  return false;
 }

 public FeedUndoEntry? GetActive(Book? book=null){
  ExpireIfNeeded(book);
  return Current;
 }

 public void Clear()=>Current=null;

 public bool ApplyStatusChange(Book book,IEnumerable<string> ids,bool targetDone,string summary,Action onMutated){
  var snapshots=new List<FeedUndoRowSnapshot>();
  foreach(var id in ids.Distinct()){
   if(!book.Rows.TryGetValue(id,out var old))continue;
   if(old.deleted||book.Retired.Contains(id)||book.Held.ContainsKey(id))continue;
   if(old.done==targetDone)continue;
   bool hadPending=book.Pending.TryGetValue(id,out var prevPending);
   var applied=old with{updatedAt=Math.Max(Book.Now,old.updatedAt+1),done=targetDone};
   book.Edit(applied);
   snapshots.Add(new(id,old,applied,hadPending,prevPending));
  }
  if(snapshots.Count==0)return false;
  onMutated();
  Current=new FeedUndoEntry(summary,snapshots.ToArray(),clock()+window);
  return true;
 }

 public bool Undo(Book book,Action onMutated,out string summary)=>Undo(book,onMutated,out summary,out _,out _);

 public bool Undo(Book book,Action onMutated,out string summary,out int skippedConflicts,out int compensatedCount){
  skippedConflicts=0;
  compensatedCount=0;
  ExpireIfNeeded();
  if(Current==null){summary="";return false;}
  var entry=Current;
  Current=null;
  int reverted=0;
  foreach(var snap in entry.Snapshots){
   if(book.Retired.Contains(snap.Id)||book.Held.ContainsKey(snap.Id)){
    skippedConflicts++;
    continue;
   }
   if(!book.Rows.TryGetValue(snap.Id,out var curr)||curr.deleted||curr!=snap.AppliedRow){
    skippedConflicts++;
    continue;
   }
   bool isInFlight=book.InFlight.TryGetValue(snap.Id,out var inf)&&inf==snap.AppliedRow;
   bool wasDispatched=book.Dispatched.TryGetValue(snap.Id,out var disp)&&disp==snap.AppliedRow;
   bool unsyncedLocal=!isInFlight&&!wasDispatched&&book.Pending.TryGetValue(snap.Id,out var pend)&&pend==snap.AppliedRow&&(!book.Confirmed.TryGetValue(snap.Id,out var conf)||conf!=snap.AppliedRow);
   if(unsyncedLocal){
    book.Rows[snap.Id]=snap.PreviousRow;
    if(snap.HadPending&&snap.PreviousPending!=null)book.Pending[snap.Id]=snap.PreviousPending;
    else book.Pending.Remove(snap.Id);
    reverted++;
   }else{
    book.Edit(snap.PreviousRow with{updatedAt=Math.Max(Book.Now,curr.updatedAt+1)});
    compensatedCount++;
   }
  }
  if(reverted+compensatedCount==0){
   summary=skippedConflicts>0?"状态已更新或已删除，无法撤销":"";
   return false;
  }
  onMutated();
  var notes=new List<string>();
  if(compensatedCount>0)notes.Add($"补偿 {compensatedCount} 条");
  if(skippedConflicts>0)notes.Add($"跳过冲突 {skippedConflicts} 条");
  summary=notes.Count>0?$"{entry.Summary}（{string.Join("，",notes)}）":entry.Summary;
  return true;
 }
}
