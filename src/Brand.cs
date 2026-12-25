using System.Windows.Media.Imaging;

internal static class Brand {
 internal const string DisplayName="源节点";
 internal const string Subtitle="Axiom";
 internal const string FullName="源节点 · Axiom";
 internal const string IconResourceName="sourcenode_axiom.ico";
 internal const string Version="1.0.0";
 internal const string FileVersion="1.0.0.0";
 internal const string SemVer="1.0.0";
 internal const string Channel="1.0.0";
 internal const string FooterSignature="源节点 AXIOM 1.0.0";

 internal static byte[] LoadIconBytes(){
  using var s=typeof(Brand).Assembly.GetManifestResourceStream(IconResourceName)
   ??throw new InvalidOperationException($"Missing embedded resource: {IconResourceName}");
  using var ms=new MemoryStream();
  s.CopyTo(ms);
  return ms.ToArray();
 }

 internal static System.Drawing.Icon LoadDrawingIcon(){
  try{
   using var ms=new MemoryStream(LoadIconBytes());
   using var icon=new System.Drawing.Icon(ms);
   return (System.Drawing.Icon)icon.Clone();
  }catch{
   return (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
  }
 }

 internal static ImageSource? LoadWindowIcon(){
  try{
   using var ms=new MemoryStream(LoadIconBytes());
   var frame=BitmapFrame.Create(ms,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
   frame.Freeze();
   return frame;
  }catch{
   return null;
  }
 }
}
