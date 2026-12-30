using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Calls COM methods by their position in the interface. Every argument is passed as a machine word, which is how
// 64-bit Windows passes integers and pointers anyway, so this program must be built for x64.
static class Com {
 delegate int F0(IntPtr o);
 delegate int F1(IntPtr o,IntPtr a);
 delegate int F2(IntPtr o,IntPtr a,IntPtr b);
 delegate int F3(IntPtr o,IntPtr a,IntPtr b,IntPtr c);
 delegate int F5(IntPtr o,IntPtr a,IntPtr b,IntPtr c,IntPtr d,IntPtr e);
 delegate int F8(IntPtr o,IntPtr a,IntPtr b,IntPtr c,IntPtr d,IntPtr e,IntPtr f,IntPtr g,IntPtr h);
 static T At<T>(IntPtr o,int slot){
  IntPtr table=Marshal.ReadIntPtr(o);
  return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,slot*IntPtr.Size),typeof(T));
 }
 public static int Call(IntPtr o,int slot){return At<F0>(o,slot)(o);}
 public static int Call(IntPtr o,int slot,IntPtr a){return At<F1>(o,slot)(o,a);}
 public static int Call(IntPtr o,int slot,IntPtr a,IntPtr b){return At<F2>(o,slot)(o,a,b);}
 public static int Call(IntPtr o,int slot,IntPtr a,IntPtr b,IntPtr c){return At<F3>(o,slot)(o,a,b,c);}
 public static int Call(IntPtr o,int slot,IntPtr a,IntPtr b,IntPtr c,IntPtr d,IntPtr e){return At<F5>(o,slot)(o,a,b,c,d,e);}
 public static int Call(IntPtr o,int slot,IntPtr a,IntPtr b,IntPtr c,IntPtr d,IntPtr e,IntPtr f,IntPtr g,IntPtr h){return At<F8>(o,slot)(o,a,b,c,d,e,f,g,h);}
 public static void Ok(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr,new IntPtr(-1));}
 public static void Free(ref IntPtr o){if(o!=IntPtr.Zero){Marshal.Release(o);o=IntPtr.Zero;}}
 public static IntPtr As(IntPtr o,string iid){Guid g=new Guid(iid);IntPtr r;Ok(Marshal.QueryInterface(o,ref g,out r));return r;}
}

// One monitor, open for reading. An HDR monitor is read in linear light, so nothing is clipped or washed out before
// we choose how to convert it.
unsafe class Source:IDisposable {
 public Rectangle Bounds;
 public bool Hdr;
 public float White=1; // brightness of ordinary white, where 1 is 80 nits
 IntPtr device,context,output,dup,staging;
 bool mapped;
 // Windows either hands over the pointer separately or, on some HDR set-ups, already blended into the picture.
 public bool PointerApart;
 public byte* Data;public int Stride;

 [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
 [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int type,IntPtr software,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,IntPtr level,out IntPtr context);

 // The parts of each monitor that touch the area. Monitors that cannot be read this way are left out.
 public static List<Source> Open(Rectangle area){
  var found=new List<Source>();
  Guid iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");IntPtr factory;
  Com.Ok(CreateDXGIFactory1(ref iid,out factory));
  try{
   for(int a=0;;a++){
    IntPtr adapter;if(Com.Call(factory,12,(IntPtr)a,(IntPtr)(&adapter))<0)break;
    for(int o=0;;o++){
     IntPtr plain;if(Com.Call(adapter,7,(IntPtr)o,(IntPtr)(&plain))<0)break;
     Source s=new Source();
     try{
      s.output=Com.As(plain,"068346e8-aaec-4b84-add7-137f513f77a1"); // IDXGIOutput6
      byte* d=stackalloc byte[160];Com.Ok(Com.Call(s.output,27,(IntPtr)d));
      int* r=(int*)(d+64);s.Bounds=Rectangle.FromLTRB(r[0],r[1],r[2],r[3]);
      int rotation=*(int*)(d+84);
      if(*(int*)(d+80)==0||rotation>1||!s.Bounds.IntersectsWith(area)){s.Dispose();continue;}
      s.Hdr=*(int*)(d+100)==12;
      if(s.Hdr)s.White=WhiteLevel(new string((char*)d));
      Com.Ok(D3D11CreateDevice(adapter,0,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out s.device,IntPtr.Zero,out s.context));
      s.Attach();found.Add(s);
     }catch(Exception){s.Dispose();}
     finally{Com.Free(ref plain);}
    }
    Com.Free(ref adapter);
   }
  }finally{Com.Free(ref factory);}
  return found;
 }
 void Attach(){
  Com.Free(ref dup);
  int* formats=stackalloc int[2];formats[0]=Hdr?10:87;formats[1]=87; // half floats, or 8-bit BGRA
  IntPtr d;Com.Ok(Com.Call(output,26,device,IntPtr.Zero,(IntPtr)(Hdr?2:1),(IntPtr)formats,(IntPtr)(&d)));dup=d;
 }
 // Waits for a new picture. False means nothing has changed, and Data still holds the last one.
 public bool Next(int wait){
  if(dup==IntPtr.Zero)try{Attach();}catch(Exception){Thread.Sleep(10);return false;} // a password or permission screen is up
  long* info=stackalloc long[6];IntPtr resource;
  int hr=Com.Call(dup,8,(IntPtr)wait,(IntPtr)info,(IntPtr)(&resource));
  if(hr==unchecked((int)0x887A0027))return false;
  if(hr==unchecked((int)0x887A0026)){Com.Free(ref dup);return false;} // the display changed; open it again next time
  Com.Ok(hr);
  try{
   if(info[1]!=0)PointerApart=((int*)info)[9]!=0;
   if(info[0]==0)return false; // only the pointer moved
   IntPtr texture=Com.As(resource,"6f15aaf2-d208-4e89-9ab4-489535d34f9c");
   try{
    int* desc=stackalloc int[11];Com.Call(texture,10,(IntPtr)desc);
    bool half=desc[4]==10;
    if(staging==IntPtr.Zero||half!=Hdr){
     Hdr=half;if(!half)White=1;
     Release();Com.Free(ref staging);
     desc[7]=3;desc[8]=0;desc[9]=0x20000;desc[10]=0; // a copy the processor can read
     IntPtr t;Com.Ok(Com.Call(device,5,(IntPtr)desc,IntPtr.Zero,(IntPtr)(&t)));staging=t;
    }
    Release();
    Com.Call(context,47,staging,texture);
    IntPtr* map=stackalloc IntPtr[2];
    Com.Ok(Com.Call(context,14,staging,IntPtr.Zero,(IntPtr)1,IntPtr.Zero,(IntPtr)map));
    mapped=true;Data=(byte*)map[0];Stride=*(int*)(map+1);
   }finally{Com.Free(ref texture);}
  }finally{Com.Free(ref resource);Com.Call(dup,14);}
  return true;
 }
 void Release(){if(mapped){Com.Call(context,15,staging,IntPtr.Zero);mapped=false;Data=null;}}
 public void Dispose(){
  if(context!=IntPtr.Zero)Release();
  Com.Free(ref dup);Com.Free(ref staging);Com.Free(ref context);Com.Free(ref device);Com.Free(ref output);
 }

 // ---- How bright Windows draws ordinary white on an HDR monitor (the "SDR content brightness" slider)
 [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
 [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint paths,byte* path,ref uint modes,byte* mode,IntPtr topology);
 [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte* request);
 static float WhiteLevel(string name){
  uint np,nm;if(GetDisplayConfigBufferSizes(2,out np,out nm)!=0)return 1;
  var paths=new byte[np*72+1];var modes=new byte[nm*64+1];
  fixed(byte* p=paths)fixed(byte* m=modes){
   if(QueryDisplayConfig(2,ref np,p,ref nm,m,IntPtr.Zero)!=0)return 1;
   byte* q=stackalloc byte[84];
   for(int i=0;i<np;i++){
    byte* path=p+i*72;
    *(int*)q=1;*(int*)(q+4)=84;*(long*)(q+8)=*(long*)path;*(int*)(q+16)=*(int*)(path+8);
    if(DisplayConfigGetDeviceInfo(q)!=0||new string((char*)(q+20))!=name)continue;
    *(int*)q=11;*(int*)(q+4)=24;*(long*)(q+8)=*(long*)(path+20);*(int*)(q+16)=*(int*)(path+28);
    if(DisplayConfigGetDeviceInfo(q)==0)return Math.Max(.5f,*(int*)(q+20)/1000f);
   }
  }
  return 1;
 }
}

// Turns linear light into an ordinary picture. Anything no brighter than normal white comes out exactly as the app
// drew it; only true HDR highlights are changed.
unsafe class Tone {
 static readonly float[] half=Halves();
 readonly float white;
 readonly byte[] exact=new byte[65536];
 public Tone(float white){this.white=white;for(int i=0;i<65536;i++)exact[i]=Encode(half[i]/white);}

 static float[] Halves(){
  var t=new float[65536];
  for(int i=0;i<65536;i++){
   int e=i>>10&31,m=i&1023;double v=e==0?m*Math.Pow(2,-24):e==31?(m==0?65504:0):(1+m/1024.0)*Math.Pow(2,e-15);
   t[i]=(float)((i&0x8000)!=0?-v:v);
  }
  return t;
 }
 public static byte Encode(double v){
  if(!(v>0))return 0;if(v>=1)return 255;
  return (byte)(255*(v<=.0031308?v*12.92:1.055*Math.Pow(v,1/2.4)-.055)+.5);
 }
 // from: half-float RGBA. to: 8-bit BGRA. Video uses quick, which clips each channel instead of rolling off.
 public void Convert(byte* from,int fromStride,byte* to,int toStride,int w,int h,bool quick){
  bool scene=false;
  if(!quick){
   // A stray highlight should not dim a whole page, but a picture that is really HDR deserves its detail.
   int over=0;ushort limit=1;while(limit<0x7BFF&&half[limit]<=white*1.03f)limit++;
   Parallel.For(0,h,y=>{
    ushort* s=(ushort*)(from+(long)y*fromStride);int n=0;
    for(int x=0;x<w;x++,s+=4)if(s[0]>=limit&&s[0]<0x8000||s[1]>=limit&&s[1]<0x8000||s[2]>=limit&&s[2]<0x8000)n++;
    if(n>0)Interlocked.Add(ref over,n);
   });
   scene=over>(long)w*h/100;
  }
  Parallel.For(0,h,y=>{
   ushort* s=(ushort*)(from+(long)y*fromStride);byte* d=to+(long)y*toStride;
   for(int x=0;x<w;x++,s+=4,d+=4){
    d[3]=255;
    float top=quick?0:Math.Max(half[s[0]],Math.Max(half[s[1]],half[s[2]]))/white;
    if(top<=(scene?Knee:1)){d[0]=exact[s[2]];d[1]=exact[s[1]];d[2]=exact[s[0]];continue;}
    double r=half[s[0]]/white,g=half[s[1]]/white,b=half[s[2]]/white;
    double level=scene?Roll(top):1,scale=level/top,pale=1-1/(1+.12*Math.Max(0,top-1)); // very bright colours drift to white
    d[0]=Encode(Fade(b*scale,level,pale));d[1]=Encode(Fade(g*scale,level,pale));d[2]=Encode(Fade(r*scale,level,pale));
   }
  });
 }
 const float Knee=.7f;
 static double Roll(double v){double x=(v-Knee)/(1-Knee);return Knee+(1-Knee)*(1-Math.Exp(-x));}
 static double Fade(double v,double to,double t){return v+(to-v)*t;}
}

static unsafe class Shot {
 public static string Trace=""; // how the last capture was made, for the self-test
 [DllImport("magnification.dll")] static extern bool MagInitialize();
 [DllImport("magnification.dll")] static extern bool MagShowSystemCursor(bool show);
 [DllImport("dwmapi.dll")] static extern int DwmFlush();
 static bool ready;
 // The area is in physical screen pixels and may span monitors. The pointer is hidden for the moment it takes, and
 // Windows brings it back by itself should the program ever stop part way.
 public static Bitmap Take(Rectangle area){
  bool hidden=false;
  try{if(!ready)ready=MagInitialize();hidden=ready&&MagShowSystemCursor(false);if(hidden){DwmFlush();DwmFlush();}}catch(DllNotFoundException){}
  try{return Copy(area);}finally{if(hidden)MagShowSystemCursor(true);}
 }
 public static Bitmap Copy(Rectangle area){
  Trace="";
  var b=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb);
  var missing=new Region(area);
  try{
   foreach(var s in Source.Open(area))using(s){
    bool got=false;for(int i=0;i<12&&!(got=s.Next(50));i++){}
    if(!got){Trace+="no frame; ";continue;}
    var part=Rectangle.Intersect(area,s.Bounds);
    var lk=b.LockBits(new Rectangle(part.X-area.X,part.Y-area.Y,part.Width,part.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
    try{Read(s,part,(byte*)lk.Scan0,lk.Stride,false);}finally{b.UnlockBits(lk);}
    missing.Exclude(part);Trace+=(s.Hdr?"HDR white "+s.White:"SDR")+"; ";
   }
  }catch(Exception ex){Trace+=ex.Message+"; ";}
  // Anything not covered, such as a rotated monitor, is copied the ordinary way.
  using(var g=Graphics.FromImage(b))using(missing)using(var m=new System.Drawing.Drawing2D.Matrix())
   foreach(RectangleF f in missing.GetRegionScans(m)){
    var r=Rectangle.Round(f);Trace+="plain copy; ";
    g.CopyFromScreen(r.X,r.Y,r.X-area.X,r.Y-area.Y,r.Size);
   }
  return b;
 }
 [ThreadStatic] static Tone tone;[ThreadStatic] static float toneWhite;
 public static void Read(Source s,Rectangle part,byte* to,int stride,bool quick){
  int x=part.X-s.Bounds.X,y=part.Y-s.Bounds.Y;
  if(s.Hdr){
   if(tone==null||toneWhite!=s.White){tone=new Tone(s.White);toneWhite=s.White;}
   tone.Convert(s.Data+(long)y*s.Stride+x*8,s.Stride,to,stride,part.Width,part.Height,quick);return;
  }
  byte* from=s.Data+(long)y*s.Stride+x*4;int step=s.Stride,w=part.Width;
  Parallel.For(0,part.Height,i=>{
   int* a=(int*)(from+(long)i*step),b=(int*)(to+(long)i*stride);
   for(int k=0;k<w;k++)b[k]=a[k]|unchecked((int)0xFF000000);
  });
 }
}
