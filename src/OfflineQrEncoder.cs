using System.Text;
using System.Windows.Media.Imaging;

internal sealed record QrMatrix(int Version,int Size,bool[,] Modules);

internal static class OfflineQrEncoder {
 // ECC Level L: (version -> dataCodewords, ecCodewordsPerBlock, numBlocks)
 static readonly (int DataCw,int EcPerBlock,int Blocks)[] VersionTable=[
  (0,0,0),        // 0 unused
  (19,7,1),       // V1: 17 bytes
  (34,10,1),      // V2: 32 bytes
  (55,15,1),      // V3: 53 bytes
  (80,20,1),      // V4: 78 bytes
  (108,26,1),     // V5: 106 bytes
  (136,18,2),     // V6: 134 bytes (2 blocks of 68)
  (156,20,2),     // V7: 154 bytes (2 blocks of 78)
  (194,24,2),     // V8: 192 bytes (2 blocks of 97)
  (232,30,2),     // V9: 230 bytes (2 blocks of 116)
  (274,18,4)      // V10: 271 bytes (2x68 + 2x69)
 ];

 static readonly int[][] AlignmentCoords=[
  [],
  [],
  [6,18],
  [6,22],
  [6,26],
  [6,30],
  [6,34],
  [6,22,38],
  [6,24,42],
  [6,26,46],
  [6,28,50]
 ];

 static readonly byte[] GfExp=new byte[512];
 static readonly byte[] GfLog=new byte[256];

 static OfflineQrEncoder(){
  int x=1;
  for(int i=0;i<255;i++){
   GfExp[i]=(byte)x;
   GfLog[x]=(byte)i;
   x<<=1;
   if((x&0x100)!=0)x^=0x11D;
  }
  for(int i=255;i<512;i++)GfExp[i]=GfExp[i-255];
 }

 static byte GfMul(byte a,byte b)=>(a==0||b==0)?(byte)0:GfExp[GfLog[a]+GfLog[b]];

 static byte[] ComputeRs(byte[] data,int ecLen){
  var gen=new byte[ecLen+1];
  gen[0]=1;
  for(int i=0;i<ecLen;i++){
   byte root=GfExp[i];
   for(int j=i+1;j>=1;j--){
    gen[j]=(byte)(GfMul(gen[j],root)^gen[j-1]);
   }
   gen[0]=GfMul(gen[0],root);
  }
  // Generator in descending degree order
  var gDesc=new byte[ecLen+1];
  for(int i=0;i<=ecLen;i++)gDesc[i]=gen[ecLen-i];
  var rem=new byte[ecLen];
  foreach(var b in data){
   byte factor=(byte)(b^rem[0]);
   Array.Copy(rem,1,rem,0,ecLen-1);
   rem[ecLen-1]=0;
   for(int j=0;j<ecLen;j++){
    rem[j]=(byte)(rem[j]^GfMul(gDesc[j+1],factor));
   }
  }
  return rem;
 }

 internal static bool TryEncode(string? text,out QrMatrix? matrix,out string error){
  matrix=null;
  error="";
  if(string.IsNullOrEmpty(text)){error="请输入内容后再生成二维码";return false;}
  var payload=Encoding.UTF8.GetBytes(text);
  int version=0;
  for(int v=1;v<=10;v++){
   int countBits=v<=9?8:16;
   int maxBytes=(VersionTable[v].DataCw*8-4-countBits)/8;
   if(payload.Length<=maxBytes){version=v;break;}
  }
  if(version==0){error=$"内容过长（{payload.Length} 字节，本地离线二维码上限 271 字节）";return false;}
  try{
   matrix=EncodeInternal(payload,version);
   return true;
  }catch{
   error="二维码编码失败";
   return false;
  }
 }

 internal static QrMatrix Encode(string text){
  if(!TryEncode(text,out var mat,out var err)||mat==null)throw new ArgumentException(err,nameof(text));
  return mat;
 }

 static QrMatrix EncodeInternal(byte[] payload,int version){
  var (dataCw,ecLen,numBlocks)=VersionTable[version];
  int countBits=version<=9?8:16;

  // Build data bit stream (Byte mode 0100)
  var bits=new List<bool>(dataCw*8);
  void PushBits(int val,int len){for(int i=len-1;i>=0;i--)bits.Add(((val>>i)&1)!=0);}
  PushBits(0b0100,4);
  PushBits(payload.Length,countBits);
  foreach(var b in payload)PushBits(b,8);
  int term=Math.Min(4,dataCw*8-bits.Count);
  PushBits(0,term);
  while(bits.Count%8!=0)bits.Add(false);

  var dataBytes=new List<byte>(dataCw);
  for(int i=0;i<bits.Count;i+=8){
   byte v=0;
   for(int j=0;j<8;j++)v=(byte)((v<<1)|(bits[i+j]?1:0));
   dataBytes.Add(v);
  }
  byte[] pads=[0xEC,0x11];
  int pi=0;
  while(dataBytes.Count<dataCw){dataBytes.Add(pads[pi++%2]);}

  // Split into RS blocks & interleave
  int shortLen=dataCw/numBlocks;
  int longBlocks=dataCw%numBlocks;
  var dataBlocks=new List<byte[]>(numBlocks);
  var ecBlocks=new List<byte[]>(numBlocks);
  int offset=0;
  for(int b=0;b<numBlocks;b++){
   int len=shortLen+(b>=numBlocks-longBlocks?1:0);
   var blk=new byte[len];
   dataBytes.CopyTo(offset,blk,0,len);
   offset+=len;
   dataBlocks.Add(blk);
   ecBlocks.Add(ComputeRs(blk,ecLen));
  }

  var finalBytes=new List<byte>(dataCw+ecLen*numBlocks);
  int maxDataLen=shortLen+(longBlocks>0?1:0);
  for(int i=0;i<maxDataLen;i++){
   for(int b=0;b<numBlocks;b++)if(i<dataBlocks[b].Length)finalBytes.Add(dataBlocks[b][i]);
  }
  for(int i=0;i<ecLen;i++){
   for(int b=0;b<numBlocks;b++)finalBytes.Add(ecBlocks[b][i]);
  }

  int size=version*4+17;
  var modules=new bool[size,size];
  var isFunc=new bool[size,size];

  void SetFunc(int r,int c,bool dark){
   if(r<0||c<0||r>=size||c>=size)return;
   modules[r,c]=dark;
   isFunc[r,c]=true;
  }

  void DrawFinder(int tr,int tc){
   for(int dr=-1;dr<=7;dr++){
    for(int dc=-1;dc<=7;dc++){
     bool inBox=dr is >=0 and <=6&&dc is >=0 and <=6;
     bool dark=inBox&&(dr is 0 or 6||dc is 0 or 6||(dr is >=2 and <=4&&dc is >=2 and <=4));
     SetFunc(tr+dr,tc+dc,dark);
    }
   }
  }

  DrawFinder(0,0);
  DrawFinder(0,size-7);
  DrawFinder(size-7,0);

  // Timing patterns
  for(int i=8;i<size-8;i++){
   SetFunc(6,i,(i%2)==0);
   SetFunc(i,6,(i%2)==0);
  }

  // Alignment patterns
  var coords=AlignmentCoords[version];
  foreach(var ar in coords){
   foreach(var ac in coords){
    if(isFunc[ar,ac])continue;
    for(int dr=-2;dr<=2;dr++){
     for(int dc=-2;dc<=2;dc++){
      bool dark=Math.Max(Math.Abs(dr),Math.Abs(dc)) is 0 or 2;
      SetFunc(ar+dr,ac+dc,dark);
     }
    }
   }
  }

  // Dark module
  SetFunc(size-8,8,true);

  // Reserve format info bits
  for(int i=0;i<=8;i++){
   if(!isFunc[8,i])SetFunc(8,i,false);
   if(!isFunc[i,8])SetFunc(i,8,false);
  }
  for(int i=0;i<8;i++){
   SetFunc(8,size-1-i,false);
   if(i<7)SetFunc(size-1-i,8,false);
  }

  // Version info for V7+
  if(version>=7){
   int rem=version;
   for(int i=0;i<12;i++)rem=(rem<<1)^(((rem>>11)&1)!=0?0x1F25:0);
   int vBits=(version<<12)|rem;
   for(int i=0;i<18;i++){
    bool dark=((vBits>>i)&1)!=0;
    int a=size-11+i%3;
    int b=i/3;
    SetFunc(a,b,dark);
    SetFunc(b,a,dark);
   }
  }

  // Place data bits (zigzag right-to-left)
  int bitIdx=0;
  int totalBits=finalBytes.Count*8;
  bool upward=true;
  for(int right=size-1;right>=1;right-=2){
   if(right==6)right=5;
   for(int step=0;step<size;step++){
    int r=upward?(size-1-step):step;
    for(int j=0;j<2;j++){
     int c=right-j;
     if(isFunc[r,c])continue;
     bool bit=false;
     if(bitIdx<totalBits){
      bit=((finalBytes[bitIdx>>3]>>(7-(bitIdx&7)))&1)!=0;
      bitIdx++;
     }
     // Mask 0: (r + c) % 2 == 0
     if((r+c)%2==0)bit=!bit;
     modules[r,c]=bit;
    }
   }
   upward=!upward;
  }

  // Format info: ECC L (01) + Mask 0 (000) -> data = 0b01000, BCH + mask 0x5412
  int fmtData=0b01_000;
  int fmtRem=fmtData;
  for(int i=0;i<10;i++)fmtRem=(fmtRem<<1)^(((fmtRem>>9)&1)!=0?0x537:0);
  int fmtBits=((fmtData<<10)|fmtRem)^0x5412;

  for(int i=0;i<=5;i++)SetFunc(8,i,((fmtBits>>i)&1)!=0);
  SetFunc(8,7,((fmtBits>>6)&1)!=0);
  SetFunc(8,8,((fmtBits>>7)&1)!=0);
  SetFunc(7,8,((fmtBits>>8)&1)!=0);
  for(int i=9;i<15;i++)SetFunc(14-i,8,((fmtBits>>i)&1)!=0);

  for(int i=0;i<8;i++)SetFunc(size-1-i,8,((fmtBits>>i)&1)!=0);
  for(int i=8;i<15;i++)SetFunc(8,size-15+i,((fmtBits>>i)&1)!=0);
  SetFunc(size-8,8,true);

  return new QrMatrix(version,size,modules);
 }

 internal static WriteableBitmap RenderBitmap(QrMatrix matrix,int pixelsPerModule=6,int quietModules=4){
  int totalModules=matrix.Size+quietModules*2;
  int px=totalModules*pixelsPerModule;
  var bmp=new WriteableBitmap(px,px,96,96,PixelFormats.Bgra32,null);
  var buffer=new byte[px*px*4];
  // Fill white
  Array.Fill(buffer,(byte)255);
  for(int r=0;r<matrix.Size;r++){
   for(int c=0;c<matrix.Size;c++){
    if(!matrix.Modules[r,c])continue;
    int y0=(r+quietModules)*pixelsPerModule;
    int x0=(c+quietModules)*pixelsPerModule;
    for(int dy=0;dy<pixelsPerModule;dy++){
     int rowOff=(y0+dy)*px*4;
     for(int dx=0;dx<pixelsPerModule;dx++){
      int off=rowOff+(x0+dx)*4;
      buffer[off]=20;
      buffer[off+1]=20;
      buffer[off+2]=22;
      buffer[off+3]=255;
     }
    }
   }
  }
  bmp.WritePixels(new Int32Rect(0,0,px,px),buffer,px*4,0);
  bmp.Freeze();
  return bmp;
 }
}
