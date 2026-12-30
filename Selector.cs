using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// The crosshair, the adjustable box and the window picker. Sizes, colours and drag rules follow spec/macos-screenshot-spec.md.
// From the shortcut the screen stays live and undimmed and letting go captures. From the wheel the box stays put, with
// handles, until Capture is pressed.
class Selector:Layered {
 [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICON info);
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
 [StructLayout(LayoutKind.Sequential)] struct ICON{public bool icon;public int x,y;public IntPtr mask,color;}

 public Action<Rectangle> Area;public Action<Win> Window;public Action Began,Changed;
 public bool Picking; // choosing a window rather than an area
 public bool Editing; // the box stays until Capture is pressed
 public bool Dragging;
 public Rectangle Box{get;private set;}
 public bool Alt{get{return drag.Alt;}}
 Rectangle all,painted,hint;Point at,off;bool queued,moving;int grip=-1;
 Win over;List<Win> windows=new List<Win>();int listed;
 readonly HashSet<Keys> stale=new HashSet<Keys>(); // still down from the shortcut itself, so not yet a request for anything
 bool space;readonly Drag drag=new Drag();
 Cursor cross,camera;IntPtr crossIcon,cameraIcon;Color tint;

 public Selector():base(false){}
 void Start(){
  all=Desk.All;at=Cursor.Position;Dragging=space=moving=false;over=null;hint=Rectangle.Empty;listed=0;grip=-1;drag.Reset();
  stale.Clear();foreach(var k in new[]{Keys.LShiftKey,Keys.RShiftKey,Keys.LMenu,Keys.RMenu})if(Input.Down(k))stale.Add(k);
  // The text highlight colour, or the Mac's own when Windows' has never been changed.
  tint=SystemColors.Highlight;if(tint.R==0&&tint.G==120&&tint.B==215)tint=Color.FromArgb(135,185,231);
  MakeCursors(Draw.Scale(at));Canvas(all.Width,all.Height);
 }
 public void Begin(bool picking){Start();Choose(picking);Up();}
 public void Edit(Rectangle box){
  if(!Visible)Start();
  if(box.IsEmpty){var b=Desk.Bounds(at);box=new Rectangle(b.X+b.Width/4,b.Y+b.Height/4,b.Width/2,b.Height/2);}
  Editing=true;Picking=false;over=null;hint=Rectangle.Empty;Box=box;Changed();Aim();Whole();if(!Visible)Up();
 }
 void Up(){Raise();Cursor.Position=at;} // Windows only looks for a new pointer shape when the mouse moves
 public void Choose(bool picking){Editing=false;Picking=picking;Cursor=picking?camera:cross;over=null;listed=0;Look();Whole();}
 public void End(){Hide();DropCanvas();windows.Clear();Editing=false;}
 // Shows where a repeat of the last area would be.
 public void Hint(Rectangle r){if(hint!=r){hint=r;Ask();}}

 public void Mouse(int m,Point p){
  at=new Point(Math.Max(all.Left,Math.Min(all.Right-1,p.X)),Math.Max(all.Top,Math.Min(all.Bottom-1,p.Y)));
  if(m==0x200){
   if(Dragging){drag.To(new Point(at.X+off.X,at.Y+off.Y),space||moving,moving?all:Rectangle.Empty);if(Editing){Box=Chosen();Changed();}}
   else if(Editing)Aim();
   Look();Ask();
  }else if(m==0x201){
   if(Picking){Look();if(over!=null){var w=over;Window(w);}return;}
   hint=Rectangle.Empty;off=Point.Empty;moving=false;grip=Editing?Grip(at):-1;
   if(grip>=0){
    // The opposite corner stays where it is; a handle on an edge moves only that edge.
    int gx=grip%3,gy=grip/3,l=Box.Left,r=Box.Right-1,t=Box.Top,b=Box.Bottom-1;
    drag.Begin(new Point(gx==0?r:l,gy==0?b:t),new Point(gx==0?l:r,gy==0?t:b),gx==1?2:gy==1?1:0);
   }else if(Editing&&Box.Contains(at)){moving=true;drag.Begin(Box.Location,new Point(Box.Right-1,Box.Bottom-1),0);}
   else drag.Begin(at,at,0);
   off=new Point(drag.Current.X-at.X,drag.Current.Y-at.Y);
   Dragging=true;if(!Editing)Began();else{Box=Chosen();Changed();}Ask();
  }else if(m==0x202&&Dragging){
   var r=Chosen();Dragging=moving=false;grip=-1;bool small=r.Width<4&&r.Height<4;
   if(!Editing){Area(small?Rectangle.Empty:r);return;}
   Box=small?Rectangle.Empty:r;Changed();Aim();Ask();
  }
 }
 // Space moves the box while dragging and otherwise swaps between area and window.
 public bool Key(Keys k,bool down){
  // A press of a key that is already up means its release came before we were listening.
  if(stale.Contains(k)){if(down&&Input.Down(k))return false;stale.Remove(k);if(!down)return false;}
  if(k==Keys.Space){if(down&&!space&&!Dragging&&!Editing)Choose(!Picking);space=down;return true;}
  if(k==Keys.LShiftKey||k==Keys.RShiftKey){drag.Shift=down;return true;} // only later movement is affected, so nothing jumps
  if(k==Keys.LMenu||k==Keys.RMenu){drag.Alt=down;return true;}
  if(k==Keys.Delete&&Editing){if(down&&!Dragging){Box=Rectangle.Empty;Changed();Aim();Ask();}return true;}
  return false;
 }
 Rectangle Chosen(){return Rectangle.Intersect(drag.Box,all);}
 // Handles are numbered left to right, top to bottom; 4 would be the middle.
 Point GripAt(int i){return new Point(i%3==0?Box.Left:i%3==1?Box.Left+Box.Width/2:Box.Right-1,i/3==0?Box.Top:i/3==1?Box.Top+Box.Height/2:Box.Bottom-1);}
 int Grip(Point p){
  if(Box.IsEmpty)return -1;double best=9*Draw.Scale(p);int found=-1;
  for(int i=0;i<9;i++){if(i==4)continue;var g=GripAt(i);double d=Math.Sqrt((g.X-p.X)*(g.X-p.X)+(g.Y-p.Y)*(g.Y-p.Y));if(d<=best){best=d;found=i;}}
  return found;
 }
 void Aim(){
  int g=Grip(at);
  Cursor=g==0||g==8?Cursors.SizeNWSE:g==2||g==6?Cursors.SizeNESW:g==1||g==7?Cursors.SizeNS:g==3||g==5?Cursors.SizeWE:!Box.IsEmpty&&Box.Contains(at)?Cursors.SizeAll:cross;
 }
 void Look(){
  if(!Picking)return;
  if(Environment.TickCount-listed>250){windows=Win.List();listed=Environment.TickCount;}
  over=windows.Find(w=>w.Box.Contains(at));
 }
 void Ask(){if(!queued&&IsHandleCreated){queued=true;BeginInvoke((Action)delegate{queued=false;Paint();});}}
 void Whole(){painted=all;Paint();}
 new void Paint(){
  if(G==null)return;
  float s=Draw.Scale(at);int one=Math.Max(1,(int)s);
  Rectangle r=Editing?Box:Dragging?Chosen():Picking?(over==null?Rectangle.Empty:Rectangle.Intersect(over.Box,all)):hint;
  bool read=!Picking&&!Editing&&hint.IsEmpty;
  var tag=read?new Rectangle(at.X+(int)(7*s),at.Y+(int)(2*s),(int)(42*s),(int)(23*s)):Rectangle.Empty;
  if(tag.Right>all.Right)tag.X=at.X-(int)(8*s)-tag.Width;if(tag.Bottom>all.Bottom)tag.Y=at.Y-(int)(2*s)-tag.Height;
  var next=r.IsEmpty?Rectangle.Empty:Rectangle.Inflate(r,(int)(7*s),(int)(7*s));
  if(!tag.IsEmpty)next=next.IsEmpty?tag:Rectangle.Union(next,tag);
  var dirty=next.IsEmpty?painted:painted.IsEmpty?next:Rectangle.Union(painted,next);painted=next;
  dirty.Intersect(all);if(dirty.IsEmpty)return;
  dirty.Offset(-all.X,-all.Y);
  G.ResetTransform();G.SetClip(dirty);G.Clear(Editing?Color.FromArgb(128,0,0,0):Color.FromArgb(1,0,0,0)); // never quite clear, so it catches the pointer
  G.TranslateTransform(-all.X,-all.Y);G.SmoothingMode=SmoothingMode.None;G.PixelOffsetMode=PixelOffsetMode.Half;
  if(!r.IsEmpty){
   if(Editing){
    G.CompositingMode=CompositingMode.SourceCopy;using(var hole=new SolidBrush(Color.FromArgb(1,0,0,0)))G.FillRectangle(hole,r);G.CompositingMode=CompositingMode.SourceOver;
    using(var under=new Pen(Color.FromArgb(90,0,0,0),one))using(var dash=new Pen(Color.FromArgb(235,255,255,255),one){DashPattern=new[]{4f,4f}}){
     var e=new RectangleF(r.X+one/2f,r.Y+one/2f,Math.Max(0,r.Width-one),Math.Max(0,r.Height-one));G.DrawRectangle(under,e.X,e.Y,e.Width,e.Height);G.DrawRectangle(dash,e.X,e.Y,e.Width,e.Height);
    }
    Draw.Smooth(G);
    using(var f=new SolidBrush(Color.FromArgb(240,240,242)))using(var edge=new Pen(Color.FromArgb(120,0,0,0),s))for(int i=0;i<9;i++)if(i!=4){
     var g=GripAt(i);G.FillEllipse(f,g.X+.5f-4*s,g.Y+.5f-4*s,8*s,8*s);G.DrawEllipse(edge,g.X+.5f-4*s,g.Y+.5f-4*s,8*s,8*s);
    }
   }else{
    using(var f=new SolidBrush(Picking?Color.FromArgb(128,tint):Color.FromArgb(64,135,135,135)))G.FillRectangle(f,r);
    if(!Picking)using(var white=new SolidBrush(Color.White)){
     G.FillRectangle(white,r.X,r.Y,r.Width,one);G.FillRectangle(white,r.X,r.Bottom-one,r.Width,one);G.FillRectangle(white,r.X,r.Y,one,r.Height);G.FillRectangle(white,r.Right-one,r.Y,one,r.Height);
    }
   }
  }
  if(read){
   Word((Dragging?r.Width:at.X).ToString(),tag.X+one,tag.Y,s);Word((Dragging?r.Height:at.Y).ToString(),tag.X+one,tag.Y+9*s,s);
  }
  G.ResetClip();
  Present(all.Location,1,dirty);
 }
 // Black with a hard white shadow one point down and right.
 void Word(string t,float x,float y,float s){
  G.PixelOffsetMode=PixelOffsetMode.Default;G.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  using(var f=new Font("Segoe UI Semibold",Readout*s,GraphicsUnit.Pixel))using(var pale=new SolidBrush(Color.FromArgb(168,255,255,255)))using(var ink=new SolidBrush(Color.Black)){
   float one=Math.Max(1,(int)s);G.DrawString(t,f,pale,x+one,y+one,StringFormat.GenericTypographic);G.DrawString(t,f,ink,x,y,StringFormat.GenericTypographic);
  }
 }
 const float Readout=9;

 // ---- Pointers, from the Mac's own images
 void MakeCursors(float s){
  FreeCursors();
  int one=Math.Max(1,(int)Math.Round(s)),arm=(int)Math.Round(11*s),m=arm+one+one/2+1,n=2*m+1;
  using(var b=new Bitmap(n,n,PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(b)){
    int o=m-one/2;float c=o+one/2f,r=6*s;
    Draw.Smooth(g);
    using(var f=new SolidBrush(Color.FromArgb(38,47,47,47)))g.FillEllipse(f,c-r,c-r,2*r,2*r);
    using(var p=new Pen(Color.FromArgb(124,74,74,74),s))g.DrawEllipse(p,c-r,c-r,2*r,2*r);
    g.SmoothingMode=SmoothingMode.None;
    using(var halo=new SolidBrush(Color.FromArgb(48,255,255,255)))using(var both=new Region(new Rectangle(o-one,o-arm-one,3*one,2*arm+3*one))){both.Union(new Rectangle(o-arm-one,o-one,2*arm+3*one,3*one));g.FillRegion(halo,both);}
    g.CompositingMode=CompositingMode.SourceCopy;
    using(var ink=new SolidBrush(Color.FromArgb(191,0,0,0)))using(var mid=new SolidBrush(Color.FromArgb(69,52,52,52))){
     g.FillRectangle(ink,o,o-arm,one,2*arm+one);g.FillRectangle(ink,o-arm,o,2*arm+one,one);g.FillRectangle(mid,o,o,one,one);
    }
   }
   cross=ToCursor(b,m,m,out crossIcon);
  }
  using(var b=new Bitmap((int)Math.Ceiling(28*s),(int)Math.Ceiling(25*s),PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(b)){
    Draw.Smooth(g);g.ScaleTransform(s,s);
    Action<Color,float,float> body=(col,grow,dy)=>{
     using(var f=new SolidBrush(col))using(var p=new GraphicsPath(FillMode.Winding))using(var box=Draw.Round(new RectangleF(4-grow,5-grow+dy,20,13).Grown(grow),2+grow)){
      p.AddPath(box,false);p.AddPolygon(new[]{new PointF(8.6f-grow,5+dy),new PointF(10-grow*.7f,3-grow+dy),new PointF(18+grow*.7f,3-grow+dy),new PointF(19.4f+grow,5+dy)});g.FillPath(f,p);
     }
    };
    for(int i=3;i>0;i--)body(Color.FromArgb(28,0,0,0),1+i*.6f,.8f);
    body(Color.White,1.1f,0);body(Color.Black,0,0);
    using(var p=new Pen(Color.White,1.5f))g.DrawEllipse(p,14-4.25f,11.5f-4.25f,8.5f,8.5f);
    g.FillEllipse(Brushes.White,19.4f,5.9f,2,2);
   }
   camera=ToCursor(b,(int)(14*s),(int)(11*s),out cameraIcon);
  }
 }
 [StructLayout(LayoutKind.Sequential)] struct BMI{public int size,w,h;public short planes,bits;public int comp,img,xp,yp,used,imp,pad;}
 [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BMI info,uint use,out IntPtr bits,IntPtr sec,uint off);
 [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w,int h,uint planes,uint bits,byte[] data);
 // Built by hand because the usual conversion throws away partial transparency.
 static Cursor ToCursor(Bitmap b,int x,int y,out IntPtr made){
  int w=b.Width,h=b.Height;IntPtr bits;var info=new BMI{size=40,w=w,h=-h,planes=1,bits=32};
  var i=new ICON{icon=false,x=x,y=y,color=CreateDIBSection(IntPtr.Zero,ref info,0,out bits,IntPtr.Zero,0),mask=CreateBitmap(w,h,1,1,new byte[(w+15)/16*2*h])};
  var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  var a=new int[w*h];Marshal.Copy(d.Scan0,a,0,a.Length);b.UnlockBits(d);Marshal.Copy(a,0,bits,a.Length);
  made=CreateIconIndirect(ref i);DeleteObject(i.mask);DeleteObject(i.color);return new Cursor(made);
 }
 void FreeCursors(){
  if(cross==null)return;
  Cursor=Cursors.Default;cross.Dispose();camera.Dispose();DestroyIcon(crossIcon);DestroyIcon(cameraIcon);cross=null;
 }
 protected override void Dispose(bool d){if(d)FreeCursors();base.Dispose(d);}
}

// How a drag answers to Shift, Alt and Space: section 4 of the spec, step for step.
class Drag {
 public Point Anchor,Current;public bool Shift,Alt;
 int axis,edge; // 1 across only, 2 down only; edge is the same but fixed for the whole drag
 public void Reset(){Shift=Alt=false;axis=edge=0;}
 public void Begin(Point anchor,Point current,int edge){Anchor=anchor;Current=current;this.edge=edge;axis=0;}
 public Rectangle Box{get{return Rectangle.FromLTRB(Math.Min(Anchor.X,Current.X),Math.Min(Anchor.Y,Current.Y),Math.Max(Anchor.X,Current.X)+1,Math.Max(Anchor.Y,Current.Y)+1);}}
 public void To(Point p,bool move,Rectangle within){
  int dx=p.X-Current.X,dy=p.Y-Current.Y;
  if(edge!=0)axis=edge;
  else if(!Shift)axis=0;
  else if(axis==0){if(Math.Abs(dx)>Math.Abs(dy))axis=1;else if(Math.Abs(dy)>Math.Abs(dx))axis=2;}
  if(axis==1)dy=0;if(axis==2)dx=0;
  if(move){
   if(!within.IsEmpty){var b=Box;dx=Math.Max(within.Left-b.Left,Math.Min(within.Right-b.Right,dx));dy=Math.Max(within.Top-b.Top,Math.Min(within.Bottom-b.Bottom,dy));}
   Anchor.Offset(dx,dy);
  }else if(Alt)Anchor.Offset(-dx,-dy);
  Current.Offset(dx,dy);
 }
 public static void Check(Action<bool,string> ok){
  var d=new Drag();Action<int,int> to=(x,y)=>d.To(new Point(x,y),false,Rectangle.Empty);
  d.Begin(new Point(374,300),new Point(374,300),0);to(573,425);ok(d.Box.Size==new Size(200,126),"both ends counted");
  d.Shift=true;ok(d.Box.Width==200,"no jump on Shift");to(580,427);to(600,500);ok(d.Current==new Point(600,425),"Shift holds one axis");
  d.Shift=false;ok(d.Current.Y==425,"no jump on release");to(601,500);ok(d.Current==new Point(601,500),"Shift let go");
  d.Alt=true;to(611,520);ok(d.Anchor==new Point(364,280)&&d.Current==new Point(611,520),"Alt mirrors");d.Alt=false;
  var size=d.Box.Size;d.To(new Point(700,600),true,Rectangle.Empty);ok(d.Box.Size==size&&d.Current==new Point(700,600),"Space moves");
  d.Begin(new Point(10,10),new Point(50,50),1);to(70,90);ok(d.Current==new Point(70,50),"edge handle");
  d.Begin(new Point(10,10),new Point(50,50),0);d.To(new Point(-100,60),true,new Rectangle(0,0,200,200));ok(d.Box==new Rectangle(0,20,41,41),"box stays on screen");
 }
}

// A window that can be picked.
class Win {
 delegate bool Each(IntPtr w,IntPtr data);
 [DllImport("user32.dll")] static extern bool EnumWindows(Each f,IntPtr data);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w,int what);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder text,int count);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RECT r);
 [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w,IntPtr dc,uint flags);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int what,out RECT r,int size);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int what,out int v,int size);
 public IntPtr Handle;public Rectangle Box;public bool Desktop,Covered;

 public static List<Win> List(){
  var found=new List<Win>();uint self=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
  EnumWindows(delegate(IntPtr w,IntPtr data){
   uint id;int cloaked;RECT r;
   if(!IsWindowVisible(w)||IsIconic(w))return true;
   GetWindowThreadProcessId(w,out id);if(id==self)return true;
   if(DwmGetWindowAttribute(w,14,out cloaked,4)==0&&cloaked!=0)return true;
   var name=new StringBuilder(64);GetClassName(w,name,64);string c=name.ToString();
   if((GetWindowLong(w,-20)&0x20)!=0)return true; // clicks pass through it, so the pointer is not really on it
   if(DwmGetWindowAttribute(w,9,out r,16)!=0&&!GetWindowRect(w,out r))return true;
   var box=r.Box;if(box.Width<8||box.Height<8)return true;
   bool desk=c=="Progman"||c=="WorkerW";
   found.Add(new Win{Handle=w,Box=box,Desktop=desk,Covered=found.Exists(o=>o.Box.IntersectsWith(box))});
   return true;
  },IntPtr.Zero);
  return found;
 }
 // A window in full view is read from the screen, colours and all. One that is partly covered or off the edge is
 // asked to draw itself instead, so what is in front of it stays out of the picture.
 public Bitmap Take(){
  var screen=Desk.All;
  if(!Desktop&&(Covered||!screen.Contains(Box))){
   RECT whole;GetWindowRect(Handle,out whole);var w=whole.Box;
   if(w.Width>0&&w.Height>0)using(var b=new Bitmap(w.Width,w.Height,PixelFormat.Format32bppRgb)){
    bool ok;using(var g=Graphics.FromImage(b)){IntPtr dc=g.GetHdc();try{ok=PrintWindow(Handle,dc,2);}finally{g.ReleaseHdc(dc);}}
    var part=Box;part.Offset(-w.X,-w.Y);part.Intersect(new Rectangle(Point.Empty,w.Size));
    if(ok&&!part.IsEmpty&&!Blank(b,part))return b.Clone(part,PixelFormat.Format32bppRgb);
   }
  }
  var seen=Rectangle.Intersect(Box,screen);return Shot.Take(seen);
 }
 static bool Blank(Bitmap b,Rectangle r){
  int first=b.GetPixel(r.X+r.Width/2,r.Y+r.Height/2).ToArgb();
  for(int y=0;y<16;y++)for(int x=0;x<16;x++)if(b.GetPixel(r.X+x*(r.Width-1)/15,r.Y+y*(r.Height-1)/15).ToArgb()!=first)return false;
  return (first&0xFFFFFF)==0;
 }
 public static Bitmap WithShadow(Bitmap b,float s){
  int side=(int)(56*s),top=(int)(40*s),bottom=(int)(73*s);
  var o=new Bitmap(b.Width+2*side,b.Height+top+bottom,PixelFormat.Format32bppArgb);
  using(var g=Graphics.FromImage(o)){
   g.SmoothingMode=SmoothingMode.AntiAlias;
   Draw.Shadow(g,new RectangleF(side,top,b.Width,b.Height),1,55*s,.5);
   g.SmoothingMode=SmoothingMode.None;g.CompositingMode=CompositingMode.SourceCopy;g.DrawImage(b,new Rectangle(side,top,b.Width,b.Height),0,0,b.Width,b.Height,GraphicsUnit.Pixel);
  }
  return o;
 }
}
