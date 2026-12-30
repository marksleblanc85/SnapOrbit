using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[StructLayout(LayoutKind.Sequential)] struct RECT{public int l,t,r,b;public Rectangle Box{get{return Rectangle.FromLTRB(l,t,r,b);}}}

// A see-through window that never takes focus. Everything SnapOrbit shows on screen is one of these.
unsafe class Layered:Form {
 [StructLayout(LayoutKind.Sequential)] struct BMI{public int size,w,h;public short planes,bits;public int comp,img,xp,yp,used,imp,pad;}
 [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend{public byte op,flags,opacity,format;}
 [StructLayout(LayoutKind.Sequential)] struct ULW{public int size;public IntPtr dst;public Point* at;public Size* extent;public IntPtr src;public Point* from;public int key;public Blend* blend;public int flags;public RECT* dirty;}
 [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BMI info,uint use,out IntPtr bits,IntPtr sec,uint off);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("user32.dll")] static extern bool UpdateLayeredWindowIndirect(IntPtr w,ref ULW info);
 [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr w,uint how);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int cx,int cy,uint flags);

 protected Graphics G;
 Bitmap surface;IntPtr dc,bits,old;
 readonly bool through;
 protected Layered(bool through){
  this.through=through;
  FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;Text="SnapOrbit overlay";
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x08080088|(through?0x20:0);return c;}}
 protected override void WndProc(ref Message m){
  if(m.Msg==0x21){m.Result=new IntPtr(3);return;} // a click never takes focus from the app in use
  base.WndProc(ref m);
 }
 // Keeps this window out of screenshots and recordings.
 public static bool Reveal; // /visible: let them be photographed, for testing and for pictures in the README
 protected void Unseen(){if(!Reveal)SetWindowDisplayAffinity(Handle,0x11);}
 protected void Canvas(int w,int h){
  if(surface!=null&&surface.Width==w&&surface.Height==h)return;
  DropCanvas();
  var info=new BMI{size=40,w=w,h=-h,planes=1,bits=32};IntPtr data;
  dc=CreateCompatibleDC(IntPtr.Zero);bits=CreateDIBSection(dc,ref info,0,out data,IntPtr.Zero,0);old=SelectObject(dc,bits);
  surface=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,data);G=Graphics.FromImage(surface);
 }
 protected void DropCanvas(){
  if(surface==null)return;
  G.Dispose();surface.Dispose();surface=null;G=null;SelectObject(dc,old);DeleteObject(bits);DeleteDC(dc);
 }
 protected void Present(Point at,double opacity,Rectangle dirty){
  if(surface==null||IsDisposed)return;
  G.Flush(FlushIntention.Sync);
  Point zero=Point.Empty;Size size=surface.Size;var blend=new Blend{opacity=(byte)Math.Round(255*Math.Max(0,Math.Min(1,opacity))),format=1};
  RECT r=new RECT{l=dirty.Left,t=dirty.Top,r=dirty.Right,b=dirty.Bottom};
  var u=new ULW{at=&at,extent=&size,src=dc,from=&zero,blend=&blend,flags=2,dirty=dirty.IsEmpty?null:&r};
  u.size=Marshal.SizeOf(typeof(ULW));
  UpdateLayeredWindowIndirect(Handle,ref u);
 }
 protected void Raise(){Show();SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);}
 protected override void Dispose(bool d){DropCanvas();base.Dispose(d);}
}

// A picture that both drawing systems share. Drawing a pointer through Graphics.GetHdc would blend it with black.
class Shared:IDisposable {
 [StructLayout(LayoutKind.Sequential)] struct BMI{public int size,w,h;public short planes,bits;public int comp,img,xp,yp,used,imp,pad;}
 [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BMI info,uint use,out IntPtr bits,IntPtr sec,uint off);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern bool GdiFlush();
 [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr icon,int w,int h,int step,IntPtr brush,int flags);
 public readonly Bitmap Picture;readonly IntPtr dc,bits,old;
 public Shared(int w,int h){
  var info=new BMI{size=40,w=w,h=-h,planes=1,bits=32};IntPtr data;
  dc=CreateCompatibleDC(IntPtr.Zero);bits=CreateDIBSection(dc,ref info,0,out data,IntPtr.Zero,0);old=SelectObject(dc,bits);
  Picture=new Bitmap(w,h,w*4,PixelFormat.Format32bppRgb,data);
 }
 public void Pointer(IntPtr icon,int x,int y){DrawIconEx(dc,x,y,icon,0,0,0,IntPtr.Zero,3);GdiFlush();}
 public void Dispose(){Picture.Dispose();SelectObject(dc,old);DeleteObject(bits);DeleteDC(dc);}
}

// Everything that moves is stepped once per display refresh, and nothing runs while all is still.
static class Motion {
 [StructLayout(LayoutKind.Sequential)] struct MSG{public IntPtr h;public uint m;public IntPtr w,l;public uint t;public int x,y;}
 [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m,IntPtr h,uint a,uint b,uint remove);
 [DllImport("dwmapi.dll")] public static extern int DwmFlush();
 [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint p,out int value,uint f);
 static readonly List<Func<double,bool>> moving=new List<Func<double,bool>>();
 static readonly Stopwatch clock=Stopwatch.StartNew();
 static double last;static bool hooked;
 public static bool Reduced{get{int on;return SystemParametersInfo(0x1042,0,out on,0)&&on==0;}}
 public static void Run(Func<double,bool> step){
  if(!hooked){hooked=true;Application.Idle+=Idle;}
  if(moving.Count==0)last=clock.Elapsed.TotalSeconds-.008;
  if(!moving.Contains(step))moving.Add(step);
 }
 static void Idle(object s,EventArgs e){
  MSG m;
  while(moving.Count>0&&!PeekMessage(out m,IntPtr.Zero,0,0,0)){
   double t=clock.Elapsed.TotalSeconds,dt=Math.Min(.05,t-last);last=t;
   foreach(var f in moving.ToArray())if(!f(dt))moving.Remove(f);
   if(moving.Count>0&&DwmFlush()!=0)Thread.Sleep(8);
  }
 }
 public static bool Ease(ref float v,float to,double dt,double tau){
  if(v==to)return false;
  v+=(to-v)*(float)(1-Math.Exp(-dt/tau));if(Math.Abs(to-v)<.004f)v=to;
  return true;
 }
}

// Watches the mouse and keyboard while the selector or wheel is up, and only then. Handlers return true to keep the
// input from reaching other programs, which is what lets an open menu stay open while you snip it.
static class Input {
 public delegate bool MouseEvent(int message,Point at,int delta);
 public delegate bool KeyEvent(Keys key,bool down);
 delegate IntPtr Hook(int code,IntPtr w,IntPtr l);
 [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,Hook h,IntPtr module,uint thread);
 [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr w,IntPtr l);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
 [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,IntPtr extra);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 static MouseEvent mouse;static KeyEvent keys;static IntPtr mouseHook,keyHook;
 static readonly Hook onMouse=Mouse,onKey=Key; // kept, or the garbage collector would take them
 public static void Watch(MouseEvent m,KeyEvent k){
  Stop();mouse=m;keys=k;IntPtr self=GetModuleHandle(null);
  mouseHook=SetWindowsHookEx(14,onMouse,self,0);keyHook=SetWindowsHookEx(13,onKey,self,0);
 }
 public static void Stop(){
  if(mouseHook!=IntPtr.Zero)UnhookWindowsHookEx(mouseHook);if(keyHook!=IntPtr.Zero)UnhookWindowsHookEx(keyHook);
  mouseHook=keyHook=IntPtr.Zero;mouse=null;keys=null;
 }
 static IntPtr Mouse(int code,IntPtr w,IntPtr l){
  if(code>=0&&mouse!=null&&mouse((int)w,new Point(Marshal.ReadInt32(l),Marshal.ReadInt32(l,4)),Marshal.ReadInt32(l,8)>>16))return new IntPtr(1);
  return CallNextHookEx(IntPtr.Zero,code,w,l);
 }
 static IntPtr Key(int code,IntPtr w,IntPtr l){
  if(code>=0&&keys!=null){int m=(int)w;if(keys((Keys)Marshal.ReadInt32(l),m==0x100||m==0x104))return new IntPtr(1);}
  return CallNextHookEx(IntPtr.Zero,code,w,l);
 }
 public static bool Down(Keys k){return (GetAsyncKeyState((int)k)&0x8000)!=0;}
 // Alt+Shift by itself switches the input language, and Alt by itself opens a window's menu. A key that means
 // nothing, tapped while they are held, stops Windows reading our shortcut as either.
 public static void Disarm(){keybd_event(0xE8,0,0,IntPtr.Zero);keybd_event(0xE8,0,2,IntPtr.Zero);}
}

// The monitors. A stage stands in for them when clips are recorded, so nothing outside it is shown or captured.
static class Desk {
 public static Rectangle Stage;
 public static Rectangle All{get{return Stage.IsEmpty?SystemInformation.VirtualScreen:Stage;}}
 public static Rectangle Bounds(Point p){return Stage.IsEmpty?Screen.FromPoint(p).Bounds:Stage;}
 public static Rectangle Work(Point p){return Stage.IsEmpty?Screen.FromPoint(p).WorkingArea:Stage;}
 // The main one last, so it is the one shown and copied.
 public static List<Rectangle> Each(){
  var l=new List<Rectangle>();if(!Stage.IsEmpty){l.Add(Stage);return l;}
  foreach(var s in Screen.AllScreens)if(!s.Primary)l.Add(s.Bounds);
  l.Add(Screen.PrimaryScreen.Bounds);return l;
 }
}

static class Draw {
 public static RectangleF Grown(this RectangleF r,float by){r.Width+=2*by;r.Height+=2*by;return r;}
 [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p,uint flags);
 [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
 public static float Scale(Point p){uint x=96,y;try{if(GetDpiForMonitor(MonitorFromPoint(p,2),0,out x,out y)!=0)x=96;}catch(Exception){x=96;}return x/96f;}
 public static void Smooth(Graphics g){g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.InterpolationMode=InterpolationMode.HighQualityBicubic;}
 public static Color Fade(Color c,double a){return Color.FromArgb((int)Math.Round(255*Math.Max(0,Math.Min(1,a))),c);}
 public static Color Mix(Color a,Color b,double t){t=Math.Max(0,Math.Min(1,t));return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
 public static GraphicsPath Round(RectangleF r,float c){
  var p=new GraphicsPath();float d=Math.Max(.1f,Math.Min(2*c,Math.Min(r.Width,r.Height)));
  p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 public static GraphicsPath Words(string text,float size,bool strong){
  var p=new GraphicsPath(FillMode.Winding);
  using(var f=new FontFamily(strong?"Segoe UI Semibold":"Segoe UI"))p.AddString(text,f,0,size,PointF.Empty,StringFormat.GenericTypographic);
  return p;
 }
 // A soft shadow. Outlines from well inside the box to well outside it add up to the same falloff as a blur.
 public static void Shadow(Graphics g,RectangleF r,float corner,float reach,double strength){
  int n=Math.Max(16,(int)(reach*1.2f));double total=0;
  for(int i=0;i<n;i++)total+=Math.Sin(Math.PI*(i+.5)/n);
  for(int i=0;i<n;i++){
   float t=(i+.5f)/n,o=reach*(1-1.7f*t);var q=new RectangleF(r.X-o,r.Y-o+reach*.3f,r.Width+2*o,r.Height+2*o);
   if(q.Width<=0||q.Height<=0)continue;
   using(var p=Round(q,Math.Max(corner,corner+reach*.7f+o)))using(var b=new SolidBrush(Fade(Color.Black,strength*Math.Sin(Math.PI*t)/total)))g.FillPath(b,p);
  }
 }
}
