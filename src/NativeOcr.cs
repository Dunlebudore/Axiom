using System.Text;

internal sealed record OcrResult(bool Success,string Text,string ErrorCode,string Message);

internal static class NativeOcr {
 internal static bool ValidateImagePath(string? rawPath,out string fullPath,out string error){
  fullPath="";
  error="";
  var trimmed=(rawPath??"").Trim();
  if(trimmed==""){error="请选择或粘贴图片";return false;}
  if(trimmed.StartsWith(@"\\",StringComparison.Ordinal)||trimmed.Contains('/')||!Regex.IsMatch(trimmed,@"^[CDcd]:\\")){
   error="仅允许本机 C:/D: 普通图片路径（已拦截 UNC/非授权盘符）";
   return false;
  }
  var drive=trimmed[..1].ToUpperInvariant();
  if(drive is "F" or "G"){error=$"盘符 {drive}: 已屏蔽";return false;}
  if(trimmed[2..].Contains(':')){error="禁止 NTFS 备用数据流（ADS）";return false;}
  foreach(var seg in trimmed[3..].Split('\\')){
   if(seg is "." or ".."){error="禁止相对路径跳转";return false;}
   if(seg.Length>0&&(seg.EndsWith(' ')||seg.EndsWith('.'))){error="禁止末尾空格或点号段";return false;}
  }
  try{
   fullPath=System.IO.Path.GetFullPath(trimmed);
  }catch{
   error="路径无效";
   return false;
  }
  var ext=System.IO.Path.GetExtension(fullPath);
  if(ext.ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp")){
   error="仅支持 png / jpg / jpeg / bmp 图片";
   return false;
  }
  if(!File.Exists(fullPath)){error="图片文件不存在";return false;}
  try{
   var cur=fullPath[..3];
   foreach(var part in fullPath[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries)){
    cur=System.IO.Path.Combine(cur,part);
    if(File.GetAttributes(cur).HasFlag(FileAttributes.ReparsePoint)){
     error="禁止重定向路径（ReparsePoint）";
     return false;
    }
   }
  }catch{
   error="路径属性校验失败";
   return false;
  }
  return true;
 }

 internal static async Task<OcrResult> RecognizeAsync(
  string? imagePath,
  CancellationToken ct,
  Func<string,CancellationToken,Task<OcrResult>>? runnerOverride=null){
  if(!ValidateImagePath(imagePath,out var full,out var err)){
   return new OcrResult(false,"","PATH_BLOCKED",err);
  }
  if(runnerOverride!=null){
   return await runnerOverride(full,ct).ConfigureAwait(false);
  }
  return await RunWindowsOcrAsync(full,ct).ConfigureAwait(false);
 }

 internal static OcrResult ParseWorkerOutput(string stdout,int exitCode){
  var text=(stdout??"").Trim();
  if(text=="NO_OCR_LANG"||exitCode==42){
   return new OcrResult(false,"","NO_OCR_LANG","未检测到 Windows OCR 语言包（可在系统「语言和区域」中安装中文/英文 OCR 组件）");
  }
  if(exitCode!=0){
   return new OcrResult(false,"","OCR_FAILED","离线 OCR 执行失败（请确认图片格式完整）");
  }
  if(text.StartsWith("OK:",StringComparison.Ordinal)){
   var body=text[3..].Trim();
   return new OcrResult(true,body,"OK",body==""?"未识别到文字内容":"识别完成");
  }
  return new OcrResult(true,text,"OK",text==""?"未识别到文字内容":"识别完成");
 }

 static async Task<OcrResult> RunWindowsOcrAsync(string fullPath,CancellationToken ct){
  // 零依赖调用 Windows 10/11 内置 Windows.Media.Ocr
  var escaped=fullPath.Replace("'","''");
  var psScript=
   "$ErrorActionPreference='Stop';" +
   "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8;" +
   "Add-Type -AssemblyName System.Runtime.WindowsRuntime;" +
   "$null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime];" +
   "$null=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime];" +
   "$null=[Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime];" +
   "function Await($op,$type){$m=([System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.IsGenericMethod})[0];$gm=$m.MakeGenericMethod($type);$t=$gm.Invoke($null,@($op));$t.Wait();return $t.Result}" +
   "$eng=[Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages();" +
   "if($null -eq $eng){$langs=[Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages;if($langs.Count -eq 0){Write-Output 'NO_OCR_LANG';exit 42};$eng=[Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($langs[0])};" +
   $"$file=Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync('{escaped}')) ([Windows.Storage.StorageFile]);" +
   "$stream=Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream]);" +
   "$dec=Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder]);" +
   "$bmp=Await ($dec.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap]);" +
   "$res=Await ($eng.RecognizeAsync($bmp)) ([Windows.Media.Ocr.OcrResult]);" +
   "Write-Output ('OK:'+$res.Text)";
  var encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
  using var proc=new Process{
   StartInfo=new ProcessStartInfo{
    FileName="powershell.exe",
    Arguments=$"-NoProfile -NonInteractive -STA -EncodedCommand {encoded}",
    UseShellExecute=false,
    CreateNoWindow=true,
    RedirectStandardOutput=true,
    RedirectStandardError=true,
    StandardOutputEncoding=Encoding.UTF8
   }
  };
  try{
   if(!proc.Start())return new OcrResult(false,"","OCR_START_FAIL","无法启动系统 OCR 进程");
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,Lifetime.Token);
   deadline.CancelAfter(8000);
   var outTask=proc.StandardOutput.ReadToEndAsync(deadline.Token);
   var errTask=proc.StandardError.ReadToEndAsync(deadline.Token);
   await proc.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
   var stdout=await outTask.ConfigureAwait(false);
   _=await errTask.ConfigureAwait(false);
   return ParseWorkerOutput(stdout,proc.ExitCode);
  }catch{
   try{if(!proc.HasExited)proc.Kill(true);}catch{}
   return new OcrResult(false,"","OCR_TIMEOUT","离线 OCR 超时或不可用");
  }
 }
}
