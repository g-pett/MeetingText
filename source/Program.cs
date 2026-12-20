using System.Linq;
using System.Drawing.Drawing2D;
using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;
[assembly: AssemblyTitle("MeetingText")]
[assembly: AssemblyProduct("MeetingText")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyInformationalVersion("1.6.0")]
namespace MeetingText {
static class Program {
 [STAThread] static int Main(string[] args) {
  string root=AppDomain.CurrentDomain.BaseDirectory;
  if(args.Length>0){
   Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
   Console.SetError(new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true});
  }
  if(args.Length==1 && args[0]=="--check-updates"){
   try{Console.WriteLine(Release.Latest().GetAwaiter().GetResult()??"up-to-date");return 0;}
   catch(Exception ex){Console.Error.WriteLine(ex.GetBaseException().Message);return 1;}
  }
  if(args.Length>0 && args[0]=="--transcribe") {
   try {
    if(args.Length<3) throw new ArgumentException("Usage: --transcribe input output [--model base|small|medium|large-v3-turbo] [--language ru|en|auto] [--save-audio] [--speakers auto|1..50] [--auto-device|--cpu|--cuda]");
    var o=new TranscriptionOptions {InputPath=Path.GetFullPath(args[1]),OutputDirectory=Path.GetFullPath(args[2])};
    for(int i=3;i<args.Length;i++) {
     if(args[i]=="--model" && i+1<args.Length) o.ModelId=args[++i];
     else if(args[i]=="--language" && i+1<args.Length) o.Language=args[++i];
     else if(args[i]=="--speakers" && i+1<args.Length) {o.Separate=true; string n=args[++i];o.Count=n=="auto"?0:int.Parse(n);}
     else if(args[i]=="--cuda") {o.Automatic=false;o.Cuda=true;}
     else if(args[i]=="--auto-device") o.Automatic=true;
     else if(args[i]=="--cpu") {o.Automatic=false;o.Cuda=false;}
     else if(args[i]=="--save-audio") o.SaveAudio=true;
     else throw new ArgumentException("Unknown argument: "+args[i]);
    }
    var r=new Transcriber(root).RunAsync(o,new ConsoleProgress(),CancellationToken.None).GetAwaiter().GetResult();
    Console.WriteLine(r.TextPath); return 0;
   } catch(Exception ex) { Console.Error.WriteLine(ex.GetBaseException().Message); return 1; }
  }
  Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
  Application.Run(new MainForm(root)); return 0;
 }
 class ConsoleProgress:IProgress<ProgressUpdate> { public void Report(ProgressUpdate p) {Console.WriteLine(p.Stage+(p.Percent<0?" ":" "+p.Percent+"% ")+p.Message);} }
}
sealed partial class MainForm:Form {
 readonly string root;
 readonly TextBox input=new TextBox(),destination=new TextBox(),details=new TextBox();
 readonly CueTextBox transcript=new CueTextBox();
 readonly Label state=new SmoothLabel(),elapsed=new SmoothLabel();
 readonly Stopwatch watch=new Stopwatch();
 readonly ToolTip tips=new ToolTip();
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 CancellationTokenSource cancellation;
 TranscriptionResult result;
 bool closeAfterCancel,light,dragging,logging;
 int model=1,language,count;
 bool separate,saveAudio;
 float scale=1,phase,shown,target;
 double[] peaks;
 string length="";
 int left,top,right,end;
 string ModelId(){return modelKeys[model];}
 string LanguageId(){return new[]{"ru","auto","en"}[language];}
 static Color Hex(string v){return ColorTranslator.FromHtml("#"+v);}
 Color Pair(string night,string day){return Hex(light?day:night);}
 Color card{get{return Pair("131f30","ffffff");}}
 Color field{get{return Pair("19293c","f4f7fb");}}
 Color line{get{return Pair("2b3c52","d4dfe9");}}
 Color ink{get{return Pair("eff4fe","15283c");}}
 Color dim{get{return Pair("a4b7ce","52687f");}}
 Color mint{get{return Pair("64e6cd","007b70");}}
 Color SelectionFill{get{return Mix(card,mint,light?.067f:.075f);}}
 Color SelectionEdge{get{return Mix(line,mint,.45f);}}
 Color violet{get{return Pair("afa5ff","6652c4");}}
 int P(float n){return (int)Math.Round(n*scale);}
 static Color Mix(Color a,Color b,float t){return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
 static void Box(Graphics g,int x,int y,int w,int h,int radius,Color bg,Color edge){
  using(var path=new GraphicsPath()){
   int d=radius*2;
   path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
   path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);path.CloseFigure();
   using(var brush=new SolidBrush(bg))g.FillPath(brush,path);
   using(var pen=new Pen(edge))g.DrawPath(pen,path);
  }
 }
 static void Txt(Graphics g,string value,int x,int y,int w,int h,int size,Color color,bool bold=false,bool center=false,string face=null){
  using(var font=display!=null&&bold&&size>=18&&size<=25?new Font(display,size,FontStyle.Regular,GraphicsUnit.Pixel):face==null?Face(size,bold?FontStyle.Bold:FontStyle.Regular):new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
  using(var brush=new SolidBrush(color))
  using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=center?StringAlignment.Center:StringAlignment.Near,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
   g.DrawString(value,font,brush,new RectangleF(x,y,w,h),fmt);
 }
 [System.Runtime.InteropServices.DllImport("gdi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 static extern int AddFontResourceEx(string path,uint flags,IntPtr reserved);
 static readonly System.Drawing.Text.PrivateFontCollection faces=new System.Drawing.Text.PrivateFontCollection();
 static Font Face(float size,FontStyle style){if(style==FontStyle.Bold&&medium!=null)return new Font(medium,size,FontStyle.Regular,GraphicsUnit.Pixel);return custom==null?new Font(family,size,style,GraphicsUnit.Pixel):new Font(custom,size,style,GraphicsUnit.Pixel);}
 static FontFamily custom,display,medium;
 static string family="Segoe UI";
 static void LoadFaces(string root){
  foreach(string style in new[]{"Regular","Bold","Display"}){
   string path=Path.Combine(root,"fonts","MeetingUI-"+style+".ttf");
   if(!File.Exists(path))return;
   Components.Verify(root,"fonts/MeetingUI-"+style+".ttf");
   AddFontResourceEx(path,16,IntPtr.Zero);
   faces.AddFontFile(path);
  }
  medium=faces.Families.FirstOrDefault(x=>x.Name=="Meeting Medium");display=faces.Families.FirstOrDefault(x=>x.Name=="Meeting Display");custom=faces.Families.FirstOrDefault(x=>x.Name=="Meeting UI");if(custom!=null)family=custom.Name;
 }
 static GraphicsPath Round(float x,float y,float w,float h,float r){
  var p=new GraphicsPath();float d=r*2;
  p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
  p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
 }
 static void Glyph(Graphics g,string id,float x,float y,float size,Color c){
  var save=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24,size/24);
  using(var p=new Pen(c,2.1f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
  using(var fill=new SolidBrush(c)){
   switch(id){
    case "info":g.DrawEllipse(p,3,3,18,18);Stroke(g,p,12,11,12,16);g.FillEllipse(fill,10.7f,6.8f,2.6f,2.6f);break;
    case "shield":using(var a=new GraphicsPath()){
     a.AddLines(new[]{new Point(12,2),new Point(20,5),new Point(20,11)});
     a.AddBezier(20,11,20,16,17,19,12,22);a.AddBezier(12,22,7,19,4,16,4,11);a.AddLine(4,11,4,5);a.CloseFigure();
     g.DrawPath(p,a);Stroke(g,p,8,12,11,15,16,9);
    }break;
    case "import":Stroke(g,p,12,15,12,2);Stroke(g,p,7,7,12,2,17,7);Stroke(g,p,3,15,3,20,21,20,21,15);break;
    case "bolt": Stroke(g,p,14,2,4,14,11,14,10,22,20,10,13,10,14,2);break;
    case "spark": Stroke(g,p,10,3,12,10,19,12,12,14,10,21,8,14,1,12,8,10,10,3);Stroke(g,p,19,2,19,7);Stroke(g,p,16.5f,4.5f,21.5f,4.5f);Stroke(g,p,20,17,20,21);Stroke(g,p,18,19,22,19);break;
    case "tune": Stroke(g,p,3,7,6,7);g.DrawEllipse(p,6,5,4,4);Stroke(g,p,10,7,21,7);Stroke(g,p,3,17,14,17);g.DrawEllipse(p,14,15,4,4);Stroke(g,p,18,17,21,17);break;
    case "clock":g.DrawEllipse(p,3,3,18,18);Stroke(g,p,12,7,12,12,15,14);break;
    case "check":Stroke(g,p,4,12,9,17,20,6);break;
    case "cpu":g.DrawRectangle(p,5,5,14,14);g.DrawRectangle(p,9,9,6,6);for(int i=9;i<=15;i+=6){Stroke(g,p,i,2,i,5);Stroke(g,p,i,19,i,22);Stroke(g,p,2,i,5,i);Stroke(g,p,19,i,22,i);}break;
    case "book":Stroke(g,p,12,6,6,4,2,4,2,18,6,18,12,20,18,18,22,18,22,4,18,4,12,6,12,20);break;
    case "update":
     g.DrawArc(p,3,3,18,18,188,144);Stroke(g,p,20,2,20,8,14,8);
     g.DrawArc(p,3,3,18,18,8,144);Stroke(g,p,4,22,4,16,10,16);break;
    case "trash":Stroke(g,p,3,6,21,6);Stroke(g,p,9,6,9,3,15,3,15,6);Stroke(g,p,5,7,6,21,18,21,19,7);Stroke(g,p,10,10,10,17);Stroke(g,p,14,10,14,17);break;
    case "search":g.DrawEllipse(p,3,3,13,13);Stroke(g,p,15,15,21,21);break;
    case "pause":using(var a=Round(5,3,5,18,2))g.FillPath(fill,a);using(var a=Round(14,3,5,18,2))g.FillPath(fill,a);break;
    case "back5":case "forward5":
     var mirror=g.Save();if(id=="forward5"){g.TranslateTransform(24,0);g.ScaleTransform(-1,1);}
     g.DrawArc(p,3,3,18,18,-135,285);Stroke(g,p,3,2,3,8,9,8);g.Restore(mirror);
     using(var f=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Pixel))
     using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
      g.DrawString("5",f,fill,new RectangleF(0,0,24,24),fmt);break;
    case "follow":Stroke(g,p,3,5,15,5);Stroke(g,p,3,10,12,10);Stroke(g,p,3,15,12,15);Stroke(g,p,18,9,18,21,14,17);Stroke(g,p,18,21,22,17);break;
    case "pencil":Stroke(g,p,4,16,16,4,20,8,8,20,3,21,4,16);Stroke(g,p,13,7,17,11);break;
    case "undo":Stroke(g,p,3,9,8,4);Stroke(g,p,3,9,8,14);g.DrawArc(p,5,8,16,12,-90,180);break;
    case "history":g.DrawArc(p,3,3,18,18,193,321);Stroke(g,p,2,4,2,10,8,10);Stroke(g,p,12,7,12,12,16,14);break;
    case "system":g.DrawRectangle(p,2,4,20,13);Stroke(g,p,12,17,12,21);Stroke(g,p,8,21,16,21);break;
    case "left":Stroke(g,p,15,5,8,12,15,19);break;
    case "right":Stroke(g,p,9,5,16,12,9,19);break;
    case "min":Stroke(g,p,5,12,19,12);break;
    case "max":g.DrawRectangle(p,5,5,14,14);break;
    case "close":Stroke(g,p,5,5,19,19);Stroke(g,p,5,19,19,5);break;
    case "play":
     using(var path=new GraphicsPath()){
      path.AddBezier(5,5,5,2,7,1,9,2.5f);path.AddLine(9,2.5f,21,10);
      path.AddBezier(21,10,23,11,23,13,21,14);path.AddLine(21,14,9,21.5f);
      path.AddBezier(9,21.5f,7,23,5,22,5,19);path.CloseFigure();g.FillPath(fill,path);
     }break;
    case "stop":using(var a=Round(4,4,16,16,4))g.FillPath(fill,a);break;
    case "copy":
     using(var a=Round(8,8,13,13,3))g.DrawPath(p,a);
     g.DrawBezier(p,4,16,2,16,2,15,2,13);Stroke(g,p,2,13,2,6);
     g.DrawArc(p,2,2,8,8,180,90);Stroke(g,p,6,2,13,2);g.DrawArc(p,10,2,6,6,270,90);break;
    case "people":
     g.DrawEllipse(p,5,3,8,8);g.DrawBezier(p,2,20,2,12,16,12,16,20);g.DrawArc(p,12,3,7,8,-74,148);g.DrawBezier(p,18,14,21,15,22,17,22,20);break;
    case "folder":
     using(var a=new GraphicsPath()){
      a.AddLines(new[]{new Point(2,8),new Point(2,5),new Point(9,5),new Point(12,8),new Point(22,8),new Point(22,18)});
      a.AddArc(18,16,4,4,0,90);a.AddLine(20,20,4,20);a.AddArc(2,16,4,4,90,90);a.CloseFigure();
      using(var b=new SolidBrush(Color.FromArgb(46,c)))g.FillPath(b,a);g.DrawPath(p,a);
     }break;
    case "save":Stroke(g,p,12,2,12,15);Stroke(g,p,7,10,12,15,17,10);g.DrawArc(p,2,15,6,6,90,90);Stroke(g,p,5,21,19,21);g.DrawArc(p,16,15,6,6,0,90);Stroke(g,p,2,18,2,15);Stroke(g,p,22,18,22,15);break;
    case "sun":g.FillEllipse(fill,7,7,10,10);for(int i=0;i<8;i++){g.TranslateTransform(12,12);g.RotateTransform(45);g.TranslateTransform(-12,-12);Stroke(g,p,12,1,12,3);}break;
    case "moon":using(var a=new GraphicsPath()){a.AddBezier(10,2,-3,6,2,26,17,21);a.AddBezier(17,21,19,20,21,18,22,15);a.AddBezier(22,15,13,18,7,11,10,2);g.FillPath(fill,a);}break;
    case "down":Stroke(g,p,5,9,12,16,19,9);break;
    case "replace":Stroke(g,p,3,7,20,7,16,3);Stroke(g,p,21,17,4,17,8,21);break;
    case "plus":Stroke(g,p,12,4,12,20);Stroke(g,p,4,12,20,12);break;
    case "log":for(int i=5;i<=19;i+=7){g.FillEllipse(fill,2,i-1.5f,3,3);Stroke(g,p,9,i,21,i);}break;
    case "wave":p.Width=2.7f;for(int i=0;i<5;i++){int a=new[]{2,6,10,5,2}[i];Stroke(g,p,3+i*4.5f,12-a,3+i*4.5f,12+a);}break;
   }
  }
  g.Restore(save);
 }
 class Tile:Button {
  public string kind,icon,small="";
  public bool active,over;
  bool down;
  public float hover;
  public MainForm host;
  public int logicalWidth,logicalHeight;
  public Tile(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);Cursor=Cursors.Hand;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;if(Parent==host)host.timer.Start();else{hover=1;Invalidate();}}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;down=false;if(Parent==host)host.timer.Start();else{hover=0;Invalidate();}}
  protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
  protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;var f=host;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(f.card);
   g.ScaleTransform(f.scale,f.scale);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   int w=logicalWidth,h=logicalHeight;
   bool main=kind=="main",header=kind=="theme",field=kind=="file"||kind=="select";
   Color fg=Enabled?f.ink:f.dim,bg=header?Hex("1b2c40"):f.field,edge=header?Hex("354960"):f.line;
   Color accent=header?Hex("87eeda"):f.mint;
   if(kind=="plan"||kind=="device"||kind=="retry"||kind=="more"){
    f.PaintChoice(g,this,w,h,Focused&&ShowFocusCues);return;
   }
   if(header){fg=f.ink;bg=f.field;edge=f.line;accent=f.mint;}
   if(this==f.recent||this==f.output||this==f.glossary){
    if((hover>0||Focused&&ShowFocusCues)&&Enabled)Box(g,1,1,w-3,h-3,10,Mix(f.card,f.field,hover),Focused&&ShowFocusCues?f.violet:Mix(f.card,f.line,hover));
    CenterAction(g,Text,icon,w,h,13,17,Enabled?f.mint:f.dim,Enabled?f.ink:f.dim,false);
    return;
   }
   if(this==f.play||this==f.followCue||this==f.editCue||this==f.speedCue||this==f.skipBack||this==f.skipForward||this==f.prevMatch||this==f.nextMatch||this==f.undoCue){
    bool selected=this==f.play||active;
    Color fillColor=selected?f.SelectionFill:Mix(f.card,f.field,hover);
    Color border=selected?f.SelectionEdge:Mix(f.card,f.line,hover);
    if(this==f.speedCue){fillColor=f.field;border=f.line;}
    if(Enabled&&(selected||hover>0||this==f.speedCue||Focused&&ShowFocusCues))
     Box(g,1,1,w-3,h-3,8,fillColor,Focused&&ShowFocusCues?f.violet:border);
    if(this==f.speedCue)Txt(g,Text,0,0,w,h-2,12,fg,true,true);
    else Glyph(g,icon,w/2-9,h/2-9,18,Enabled?(selected?f.mint:f.dim):Mix(f.card,f.dim,.55f));
    return;
   }
   if(kind=="chrome"){
    if(active||over||Focused&&ShowFocusCues)Box(g,2,2,w-5,h-5,8,over&&icon=="close"?Hex("c04851"):active?Mix(f.field,f.mint,.13f):f.field,active?f.mint:f.violet);
    Glyph(g,icon,w/2-10,h/2-10,20,!Enabled?f.dim:over&&icon=="close"?Color.White:active?f.mint:f.ink);
    if(this==f.updates&&f.available!=null)using(var a=new SolidBrush(f.mint))g.FillEllipse(a,w-11,6,6,6);
    return;
   }
   if(kind=="drop"){
    Box(g,2,2,w-5,h-5,16,Mix(bg,accent,f.dragging?.18f:.04f),Mix(edge,accent,.6f+hover*.4f));
    Glyph(g,f.input.Text==""?"plus":"wave",w/2-20,h/2-65,40,accent);
    Txt(g,f.input.Text==""?(f.AllowDrop?"Перетащите аудио или видео":"Выберите аудио или видео"):Path.GetFileName(f.input.Text),20,h/2-18,w-40,34,22,fg,true,true);
    Txt(g,f.input.Text==""?"Выбрать файл":"Заменить запись",0,h/2+20,w,26,16,accent,true,true);
    Txt(g,"WAV, MP3, M4A, FLAC, MP4, MKV и другие форматы",0,h/2+53,w,20,13,f.dim,false,true);return;
   }
   if(kind=="entry"){
    Box(g,1,1,w-3,h-5,11,bg,Focused&&ShowFocusCues?f.violet:Mix(edge,accent,hover));Glyph(g,"wave",16,h/2-13,24,accent);
    Txt(g,Text,53,4,w-100,25,15,fg,true);Txt(g,small,53,28,w-100,23,13,f.dim);Glyph(g,"right",w-35,h/2-10,18,f.dim);return;
   }
   if(kind=="toggle"){
    Txt(g,Text,0,0,w-48,h,14,fg,true);
    var track=active?f.Pair("59e3c9","009a88"):f.Pair("374b63","c3cfda");
    Box(g,w-43,h/2-12,42,24,12,track,Mix(track,accent,hover));
    int x=w-(active?23:41);
    using(var b=new SolidBrush(Color.FromArgb(54,0,25,55)))g.FillEllipse(b,x,h/2-9,20,20);
    using(var b=new LinearGradientBrush(new Point(0,h/2-10),new Point(0,h/2+11),Color.White,Hex("eff5fc")))g.FillEllipse(b,x,h/2-10,20,20);
   }else{
    if(main&&Enabled){bg=f.Pair("57e3ce","008579");fg=f.light?Color.White:Hex("082933");edge=bg;}
    if(kind=="file"&&f.input.Text==""){edge=Mix(edge,accent,.68f);bg=Mix(bg,accent,.07f);}
    if(kind=="file"&&f.dragging){edge=accent;bg=Mix(bg,accent,.18f);}
    if(!Enabled&&!field&&!main)bg=edge=f.card;
    if(down)g.TranslateTransform(0,1);
    bg=Mix(bg,down?Color.Black:main?Color.White:accent,down?.09f:hover*.1f);
    int radius=main?15:11;
    if(!down&&Enabled&&!field)using(var a=Round(2,4,w-4,h-6,radius))
    using(var b=new SolidBrush(Color.FromArgb(main?56:16,main?f.Pair("24cdb8","00685c"):Color.Black)))g.FillPath(b,a);
    using(var a=Round(1,1,w-3,h-6,radius))
    using(var b=new LinearGradientBrush(new Point(0,0),new Point(0,h),Mix(bg,Color.White,Enabled?(main?.18f:.025f):0),Mix(bg,main?Hex("007c85"):Color.Black,Enabled?(main?.13f:.035f):0)))
    using(var border=new Pen(Mix(edge,accent,hover*.8f))){
     g.FillPath(b,a);g.DrawPath(border,a);
     if(Enabled&&!field)using(var shine=new Pen(Color.FromArgb(main?105:28,Color.White)))g.DrawLine(shine,radius,2,w-radius,2);
    }
    h-=4;
    if(kind=="file"){
     Box(g,12,h/2-18,36,36,11,Mix(bg,accent,.12f),Mix(bg,accent,.15f));
     Glyph(g,f.input.Text==""?"plus":"wave",19,h/2-11,22,accent);
     Txt(g,Text,55,7,w-86,25,13,f.ink,true);Txt(g,small,55,30,w-77,23,12,f.dim);
     if(f.input.Text!="")Glyph(g,"replace",w-32,h/2-9,18,f.dim);
    }else if(kind=="select"){
     Txt(g,Text,12,0,w-50,h,14,fg,true);Glyph(g,"down",w-32,h/2-9,18,f.dim);
    }else{
     CenterAction(g,Text,icon,w,h,main?15:13,main?19:17,Enabled&&!main?accent:fg,fg,true);
    }
   }
   if(Focused&&ShowFocusCues)using(var pen=new Pen(f.violet,2))using(var a=Round(3,3,w-7,logicalHeight-9,10))g.DrawPath(pen,a);
  }
 }
 static void CenterAction(Graphics g,string text,string icon,int width,int h,int size,int ico,Color accent,Color fg,bool bold){
  int gap=String.IsNullOrEmpty(icon)?0:7;
  if(gap==0)ico=0;
  using(var font=Face(size,bold?FontStyle.Bold:FontStyle.Regular)){
   int tw=Math.Max(1,Math.Min(width-ico-gap-10,(int)Math.Ceiling(g.MeasureString(text,font).Width)+2));
   int x=(width-tw-ico-gap)/2;
   if(ico>0)Glyph(g,icon,x,(h-ico)*.5f,ico,accent);
   Txt(g,text,x+ico+gap,0,tw,h,size,fg,bold,true);
  }
 }

 readonly System.Collections.Generic.List<Tile> tiles=new System.Collections.Generic.List<Tile>();
 int deviceMode;
 bool devicesReady;
 bool analyzeVoices {get{return separate && count!=1;}}
 bool useCuda {get{return deviceMode==2 || (devicesReady && deviceMode==0 && DeviceChoice.PreferCuda(root,ModelId(),analyzeVoices,inputSeconds));}}
 Tile file,lang,models,voices,number,wav,output,start,names,copy,folder,saveAs,theme,log;
 Tile Add(string text,string kind,string icon,Action action){
  var b=new Tile{Text=text,kind=kind,icon=icon,host=this};
  b.Click+=delegate{action();};tiles.Add(b);Controls.Add(b);return b;
 }
 void Place(Tile t,int x,int y,int w,int h){t.logicalWidth=w;t.logicalHeight=h;t.SetBounds(P(x),P(y),P(w),P(h));}
 void Choose(Tile b,string[] values,int selected,Action<int> change){
  string[] icons=b==theme?new[]{"system","sun","moon"}:null;
  ShowOptions(b,values,icons,selected,delegate(int i){change(i);RefreshUI();},b==theme?220:248);
 }
 readonly string[] langs={"Русский","Автоопределение","English"};
 public MainForm(string appRoot){
  root=appRoot;try{LoadFaces(root);}catch(ArgumentException){}catch(IOException){}Text="MeetingText";StartPosition=FormStartPosition.Manual;
  var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
  DoubleBuffered=true;ResizeRedraw=true;AutoScaleMode=AutoScaleMode.None;
  using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((screen.Height-60)/720f,(screen.Width-24)/990f));
  scale=Math.Max(.7f,scale);
  Font=Face(P(14),FontStyle.Regular);
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  MinimumSize=new Size(P(980)+16,P(710)+40);

  ClientSize=new Size(Math.Min(screen.Width-24,P(1200)),Math.Min(screen.Height-55,P(830)));
  destination.Text=Path.Combine(root,"Результаты");
  try{mode=Math.Max(0,Array.IndexOf(new[]{"system","light","dark"},File.ReadAllText(Path.Combine(root,"theme.txt")).Trim()));}catch(IOException){}catch(UnauthorizedAccessException){}
  Theme(mode,false);
  theme=Add("","theme","",()=>Choose(theme,modes,mode,i=>Theme(i,true)));
  file=Add("Выбрать файл","file","",delegate{using(var d=new OpenFileDialog{Title="Выберите аудио или видео",Filter=MediaFilter})if(d.ShowDialog(this)==DialogResult.OK)SetInput(d.FileName);});
  lang=Add("","select","",()=>Choose(lang,langs,language,i=>language=i));
  SetupPlanning();
  voices=Add("Разделять голоса","toggle","",delegate{separate=!separate;RefreshUI();});
  number=Add("","select","",delegate{var items=new string[51];items[0]="Авто";for(int i=1;i<=50;i++)items[i]=i.ToString();Choose(number,items,count,i=>count=i);});
  wav=Add("Сохранить WAV","toggle","",delegate{saveAudio=!saveAudio;RefreshUI();});
  output=Add("Результаты","button","folder",delegate{if(result!=null){OpenFolder(OutputPath());return;}using(var d=new FolderBrowserDialog{Description="Папка результатов",SelectedPath=Directory.Exists(destination.Text)?destination.Text:root})if(d.ShowDialog(this)==DialogResult.OK){destination.Text=d.SelectedPath;RefreshUI();}});
  start=Add("Расшифровать","main","play",async delegate{
   if(cancellation!=null)CancelWork();
   else if(browsing)ResetView();
   else if(result!=null){if(EnsureRepeatSource())await TranscribeAsync();}
   else if(input.Text=="")file.PerformClick();
   else await TranscribeAsync();
  });
  names=Add("Имена участников","button","people",delegate{try{if(result.Speakers.Rename(this,result.TextPath)){result.Text=result.Speakers.Render();RenderText();state.Text="Имена сохранены";}}catch(Exception ex){ShowError(ex.Message);}});
  copy=Add("Копировать","button","copy",delegate{try{Clipboard.SetText(result.Text);state.Text="Текст скопирован";}catch(Exception ex){ShowError(ex.Message);}});
  folder=Add("Открыть папку","button","folder",()=>OpenFolder(Path.GetDirectoryName(result.TextPath)));
  saveAs=Add("Экспорт TXT","button","save",SaveTranscript);
  tips.SetToolTip(saveAs,"Сохранить копию расшифровки в другом месте. Рабочий TXT обновляется автоматически.");
  log=Add("Журнал","button","log",delegate{logging=!logging;RefreshUI();});
  foreach(TextBoxBase t in new TextBoxBase[]{transcript,details}){
   t.ReadOnly=true;t.Multiline=true;t.BorderStyle=BorderStyle.None;t.WordWrap=true;Controls.Add(t);
  }
  transcript.DetectUrls=false;transcript.EnableAutoDragDrop=false;transcript.ScrollBars=RichTextBoxScrollBars.Vertical;
  transcript.Font=Face(P(15),FontStyle.Regular);
  details.ScrollBars=ScrollBars.Vertical;
  StyleScroll(transcript);StyleScroll(details);
  foreach(var l in new[]{state,elapsed}){l.TextAlign=ContentAlignment.MiddleLeft;l.AutoEllipsis=true;Controls.Add(l);}
  elapsed.TextAlign=ContentAlignment.MiddleRight;
  state.Text="Выберите запись";
  ForeColor=ink;
  state.TextChanged+=delegate{tips.SetToolTip(state,state.Text);};
  Shown+=async delegate{
   try{AllowDrop=true;}
   catch(InvalidOperationException){AllowDrop=false;}
   catch(System.Runtime.InteropServices.COMException){AllowDrop=false;}
   await Task.Run(()=>DeviceChoice.Card);
   if(IsDisposed||Disposing)return;
   devicesReady=true;
   if(DeviceChoice.Card==null&&deviceMode==2)deviceMode=0;
   RefreshUI();
  };
  DragEnter+=OnDragEnter;DragLeave+=delegate{dragging=false;file.Invalidate();drop.Invalidate();};DragDrop+=OnDrop;  tips.SetToolTip(lang,"Язык записи");tips.SetToolTip(models,"Недостающие модели загружаются один раз.");
  SetupPreferences();Extras();Location=new Point(screen.Left+(screen.Width-Width)/2,screen.Top+(screen.Height-Height)/2);timer.Interval=40;timer.Tick+=Tick;FormClosing+=OnFormClosing;Resize+=delegate{Arrange();};Arrange();RefreshUI();
 }

 void Arrange(){
  int w=(int)(ClientSize.Width/scale);
  left=16;top=72;right=282;end=(int)(ClientSize.Height/scale)-12;
  int x=left+19,y=top,pad=0;
  LayoutExtra(w);
  Place(file,x,y+44,216,60);
  y+=pad;
  Place(lang,x,y+132,216,42);
  y+=pad;
  int planningY=y;
  y+=pad;
  Place(voices,x,y+294,216,34);
  Place(number,x,y+334,216,42);
  y+=pad;Place(wav,x,separate?y+387:(int)(number.Top/scale),216,34);
  Place(output,x,end-99,216,36);
  Place(start,x,end-57,216,46);
  Place(names,w-386,top+9,188,38);Place(copy,w-190,top+9,144,38);
  foreach(var t in new TextBoxBase[]{details})t.SetBounds(P(right+23),P(top+82),P(w-right-69),P(end-top-198));
  state.SetBounds(P(right+22),P(end-98),P(w-right-157),P(30));
  elapsed.SetBounds(P(w-125),P(end-98),P(80),P(30));
  Place(log,right+22,end-57,114,42);Place(folder,w-386,end-57,166,42);Place(saveAs,w-212,end-57,166,42);
  PlacePlanning(x,planningY,w);
  if(cancellation!=null&&!browsing){
   Place(log,right+22,end-49,114,38);
   state.SetBounds(P(right+148),P(end-45),P(Math.Max(1,w-right-525)),P(30));
   elapsed.SetBounds(P(w-125),P(end-45),P(80),P(30));
   details.SetBounds(P(right+23),P(top+82),P(w-right-69),P(end-top-156));
  }
  if(result!=null&&!browsing&&!logging){
   int statusX=(int)Math.Ceiling(models.Right/scale)+12;
   state.SetBounds(P(statusX),P(end-113),P(Math.Max(1,w-46-statusX)),P(35));
   elapsed.SetBounds(P(w-125),P(end-74),P(80),P(15));
  }
 }
 void RefreshUI(){
  bool busy=cancellation!=null,ready=result!=null;
  ForeColor=ink;BackColor=Pair("0b1522","eaf0f6");
  foreach(Control b in new Control[]{details,transcript,state,elapsed}){b.BackColor=card;b.ForeColor=b==elapsed?dim:ink;}
  theme.Text=modes[mode];theme.icon=mode==0?"system":light?"sun":"moon";
  file.Text=input.Text==""?"Выбрать файл":Path.GetFileName(input.Text);
  file.small=input.Text==""?(AllowDrop?"или перетащить в окно":"Видео или аудио"):length;
  tips.SetToolTip(file,input.Text==""?"Выбрать файл":"Выбрать другую запись\n"+input.Text);tips.SetToolTip(output,destination.Text);
  output.Text="Папка · "+Path.GetFileName(destination.Text.TrimEnd('\\'));
  lang.Text=langs[language];voices.active=separate;wav.active=saveAudio;
  number.Text="Участники   ·   "+(count==0?"Авто":count.ToString());
  foreach(var b in new[]{file,lang,models,voices,wav,output})b.Enabled=!busy;
  number.Enabled=!busy&&separate;number.Visible=separate;
  start.Enabled=busy?!cancellation.IsCancellationRequested:input.Text!="";
  start.Text=busy?"Отменить":"Расшифровать";start.icon=busy?"stop":"play";
  folder.Enabled=ready;copy.Enabled=saveAs.Enabled=ready&&!String.IsNullOrWhiteSpace(result.Text);
  names.Enabled=ready&&result.Speakers!=null;
  transcript.Visible=!logging&&copy.Enabled;details.Visible=logging;log.Text=logging?(ready?"К тексту":"Назад"):"Журнал";
  names.Visible=names.Enabled;copy.Visible=copy.Enabled;folder.Visible=saveAs.Visible=ready;log.Visible=busy||details.TextLength>0||logging;
  ExtraUI();
  RefreshPlanning();
  if(!devicesReady && deviceMode!=1 && !busy && !browsing && (ready||input.Text!=""))start.Enabled=false;
  Invalidate(true);
 }
 void SetBusy(bool busy){
  if(busy){historyName=null;result=null;transcript.Clear();logging=false;shown=target=0;doc=null;matches.Clear();}
  else{phase=0;shown=target;}
  RefreshUI();
 }
 void SetInput(string path){
  if(cancellation!=null||!File.Exists(path))return;
  try{
   browsing=false;VersionsOnly=false;StopAudio();length=(new FileInfo(path).Length/1000000d).ToString("0.#")+" МБ";
   input.Text=path;peaks=null;details.Clear();elapsed.Text="";state.Text="Запись выбрана";ProbeInput();SetBusy(true);
  }catch(Exception ex){ShowError(ex.Message);}
 }
 void OnDragEnter(object sender,DragEventArgs e){
  dragging=cancellation==null&&e.Data.GetDataPresent(DataFormats.FileDrop);
  e.Effect=dragging?DragDropEffects.Copy:DragDropEffects.None;file.Invalidate();drop.Invalidate();
 }
 void OnDrop(object sender,DragEventArgs e){
  dragging=false;file.Invalidate();drop.Invalidate();var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
  if(paths!=null&&paths.Length>0)SetInput(paths[0]);
 }
 void RenderText(){
  if(result==null)return;
  if(RenderEditor())return;
  var handle=transcript.Handle; int pos=transcript.SelectionStart;
  if(result.Speakers==null){transcript.Text=Dialogue.Timed(result.SrtPath,result.Text);transcript.SelectAll();transcript.SelectionColor=ink;}
  else {try{transcript.Rtf=result.Speakers.Styled(ink,dim,mint,violet);}catch(ArgumentException){transcript.Text=result.Text;}}
  if(transcript.TextLength==0)transcript.Text=result.Text;
  transcript.Select(Math.Min(pos,transcript.TextLength),0);transcript.ScrollToCaret();
 }
 void Tick(object sender,EventArgs e){
  if(WindowState==FormWindowState.Minimized){timer.Stop();return;}
  if(playing)PlaybackTick();
  bool run=cancellation!=null||playing;
  foreach(var b in tiles){
   float next=b.over&&b.Enabled?1:0;
   if(next==b.hover)continue;
   b.hover+=Math.Sign(next-b.hover)*Math.Min(.25f,Math.Abs(next-b.hover));b.Invalidate();run=true;
  }
  if(cancellation!=null){
   elapsed.Text=watch.Elapsed.ToString(@"hh\:mm\:ss");if(!logging)phase+=.045f;
   AdvanceProgress();
   if(!logging)Invalidate(new Rectangle(P(right+22),P((end+top)/2-190),Math.Max(1,ClientSize.Width-P(right+68)),P(340)));
   if(logging)Invalidate(new Rectangle(P(right+20),P(end-61),ClientSize.Width-P(right+64),P(6)));
  }
  if(InPlan&&ContainsFocus){
   run=true;phase+=.024f;
   Invalidate(PlanWaveBounds());
  }
  if(!run)timer.Stop();
 }
 static void Stroke(Graphics g,Pen pen,params float[] points){
  for(int i=2;i<points.Length;i+=2)g.DrawLine(pen,points[i-2],points[i-1],points[i],points[i+1]);
 }
 void Brand(Graphics g){
  var saved=g.Save();g.TranslateTransform(28,26);
  using(var gradient=new LinearGradientBrush(new Point(14,0),new Point(44,59),Hex("67efcd"),Hex("877cff")))
  using(var p=new Pen(gradient,7)){p.StartCap=p.EndCap=LineCap.Round;
   g.DrawEllipse(p,3,3,53,53);
   p.Color=ink;p.Width=3.6f;
   for(int i=0;i<5;i++){int a=new[]{4,8,13,7,3}[i];g.DrawLine(p,16+i*6,29-a,16+i*6,29+a);}
  }
  g.Restore(saved);
 }

 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);if(log==null||end<=top)return;
  var g=e.Graphics;g.ScaleTransform(scale,scale);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;g.SmoothingMode=SmoothingMode.AntiAlias;
  int w=(int)(ClientSize.Width/scale);
  if(e.ClipRectangle.Top<P(57)){
   using(var b=new SolidBrush(card))g.FillRectangle(b,0,0,w+1,56);
   var save=g.Save();g.TranslateTransform(4,-7);g.ScaleTransform(.64f,.64f);Brand(g);g.Restore(save);
   Txt(g,"MeetingText",63,0,162,55,23,ink,true);
   Box(g,222,16,52,23,6,field,line);Txt(g,Release.Current.ToString(3),222,16,52,23,12,dim,true,true);
   using(var sep=new Pen(line))g.DrawLine(sep,0,56,w,56);
  }
  if(e.ClipRectangle.Bottom<P(top))return;
  if(InPlan&&PlanWaveBounds().Contains(e.ClipRectangle)){
   using(var fill=new SolidBrush(card))g.FillRectangle(fill,right+12,top+69,w-right-36,end-top-126);
   PaintPlanning(g,w);return;
  }
  if(e.ClipRectangle.Left>=P(right+10)&&e.ClipRectangle.Top>=P(top+68)&&e.ClipRectangle.Bottom<=P(end-109)){
   if(play.Visible&&!logging&&result!=null&&e.ClipRectangle.Top>=P(top+72)&&e.ClipRectangle.Bottom<=P(top+119)
      &&e.ClipRectangle.Left>=P(right+128)&&e.ClipRectangle.Right<=P(w-128)){
    using(var fill=new SolidBrush(card))g.FillRectangle(fill,right+128,top+72,w-right-256,47);Player(g,w);return;
   }
  }
  Box(g,left,top,right-left-15,end-top,14,card,line);Box(g,right,top,w-right-16,end-top,14,card,line);
  Txt(g,"Запись",33,top+8,220,36,18,ink,true);
  Txt(g,browsing?(VersionsOnly?"Версии записи":"История"):logging?"Журнал":cancellation==null&&result==null?"Новая запись":cancellation!=null&&downloading?"Загрузка компонентов":"Расшифровка",right+22,top+12,233,40,18,ink,true);
  Txt(g,"Язык записи",33,(int)(lang.Top/scale)-24,280,22,13,dim);
  PaintPlanning(g,w);

  using(var p=new Pen(line,2)){
   g.DrawLine(p,right+22,top+66,w-46,top+66);
   if(!browsing){int footerLine=cancellation!=null?end-58:result!=null&&!logging?end-125:end-(InPlan?56:107);g.DrawLine(p,right+22,footerLine,w-46,footerLine);}
   if(logging&&shown>0&&!browsing&&cancellation!=null){p.Color=mint;p.Width=3;g.DrawLine(p,right+22,end-58,right+22+(w-right-68)*shown/100,end-58);}
  }
  if(browsing){
   if(HistoryCount==0)Txt(g,"Здесь появятся готовые расшифровки",right,top+110,w-right-24,42,16,dim,false,true);
  }else if(!logging){
   if(cancellation!=null)Wave(g,right+42,(top+end)/2-10,w-right-108);
   else if(result!=null)Player(g,w);
   else if(!InPlan&&entries.Count>0)Txt(g,"Недавние",right+24,end-241,200,30,15,dim,true);
  }
 }
 async Task TranscribeAsync() {
  if(cancellation!=null) return;
  if(!File.Exists(input.Text)) {ShowError("Сначала выберите запись."); return;}
  if(String.IsNullOrWhiteSpace(destination.Text)) {ShowError("Укажите папку для результатов."); return;}
  if(!devicesReady&&deviceMode!=1)return;
  bool gpu=useCuda;
  if(gpu && DeviceChoice.Card==null){ShowError("Нет доступной NVIDIA с поддержкой CUDA 12.4 и памятью от 4 ГБ. Выберите Авто или CPU.");return;}
  long cpuBytes=Transcriber.RequiredBytes(root,analyzeVoices,ModelId());
  long cudaBytes=gpu?Components.CudaMissing(root):0;
  long required=cpuBytes+cudaBytes;
  string sources="\n\nИсточники — GitHub и Hugging Face. Запись останется на компьютере. Условия в THIRD-PARTY-NOTICES.txt.";
  if(deviceMode==0 && cudaBytes>0){
   string cpuSize=cpuBytes>0?", скачать до "+DownloadPlan.MB(cpuBytes):" без загрузки";
   var answer=MessageBox.Show(this,"Для "+ModelId()+" выбрана "+DeviceChoice.Card+". Скачать компоненты и модели для ускорения?\n\n"+
      "Да — использовать видеокарту, скачать до "+DownloadPlan.MB(required)+" (включая CUDA).\n"+
      "Нет — обработать на CPU"+cpuSize+".\nОтмена — вернуться к выбору."+sources, "MeetingText",MessageBoxButtons.YesNoCancel);
   if(answer==DialogResult.Cancel)return;
   gpu=answer==DialogResult.Yes;
  }else if(required>0 && MessageBox.Show(this,"Скачать недостающие компоненты и модели (до "+DownloadPlan.MB(required)+")?"+sources,"MeetingText",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
  var o=new TranscriptionOptions {Preview=true,Automatic=deviceMode==0,ResolvedCuda=gpu,InputPath=input.Text,OutputDirectory=destination.Text,ModelId=ModelId(),Language=LanguageId(),SaveAudio=saveAudio,Separate=separate,Count=count};
  string deviceLabel=gpu?"NVIDIA CUDA":"CPU";
  var oldResult=result;var oldPeaks=peaks;string oldName=historyName,oldAudio=temporary,oldLength=length;
  temporary=null; // Keep a previous preview alive until the replacement succeeds.
  runningGpu=gpu;StopProbe();ResetProgress();
  downloading=false;historyName=null;StopAudio();state.Text="Подготовка…";stage="Подготовка";cancellation=new CancellationTokenSource(); SetBusy(true); details.Clear(); watch.Restart(); timer.Start(); elapsed.Text="00:00:00"; target=0;
  try {
   var job=cancellation; var reporter=new Progress<ProgressUpdate>(delegate(ProgressUpdate p) {
    if(IsDisposed||job!=cancellation||job.IsCancellationRequested) return;
    if(p.Stage=="Повтор" || p.Stage=="Устройство"){deviceLabel="CPU";runningGpu=false;Invalidate();}
    if(p.Peaks==null)state.Text=p.Amount!=null?"Загружаю компоненты":p.Stage=="Текст"||p.Stage=="Голоса"||p.Stage=="Аудио"?"Речь на "+deviceLabel+(analyzeVoices?"  ·  Голоса на CPU":""):p.Message??p.Stage;
    if(p.Peaks!=null){
     peaks=p.Peaks;
     TimeSpan found;
     if(TimeSpan.TryParse(p.Duration,out found)&&found.TotalSeconds>0)inputSeconds=found.TotalSeconds;
     string size=length.Contains("МБ")?"   ·   "+length.Split('·').Last().Trim():"";
     file.small=length=ShortClock(inputSeconds)+size;
     file.Invalidate();Invalidate();return;
    }
    UpdateStage(p);
    if(!String.IsNullOrWhiteSpace(p.Message)) {if(details.TextLength>60000) details.Text=details.Text.Substring(details.TextLength-40000); details.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+p.Message+Environment.NewLine);}
   });
   result=await new Transcriber(root).RunAsync(o,reporter,cancellation.Token);
   if(oldAudio!=null)try{File.Delete(oldAudio);}catch(IOException){}catch(UnauthorizedAccessException){}
   temporary=result.TemporaryAudio;LoadAudio(temporary??result.AudioPath);Remember();RenderText(); copy.Enabled=saveAs.Enabled=!String.IsNullOrWhiteSpace(result.Text); folder.Enabled=true; target=100;
   state.Text=String.IsNullOrWhiteSpace(result.Text)?"Обработка завершена. Речь не обнаружена.":"Готово  ·  "+ResultSummary()+"  ·  TXT и SRT сохранены";
   details.AppendText(Environment.NewLine+"TXT: "+result.TextPath+Environment.NewLine+"SRT: "+result.SrtPath+Environment.NewLine);
  } catch(OperationCanceledException) {state.Text="Обработка отменена"; target=0; details.AppendText("Отменено пользователем."+Environment.NewLine);}
  catch(Exception ex) {state.Text="Не удалось завершить обработку"; target=0; details.AppendText(ex.Message+Environment.NewLine); if(!closeAfterCancel) ShowError(ex.Message);}
  finally {
   timer.Stop();watch.Stop();elapsed.Text=result==null?watch.Elapsed.ToString(@"hh\:mm\:ss"):"";
   cancellation.Dispose();cancellation=null;
   if(result==null&&oldResult!=null){
    result=oldResult;peaks=oldPeaks;historyName=oldName;temporary=oldAudio;length=oldLength;
    LoadAudio(temporary??result.AudioPath);RenderText();
    state.Text+=". Предыдущий результат сохранён.";
   }
   SetBusy(false);
   if(closeAfterCancel)Close();
   else if(inputSeconds==0&&File.Exists(input.Text))ProbeInput();
  }
 }
 void CancelWork() {if(cancellation!=null) {start.Enabled=false; state.Text="Остановка обработки…"; cancellation.Cancel();}}
 void OnFormClosing(object sender,FormClosingEventArgs e) {StopProbe();if(cancellation!=null) {e.Cancel=true; closeAfterCancel=true; CancelWork();} else if(decoding!=null){e.Cancel=true;closeAfterCancel=true;decoding.Cancel();} else {if(popup!=null)popup.Dismiss();StopAudio();timer.Dispose(); tips.Dispose();}}
 void SaveTranscript() {if(result==null) return; using(var d=new SaveFileDialog {Title="Сохранить текст для ИИ",Filter="Текст UTF-8 (*.txt)|*.txt",FileName="Расшифровка.txt",DefaultExt="txt",AddExtension=true}) {if(d.ShowDialog(this)!=DialogResult.OK) return; try {File.WriteAllText(d.FileName,result.Text,new UTF8Encoding(true)); state.Text="Текст сохранён: "+d.FileName;} catch(Exception ex) {ShowError(ex.Message);}}}
 void OpenFolder(string p) {try {if(!Directory.Exists(p))throw new IOException("Папка не найдена.");Process.Start(new ProcessStartInfo {FileName=p,UseShellExecute=true});} catch(Exception ex) {ShowError(ex.Message);}}
 void ShowError(string m) {MessageBox.Show(this,m,"MeetingText",MessageBoxButtons.OK,MessageBoxIcon.Information);}
}
}
