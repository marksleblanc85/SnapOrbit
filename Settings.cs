using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

// Saved choices, kept beside the program so it stays portable. If the folder is read-only they last for the session.
static class Settings {
 public static string Folder="";      // empty means the Desktop
 public static bool Copy=true,Thumbnail=true,Shadow=true,Pointer=true;
 public static int Fps=30;
 public static Point Wheel;          // where the wheel was dragged to; empty means bottom centre
 public static Rectangle Last;       // the last area, offered again by the wheel
 public static string Theme="light";  // light, dark or windows
 public static readonly Combo[] Defaults={new Combo(0x2C,0),new Combo('3',5),new Combo('4',5),new Combo('5',5)};
 public static readonly Combo[] Combos=(Combo[])Defaults.Clone();
 public static readonly string[] Names={"wheel","screen","selection","wheel2"};
 public static string FilePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SnapOrbit.ini");
 public static bool Persist;

 public static bool Light{get{
  if(Theme!="windows")return Theme!="dark";
  object v=null;try{v=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",null);}catch(Exception){}
  return v is int&&(int)v==1;
 }}
 public static string SaveTo{get{return Folder!=""&&Directory.Exists(Folder)?Folder:Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);}}
 public static void Load(){
  try{
   if(!File.Exists(FilePath))return;
   foreach(string line in File.ReadAllLines(FilePath)){
    int at=line.IndexOf('=');if(at<0)continue;string k=line.Substring(0,at).Trim(),v=line.Substring(at+1).Trim();
    switch(k){
     case "folder":Folder=v;break;
     case "copy":Copy=v!="0";break;
     case "thumbnail":Thumbnail=v!="0";break;
     case "shadow":Shadow=v!="0";break;
     case "pointer":Pointer=v!="0";break;
     case "fps":Fps=v=="60"?60:30;break;
     case "theme":if(v=="light"||v=="dark"||v=="windows")Theme=v;break;
     case "area":var p=v.Split(',');int ax,ay,aw,ah;if(p.Length==4&&int.TryParse(p[0],out ax)&&int.TryParse(p[1],out ay)&&int.TryParse(p[2],out aw)&&int.TryParse(p[3],out ah))Last=new Rectangle(ax,ay,aw,ah);break;
     case "wheelat":var w=v.Split(',');int wx,wy;if(w.Length==2&&int.TryParse(w[0],out wx)&&int.TryParse(w[1],out wy))Wheel=new Point(wx,wy);break;
     default:Combo c;int i=Array.IndexOf(Names,k);if(i>=0&&Combo.Parse(v,out c))Combos[i]=c;break;
    }
   }
   for(int i=0;i<Combos.Length;i++)for(int j=0;j<i;j++)if(Combos[i].Same(Combos[j])){Array.Copy(Defaults,Combos,Defaults.Length);return;}
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 public static void Save(){
  if(!Persist)return;
  var l=new List<string>{"folder="+Folder,"copy="+(Copy?1:0),"thumbnail="+(Thumbnail?1:0),"shadow="+(Shadow?1:0),"pointer="+(Pointer?1:0),"fps="+Fps,"theme="+Theme,"area="+Last.X+","+Last.Y+","+Last.Width+","+Last.Height,"wheelat="+Wheel.X+","+Wheel.Y};
  for(int i=0;i<Combos.Length;i++)l.Add(Names[i]+"="+Combos[i]);
  try{File.WriteAllLines(FilePath,l);}catch(IOException){}catch(UnauthorizedAccessException){}
 }

 // Starting with Windows is an entry under the user's own Run key, present only while the menu item is ticked.
 const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 public static bool AtStart{
  get{using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)){var v=k==null?null:k.GetValue("SnapOrbit") as string;return v!=null&&v.Trim('"').Equals(Application.ExecutablePath,StringComparison.OrdinalIgnoreCase);}}
  set{using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)){if(value)k.SetValue("SnapOrbit","\""+Application.ExecutablePath+"\"");else k.DeleteValue("SnapOrbit",false);}}
 }
}

struct Combo {
 public int Key;public uint Mods; // as RegisterHotKey expects: 1 Alt, 2 Ctrl, 4 Shift
 public Combo(int key,uint mods){Key=key;Mods=mods;}
 public bool Same(Combo o){return Key==o.Key&&Mods==o.Mods;}
 public override string ToString(){return ModText(Mods)+KeyName(Key);}
 public static string ModText(uint m){return ((m&2)!=0?"Ctrl+":"")+((m&1)!=0?"Alt+":"")+((m&4)!=0?"Shift+":"");}
 static string KeyName(int k){
  if(k>=0x70&&k<=0x87)return "F"+(k-0x6F);
  if(k>='A'&&k<='Z'||k>='0'&&k<='9')return ((char)k).ToString();
  if(k>=0x60&&k<=0x69)return "Num"+(k-0x60);
  switch(k){
   case 0x2C:return "PrintScreen";case 0x2D:return "Insert";case 0x24:return "Home";case 0x23:return "End";
   case 0x21:return "PageUp";case 0x22:return "PageDown";case 0x13:return "Pause";case 0x91:return "ScrollLock";
   case 0xC0:return "`";case 0xBA:return ";";case 0xBB:return "=";case 0xBC:return ",";
   case 0xBD:return "-";case 0xBE:return ".";case 0xBF:return "/";case 0xDB:return "[";case 0xDC:return "\\";case 0xDD:return "]";case 0xDE:return "'";
  }
  return null;
 }
 // Keys that type something need two modifiers, so everyday shortcuts such as Ctrl+C are never taken over.
 public bool Usable{get{
  if(KeyName(Key)==null||Key==0x73&&Mods==1)return false; // Alt+F4 closes windows
  bool special=Key>=0x70&&Key<=0x87||Key==0x2C||Key==0x2D||Key>=0x21&&Key<=0x24||Key==0x13||Key==0x91;
  return special||Mods==3||Mods==5||Mods==6||Mods==7;
 }}
 public static bool Parse(string s,out Combo c){
  c=new Combo();s=s.Replace(" ","");
  foreach(var m in new[]{"Ctrl+","Alt+","Shift+"}){
   int at=s.IndexOf(m,StringComparison.OrdinalIgnoreCase);if(at<0)continue;
   s=s.Remove(at,m.Length);c.Mods|=m=="Ctrl+"?2u:m=="Alt+"?1u:4u;
  }
  for(int k=1;k<255;k++)if(string.Equals(KeyName(k),s,StringComparison.OrdinalIgnoreCase)){c.Key=k;return c.Usable;}
  return false;
 }
}

// The small window that listens for a new shortcut.
class KeyWindow:Form {
 readonly string title;readonly float u;readonly Func<Combo,string> attempt;readonly Combo current;
 string shown,note="Press a new key";bool done,problem;
 readonly Color back,ink,tile;
 readonly Timer close=new Timer{Interval=650};
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
 public KeyWindow(string title,Combo current,Func<Combo,string> attempt){
  this.title=title;this.attempt=attempt;this.current=current;shown=current.ToString();
  bool light=Settings.Light;back=light?Color.FromArgb(249,249,250):Color.FromArgb(28,28,30);ink=light?Color.FromArgb(26,26,28):Color.FromArgb(245,245,246);tile=light?Color.FromArgb(232,232,235):Color.FromArgb(62,62,66);
  u=Draw.Scale(Cursor.Position);var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
  Text="SnapOrbit shortcut";AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  DoubleBuffered=true;ShowInTaskbar=false;TopMost=true;KeyPreview=true;BackColor=back;Size=new Size((int)(340*u),(int)(196*u));
  Location=new Point(screen.X+(screen.Width-Width)/2,screen.Y+(screen.Height-Height)/2);
  close.Tick+=(s,e)=>{close.Stop();Close();};
  Shown+=(s,e)=>{SetForegroundWindow(Handle);Activate();};Deactivate+=(s,e)=>{if(!done)Close();};
 }
 static uint Held(){var m=ModifierKeys;return ((m&Keys.Control)!=0?2u:0)|((m&Keys.Alt)!=0?1u:0)|((m&Keys.Shift)!=0?4u:0);}
 protected override bool ProcessCmdKey(ref Message msg,Keys data){
  if(done)return true;int k=(int)(data&Keys.KeyCode);
  if(k==27){Close();return true;}
  if(k==16||k==17||k==18){Waiting();return true;}
  Try(k);return true;
 }
 void Try(int k){
  var c=new Combo(k,Held());string error=attempt(c);problem=error!=null;
  if(problem)note=error;else{shown=c.ToString();note="Saved";done=true;close.Start();}
  Invalidate();
 }
 void Waiting(){uint m=Held();problem=false;note="Press a new key";shown=m==0?current.ToString():Combo.ModText(m)+"…";Invalidate();}
 protected override void OnKeyUp(KeyEventArgs e){
  if(!done&&e.KeyCode==Keys.PrintScreen)Try(0x2C); // Windows reports this key only as it is let go
  else if(!done&&!problem)Waiting();
  e.Handled=true;
 }
 protected override void OnMouseDown(MouseEventArgs e){if(!done)Close();}
 protected override void Dispose(bool d){if(d)close.Dispose();base.Dispose(d);}
 void Line(Graphics g,string t,float y,float size,double strength,bool strong){
  using(var f=new Font(strong?"Segoe UI Semibold":"Segoe UI",size*u,GraphicsUnit.Pixel))
   TextRenderer.DrawText(g,t,f,new Rectangle(0,(int)((y-20)*u),Width,(int)(40*u)),Draw.Mix(back,ink,strength),back,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  Line(g,title,30,14,.78,false);
  string label=shown.Replace("+"," + ");
  using(var f=new Font("Segoe UI Semibold",22*u,GraphicsUnit.Pixel)){
   var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
   int w=Math.Max((int)(96*u),TextRenderer.MeasureText(g,label,f,Size.Empty,flags).Width+(int)(28*u));
   var r=new Rectangle((Width-w)/2,(int)(58*u),w,(int)(52*u));Color fill=done?ink:tile;
   using(var p=Draw.Round(r,7*u))using(var b=new SolidBrush(fill))g.FillPath(b,p);
   TextRenderer.DrawText(g,label,f,r,done?back:ink,fill,flags);
  }
  Line(g,note,136,14,problem||done?1:.78,problem);
  if(!done)Line(g,"Esc to cancel",164,12,.62,false);
  using(var pen=new Pen(Draw.Mix(back,ink,.18)))g.DrawRectangle(pen,0,0,Width-1,Height-1);
 }
}
