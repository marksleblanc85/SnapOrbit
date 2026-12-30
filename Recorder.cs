using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Records an area to an H.264 MP4 using the encoder built into Windows, on the graphics card where there is one.
unsafe class Recorder {
 [DllImport("mfplat.dll")] static extern int MFStartup(int version,int flags);
 [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr a,int size);
 [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
 [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr s);
 [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int size,out IntPtr b);
 [DllImport("mfreadwrite.dll",CharSet=CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string path,IntPtr stream,IntPtr attributes,out IntPtr writer);
 [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
 [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
 [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSOR c);
 [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out ICON info);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
 [StructLayout(LayoutKind.Sequential)] struct CURSOR{public int size,flags;public IntPtr handle;public Point at;}
 [StructLayout(LayoutKind.Sequential)] struct ICON{public bool icon;public int x,y;public IntPtr mask,color;}

 public readonly string Path;public readonly Rectangle Area;public Bitmap First;public string Error;
 public int Frames;public double Seconds{get{return clock.Elapsed.TotalSeconds;}}
 readonly int fps;readonly bool pointer;readonly Action<Recorder> done;
 readonly Stopwatch clock=new Stopwatch();readonly Thread thread;
 volatile bool stop;Shared surface;bool apart; // whether the pointer has to be added by us

 public Recorder(Rectangle area,string path,int fps,bool pointer,Action<Recorder> done){
  area.Width&=~1;area.Height&=~1; // video sizes must be even
  Area=area;Path=path;this.fps=fps;this.pointer=pointer;this.done=done;
  thread=new Thread(Run){IsBackground=false,Name="Recorder"};
 }
 public void Start(){thread.Start();}
 public void Stop(){stop=true;}
 public void Wait(){stop=true;thread.Join(8000);}

 void Run(){
  bool writing=false;timeBeginPeriod(1);
  try{writing=Record();}
  catch(Exception ex){Error=ex.Message;}
  timeEndPeriod(1);clock.Stop();
  if(!writing||Error!=null&&Frames==0)try{File.Delete(Path);}catch(IOException){}catch(UnauthorizedAccessException){}
  done(this);
 }
 static void Set(IntPtr t,string key,int v){Guid k=new Guid(key);Com.Ok(Com.Call(t,21,(IntPtr)(&k),(IntPtr)v));}
 static void Set(IntPtr t,string key,int high,int low){Guid k=new Guid(key);Com.Ok(Com.Call(t,22,(IntPtr)(&k),(IntPtr)((long)high<<32|(uint)low)));}
 static void Set(IntPtr t,string key,string v){Guid k=new Guid(key),g=new Guid(v);Com.Ok(Com.Call(t,24,(IntPtr)(&k),(IntPtr)(&g)));}
 IntPtr Kind(string subtype){
  IntPtr t;Com.Ok(MFCreateMediaType(out t));
  Set(t,"48eba18e-f8c9-4687-bf11-0a74c9f96a8f","73646976-0000-0010-8000-00aa00389b71");
  Set(t,"f7e34c9a-42e8-4714-b74b-cb29d72c35e5",subtype);
  Set(t,"1652c33d-d6b2-4012-b834-72030849a37d",Area.Width,Area.Height);
  Set(t,"c459a2e8-3d2c-4e44-b132-fee5156c7bb0",fps,1);
  Set(t,"c6376a1e-8d0a-4027-be45-6d9a0ad39bb6",1,1);
  Set(t,"e2724bb8-e676-4806-b4b2-a8d6efb44ccd",2);  // whole frames
  Set(t,"3e23d450-2c75-4d25-a00e-b91670d12327",1);  // BT.709 colour throughout, so players do not guess
  Set(t,"dbfbe4d7-0740-4ee0-8192-850ab0e21935",2);
  Set(t,"5fb0fce9-be5c-4935-a811-ec838f8eed93",5);
  Set(t,"c21b8ee5-b956-4071-8daf-325edf5cab11",2);
  return t;
 }
 bool Record(){
  int w=Area.Width,h=Area.Height;
  if(w<64||h<64)throw new Exception("Choose a larger area to record.");
  Com.Ok(MFStartup(0x20070,0));
  IntPtr attributes=IntPtr.Zero,writer=IntPtr.Zero,output=IntPtr.Zero,input=IntPtr.Zero;
  var sources=new List<Source>();surface=new Shared(w,h);var frame=surface.Picture;
  try{
   Com.Ok(MFCreateAttributes(out attributes,2));Set(attributes,"a634a91c-822b-41b9-a494-4de4643612b0",1);
   Com.Ok(MFCreateSinkWriterFromURL(Path,IntPtr.Zero,attributes,out writer));
   output=Kind("34363248-0000-0010-8000-00aa00389b71");
   Set(output,"20332624-fb0d-4d9e-bd0d-cbf6786c102e",(int)Math.Min(60e6,Math.Max(4e6,(double)w*h*fps*.11)));
   int stream=0;Com.Ok(Com.Call(writer,3,output,(IntPtr)(&stream)));
   input=Kind("3231564e-0000-0010-8000-00aa00389b71");
   Com.Ok(Com.Call(writer,4,(IntPtr)stream,input,IntPtr.Zero));
   Com.Ok(Com.Call(writer,5));

   sources=Source.Open(Area);
   if(sources.Count==0)throw new Exception("Windows would not let the screen be recorded.");
   bool primed=false;for(int i=0;i<12&&!primed;i++)primed=Pull(sources,frame,50);
   First=new Bitmap(frame);
   clock.Start();long n=0;
   while(!stop){
    Pull(sources,frame,0);
    Write(writer,stream,frame,n);Frames++;
    long next=Math.Max(n+1,(long)(clock.Elapsed.TotalSeconds*fps)); // skip ahead if the computer cannot keep up
    int rest;while(!stop&&(rest=(int)(next*1000.0/fps-clock.Elapsed.TotalMilliseconds))>0)Thread.Sleep(Math.Min(rest,20));
    n=next;
   }
   clock.Stop();
   Com.Ok(Com.Call(writer,11));
   return Frames>0;
  }finally{
   foreach(var s in sources)s.Dispose();surface.Dispose();
   Com.Free(ref input);Com.Free(ref output);Com.Free(ref writer);Com.Free(ref attributes);
  }
 }
 bool Pull(List<Source> sources,Bitmap frame,int wait){
  bool any=false;
  foreach(var s in sources){
   bool fresh=s.Next(wait);if(s.Bounds.Contains(Cursor.Position))apart=s.PointerApart;
   if(!fresh)continue;any=true;
   var part=Rectangle.Intersect(Area,s.Bounds);
   var d=frame.LockBits(new Rectangle(part.X-Area.X,part.Y-Area.Y,part.Width,part.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
   try{Shot.Read(s,part,(byte*)d.Scan0,d.Stride,true);}finally{frame.UnlockBits(d);}
  }
  return any;
 }
 void Write(IntPtr writer,int stream,Bitmap frame,long n){
  int w=Area.Width,h=Area.Height,size=w*h*3/2;
  Rectangle under=Rectangle.Empty;Bitmap saved=pointer&&apart?DrawPointer(frame,out under):null;
  IntPtr buffer=IntPtr.Zero,sample=IntPtr.Zero;
  try{
   Com.Ok(MFCreateMemoryBuffer(size,out buffer));
   IntPtr data;Com.Ok(Com.Call(buffer,3,(IntPtr)(&data),IntPtr.Zero,IntPtr.Zero));
   var d=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
   try{ToNv12((byte*)d.Scan0,d.Stride,(byte*)data,w,h);}finally{frame.UnlockBits(d);}
   Com.Call(buffer,4);Com.Ok(Com.Call(buffer,6,(IntPtr)size));
   Com.Ok(MFCreateSample(out sample));Com.Ok(Com.Call(sample,42,buffer));
   Com.Ok(Com.Call(sample,36,(IntPtr)(n*10000000/fps)));Com.Ok(Com.Call(sample,38,(IntPtr)(10000000/fps)));
   Com.Ok(Com.Call(writer,6,(IntPtr)stream,sample));
  }finally{
   Com.Free(ref sample);Com.Free(ref buffer);
   if(saved!=null)using(saved)using(var g=Graphics.FromImage(frame)){g.CompositingMode=CompositingMode.SourceCopy;g.DrawImage(saved,under,0,0,under.Width,under.Height,GraphicsUnit.Pixel);}
  }
 }
 // The pointer is not part of the screen picture, so it is drawn on and then taken off again.
 Bitmap DrawPointer(Bitmap frame,out Rectangle box){
  box=Rectangle.Empty;var c=new CURSOR{size=Marshal.SizeOf(typeof(CURSOR))};ICON i;
  if(!GetCursorInfo(ref c)||(c.flags&1)==0||!GetIconInfo(c.handle,out i))return null;
  if(i.mask!=IntPtr.Zero)DeleteObject(i.mask);if(i.color!=IntPtr.Zero)DeleteObject(i.color);
  int px=c.at.X-Area.X-i.x,py=c.at.Y-Area.Y-i.y;
  box=Rectangle.Intersect(new Rectangle(px,py,128,128),new Rectangle(Point.Empty,Area.Size));
  if(box.IsEmpty)return null;
  var saved=frame.Clone(box,PixelFormat.Format32bppRgb);
  surface.Pointer(c.handle,px,py);
  return saved;
 }
 public static void ToNv12(byte* from,int stride,byte* to,int w,int h){
  byte* chroma=to+(long)w*h;
  Parallel.For(0,h/2,j=>{
   byte* a=from+(long)2*j*stride,b=a+stride;byte* ya=to+(long)2*j*w,yb=ya+w,uv=chroma+(long)j*w;
   for(int x=0;x<w;x+=2,a+=8,b+=8){
    ya[x]=Y(a);ya[x+1]=Y(a+4);yb[x]=Y(b);yb[x+1]=Y(b+4);
    int B=a[0]+a[4]+b[0]+b[4],G=a[1]+a[5]+b[1]+b[5],R=a[2]+a[6]+b[2]+b[6];
    uv[x]=(byte)((-26*R-86*G+112*B+512>>10)+128);uv[x+1]=(byte)((112*R-102*G-10*B+512>>10)+128);
   }
  });
 }
 static byte Y(byte* p){return (byte)((47*p[2]+157*p[1]+16*p[0]+128>>8)+16);}
}

// What is on screen while recording: an outline around the area and a small timer that stops it. Neither is recorded.
class RecordingBar:Layered {
 readonly Recorder recorder;readonly Action stop;readonly Outline outline;
 readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=250};
 readonly float s;bool hot,ending;
 public RecordingBar(Recorder r,bool whole,Action stop):base(false){
  recorder=r;this.stop=stop;Cursor=Cursors.Hand;
  var mid=new Point(r.Area.X+r.Area.Width/2,r.Area.Y+r.Area.Height/2);s=Draw.Scale(mid);
  if(!whole){outline=new Outline(r.Area,s);}
  Unseen();Render(mid);Raise();
  tick.Tick+=(o,e)=>Render(mid);tick.Start();
 }
 void Render(Point mid){
  int w=(int)(132*s),h=(int)(46*s);Canvas(w,h);
  G.ResetTransform();G.Clear(Color.Transparent);Draw.Smooth(G);G.ScaleTransform(s,s);
  var box=new RectangleF(6,5,120,34);Draw.Shadow(G,box,17,5,.3);
  using(var p=Draw.Round(box,17))using(var f=new SolidBrush(Color.FromArgb(hot?250:235,34,34,36)))using(var e=new Pen(Color.FromArgb(50,255,255,255))){G.FillPath(f,p);G.DrawPath(e,p);}
  using(var red=new SolidBrush(Color.FromArgb(255,69,58)))using(var p=Draw.Round(new RectangleF(20,15.5f,13,13),3))G.FillPath(red,p);
  int t=(int)recorder.Seconds;
  using(var p=Draw.Words(ending?"Saving…":t/60+":"+(t%60).ToString("00"),15,true))using(var m=new Matrix(1,0,0,1,ending?44:48,11.5f))using(var f=new SolidBrush(Color.White)){p.Transform(m);G.FillPath(f,p);}
  var a=Desk.Work(mid);
  Present(new Point(a.X+(a.Width-w)/2,a.Bottom-h-(int)(10*s)),1,Rectangle.Empty);
 }
 public void Ending(){ending=true;}
 protected override void OnMouseEnter(EventArgs e){hot=true;}
 protected override void OnMouseLeave(EventArgs e){hot=false;}
 protected override void OnMouseUp(MouseEventArgs e){if(e.Button==MouseButtons.Left)stop();}
 protected override void Dispose(bool d){if(d){tick.Dispose();if(outline!=null)outline.Dispose();}base.Dispose(d);}

 class Outline:Layered {
  public Outline(Rectangle area,float s):base(true){
   Unseen();int t=Math.Max(2,(int)(2*s));var r=Rectangle.Inflate(area,t,t);
   Canvas(r.Width,r.Height);G.Clear(Color.Transparent);
   using(var b=new SolidBrush(Color.FromArgb(220,255,69,58))){
    G.FillRectangle(b,0,0,r.Width,t);G.FillRectangle(b,0,r.Height-t,r.Width,t);G.FillRectangle(b,0,0,t,r.Height);G.FillRectangle(b,r.Width-t,0,t,r.Height);
   }
   Present(r.Location,1,Rectangle.Empty);Raise();
  }
 }
}
