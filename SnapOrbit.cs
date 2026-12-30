using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Tray icon, shortcuts, and what happens from pressing a key to a file on the Desktop.
class App:Form {
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w,int id,uint mod,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w,int id);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

 readonly Wheel wheel=new Wheel();readonly Selector selector=new Selector();
 NotifyIcon tray;ContextMenuStrip menu,thumbMenu;IntPtr trayHandle;Thumbnail thumb;
 Recorder recorder;RecordingBar bar;
 bool active,selecting,copyOnly,ctrlStale;Mode mode;
 // Forgotten if the monitors have changed so that it no longer fits.
 Rectangle lastArea{get{var r=Settings.Last;return r.Width>3&&r.Height>3&&Desk.All.Contains(r)?r:Rectangle.Empty;}set{Settings.Last=value;}}

 public App(){
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;Text="SnapOrbit";
  var create=Handle;create=selector.Handle;create=wheel.Handle;
  BuildMenu();
  tray=new NotifyIcon{Text="Snap Orbit",ContextMenuStrip=menu};TrayIcon();tray.Visible=true;
  tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left){if(recorder!=null)StopRecording();else if(active)Close(false);else OpenWheel(false);}};
  wheel.Pressed=OnWheel;
  selector.Began=()=>wheel.Shutdown(true);
  selector.Changed=()=>wheel.Allow(!selector.Box.IsEmpty);
  selector.Area=r=>BeginInvoke((Action)(()=>Finish(r)));
  selector.Window=w=>BeginInvoke((Action)(()=>Finish(w)));
  Claim();ReportTaken();
  retry.Tick+=(s,e)=>Claim();retry.Start();
 }
 protected override void SetVisibleCore(bool v){base.SetVisibleCore(false);}
 protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x80;return c;}}

 // ---- Shortcuts. A second id with Ctrl added sends the picture to the clipboard without saving it.
 const uint NoRepeat=0x4000;const int WithCtrl=10,StopId=30;
 readonly bool[] claimed=new bool[20];
 readonly System.Windows.Forms.Timer retry=new System.Windows.Forms.Timer{Interval=3000};
 static readonly string[] purposes={"Open the wheel","Capture screen","Capture selection","Open the wheel, second key"};
 // Keys another program holds are tried again every few seconds, so they start working once it lets go.
 void Claim(){
  bool all=true;
  for(int i=0;i<Settings.Combos.Length;i++){
   var c=Settings.Combos[i];
   if(!claimed[i])claimed[i]=RegisterHotKey(Handle,i+1,NoRepeat|c.Mods,(uint)c.Key);
   all&=claimed[i];
   if((i==1||i==2)&&(c.Mods&2)==0&&!claimed[i+WithCtrl])claimed[i+WithCtrl]=RegisterHotKey(Handle,i+1+WithCtrl,NoRepeat|c.Mods|2,(uint)c.Key);
  }
  if(all)retry.Stop();
 }
 void Unclaim(){for(int i=0;i<20;i++)if(claimed[i]){UnregisterHotKey(Handle,i+1);claimed[i]=false;}}
 void ReportTaken(){
  var l=new List<string>();for(int i=0;i<Settings.Combos.Length;i++)if(!claimed[i])l.Add(Settings.Combos[i].ToString());
  if(l.Count>0)Tell("Another program is using "+string.Join(" and ",l)+". It will start working here when that program closes, or choose another key under Shortcuts.");
 }
 void EditCombo(int which){
  Close(false);Unclaim();
  using(var w=new KeyWindow(purposes[which],Settings.Combos[which],c=>{
   if(!c.Usable)return "Use a function key, or add Alt+Shift";
   int other=Array.FindIndex(Settings.Combos,o=>o.Same(c));
   if(other>=0&&other!=which)Settings.Combos[other]=Settings.Combos[which]; // swaps the two
   else{if(!RegisterHotKey(Handle,which+1,NoRepeat|c.Mods,(uint)c.Key))return c+" is used by another program";UnregisterHotKey(Handle,which+1);}
   Settings.Combos[which]=c;return null;
  }))w.ShowDialog();
  retry.Start();Claim();ReportTaken();Settings.Save();
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x312){
   int id=m.WParam.ToInt32()-1;bool ctrl=id>=WithCtrl&&id!=StopId;if(ctrl)id-=WithCtrl;
   Input.Disarm();
   if(id==StopId){StopRecording();return;}
   if(id==0){if(wheel.Showing){copyOnly=false;Close(true);GrabScreen();}else OpenWheel(false);} // twice for the whole screen
   else if(id==1){copyOnly=ctrl;Close(true);GrabScreen();}
   else if(id==2)Snip(false,ctrl);
   else if(id==3){if(recorder!=null)StopRecording();else if(active)Close(false);else OpenWheel(false);}
   return;
  }
  if((m.Msg==0x320||m.Msg==0x1A)&&tray!=null)TrayIcon(); // the Windows accent changed
  base.WndProc(ref m);
 }

 // ---- A session: the wheel, the crosshair, or both, until something is captured or cancelled
 void Listen(){active=true;ctrlStale=Input.Down(Keys.ControlKey);Input.Watch(OnMouse,OnKey);}
 void OpenWheel(bool low){
  Close(true);copyOnly=false;mode=Mode.Screen;wheel.CanRepeat=!lastArea.IsEmpty;
  wheel.Open(Cursor.Position,low,mode);Listen();
 }
 // Straight to the crosshair, with the wheel waiting at the bottom of the screen for a change of mind.
 void Snip(bool picking,bool clip){
  Close(true);copyOnly=clip;mode=picking?Mode.Window:Mode.Area;wheel.CanRepeat=!lastArea.IsEmpty;
  selecting=true;selector.Begin(picking);wheel.Open(Cursor.Position,true,mode);Listen();
 }
 void Close(bool now){
  Input.Stop();active=false;
  if(selecting){selecting=false;if(selector.Editing&&!selector.Box.IsEmpty){lastArea=selector.Box;Settings.Save();}selector.End();}
  wheel.Shutdown(now);
 }
 // The picture must not include anything of ours, so wait until the screen has been redrawn without it.
 static void Settle(){Motion.DwmFlush();Motion.DwmFlush();}
 void Later(Action a){BeginInvoke(a);} // the input hooks have to return before anything slow happens

 bool OnMouse(int m,Point p,int delta){
  if(m==0x20A){
   if(wheel.Showing){Switch(wheel.Turn(delta<0?1:-1),true);return true;}
   return selecting;
  }
  bool press=m==0x201||m==0x202;
  if(!selector.Dragging&&(m==0x200||press)&&wheel.Showing&&wheel.Mouse(m,p)){
   if(selecting)selector.Hint(!selector.Editing&&wheel.Hot==Wheel.Centre&&mode==Mode.Area?lastArea:Rectangle.Empty);
   return press;
  }
  if(selecting){
   selector.Hint(Rectangle.Empty);
   if(m==0x205){Later(()=>Close(false));return true;}
   if(m==0x200||press)selector.Mouse(m,p);
   return m!=0x200; // clicks stop here, so an open menu stays open
  }
  if(m==0x201||m==0x204||m==0x207)Later(()=>Close(false)); // clicked elsewhere
  return false;
 }
 bool OnKey(Keys k,bool down){
  if(k==Keys.LControlKey||k==Keys.RControlKey){if(!down||!Input.Down(k))ctrlStale=false;return false;}
  if(k==Keys.Escape){if(down)Later(()=>Close(false));return true;}
  if(selecting&&selector.Key(k,down)){
   if(k==Keys.Space&&!selector.Dragging&&!selector.Editing)Follow();
   return true;
  }
  if(!wheel.Showing)return false;
  if(k==Keys.Enter){if(down)Later(()=>OnWheel(Wheel.Centre));return true;}
  if(k==Keys.Right||k==Keys.Down){if(down)Switch(wheel.Turn(1),true);return true;}
  if(k==Keys.Left||k==Keys.Up){if(down)Switch(wheel.Turn(-1),true);return true;}
  return false;
 }
 // Space swapped the crosshair and the window picker; keep the wheel in step.
 void Follow(){mode=selector.Picking?Mode.Window:Mode.Area;wheel.Choose(mode);wheel.Allow(!lastArea.IsEmpty);}

 // Turning through the wheel only highlights. Clicking a selection segment brings back the last box to adjust, and
 // clicking the window segment starts the picker; the wheel moves out of the way of either.
 void Switch(Mode to,bool light){
  mode=to;wheel.Choose(to);
  bool area=to==Mode.Area||to==Mode.RecordArea,wants=area||to==Mode.Window;
  if(selecting&&!wants){selecting=false;selector.End();return;}
  if(!wants||light&&!selecting)return;
  bool first=!selecting;selecting=true;
  if(area)selector.Edit(selector.Editing?selector.Box:lastArea);
  else if(first)selector.Begin(true);else selector.Choose(true);
  if(first){wheel.Raised();wheel.Glide(true);}
 }
 void OnWheel(int h){Later(()=>{
  if(!active)return;
  if(h==Wheel.Shut){Close(false);return;}
  if(h!=Wheel.Centre){
   var to=(Mode)h;
   if(to==Mode.Settings){Close(false);ShowMenu();return;}
   if(to==mode&&(to==Mode.Screen||to==Mode.RecordScreen))h=Wheel.Centre; // a second click on it goes ahead
   else{Switch(to,false);return;}
  }
  switch(mode){
   case Mode.Screen:Close(true);GrabScreen();break;
   case Mode.RecordScreen:var all=Desk.Bounds(Cursor.Position);Close(true);StartRecording(all,true);break;
   case Mode.Settings:Close(false);ShowMenu();break;
   case Mode.Window:if(!selecting)Switch(mode,false);break;
   default:if(!selecting)Switch(mode,false);else if(selector.Editing){if(!selector.Box.IsEmpty)Finish(selector.Box);}else if(!lastArea.IsEmpty)Finish(lastArea);break;
  }
 });}
 bool ToClipboard{get{return copyOnly||!ctrlStale&&Input.Down(Keys.ControlKey);}}

 // ---- Capturing
 void Finish(Rectangle r){
  bool clip=ToClipboard,record=mode==Mode.RecordArea;Close(true);
  if(r.IsEmpty)return;lastArea=r;Settings.Save();
  if(record){StartRecording(r,false);return;}
  Settle();Deliver(Shot.Take(r),clip,r.Location);
 }
 void Finish(Win w){
  bool clip=ToClipboard,bare=selector.Alt;var at=Cursor.Position;Close(true);Settle(); // Alt+click leaves the shadow off
  var b=w.Desktop?Shot.Take(Desk.Bounds(at)):w.Take();
  if(Settings.Shadow&&!bare&&!w.Desktop)using(var plain=b)b=Win.WithShadow(plain,Draw.Scale(at));
  Deliver(b,clip,at);
 }
 void GrabScreen(){
  Settle();foreach(var r in Desk.Each())Deliver(Shot.Take(r),copyOnly,r.Location);
 }

 // ---- Saving
 static readonly object naming=new object();
 static string NewPath(string folder,string kind,string ext){
  string name=kind+" "+DateTime.Now.ToString("yyyy-MM-dd 'at' h.mm.ss tt",CultureInfo.InvariantCulture);
  lock(naming)for(int i=1;;i++){
   string p=Path.Combine(folder,name+(i>1?" ("+i+")":"")+ext);
   try{using(new FileStream(p,FileMode.CreateNew)){}return p;}catch(IOException){if(!File.Exists(p))throw;}
  }
 }
 void Deliver(Bitmap b,bool clipOnly,Point near){
  float dpi=96*Draw.Scale(near);b.SetResolution(dpi,dpi);
  Thumbnail t=!clipOnly&&Settings.Thumbnail?ShowThumb(b,near):null;
  string folder=Settings.SaveTo;bool copy=clipOnly||Settings.Copy;
  ThreadPool.QueueUserWorkItem(delegate{
   string error=null,path=null;var png=new MemoryStream();
   try{
    b.Save(png,ImageFormat.Png);
    if(!clipOnly){path=NewPath(folder,"Screenshot",".png");File.WriteAllBytes(path,png.ToArray());}
   }catch(Exception ex){error=ex.Message;}
   Post(()=>{
    if(t!=null&&!t.IsDisposed)if(error==null)t.Path=path;else t.Dismiss();
    if(copy&&png.Length>0)error=ToClip(b,png)??error;
    if(error!=null)Tell("The screenshot could not be saved. "+error);
    b.Dispose();
   });
  });
 }
 void Post(Action a){try{BeginInvoke(a);}catch(InvalidOperationException){}}
 static string ToClip(Bitmap b,MemoryStream png){
  try{
   var d=new DataObject();d.SetData("PNG",false,png); // keeps a window's shadow see-through where that is understood
   using(var flat=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppRgb)){
    using(var g=Graphics.FromImage(flat)){g.Clear(Color.White);g.DrawImage(b,new Rectangle(Point.Empty,b.Size),0,0,b.Width,b.Height,GraphicsUnit.Pixel);}
    d.SetData(DataFormats.Bitmap,true,flat);Clipboard.SetDataObject(d,true,8,60);
   }
   return null;
  }catch(ExternalException){return "Another program is using the clipboard.";}
 }
 Thumbnail ShowThumb(Bitmap b,Point near){
  if(thumb!=null&&!thumb.IsDisposed)thumb.Close();
  var t=thumb=new Thumbnail(b,near,thumbMenu);t.FormClosed+=(s,e)=>t.Dispose();return t;
 }
 public static void Launch(string path){try{Process.Start(path);}catch(Exception){}}

 // ---- Recording
 void StartRecording(Rectangle area,bool whole){
  if(recorder!=null)return;
  string path;try{path=NewPath(Settings.SaveTo,"Screen Recording",".mp4");}catch(Exception ex){Tell("The recording could not be saved. "+ex.Message);return;}
  Settle();
  recorder=new Recorder(area,path,Settings.Fps,Settings.Pointer,r=>Post(()=>Recorded(r)));
  bar=new RecordingBar(recorder,whole,StopRecording);recorder.Start();TrayIcon();
  RegisterHotKey(Handle,StopId+1,NoRepeat|3,27); // Ctrl+Alt+Esc, only while recording
 }
 void StopRecording(){if(recorder!=null){bar.Ending();recorder.Stop();}}
 void Recorded(Recorder r){
  if(bar!=null){bar.Close();bar.Dispose();bar=null;}
  recorder=null;UnregisterHotKey(Handle,StopId+1);TrayIcon();
  if(r.Error!=null)Tell("Recording stopped. "+r.Error);
  else if(Settings.Thumbnail&&r.First!=null)ShowThumb(r.First,r.Area.Location).Path=r.Path;
  if(r.First!=null)r.First.Dispose();
 }

 // ---- Tray and menus
 void Tell(string text){if(tray!=null)tray.ShowBalloonTip(5000,"Snap Orbit",text,ToolTipIcon.None);}
 void TrayIcon(){
  using(var b=Mark(SystemInformation.SmallIconSize.Width,Accent(),recorder!=null)){
   IntPtr h=b.GetHicon();tray.Icon=Icon.FromHandle(h);if(trayHandle!=IntPtr.Zero)DestroyIcon(trayHandle);trayHandle=h;
  }
  tray.Text=recorder!=null?"Snap Orbit is recording. Click to stop.":"Snap Orbit";
 }
 // The app mark: a viewfinder, with four rounded grey corners around a dot in the accent colour that Kana Orbit
 // lights its ring with. The dot turns red while recording.
 static Bitmap Mark(int n,Color lit,bool recording){
  var b=new Bitmap(n,n,PixelFormat.Format32bppArgb);
  using(var g=Graphics.FromImage(b)){
   Draw.Smooth(g);float w=Math.Max(2,(float)Math.Round(n*.13f)),o=w/2+(n>=32?n*.03f:0),e=n-o,c=n*.2f,arm=n*.26f;
   using(var p=new Pen(Color.FromArgb(150,150,155),w){StartCap=LineCap.Round,EndCap=LineCap.Round})
    foreach(int sx in new[]{0,1})foreach(int sy in new[]{0,1})using(var k=new GraphicsPath()){
     float x=sx==0?o:e,y=sy==0?o:e,dx=sx==0?1:-1,dy=sy==0?1:-1,h=c*.45f;
     k.AddLine(x,y+dy*arm,x,y+dy*c);k.AddBezier(x,y+dy*c,x,y+dy*h,x+dx*h,y,x+dx*c,y);k.AddLine(x+dx*c,y,x+dx*arm,y);g.DrawPath(p,k);
    }
   float r=n*.19f;using(var f=new SolidBrush(recording?Color.FromArgb(255,69,58):lit))g.FillEllipse(f,n/2f-r,n/2f-r,2*r,2*r);
  }
  return b;
 }
 // The Windows accent, lightened if need be until it shows on a dark taskbar, as Kana Orbit does it.
 static Color Accent(){
  object v=null;try{v=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM","AccentColor",null);}catch(Exception){}
  if(!(v is int))return Color.White;
  int n=(int)v;var c=Color.FromArgb(n&255,n>>8&255,n>>16&255);
  for(int i=0;i<12&&(Luma(c)+.05)/(Luma(Color.FromArgb(24,24,26))+.05)<3;i++)c=Draw.Mix(c,Color.White,.1);
  return c;
 }
 static double Luma(Color c){
  Func<int,double> f=v=>{double x=v/255.0;return x<=.03928?x/12.92:Math.Pow((x+.055)/1.055,2.4);};
  return .2126*f(c.R)+.7152*f(c.G)+.0722*f(c.B);
 }
 static void SaveIcon(string path){
  int[] sizes={16,20,24,32,48,64,256};
  using(var f=new BinaryWriter(File.Create(path))){
   f.Write((short)0);f.Write((short)1);f.Write((short)sizes.Length);int at=6+16*sizes.Length;var images=new List<byte[]>();
   foreach(int n in sizes)using(var b=Mark(n,Color.White,false))using(var m=new MemoryStream()){
    b.Save(m,ImageFormat.Png);var bytes=m.ToArray();images.Add(bytes);
    f.Write((byte)n);f.Write((byte)n);f.Write((short)0);f.Write((short)1);f.Write((short)32);f.Write(bytes.Length);f.Write(at);at+=bytes.Length;
   }
   foreach(var i in images)f.Write(i);
  }
 }
 class FlatRenderer:ToolStripRenderer {
  Color Grey(int light,int dark){int v=Settings.Light?light:dark;return Color.FromArgb(v,v,v+2);}
  static void Fill(Graphics g,Color c,Rectangle r){using(var b=new SolidBrush(c))g.FillRectangle(b,r);}
  protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){Fill(e.Graphics,Grey(250,28),e.AffectedBounds);}
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){using(var p=new Pen(Grey(222,54)))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
  protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
  protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){if(e.Item.Selected&&e.Item.Enabled)Fill(e.Graphics,Grey(234,52),new Rectangle(4,0,e.Item.Width-7,e.Item.Height));}
  protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){Fill(e.Graphics,Grey(222,54),new Rectangle(12,e.Item.Height/2,e.Item.Width-23,1));}
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
   var r=new Rectangle(e.TextRectangle.X,0,e.TextRectangle.Width,e.Item.Height-1);
   TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,r,e.Text!=e.Item.Text?Grey(104,148):Grey(26,240),e.TextFormat&~TextFormatFlags.Bottom|TextFormatFlags.VerticalCenter);
  }
  protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;float u=e.Item.Height/28f,x=e.ArrowRectangle.X+e.ArrowRectangle.Width/2f,y=(e.Item.Height-1)/2f;
   using(var p=new Pen(Grey(104,148),1.4f*u))g.DrawLines(p,new[]{new PointF(x-2*u,y-4*u),new PointF(x+2*u,y),new PointF(x-2*u,y+4*u)});
  }
  protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;var r=e.ImageRectangle;float u=r.Height/16f,x=r.X+r.Width/2f,y=(e.Item.Height-1)/2f+u;
   using(var p=new Pen(Grey(26,240),1.6f*u){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(p,new[]{new PointF(x-4*u,y),new PointF(x-1.2f*u,y+3*u),new PointF(x+4.2f*u,y-3.2f*u)});
  }
 }
 readonly List<Action> sync=new List<Action>();
 ToolStripMenuItem Item(ToolStripItemCollection to,string text,Func<string> keys,Func<bool> on,Action run){
  var m=new ToolStripMenuItem(text){Padding=new Padding(0,4,0,4)};
  if(keys!=null)sync.Add(()=>m.ShortcutKeyDisplayString=keys());if(on!=null)sync.Add(()=>m.Checked=on());
  if(run!=null)m.Click+=(s,e)=>{run();Settings.Save();};
  to.Add(m);return m;
 }
 static ContextMenuStrip NewMenu(){return new ContextMenuStrip{Renderer=new FlatRenderer(),Font=new Font("Segoe UI",9.5f),ShowImageMargin=false,ShowCheckMargin=true,Padding=new Padding(1,5,1,5)};}
 ToolStripItemCollection Sub(string text){
  var m=Item(menu.Items,text,null,null,null);m.DropDown.Renderer=menu.Renderer;m.DropDown.Font=menu.Font;m.DropDown.Padding=new Padding(1,5,1,5);return m.DropDownItems;
 }
 void BuildMenu(){
  menu=NewMenu();var top=menu.Items;
  Action<Action> after=a=>{var t=new System.Windows.Forms.Timer{Interval=180};t.Tick+=(s,e)=>{t.Dispose();a();};t.Start();}; // let the menu fade first
  Item(top,"Capture screen",()=>Settings.Combos[1].ToString(),null,()=>after(()=>{copyOnly=false;Close(true);GrabScreen();}));
  Item(top,"Capture selection",()=>Settings.Combos[2].ToString(),null,()=>after(()=>Snip(false,false)));
  Item(top,"Capture window",()=>"then Space",null,()=>after(()=>Snip(true,false)));
  Item(top,"Open the wheel",()=>Settings.Combos[0].ToString(),null,()=>after(()=>OpenWheel(false)));
  var end=Item(top,"Stop recording",null,null,StopRecording);sync.Add(()=>end.Visible=recorder!=null);
  top.Add(new ToolStripSeparator());
  var t2=Sub("Save to");Func<Environment.SpecialFolder,string> known=Environment.GetFolderPath;
  Item(t2,"Desktop",null,()=>Settings.Folder=="",()=>Settings.Folder="");
  foreach(var f in new[]{"Documents","Pictures"}){string path=known(f=="Documents"?Environment.SpecialFolder.MyDocuments:Environment.SpecialFolder.MyPictures);Item(t2,f,null,()=>Settings.Folder==path,()=>Settings.Folder=path);}
  t2.Add(new ToolStripSeparator());
  var other=Item(t2,"Other folder…",null,()=>Settings.Folder!=""&&Settings.Folder!=known(Environment.SpecialFolder.MyDocuments)&&Settings.Folder!=known(Environment.SpecialFolder.MyPictures),()=>{
   using(var d=new FolderBrowserDialog{Description="Where should screenshots be saved?",SelectedPath=Settings.SaveTo})if(d.ShowDialog()==DialogResult.OK)Settings.Folder=d.SelectedPath;});
  Item(top,"Also copy to the clipboard",null,()=>Settings.Copy,()=>Settings.Copy=!Settings.Copy);
  Item(top,"Show a thumbnail",null,()=>Settings.Thumbnail,()=>Settings.Thumbnail=!Settings.Thumbnail);
  Item(top,"Shadow around windows",null,()=>Settings.Shadow,()=>Settings.Shadow=!Settings.Shadow);
  top.Add(new ToolStripSeparator());
  t2=Sub("Recording");
  Item(t2,"30 frames a second",null,()=>Settings.Fps==30,()=>Settings.Fps=30);
  Item(t2,"60 frames a second",null,()=>Settings.Fps==60,()=>Settings.Fps=60);
  t2.Add(new ToolStripSeparator());
  Item(t2,"Show the pointer",null,()=>Settings.Pointer,()=>Settings.Pointer=!Settings.Pointer);
  t2=Sub("Theme");
  foreach(var o in new[]{"Light|light","Dark|dark","Match Windows|windows"}){var p=o.Split('|');Item(t2,p[0],null,()=>Settings.Theme==p[1],()=>Settings.Theme=p[1]);}
  t2=Sub("Shortcuts");
  for(int i=0;i<purposes.Length;i++){int n=i;Item(t2,purposes[i]+"…",()=>Settings.Combos[n].ToString(),null,()=>Later(()=>EditCombo(n)));}
  t2.Add(new ToolStripSeparator());
  Item(t2,"Use the original keys",null,()=>{for(int i=0;i<4;i++)if(!Settings.Combos[i].Same(Settings.Defaults[i]))return false;return true;},()=>{Unclaim();Array.Copy(Settings.Defaults,Settings.Combos,4);retry.Start();Claim();ReportTaken();});
  Item(top,"Start with Windows",null,()=>Settings.AtStart,()=>Settings.AtStart=!Settings.AtStart);
  top.Add(new ToolStripSeparator());
  Item(top,"Quit",null,null,()=>Application.ExitThread());
  menu.Opening+=(s,e)=>{Close(false);foreach(var f in sync)f();};

  thumbMenu=NewMenu();thumbMenu.ShowCheckMargin=false;
  Action<string,Action<Thumbnail>> add=(text,run)=>Item(thumbMenu.Items,text,null,null,()=>{var t=thumbMenu.Tag as Thumbnail;if(t!=null&&!t.IsDisposed&&t.Path!=null){run(t);t.Dismiss();}});
  add("Open",t=>Launch(t.Path));
  add("Show in folder",t=>Process.Start("explorer.exe","/select,\""+t.Path+"\""));
  add("Copy file",t=>{var d=new DataObject();d.SetFileDropList(new System.Collections.Specialized.StringCollection{t.Path});try{Clipboard.SetDataObject(d,true,8,60);}catch(ExternalException){}});
  add("Move to Recycle Bin",t=>Recycle(t.Path));
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct FILEOP{public IntPtr owner;public uint what;public string from,to;public ushort flags;public bool aborted;public IntPtr map;public string title;}
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHFileOperation(ref FILEOP f);
 static void Recycle(string path){var f=new FILEOP{what=3,from=path+"\0",flags=0x40|0x10|0x400|4};SHFileOperation(ref f);}
 void ShowMenu(){SetForegroundWindow(Handle);menu.Show(Cursor.Position);}
 protected override void Dispose(bool d){
  if(d&&tray!=null){
   if(recorder!=null)recorder.Wait(); // finish the file before leaving
   Close(true);Unclaim();retry.Dispose();tray.Visible=false;tray.Dispose();tray=null;
   if(bar!=null)bar.Dispose();if(thumb!=null)thumb.Dispose();wheel.Dispose();selector.Dispose();
  }
  base.Dispose(d);
 }

 // ---- Starting up. Running it again replaces the copy already running.
 static void ReplaceRunning(EventWaitHandle quit,Mutex gate){quit.Set();try{gate.WaitOne(4000);}catch(AbandonedMutexException){}quit.Reset();}
 [STAThread] static void Main(string[] args){
  SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
  string how=args.Length>0?args[0]:"";
  if(how=="/icon"){SaveIcon(args[1]);return;}
  if(how=="/test"){Test(args[1]);return;}
  Layered.Reveal=how=="/visible"||how=="/stage";
  if(how=="/stage"){var n=Array.ConvertAll(args[1].Split(','),int.Parse);Desk.Stage=new Rectangle(n[0],n[1],n[2],n[3]);}
  using(var quit=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\SnapOrbit_quit"))using(var gate=new Mutex(false,"Local\\SnapOrbit")){
   bool mine;try{mine=gate.WaitOne(0);}catch(AbandonedMutexException){mine=true;}
   if(!mine)ReplaceRunning(quit,gate);
   Settings.Persist=true;Settings.Load();
   using(var app=new App()){
    var watch=ThreadPool.RegisterWaitForSingleObject(quit,(o,late)=>app.Post(()=>Application.ExitThread()),null,-1,true);
    Application.Run();watch.Unregister(null);
   }
   try{gate.ReleaseMutex();}catch(ApplicationException){}
  }
 }

 // ---- Self-test: checks what can be checked without anyone at the keyboard, and saves pictures of the wheel
 static void Check(bool ok,string what){if(!ok)throw new Exception(what);}
 static unsafe void Test(string dir){
  try{
   Wheel.CheckHits();Drag.Check(Check);
   Combo c;foreach(string ok in new[]{"PrintScreen","Alt+Shift+4","F9","Ctrl+Alt+H","Alt+PrintScreen"})Check(Combo.Parse(ok,out c)&&c.ToString()==ok,"shortcut "+ok);
   foreach(string bad in new[]{"","A","Ctrl+C","Alt+F4","Esc","Shift+4"})Check(!Combo.Parse(bad,out c),"unsafe shortcut "+bad);
   // Every ordinary colour must survive the trip through linear light at any brightness setting.
   foreach(float white in new[]{1f,2.5f,4f,6f}){
    var from=new ushort[256*4];var to=new byte[256*4];
    for(int i=0;i<256;i++){double v=i/255.0;v=v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);ushort h=ToHalf(v*white);from[i*4]=from[i*4+1]=from[i*4+2]=h;}
    fixed(ushort* f=from)fixed(byte* t=to)new Tone(white).Convert((byte*)f,2048,t,1024,256,1,false);
    for(int i=0;i<256;i++)Check(to[i*4]==i&&to[i*4+1]==i&&to[i*4+2]==i,"grey "+i+" at white "+white+" became "+to[i*4]);
   }
   using(var back=new Bitmap(600,600)){
    using(var g=Graphics.FromImage(back)){
     g.Clear(Color.FromArgb(92,70,34));g.RotateTransform(-14);
     for(int i=-10;i<50;i++)using(var p=new Pen(i%2==0?Color.FromArgb(128,140,52):Color.FromArgb(74,48,26),9))g.DrawLine(p,-300,i*18,900,i*18);
    }
    using(var w=new Wheel()){
     w.CanRepeat=true;
     using(var b=w.Still(back,Mode.Screen,-1,2))b.Save(Path.Combine(dir,"wheel-light.png"));
     using(var b=w.Still(back,Mode.RecordArea,1,2))b.Save(Path.Combine(dir,"wheel-record.png"));
     Settings.Theme="dark";using(var b=w.Still(back,Mode.Area,-1,2))b.Save(Path.Combine(dir,"wheel-dark.png"));Settings.Theme="light";
     using(var white=new Bitmap(8,8)){using(var g=Graphics.FromImage(white))g.Clear(Color.White);using(var b=w.Still(white,Mode.Screen,-1,1))b.Save(Path.Combine(dir,"wheel-white.png"));
      using(var g=Graphics.FromImage(white))g.Clear(Color.Black);using(var b=w.Still(white,Mode.Screen,-1,1))b.Save(Path.Combine(dir,"wheel-black.png"));}
    }
   }
   File.WriteAllText(Path.Combine(dir,"check.txt"),"PASS");
  }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"check.txt"),ex.ToString());Environment.ExitCode=1;}
 }
 static ushort ToHalf(double v){
  if(v<Math.Pow(2,-14))return (ushort)Math.Round(v*Math.Pow(2,24));
  int e=(int)Math.Floor(Math.Log(v,2));int m=(int)Math.Round((v/Math.Pow(2,e)-1)*1024);return (ushort)((e+15<<10)+m);
 }
}
