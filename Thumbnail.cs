using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The preview that slides in at the bottom right. Click to open, drag it into another program, flick it right to
// dismiss, or leave it alone. The file is already saved by the time this appears or very soon after.
class Thumbnail:Layered {
 const float Edge=16,Pad=18,Frame=4;const int Stay=5000; // sizes and timing from the spec
 public string Path; // null until the file is written
 readonly Bitmap small;readonly float s;readonly int w,h,rest,off,row;
 readonly Timer wait=new Timer{Interval=Stay};readonly Func<double,bool> step;readonly ContextMenuStrip menu;
 float x,goX,away,from;Point grab,lastAt;int lastTick;double speed;bool held,leaving,moved,sliding;
 public Thumbnail(Bitmap picture,Point near,ContextMenuStrip menu):base(false){
  this.menu=menu;step=Step;Cursor=Cursors.Hand;s=Draw.Scale(near);
  // A tenth of the screen on the longer side. The other follows the picture, within limits, and is cropped to fit.
  var screen=Desk.Bounds(near);double pw0,ph0,q=(double)picture.Height/picture.Width;
  if(q<=1){pw0=.1*screen.Width;ph0=Math.Max(.25*pw0,Math.Min(.1*screen.Height,pw0*q));}
  else{ph0=.1*screen.Height;pw0=Math.Max(.25*ph0,Math.Min(.1*screen.Width,ph0/q));}
  int pw=(int)Math.Round(pw0),ph=(int)Math.Round(ph0);
  small=new Bitmap(pw,ph);
  using(var g=Graphics.FromImage(small)){
   g.Clear(Color.FromArgb(236,236,238));Draw.Smooth(g);double k=Math.Max((double)pw/picture.Width,(double)ph/picture.Height);
   float iw=(float)(picture.Width*k),ih=(float)(picture.Height*k);g.DrawImage(picture,(pw-iw)/2,(ph-ih)/2,iw,ih);
  }
  int pad=(int)(Pad*s);w=pw+2*pad;h=ph+2*pad;
  var a=Desk.Work(near);
  rest=a.Right-(int)(Edge*s)-w+pad;off=a.Right+4;row=a.Bottom-(int)(Edge*s)-h+pad;x=off;goX=rest;
  Canvas(w,h);G.Clear(Color.Transparent);Draw.Smooth(G);
  var box=new RectangleF(pad,pad,pw,ph);Draw.Shadow(G,box,6*s,12*s,.42);
  float fr=Frame*s;var inside=RectangleF.Inflate(box,-fr,-fr);
  using(var p=Draw.Round(box,6*s))using(var q2=Draw.Round(inside,2.5f*s))using(var b=new TextureBrush(small,WrapMode.Clamp))using(var white=new SolidBrush(Color.FromArgb(250,250,251)))using(var hair=new Pen(Color.FromArgb(90,0,0,0),Math.Max(.5f,.5f*s))){
   G.FillPath(white,p);b.TranslateTransform(inside.X,inside.Y);b.ScaleTransform(inside.Width/pw,inside.Height/ph);G.FillPath(b,q2);G.DrawPath(hair,p);
  }
  Unseen();Present(new Point((int)x,row),1,Rectangle.Empty);Raise();Motion.Run(step);
  wait.Tick+=(o,e)=>{if(!held&&!Bounds2.Contains(Cursor.Position)&&!menu.Visible)Dismiss();};wait.Start();
 }
 Rectangle Bounds2{get{return new Rectangle((int)x,row,w,h);}}
 bool Step(double dt){
  if(IsDisposed)return false;if(Motion.Reduced)dt=99;
  if(leaving){ // half a second, twice its own width to the right, fading after the first quarter
   away=Math.Min(1,away+(float)(dt/.5));float e=away*away*(3-2*away);x=from+2*(w-2*Pad*s)*e;
   Show(Math.Min(Opacity2,away<.25f?1:1-(away-.25f)/.75f));
   if(away>=1){BeginInvoke((Action)Close);return false;}
   return true;
  }
  bool busy=Motion.Ease(ref x,goX,dt,held?.012:.09);if(Math.Abs(goX-x)<.5f)x=goX;
  Show(Opacity2);return busy;
 }
 // It fades as it is pulled away.
 float Opacity2{get{return moved?Math.Max(.25f,1-Math.Max(0,(leaving?from:x)-rest)/(w*1.2f)):1;}}
 void Show(double opacity){Present(new Point((int)Math.Round(x),row),opacity,Rectangle.Empty);}
 public void Dismiss(){if(leaving)return;leaving=true;from=x;wait.Stop();Motion.Run(step);}
 protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){held=true;moved=false;speed=0;grab=lastAt=Cursor.Position;lastTick=Environment.TickCount;}}
 protected override void OnMouseMove(MouseEventArgs e){
  if(!held||leaving)return;int now=Environment.TickCount;
  if(now-lastTick>=15){speed=(Cursor.Position.X-lastAt.X)*1000.0/(now-lastTick)/s;lastAt=Cursor.Position;lastTick=now;}
  int dx=Cursor.Position.X-grab.X,dy=Cursor.Position.Y-grab.Y;
  if(Math.Abs(dx)<5*s&&Math.Abs(dy)<5*s&&!moved)return;moved=true;
  if(sliding||dx>0&&Math.Abs(dy)<dx){sliding=true;goX=rest+Math.Max(0,dx);Motion.Run(step);return;} // sliding it away
  if(Path==null)return;
  held=false;x=goX=rest;
  var d=new DataObject();d.SetFileDropList(new StringCollection{Path});
  if(DoDragDrop(d,DragDropEffects.Copy)!=DragDropEffects.None)Dismiss();else{Motion.Run(step);}
 }
 protected override void OnMouseUp(MouseEventArgs e){
  if(e.Button==MouseButtons.Right){menu.Tag=this;menu.Show(Cursor.Position);return;}
  if(!held)return;held=false;bool slid=sliding;sliding=false;
  if(moved){float by=goX-rest;if(slid&&(by>30*s||by>0&&speed>300))Dismiss();else{goX=rest;Motion.Run(step);}return;}
  if(Path!=null){App.Launch(Path);Dismiss();}
 }
 protected override void Dispose(bool d){if(d){wait.Dispose();small.Dispose();}base.Dispose(d);}
}
