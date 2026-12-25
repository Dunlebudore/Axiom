internal sealed record ModuleVisibility(
 bool CommuteBar=true,
 bool HardwareCards=true,
 bool AudioEndpoints=true,
 bool PeripheralBattery=true,
 bool DiagnosticsDetail=false,
 bool ExtendedLists=false,
 bool MailModule=true,
 bool TodoModule=true,
 bool HotSearchModule=true,
 bool BriefModule=true) {
 internal const int ActionModuleCount=4;
 internal const string KeyCommuteBar="modCommuteBar";
 internal const string KeyHardwareCards="modHardwareCards";
 internal const string KeyAudioEndpoints="modAudioEndpoints";
 internal const string KeyPeripheralBattery="modPeripheralBattery";
 internal const string KeyDiagnosticsDetail="modDiagnosticsDetail";
 internal const string KeyExtendedLists="modExtendedLists";
 internal const string KeyMailModule="modMail";
 internal const string KeyTodoModule="modTodo";
 internal const string KeyHotSearchModule="modHotSearch";
 internal const string KeyBriefModule="modBrief";

 internal static ModuleVisibility FromHub(Hub h)=>new(
  CommuteBar:ParseBool(h.Get(KeyCommuteBar,"true"),true),
  HardwareCards:ParseBool(h.Get(KeyHardwareCards,"true"),true),
  AudioEndpoints:ParseBool(h.Get(KeyAudioEndpoints,"true"),true),
  PeripheralBattery:ParseBool(h.Get(KeyPeripheralBattery,"true"),true),
  DiagnosticsDetail:ParseBool(h.Get(KeyDiagnosticsDetail,"false"),false),
  ExtendedLists:ParseBool(h.Get(KeyExtendedLists,"false"),false),
  MailModule:ParseBool(h.Get(KeyMailModule,"true"),true),
  TodoModule:ParseBool(h.Get(KeyTodoModule,"true"),true),
  HotSearchModule:ParseBool(h.Get(KeyHotSearchModule,"true"),true),
  BriefModule:ParseBool(h.Get(KeyBriefModule,"true"),true));

 static bool ParseBool(string? raw,bool fallback)=>raw switch{
  "true"=>true,
  "false"=>false,
  _=>fallback
 };
}
