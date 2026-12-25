using System.Globalization;
using System.Windows.Automation;

static class V184Tests {
 static IEnumerable<DependencyObject> Tree(DependencyObject obj){
  foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>()){
   yield return child;
   foreach(var nested in Tree(child))yield return nested;
  }
 }

 internal static Task Run(Action<bool,string> check){
  // 1) Version metadata bumped to 1.8.4
  check(Brand.Version=="1.0.0"
   &&Brand.FileVersion=="1.0.0.0"
   &&Brand.FooterSignature=="源节点 AXIOM 1.0.0",
   "v184 version metadata bumped to 1.0.0");

  // 2) All 4 embedded language packs loaded with 100% key parity & distinct translations
  bool packsOk=I18n.VerifyAllPacksComplete(out var packErr);
  int count=I18n.PackKeyCount(AppLanguage.ZhCN);
  bool distinctOk=I18n.T(AppLanguage.ZhCN,"settings.title")!=I18n.T(AppLanguage.EnUS,"settings.title")
   &&I18n.T(AppLanguage.ZhCN,"settings.title")!=I18n.T(AppLanguage.ZhTW,"settings.title")
   &&I18n.T(AppLanguage.ZhCN,"settings.title")!=I18n.T(AppLanguage.JaJP,"settings.title")
   &&I18n.T(AppLanguage.EnUS,"footer.settingsBtn")=="⋯ Settings"
   &&I18n.T(AppLanguage.JaJP,"footer.settingsBtn")=="⋯ 設定";
  check(packsOk&&count>=60&&distinctOk,$"v184 four embedded lang packs parity and distinct labels ({packErr})");

  // 3) Parse, DetectSystemLanguage, FormatDate & Settings validation
  var dt=new DateTime(2026,12,25,9,30,0);
  bool dateOk=I18n.FormatDate(dt,AppLanguage.ZhCN)=="2026年12月25日 星期五"
   &&I18n.FormatDate(dt,AppLanguage.EnUS)=="2026-12-25 Fri"
   &&I18n.FormatDate(dt,AppLanguage.JaJP)=="2026年12月25日 (金)";
  var h=new Hub(true);
  bool prefOk=h.UpdatePreference("language","zh-TW",out _)
   &&h.UpdatePreference("language","en-US",out _)
   &&h.UpdatePreference("language","ja-JP",out _)
   &&h.UpdatePreference("language","zh-CN",out _)
   &&!h.UpdatePreference("language","xx-YY",out _);
  var detectOk=I18n.DetectSystemLanguage(new CultureInfo("ja-JP"))==AppLanguage.JaJP
   &&I18n.DetectSystemLanguage(new CultureInfo("en-US"))==AppLanguage.EnUS
   &&I18n.DetectSystemLanguage(new CultureInfo("zh-TW"))==AppLanguage.ZhTW
   &&I18n.DetectSystemLanguage(new CultureInfo("zh-CN"))==AppLanguage.ZhCN;
  check(dateOk&&prefOk&&detectOk,"v184 i18n parse detect formatDate and preference validation");

  return Task.CompletedTask;
 }

 internal static void UiChecks(Action<bool,string> check){
  var h=new Hub(true);
  h.Config=Settings.Load(h,["language=zh-CN"]);
  var w=new Window09(h){Width=1380,Height=890,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,Left=-5000,WindowStartupLocation=WindowStartupLocation.Manual};
  try{
   w.Show();
   w.ToggleSettingsDropdownForCheck();
   w.UpdateLayout();

   var initAids=Tree(w).Select(AutomationProperties.GetAutomationId).Where(s=>!string.IsNullOrEmpty(s)).ToHashSet(StringComparer.Ordinal);
   bool langBtnsPresent=initAids.Contains("LangBtnZhCN")
    &&initAids.Contains("LangBtnZhTW")
    &&initAids.Contains("LangBtnEnUS")
    &&initAids.Contains("LangBtnJaJP");

   string GetSettingsBtnText()=>Tree(w).OfType<Button>().First(b=>AutomationProperties.GetAutomationId(b)=="SettingsDropdownButton").Content?.ToString()??"";

   var zhBtn=GetSettingsBtnText();
   var zhDate=w.UnifiedDateTextForCheck;

   // Hot-switch to zh-TW
   w.SetLanguageForCheck(AppLanguage.ZhTW);
   var twBtn=GetSettingsBtnText();
   bool twOpenKept=w.IsSettingsDropdownOpenForCheck;

   // Hot-switch to en-US
   w.SetLanguageForCheck(AppLanguage.EnUS);
   var enBtn=GetSettingsBtnText();
   var enTitle=w.Title;
   var enDate=w.UnifiedDateTextForCheck;

   // Hot-switch to ja-JP
   w.SetLanguageForCheck(AppLanguage.JaJP);
   var jaBtn=GetSettingsBtnText();
   var jaDate=w.UnifiedDateTextForCheck;

   // Localized FeedbackDialog & FirstRunSetupDialog in English
   var hEn=new Hub(true);
   hEn.Config=Settings.Load(hEn,["language=en-US"]);
   var fbEn=new FeedbackDialog(hEn);
   var frEn=new FirstRunSetupDialog(hEn,new WeatherService(hEn));
   bool dialogsEnOk;
   try{
    dialogsEnOk=fbEn.Title.Contains("Feedback")
     &&frEn.Title.Contains("First-Run")
     &&Tree(frEn).Any(e=>AutomationProperties.GetAutomationId(e)=="FirstRunLangBar");
   }finally{fbEn.Close();frEn.Close();}

   // Hot-switch back to zh-CN
   w.SetLanguageForCheck(AppLanguage.ZhCN);
   var backBtn=GetSettingsBtnText();

   check(langBtnsPresent
    &&zhBtn=="⋯ 设置"
    &&twBtn=="⋯ 設定"&&twOpenKept
    &&enBtn=="⋯ Settings"&&enTitle.Contains("SourceNode")&&!enDate.Contains("星期")
    &&jaBtn=="⋯ 設定"&&jaDate.Contains("(")
    &&backBtn=="⋯ 设置"
    &&zhDate.Contains("星期")
    &&dialogsEnOk,
    "v184 ui live 4lang hot switch without restart and localized dialogs");
  }finally{
   w.ReleaseSystemResources();
   w.Close();
  }
 }
}
