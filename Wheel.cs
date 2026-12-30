using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

enum Mode{Screen,Window,Area,Settings,RecordArea,RecordScreen}

// The capture wheel: six segments around a Capture button. Sizes are in logical units and scaled on output.
class Wheel:Layered {
 const float R=144,Hub=49.5f,Icons=99,CloseAt=122.5f,CloseR=15.5f,Half=164;
 public const int Centre=6,Shut=7,Grip=8;
 public Mode Chosen;public bool Showing;public bool CanRepeat;
 public Action<int> Pressed; // a segment, Centre or Shut
 float S=1,shown,x,y,goX,goY;int hot=-1,down=-1;
 readonly float[] heat=new float[9],lit=new float[6];
 readonly Func<double,bool> step;
 int Pixels{get{return (int)Math.Ceiling(2*Half*S);}}
 public int Hot{get{return hot;}}

 public Wheel():base(false){step=Step;Cursor=Cursors.Hand;}

 // ---- Opening, closing and moving
 static Rectangle Place(Point p,bool low,int n,float s){
  var a=Desk.Work(p);
  // Once moved, it comes back where it was left.
  if(low&&!Settings.Wheel.IsEmpty&&a.Contains(Settings.Wheel)){p=Settings.Wheel;low=false;}
  int px=low?a.X+(a.Width-n)/2:p.X-n/2,py=low?a.Bottom-n-(int)(8*s):p.Y-n/2;
  return new Rectangle(Math.Max(a.Left,Math.Min(a.Right-n,px)),Math.Max(a.Top,Math.Min(a.Bottom-n,py)),n,n);
 }
 public void Open(Point p,bool low,Mode mode){
  S=Draw.Scale(p);Chosen=mode;hot=down=-1;pulling=placed=false;
  if(!Showing&&shown==0)LookBehind(Desk.Bounds(p));
  var r=Place(p,low,Pixels,S);
  if(!Showing){x=goX=r.X;y=goY=r.Y;for(int i=0;i<6;i++)lit[i]=i==(int)mode?1:0;Array.Clear(heat,0,9);}else{goX=r.X;goY=r.Y;}
  Showing=true;Render();Raise();Motion.Run(step);
 }
 public void Glide(bool low){if(placed)return; // it is already where it was put
  var r=Place(new Point((int)goX+Pixels/2,(int)goY+Pixels/2),low,Pixels,S);goX=r.X;goY=r.Y;Motion.Run(step);}
 public void Choose(Mode m){Chosen=m;Motion.Run(step);}
 public void Allow(bool repeat){if(CanRepeat!=repeat){CanRepeat=repeat;Motion.Run(step);}}
 public void Raised(){Raise();} // back above the crosshair
 public void Shutdown(bool now){
  if(!Showing&&shown==0)return;
  Showing=false;hot=down=-1;
  if(now||Motion.Reduced){shown=0;Hide();Drop();}else Motion.Run(step);
 }
 void Drop(){DropGlass();DropCanvas();}
 bool Step(double dt){
  if(Motion.Reduced)dt=99;
  bool busy=Motion.Ease(ref shown,Showing?1:0,dt,Showing?.045:.03);
  for(int i=0;i<9;i++)busy|=Motion.Ease(ref heat[i],i==hot?(i==down?1.7f:1):0,dt,i==hot?.025:.08);
  for(int i=0;i<6;i++)busy|=Motion.Ease(ref lit[i],i==(int)Chosen?1:0,dt,.05);
  if(x!=goX||y!=goY){
   busy=true;Motion.Ease(ref x,goX,dt,.06);Motion.Ease(ref y,goY,dt,.06);
   if(Math.Abs(goX-x)<.5&&Math.Abs(goY-y)<.5){x=goX;y=goY;}
  }
  if(!Showing&&shown==0){Hide();Drop();return false;}
  if(Visible)Render();
  return busy;
 }

 // ---- Pointer
 public int Hit(Point p){
  if(!Showing)return -1;
  double dx=(p.X-x-Pixels/2f)/S,dy=(p.Y-y-Pixels/2f)/S,r=Math.Sqrt(dx*dx+dy*dy);
  if(Math.Sqrt((dx+CloseAt)*(dx+CloseAt)+(dy+CloseAt)*(dy+CloseAt))<=CloseR+2)return Shut;
  if(Math.Sqrt((dx-CloseAt)*(dx-CloseAt)+(dy+CloseAt)*(dy+CloseAt))<=CloseR+2)return Grip;
  if(r<=Hub)return Centre;if(r>R)return -1;
  return (int)Math.Floor((Math.Atan2(dx,-dy)*180/Math.PI+390)/60)%6;
 }
 // The grip moves the wheel at once. Anywhere else on it does too, after enough movement not to be a click.
 bool pulling,placed;Point grabbed;float grabX,grabY;
 void Pull(Point p){
  if(!pulling){
   if(down!=Grip&&Math.Abs(p.X-grabbed.X)<8*S&&Math.Abs(p.Y-grabbed.Y)<8*S)return;
   pulling=placed=true;
  }
  var a=Desk.Work(new Point(seenAt.X+seenAt.Width/2,seenAt.Y+seenAt.Height/2)); // it stays on its own screen, whose picture is in the glass
  x=goX=Math.Max(a.Left,Math.Min(a.Right-Pixels,grabX+p.X-grabbed.X));y=goY=Math.Max(a.Top,Math.Min(a.Bottom-Pixels,grabY+p.Y-grabbed.Y));
  Motion.Run(step);
 }
 // True when the pointer is on the wheel, so the click belongs to it.
 public bool Mouse(int m,Point p){
  if(m==0x200&&down>=0){Pull(p);if(pulling)return true;}
  if(m==0x202&&pulling){
   pulling=false;down=-1;Settings.Wheel=new Point((int)x+Pixels/2,(int)y+Pixels/2);Settings.Save();Motion.Run(step);return true;
  }
  int h=Hit(p);
  if(h!=hot){hot=h;Cursor=h==Grip?Cursors.SizeAll:Cursors.Hand;Motion.Run(step);}
  if(m==0x201){down=h;grabbed=p;grabX=x;grabY=y;Motion.Run(step);}
  if(m==0x202){int was=down;down=-1;Motion.Run(step);if(was>=0){if(was==h&&h!=Grip)Pressed(h);return true;}}
  return h>=0;
 }
 public Mode Turn(int by){
  int i=(int)Chosen;return (Mode)((i+by+6)%6);
 }

 // ---- Frosted glass: a small blurred copy of the screen, taken just before opening and dropped on closing
 const int Coarse=6;
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w,IntPtr dc);
 [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
 [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to,int x,int y,int w,int h,IntPtr from,int sx,int sy,int sw,int sh,int op);
 Rectangle seenAt;Bitmap frost;TextureBrush glass;
 bool light=true;Color ink;
 void LookBehind(Rectangle area){
  int w=(area.Width+Coarse-1)/Coarse,h=(area.Height+Coarse-1)/Coarse;
  using(var b=new Bitmap(w,h,PixelFormat.Format32bppRgb)){
   using(var g=Graphics.FromImage(b)){
    IntPtr to=g.GetHdc(),from=GetDC(IntPtr.Zero);
    try{SetStretchBltMode(to,4);StretchBlt(to,0,0,w,h,from,area.X,area.Y,w*Coarse,h*Coarse,0x00CC0020);}
    finally{ReleaseDC(IntPtr.Zero,from);g.ReleaseHdc(to);}
   }
   Behind(b,area);
  }
 }
 void Behind(Bitmap b,Rectangle area){
  DropGlass();seenAt=area;light=Settings.Light;int w=b.Width,h=b.Height;
  var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
  var a=new int[w*h];Marshal.Copy(d.Scan0,a,0,a.Length);b.UnlockBits(d);
  for(int i=0;i<3;i++){a=Soften(a,w,h);a=Soften(a,h,w);} // each call also turns it on its side
  for(int i=0;i<a.Length;i++)a[i]=Toned(a[i]);
  frost=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
  d=frost.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);Marshal.Copy(a,0,d.Scan0,a.Length);frost.UnlockBits(d);
  glass=new TextureBrush(frost,WrapMode.TileFlipXY);
 }
 static int[] Soften(int[] a,int w,int h){
  const int reach=2,n=2*reach+1;var o=new int[a.Length];
  for(int y=0;y<h;y++){
   int r=0,g=0,b=0,row=y*w;
   for(int i=-reach;i<=reach;i++){int c=a[row+Math.Max(0,Math.Min(w-1,i))];r+=c>>16&255;g+=c>>8&255;b+=c&255;}
   for(int x=0;x<w;x++){
    o[x*h+y]=(r/n)<<16|(g/n)<<8|b/n;
    int add=a[row+Math.Min(w-1,x+reach+1)],sub=a[row+Math.Max(0,x-reach)];
    r+=(add>>16&255)-(sub>>16&255);g+=(add>>8&255)-(sub>>8&255);b+=(add&255)-(sub&255);
   }
  }
  return o;
 }
 int Toned(int c){
  double r=c>>16&255,g=c>>8&255,b=c&255,grey=.3*r+.59*g+.11*b;
  return 255<<24|Channel(r,grey)<<16|Channel(g,grey)<<8|Channel(b,grey);
 }
 int Channel(double v,double grey){v=grey+(v-grey)*1.35;v=light?116+v*.42:v*.42; // never quite white, so the wheel still stands out on a white page
  return (int)Math.Max(0,Math.Min(255,v));}
 void DropGlass(){if(glass!=null){glass.Dispose();frost.Dispose();glass=null;frost=null;}}
 // The ink takes its tint from what is behind the wheel, as it does on a Mac.
 void FindInk(float left,float top){
  long r=0,g=0,b=0;int n=0;
  for(int j=1;j<8;j++)for(int i=1;i<8;i++){
   int px=(int)((left+i*Pixels/8f-seenAt.X)/Coarse),py=(int)((top+j*Pixels/8f-seenAt.Y)/Coarse);
   if(px<0||py<0||px>=frost.Width||py>=frost.Height)continue;
   var c=frost.GetPixel(px,py);r+=c.R;g+=c.G;b+=c.B;n++;
  }
  if(n==0)n=1;double m=(r+g+b)/3.0/n;
  Func<long,int> f=v=>{double q=(double)v/n-m;return (int)Math.Max(0,Math.Min(255,light?30+q*.75:236+q*.4));};
  ink=Color.FromArgb(f(r),f(g),f(b));
 }

 // ---- Drawing
 static PointF Polar(double deg,double rad){double a=deg*Math.PI/180;return new PointF((float)(rad*Math.Sin(a)),(float)(-rad*Math.Cos(a)));}
 // A segment drawn slightly inside its lines, with soft corners.
 static GraphicsPath Wedge(int i){
  const double gap=2.5,c=9,k=.45;double a=i*60-30,b=a+60,r=Hub+gap+1,t=R-gap;
  Func<double,double> inset=q=>Math.Asin(gap/q)*180/Math.PI,arc=q=>c/q*180/Math.PI;
  double ai=a+inset(r),bi=b-inset(r),ao=a+inset(t),bo=b-inset(t),u=arc(r),v=arc(t);
  var p=new GraphicsPath();
  p.AddArc((float)-t,(float)-t,(float)(2*t),(float)(2*t),(float)(ao+v-90),(float)(bo-ao-2*v));
  p.AddBezier(Polar(bo-v,t),Polar(bo-v*k,t),Polar(b-inset(t-c*k),t-c*k),Polar(b-inset(t-c),t-c));
  p.AddLine(Polar(b-inset(t-c),t-c),Polar(b-inset(r+c),r+c));
  p.AddBezier(Polar(b-inset(r+c),r+c),Polar(b-inset(r+c*k),r+c*k),Polar(bi-u*k,r),Polar(bi-u,r));
  p.AddArc((float)-r,(float)-r,(float)(2*r),(float)(2*r),(float)(bi-u-90),(float)(ai-bi+2*u));
  p.AddBezier(Polar(ai+u,r),Polar(ai+u*k,r),Polar(a+inset(r+c*k),r+c*k),Polar(a+inset(r+c),r+c));
  p.AddLine(Polar(a+inset(r+c),r+c),Polar(a+inset(t-c),t-c));
  p.AddBezier(Polar(a+inset(t-c),t-c),Polar(a+inset(t-c*k),t-c*k),Polar(ao+v*k,t),Polar(ao+v,t));
  p.CloseFigure();return p;
 }
 void Render(){
  int n=Pixels;Canvas(n,n);float left=(float)Math.Round(x),top=(float)Math.Round(y);
  Picture(G,left,top);
  Present(new Point((int)left,(int)top),shown,Rectangle.Empty);
 }
 void Picture(Graphics g,float left,float top){
  FindInk(left,top);
  g.ResetTransform();g.Clear(Color.Transparent);Draw.Smooth(g);
  float grow=S*(.94f+.06f*shown);
  g.TranslateTransform(Pixels/2f,Pixels/2f);g.ScaleTransform(grow,grow);
  glass.ResetTransform();glass.ScaleTransform(Coarse/grow,Coarse/grow);
  glass.TranslateTransform((seenAt.X-left-Pixels/2f)/grow,(seenAt.Y-top-Pixels/2f)/grow,MatrixOrder.Append);

  Disc(g,0,0,R,.16);
  using(var ring=new GraphicsPath()){
   ring.AddEllipse(-R,-R,2*R,2*R);ring.AddEllipse(-Hub,-Hub,2*Hub,2*Hub);
   g.FillPath(glass,ring);
   using(var veil=new SolidBrush(Draw.Fade(Color.White,light?.06:.03)))g.FillPath(veil,ring);
  }
  Color shade=light?ink:Color.White;
  for(int i=0;i<6;i++){
   double a=.15*lit[i]+.07*heat[i];if(a<.004)continue;
   using(var w=Wedge(i))using(var b=new SolidBrush(Draw.Fade(shade,a)))g.FillPath(b,w);
  }
  if(light)using(var line=new Pen(Draw.Fade(ink,.13),2.2f)){
   for(int i=0;i<6;i++)g.DrawLine(line,Polar(i*60+30,Hub),Polar(i*60+30,R));
   g.DrawEllipse(line,-R+.5f,-R+.5f,2*R-1,2*R-1);g.DrawEllipse(line,-Hub,-Hub,2*Hub,2*Hub);
  }
  using(var line=new Pen(Draw.Fade(Color.White,light?.5:.16),1)){
   for(int i=0;i<6;i++)g.DrawLine(line,Polar(i*60+30,Hub),Polar(i*60+30,R));
   g.DrawEllipse(line,-R+.5f,-R+.5f,2*R-1,2*R-1);
  }
  g.FillEllipse(glass,-Hub,-Hub,2*Hub,2*Hub);
  using(var b=new SolidBrush(Draw.Fade(Color.White,(light?.42:.1)+.14*heat[Centre])))g.FillEllipse(b,-Hub,-Hub,2*Hub,2*Hub);

  for(int i=0;i<6;i++){
   var q=Polar(i*60,Icons);var state=g.Save();g.TranslateTransform(q.X,q.Y);
   float z=1+.05f*Math.Min(1,heat[i]);g.ScaleTransform(z,z);Glyph(g,(Mode)i,Draw.Fade(ink,.92));g.Restore(state);
  }
  bool record=Chosen==Mode.RecordArea||Chosen==Mode.RecordScreen;
  bool ready=Chosen==Mode.Screen||Chosen==Mode.RecordScreen||Chosen==Mode.Settings||Chosen!=Mode.Window&&CanRepeat;
  using(var p=Draw.Words(Chosen==Mode.Settings?"Settings":record?"Record":"Capture",18.5f,false)){
   var b=p.GetBounds();using(var m=new Matrix(1,0,0,1,-(b.Left+b.Width/2),-13.2f))p.Transform(m);
   using(var f=new SolidBrush(Draw.Fade(ink,ready?.95:.42)))g.FillPath(f,p);
  }
  Button(g,-CloseAt,heat[Shut]);Button(g,CloseAt,heat[Grip]);
  using(var f=new SolidBrush(ink))for(int i=0;i<2;i++)for(int j=0;j<3;j++)g.FillEllipse(f,CloseAt-3+i*6-1.6f,-CloseAt-6+j*6-1.6f,3.2f,3.2f);
  using(var p=new Pen(ink,2.6f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
   const float o=4.2f;g.DrawLine(p,-CloseAt-o,-CloseAt-o,-CloseAt+o,-CloseAt+o);g.DrawLine(p,-CloseAt+o,-CloseAt-o,-CloseAt-o,-CloseAt+o);
  }
 }
 void Button(Graphics g,float cx,float warm){
  Disc(g,cx,-CloseAt,CloseR,.16);
  g.FillEllipse(glass,cx-CloseR,-CloseAt-CloseR,2*CloseR,2*CloseR);
  using(var b=new SolidBrush(Draw.Fade(Color.White,(light?.46:.12)+.16*warm)))g.FillEllipse(b,cx-CloseR,-CloseAt-CloseR,2*CloseR,2*CloseR);
 }
 static void Disc(Graphics g,float cx,float cy,float r,double strength){
  // Only the part outside the disc is drawn, or the glass would darken with it.
  using(var clip=new GraphicsPath()){
   clip.AddRectangle(new RectangleF(-Half,-Half,2*Half,2*Half));clip.AddEllipse(cx-r,cy-r,2*r,2*r);
   var s=g.Save();g.SetClip(clip,CombineMode.Intersect);
   for(int i=1;i<=6;i++)using(var b=new SolidBrush(Draw.Fade(Color.Black,strength/6)))g.FillEllipse(b,cx-r-i,cy-r-i+1.5f,2*(r+i),2*(r+i));
   g.Restore(s);
  }
 }
 static void Glyph(Graphics g,Mode m,Color c){
  using(var pen=new Pen(c,2.8f){LineJoin=LineJoin.Round})using(var fill=new SolidBrush(c)){
   bool record=m==Mode.RecordArea||m==Mode.RecordScreen;const float bx=20,by=13;
   var s=g.Save();
   if(record){
    g.TranslateTransform(-1,0);
    using(var hole=new GraphicsPath()){hole.AddRectangle(new RectangleF(-40,-40,80,80));hole.AddEllipse(bx-11.6f,by-11.6f,23.2f,23.2f);g.SetClip(hole,CombineMode.Intersect);}
   }
   if(m==Mode.Screen||m==Mode.RecordScreen){
    float w=record?20.5f:23.5f,h=record?15.5f:17.5f;
    using(var p=Draw.Round(new RectangleF(-w,-h,2*w,2*h),4.5f))g.DrawPath(pen,p);
    using(var p=Draw.Round(new RectangleF(-w+7.5f,h-11,2*w-15,6),1.4f))g.FillPath(fill,p);
   }else if(m==Mode.Window){
    using(var p=Draw.Round(new RectangleF(-21,-16,42,32),4.5f)){
     g.DrawPath(pen,p);
     using(var bar=new GraphicsPath()){
      bar.AddRectangle(new RectangleF(-22,-17,44,9.5f));for(int i=0;i<3;i++)bar.AddEllipse(-17.6f+i*5.2f,-14,3,3);
      var t=g.Save();g.SetClip(p,CombineMode.Intersect);g.FillPath(fill,bar);g.Restore(t);
     }
    }
   }else if(m==Mode.Area||m==Mode.RecordArea){
    float w=record?20.5f:21,h=record?15.5f:15.5f,k=4.5f;pen.StartCap=pen.EndCap=LineCap.Flat;
    float ex=w-9,ey=h-7.5f; // corner brackets, with two dashes between them across and one down
    foreach(int sx in new[]{-1,1})foreach(int sy in new[]{-1,1})using(var p=new GraphicsPath()){
     p.AddLine(sx*ex,sy*h,sx*(w-k),sy*h);
     p.AddBezier(sx*(w-k),sy*h,sx*(w-k*.45f),sy*h,sx*w,sy*(h-k*.45f),sx*w,sy*(h-k));
     p.AddLine(sx*w,sy*(h-k),sx*w,sy*ey);g.DrawPath(pen,p);
    }
    foreach(int sy in new[]{-1,1}){g.DrawLine(pen,-8.6f,sy*h,-1.7f,sy*h);g.DrawLine(pen,1.7f,sy*h,8.6f,sy*h);}
    foreach(int sx in new[]{-1,1})g.DrawLine(pen,sx*w,-4,sx*w,4);
   }else{
    using(var p=new GraphicsPath()){
     const int teeth=8;var q=new PointF[teeth*4];
     for(int i=0;i<teeth;i++){double a=i*45;q[i*4]=Polar(a-12.5,13.6);q[i*4+1]=Polar(a-8,17.6);q[i*4+2]=Polar(a+8,17.6);q[i*4+3]=Polar(a+12.5,13.6);}
     p.AddPolygon(q);g.DrawPath(pen,p);
    }
    g.DrawEllipse(pen,-5.8f,-5.8f,11.6f,11.6f);
   }
   g.Restore(s);
   if(record){
    g.TranslateTransform(-1,0);
    using(var ring=new Pen(c,2.5f))g.DrawEllipse(ring,bx-8.4f,by-8.4f,16.8f,16.8f);
    g.FillEllipse(fill,bx-5.2f,by-5.2f,10.4f,10.4f);
   }
  }
 }

 // A still picture over a given backdrop, for the self-test.
 public Bitmap Still(Bitmap back,Mode mode,int over,float scale){
  S=scale;int n=Pixels;var o=new Bitmap(n,n,PixelFormat.Format32bppPArgb);
  using(var small=new Bitmap(n/Coarse+1,n/Coarse+1,PixelFormat.Format32bppRgb)){
   using(var g=Graphics.FromImage(small)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(back,0,0,small.Width,small.Height);}
   Behind(small,new Rectangle(0,0,n,n));
  }
  Chosen=mode;hot=over;shown=1;for(int i=0;i<6;i++)lit[i]=i==(int)mode?1:0;for(int i=0;i<9;i++)heat[i]=i==over?1:0;
  using(var layer=new Bitmap(n,n,PixelFormat.Format32bppPArgb))using(var g=Graphics.FromImage(o)){
   using(var l=Graphics.FromImage(layer))Picture(l,0,0);
   g.DrawImage(back,0,0,n,n);g.DrawImageUnscaled(layer,0,0);
  }
  shown=0;DropGlass();return o;
 }
 public static void CheckHits(){
  using(var w=new Wheel()){
   w.Showing=true;
   foreach(float s in new[]{1f,1.5f,2f}){
    w.S=s;float c=w.Pixels/2f;Action<PointF,int> at=(p,want)=>{if(w.Hit(new Point((int)(c+p.X*s),(int)(c+p.Y*s)))!=want)throw new Exception("wheel hit "+want);};
    for(int i=0;i<6;i++)at(Polar(i*60,Icons),i);
    at(PointF.Empty,Centre);at(new PointF(-CloseAt,-CloseAt),Shut);at(new PointF(CloseAt,-CloseAt),Grip);at(new PointF(130,130),-1);
   }
  }
 }
}
