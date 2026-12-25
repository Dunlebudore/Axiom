static class V150Tests {
 internal static Task Run(Action<bool,string> check){
  // 1) --check logs are isolated under offline\results\test-logs (never pollute data\logs)
  var logOverride=Warn.LogDirOverride;
  bool isolated=!string.IsNullOrWhiteSpace(logOverride)&&logOverride.StartsWith(Layout.Evidence,StringComparison.OrdinalIgnoreCase);
  var beforeLive=Directory.Exists(Layout.Logs)?Directory.GetFiles(Layout.Logs).Length:0;
  Warn.Note("invalid-v150-check");
  var afterLive=Directory.Exists(Layout.Logs)?Directory.GetFiles(Layout.Logs).Length:0;
  var wroteIsolated=isolated&&Directory.GetFiles(logOverride!).Length>0;
  check(isolated&&wroteIsolated&&beforeLive==afterLive,"v150 test logs isolated");
  return Task.CompletedTask;
 }

 internal static void UiChecks(Action<bool,string> check){
  static List<DependencyObject> CollectTree(DependencyObject obj){
   var list=new List<DependencyObject>();
   foreach(var item in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
    list.Add(item);list.AddRange(CollectTree(item));
   }
   return list;
  }

  // 2) ConsentDialog width bumped to 500 and exposes clean Surface
  var hDlg=new Hub(true);
  hDlg.Config=Settings.Load(hDlg,["demoAnchor=2026-12-24","hardware=true"]);
  var dlg=new ConsentDialog(hDlg);
  try{
   check(dlg.Width==500&&dlg.Surface!=null,"v150 consent dialog width 500");
  }finally{dlg.Close();}

  // 3) "打开目录" quick buttons disabled when empty and enabled when valid local C/D path set
  var validDir=Path.Combine(Layout.Evidence,"v150-dir-"+Guid.NewGuid().ToString("N"));
  Layout.Ensure(validDir);
  var hEmpty=new Hub(true);
  hEmpty.Config=Settings.Load(hEmpty,["demoAnchor=2026-12-24","wechatBotImportDir=","feedExportDir="]);
  hEmpty.S.Fold["about"]=false;
  var wEmpty=new Window09(hEmpty){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  var hSet=new Hub(true);
  hSet.Config=Settings.Load(hSet,["demoAnchor=2026-12-24","wechatBotImportDir="+validDir,"feedExportDir="+validDir]);
  hSet.S.Fold["about"]=false;
  var wSet=new Window09(hSet){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wEmpty.UpdateLayout();
   var emptyBtns=CollectTree(wEmpty).OfType<Button>().Where(b=>b.Content?.ToString()=="打开目录").ToList();
   wSet.UpdateLayout();
   var setBtns=CollectTree(wSet).OfType<Button>().Where(b=>b.Content?.ToString()=="打开目录").ToList();
   check(emptyBtns.Count==2&&emptyBtns.All(b=>!b.IsEnabled)&&setBtns.Count==2&&setBtns.All(b=>b.IsEnabled),"v150 about open-dir buttons");
  }finally{wEmpty.Close();wSet.Close();}

  // 4) Safe-mode disables both "打开目录" buttons even with valid local C/D dirs
  var hSafe=new Hub(true,safe:true);
  hSafe.Config=Settings.Load(hSafe,["demoAnchor=2026-12-24","wechatBotImportDir="+validDir,"feedExportDir="+validDir]);
  hSafe.S.Fold["about"]=false;
  var wSafe=new Window09(hSafe){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wSafe.UpdateLayout();
   var safeBtns=CollectTree(wSafe).OfType<Button>().Where(b=>b.Content?.ToString()=="打开目录").ToList();
   check(safeBtns.Count==2&&safeBtns.All(b=>!b.IsEnabled),"v150 safe-mode disables open-dir");
  }finally{wSafe.Close();}

  // 5) "打开目录" blocks invalid/blocked drive path gracefully without throwing
  var hBlk=new Hub(true);
  hBlk.Config=Settings.Load(hBlk,["demoAnchor=2026-12-24","wechatBotImportDir="+validDir]);
  hBlk.Config["wechatBotImportDir"]="F:\\blocked";
  hBlk.S.Fold["about"]=false;
  var wBlk=new Window09(hBlk){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   wBlk.UpdateLayout();
   var blkBtn=CollectTree(wBlk).OfType<Button>().First(b=>b.Content?.ToString()=="打开目录");
   blkBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   check(wBlk.StatusText.Contains("目录不可用或已被拦截"),"v150 open-dir blocks invalid path");
  }finally{wBlk.Close();try{Directory.Delete(validDir,true);}catch{}}
 }
}
