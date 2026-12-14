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
[assembly: AssemblyVersion("1.2.1.0")]
namespace MeetingText {
static class Program {
 [STAThread] static int Main(string[] args) {
  string root=AppDomain.CurrentDomain.BaseDirectory;
  if(args.Length>0 && args[0]=="--transcribe") {
   try {
    if(args.Length<3) throw new ArgumentException("Usage: --transcribe input output [--model base|small|medium] [--language ru|en|auto] [--save-audio]");
    var o=new TranscriptionOptions {InputPath=Path.GetFullPath(args[1]),OutputDirectory=Path.GetFullPath(args[2])};
    for(int i=3;i<args.Length;i++) {
     if(args[i]=="--model" && i+1<args.Length) o.ModelId=args[++i];
     else if(args[i]=="--language" && i+1<args.Length) o.Language=args[++i];
     else if(args[i]=="--speakers" && i+1<args.Length) {o.Separate=true; string n=args[++i];o.Count=n=="auto"?0:int.Parse(n);}
     else if(args[i]=="--save-audio") o.SaveAudio=true;
     else throw new ArgumentException("Unknown argument: "+args[i]);
    }
    var r=new Transcriber(root).RunAsync(o,new ConsoleProgress(),CancellationToken.None).GetAwaiter().GetResult();
    Console.WriteLine(r.TextPath); return 0;
   } catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
  }
  Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
  Application.Run(new MainForm(root)); return 0;
 }
 class ConsoleProgress:IProgress<ProgressUpdate> { public void Report(ProgressUpdate p) {Console.WriteLine(p.Stage+" "+p.Percent+"% "+p.Message);} }
}
sealed class MainForm:Form {
 readonly string root;
 readonly TextBox input=new TextBox(),destination=new TextBox(),details=new TextBox();
 readonly RichTextBox transcript=new RichTextBox();
 readonly Label state=new Label(),elapsed=new Label();
 readonly Stopwatch watch=new Stopwatch();
 readonly ToolTip tips=new ToolTip();
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 CancellationTokenSource cancellation;
 TranscriptionResult result;
 bool closeAfterCancel,light,dragging,logging;
 int model,language,count;
 bool separate,saveAudio;
 float scale=1,phase,shown,target;
 double[] peaks;
 string length="";
 int left,top,right,end;
 string ModelId(){return new[]{"base","small","medium"}[model];}
 string LanguageId(){return new[]{"ru","auto","en"}[language];}
 static Color Hex(string v){return ColorTranslator.FromHtml("#"+v);}
 Color Pair(string night,string day){return Hex(light?day:night);}
 Color card{get{return Pair("131f30","ffffff");}}
 Color field{get{return Pair("19293c","f4f7fb");}}
 Color line{get{return Pair("2b3c52","d4dfe9");}}
 Color ink{get{return Pair("eff4fe","15283c");}}
 Color dim{get{return Pair("a4b7ce","52687f");}}
 Color mint{get{return Pair("64e6cd","007b70");}}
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
  using(var font=face==null?Face(size,bold?FontStyle.Bold:FontStyle.Regular):new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
  using(var brush=new SolidBrush(color))
  using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=center?StringAlignment.Center:StringAlignment.Near,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
   g.DrawString(value,font,brush,new RectangleF(x,y,w,h),fmt);
 }
 [System.Runtime.InteropServices.DllImport("gdi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 static extern int AddFontResourceEx(string path,uint flags,IntPtr reserved);
 static readonly System.Drawing.Text.PrivateFontCollection faces=new System.Drawing.Text.PrivateFontCollection();
 static Font Face(float size,FontStyle style){return custom==null?new Font(family,size,style,GraphicsUnit.Pixel):new Font(custom,size,style,GraphicsUnit.Pixel);}
 static FontFamily custom;
 static string family="Segoe UI";
 static void LoadFaces(string root){
  foreach(string style in new[]{"Regular","Bold"}){
   string path=Path.Combine(root,"fonts","MeetingSans-"+style+".ttf");
   if(!File.Exists(path))return;
   AddFontResourceEx(path,16,IntPtr.Zero);
   faces.AddFontFile(path);
  }
  custom=faces.Families.FirstOrDefault();if(custom!=null)family=custom.Name;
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
  public int width,height;
  public Tile(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);Cursor=Cursors.Hand;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;host.timer.Start();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;down=false;host.timer.Start();}
  protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
  protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;var f=host;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(kind=="theme"?Hex("101c2b"):f.card);
   g.ScaleTransform(f.scale,f.scale);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
   int w=width,h=height;
   bool main=kind=="main",header=kind=="theme",field=kind=="file"||kind=="select";
   Color fg=Enabled?f.ink:Mix(f.dim,f.card,.25f),bg=header?Hex("1b2c40"):f.field,edge=header?Hex("354960"):f.line;
   Color accent=header?Hex("87eeda"):f.mint;
   if(header)fg=Color.White;
   if(kind=="toggle"){
    Txt(g,Text,0,0,w-48,h,15,fg);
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
     Txt(g,Text,56,8,w-96,25,15,fg,true);Txt(g,small,56,32,w-84,23,13,f.dim);
     if(f.input.Text!="")Glyph(g,"replace",w-32,h/2-9,18,f.dim);
    }else if(kind=="select"){
     Txt(g,Text,12,0,w-50,h,15,fg);Glyph(g,"down",w-32,h/2-9,18,f.dim);
    }else{
     int size=main?17:14,ico=main?21:18,gap=main?9:7;
     using(var font=Face(size,FontStyle.Bold)){
      int tw=Math.Min(w-ico-gap-12,(int)Math.Ceiling(g.MeasureString(Text,font).Width)+2);
      int x=(w-tw-ico-gap)/2;
      Glyph(g,icon,x,(h-ico)*.5f,ico,Enabled&&!main?accent:fg);
      Txt(g,Text,x+ico+gap,0,tw,h,size,fg,true,true);
     }
    }
   }
   if(Focused&&ShowFocusCues)using(var pen=new Pen(f.violet,2))using(var a=Round(3,3,w-7,height-9,10))g.DrawPath(pen,a);
  }
 }
 internal Button SaveNames(){
  var b=new Tile{Text="Сохранить имена в TXT",kind="main",icon="save",host=this,Height=P(55),Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};
  b.Resize+=delegate{b.width=(int)(b.Width/scale);b.height=(int)(b.Height/scale);};
  return b;
 }

 readonly System.Collections.Generic.List<Tile> tiles=new System.Collections.Generic.List<Tile>();
 Tile file,lang,models,voices,number,wav,output,start,names,copy,folder,saveAs,theme,log;
 Tile Add(string text,string kind,string icon,Action action){
  var b=new Tile{Text=text,kind=kind,icon=icon,host=this};
  b.Click+=delegate{action();};tiles.Add(b);Controls.Add(b);return b;
 }
 void Place(Tile t,int x,int y,int w,int h){t.width=w;t.height=h;t.SetBounds(P(x),P(y),P(w),P(h));}
 void Choose(Tile b,string[] values,int selected,Action<int> change){
  var menu=new ContextMenuStrip{ShowImageMargin=false,BackColor=field,ForeColor=ink,Font=Font};
  for(int i=0;i<values.Length;i++){
   int idx=i;var item=menu.Items.Add((i==selected?"✓   ":"     ")+values[i]);
   item.ForeColor=ink;item.BackColor=field;item.Click+=delegate{change(idx);RefreshUI();};
  }
  menu.Closed+=delegate{BeginInvoke((Action)menu.Dispose);};menu.Show(b,0,b.Height);
 }
 readonly string[] langs={"Русский","Автоопределение","English"},sizes={"Base   ·   141 МБ","Small   ·   465 МБ","Medium   ·   1,43 ГБ"};
 public MainForm(string appRoot){
  root=appRoot;try{LoadFaces(root);}catch(ArgumentException){}catch(IOException){}Text="MeetingText";StartPosition=FormStartPosition.CenterScreen;
  DoubleBuffered=true;ResizeRedraw=true;AutoScaleMode=AutoScaleMode.None;
  using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((Screen.FromControl(this).WorkingArea.Height-60)/720f,(Screen.FromControl(this).WorkingArea.Width-24)/990f));
  scale=Math.Max(.7f,scale);
  Font=Face(P(15),FontStyle.Regular);
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  MinimumSize=new Size(P(980)+16,P(710)+40);
  var screen=Screen.FromControl(this).WorkingArea;
  ClientSize=new Size(Math.Min(screen.Width-24,P(1200)),Math.Min(screen.Height-55,P(830)));
  destination.Text=Path.Combine(root,"Результаты");
  try{light=File.ReadAllText(Path.Combine(root,"theme.txt")).Trim()=="light";}catch(IOException){}catch(UnauthorizedAccessException){}
  theme=Add("","theme","",delegate{
   light=!light;RefreshUI();RenderText();
   try{File.WriteAllText(Path.Combine(root,"theme.txt"),light?"light":"dark");}catch(Exception){state.Text="Тема изменена только до закрытия окна";}
  });
  file=Add("Выбрать файл","file","",delegate{using(var d=new OpenFileDialog{Title="Выберите видео или аудио",Filter="Видео и аудио|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.wmv;*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg;*.opus;*.wma;*.mpeg;*.mpg;*.ts|Все файлы|*.*"})if(d.ShowDialog(this)==DialogResult.OK)SetInput(d.FileName);});
  lang=Add("","select","",()=>Choose(lang,langs,language,i=>language=i));
  models=Add("","select","",()=>Choose(models,sizes,model,i=>model=i));
  voices=Add("Разделять по говорящим","toggle","",delegate{separate=!separate;RefreshUI();});
  number=Add("","select","",delegate{var items=new string[51];items[0]="Авто";for(int i=1;i<=50;i++)items[i]=i.ToString();Choose(number,items,count,i=>count=i);});
  wav=Add("Сохранить аудио WAV","toggle","",delegate{saveAudio=!saveAudio;RefreshUI();});
  output=Add("Результаты","button","folder",delegate{using(var d=new FolderBrowserDialog{Description="Папка результатов",SelectedPath=Directory.Exists(destination.Text)?destination.Text:root})if(d.ShowDialog(this)==DialogResult.OK){destination.Text=d.SelectedPath;RefreshUI();}});
  start=Add("Расшифровать","main","play",async delegate{if(cancellation!=null)CancelWork();else await TranscribeAsync();});
  names=Add("Имена участников","button","people",delegate{try{if(result.Speakers.Rename(this,result.TextPath)){result.Text=result.Speakers.Render();RenderText();state.Text="Имена сохранены";}}catch(Exception ex){ShowError(ex.Message);}});
  copy=Add("Копировать","button","copy",delegate{try{Clipboard.SetText(result.Text);state.Text="Текст скопирован";}catch(Exception ex){ShowError(ex.Message);}});
  folder=Add("Открыть папку","button","folder",()=>OpenFolder(Path.GetDirectoryName(result.TextPath)));
  saveAs=Add("Сохранить TXT","button","save",SaveTranscript);
  log=Add("Журнал","button","log",delegate{logging=!logging;RefreshUI();});
  foreach(TextBoxBase t in new TextBoxBase[]{transcript,details}){
   t.ReadOnly=true;t.Multiline=true;t.BorderStyle=BorderStyle.None;t.WordWrap=true;Controls.Add(t);
  }
  transcript.DetectUrls=false;transcript.EnableAutoDragDrop=false;transcript.ScrollBars=RichTextBoxScrollBars.Vertical;
  transcript.Font=Face(P(17),FontStyle.Regular);
  details.ScrollBars=ScrollBars.Vertical;
  foreach(var l in new[]{state,elapsed}){l.TextAlign=ContentAlignment.MiddleLeft;l.AutoEllipsis=true;Controls.Add(l);}
  state.Text="Выберите запись";
  ForeColor=ink;
  state.TextChanged+=delegate{tips.SetToolTip(state,state.Text);};
  Shown+=delegate{
   try{AllowDrop=true;RefreshUI();}
   catch(InvalidOperationException){AllowDrop=false;RefreshUI();}
  };
  DragEnter+=OnDragEnter;DragLeave+=delegate{dragging=false;file.Invalidate();};DragDrop+=OnDrop;  tips.SetToolTip(lang,"Язык записи");tips.SetToolTip(models,"Base включена. Small и Medium загружаются один раз.");
  timer.Interval=40;timer.Tick+=Tick;FormClosing+=OnFormClosing;Resize+=delegate{Arrange();};Arrange();RefreshUI();
 }

 void Arrange(){
  int w=(int)(ClientSize.Width/scale);
  left=24;top=126;right=364;end=(int)(ClientSize.Height/scale)-20;
  int x=left+20,y=top,pad=Math.Max(0,(end-top-560)/9);
  Place(theme,w-184,33,160,44);
  Place(file,x,y+48,280,72);
  y+=pad;
  Place(lang,x,y+199,280,42);
  y+=pad;
  Place(models,x,y+266,280,42);
  y+=pad;Place(voices,x,y+315,280,32);
  Place(number,x,y+352,280,42);
  y+=pad;Place(wav,x,separate?y+400:(int)(number.Top/scale),280,32);
  Place(output,x,end-115,280,41);
  Place(start,x,end-68,280,54);
  Place(names,w-386,top+12,188,42);Place(copy,w-190,top+12,144,42);
  foreach(var t in new TextBoxBase[]{transcript,details})t.SetBounds(P(right+23),P(top+82),P(w-right-69),P(end-top-198));
  state.SetBounds(P(right+22),P(end-98),P(w-right-157),P(30));
  elapsed.SetBounds(P(w-125),P(end-98),P(80),P(30));
  Place(log,right+22,end-57,114,42);Place(folder,w-386,end-57,166,42);Place(saveAs,w-212,end-57,166,42);
 }
 void RefreshUI(){
  bool busy=cancellation!=null,ready=result!=null;
  ForeColor=ink;BackColor=Pair("0b1522","eaf0f6");
  foreach(Control b in new Control[]{details,transcript,state,elapsed}){b.BackColor=card;b.ForeColor=b==elapsed?dim:ink;}
  theme.Text=light?"Тёмная тема":"Светлая тема";theme.icon=light?"moon":"sun";
  file.Text=input.Text==""?"Выбрать файл":Path.GetFileName(input.Text);
  file.small=input.Text==""?(AllowDrop?"или перетащить в окно":"Видео или аудио"):length;
  tips.SetToolTip(file,input.Text==""?"Выбрать файл":"Выбрать другую запись\n"+input.Text);tips.SetToolTip(output,destination.Text);
  output.Text="Папка · "+Path.GetFileName(destination.Text.TrimEnd('\\'));
  lang.Text=langs[language];models.Text=sizes[model];voices.active=separate;wav.active=saveAudio;
  number.Text="Участники   ·   "+(count==0?"Авто":count.ToString());
  foreach(var b in new[]{file,lang,models,voices,wav,output})b.Enabled=!busy;
  number.Enabled=!busy&&separate;number.Visible=separate;
  wav.Top=separate?P(top+400+4*Math.Max(0,(end-top-560)/9)):number.Top;
  start.Enabled=busy?!cancellation.IsCancellationRequested:input.Text!="";
  start.Text=busy?"Отменить":"Расшифровать";start.icon=busy?"stop":"play";
  folder.Enabled=ready;copy.Enabled=saveAs.Enabled=ready&&!String.IsNullOrWhiteSpace(result.Text);
  names.Enabled=ready&&result.Speakers!=null;
  transcript.Visible=!logging&&copy.Enabled;details.Visible=logging;log.Text=logging?"К тексту":"Журнал";
  names.Visible=names.Enabled;copy.Visible=copy.Enabled;folder.Visible=saveAs.Visible=ready;log.Visible=busy||details.TextLength>0||logging;
  Invalidate(true);
 }
 void SetBusy(bool busy){
  if(busy){result=null;transcript.Clear();logging=false;shown=target=0;}
  else{phase=0;shown=target;}
  RefreshUI();
 }
 void SetInput(string path){
  if(cancellation!=null||!File.Exists(path))return;
  try{
   length=(new FileInfo(path).Length/1048576d).ToString("0.#")+" МБ";
   input.Text=path;peaks=null;details.Clear();elapsed.Text="";state.Text="Запись выбрана";SetBusy(true);
  }catch(Exception ex){ShowError(ex.Message);}
 }
 void OnDragEnter(object sender,DragEventArgs e){
  dragging=cancellation==null&&e.Data.GetDataPresent(DataFormats.FileDrop);
  e.Effect=dragging?DragDropEffects.Copy:DragDropEffects.None;file.Invalidate();
 }
 void OnDrop(object sender,DragEventArgs e){
  dragging=false;file.Invalidate();var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
  if(paths!=null&&paths.Length>0)SetInput(paths[0]);
 }
 void RenderText(){
  if(result==null)return;
  var handle=transcript.Handle; int pos=transcript.SelectionStart;
  if(result.Speakers==null){transcript.Text=result.Text;transcript.SelectAll();transcript.SelectionColor=ink;}
  else {try{transcript.Rtf=result.Speakers.Styled(ink,dim,mint,violet);}catch(ArgumentException){transcript.Text=result.Text;}}
  if(transcript.TextLength==0)transcript.Text=result.Text;
  transcript.Select(Math.Min(pos,transcript.TextLength),0);transcript.ScrollToCaret();
 }
 void Tick(object sender,EventArgs e){
  bool run=cancellation!=null;
  foreach(var b in tiles){
   float next=b.over&&b.Enabled?1:0;
   if(next==b.hover)continue;
   b.hover+=Math.Sign(next-b.hover)*Math.Min(.25f,Math.Abs(next-b.hover));b.Invalidate();run=true;
  }
  if(cancellation!=null){
   elapsed.Text=watch.Elapsed.ToString(@"hh\:mm\:ss");phase+=.045f;
   shown+=(target-shown)*.16f;
   Invalidate(new Rectangle(P(350),0,ClientSize.Width-P(520),P(108)));
   Invalidate(new Rectangle(P(right),P(end-112),ClientSize.Width-P(right),P(10)));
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
   g.DrawArc(p,3,3,53,53,0,309);g.DrawLine(p,56,29,44,29);
   p.Color=Hex("ecfaff");p.Width=3.6f;
   for(int i=0;i<5;i++){int a=new[]{4,8,13,7,3}[i];g.DrawLine(p,16+i*6,29-a,16+i*6,29+a);}
  }
  g.TranslateTransform(78,3);
  using(var p=new Pen(Hex("f2f7ff"),3.8f)){
   p.StartCap=p.EndCap=LineCap.Round;
   Stroke(g,p,0,28,0,2,12,20,24,2,24,28);g.TranslateTransform(30,0);
   foreach(char c in "eetingText"){
    switch(c){
     case 'e':g.DrawArc(p,0,10,18,18,43,317);Stroke(g,p,0,19,18,19);g.TranslateTransform(24,0);break;
     case 't':Stroke(g,p,5,4,5,23);g.DrawArc(p,5,18,10,10,90,90);Stroke(g,p,10,28,13,28);Stroke(g,p,0,10,12,10);g.TranslateTransform(19,0);break;
     case 'i':Stroke(g,p,1,10,1,28);Stroke(g,p,1,2,1,2.6f);g.TranslateTransform(9,0);break;
     case 'n':Stroke(g,p,0,10,0,28);g.DrawArc(p,0,10,16,16,180,180);Stroke(g,p,16,18,16,28);g.TranslateTransform(22,0);break;
     case 'g':g.DrawEllipse(p,0,10,18,18);Stroke(g,p,18,10,18,29);g.DrawArc(p,0,20,18,18,0,141);g.TranslateTransform(25,0);break;
     case 'T':Stroke(g,p,0,2,22,2);Stroke(g,p,11,2,11,28);g.TranslateTransform(22,0);break;
     case 'x':Stroke(g,p,0,10,15,28);Stroke(g,p,15,10,0,28);g.TranslateTransform(20,0);break;
    }
   }
  }
  g.Restore(saved);Txt(g,"g-pett  /  LOCAL SOFTWARE",105,70,230,18,12,Hex("67efcd"),true,false,"Consolas");
 }

 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);if(log==null||end<=top)return;
  var g=e.Graphics;g.ScaleTransform(scale,scale);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;g.SmoothingMode=SmoothingMode.AntiAlias;
  int w=(int)(ClientSize.Width/scale);
  if(e.ClipRectangle.Top<P(108)){
   using(var b=new SolidBrush(Hex("101c2b")))g.FillRectangle(b,0,0,w+1,108);
   Brand(g);
   var pts=new PointF[181];
   for(int i=0;i<30;i++){
    float t=i/29f;
    for(int j=0;j<pts.Length;j++){
     double u=j/180d;
     pts[j]=new PointF(362+(float)u*(w-565),54+(float)(Math.Pow(Math.Sin(Math.PI*u),1.2)*((t-.5)*45+19*Math.Sin(13*u+4*t+phase)+10*Math.Sin(24*u-3*t+phase))));
    }
    using(var pen=new Pen(Mix(Hex("54e9c6"),Hex("8374ff"),t),1))g.DrawLines(pen,pts);
   }
  }
  if(e.ClipRectangle.Bottom<P(top))return;
  Box(g,left,top,320,end-top,16,card,line);Box(g,right,top,w-right-24,end-top,16,card,line);
  Txt(g,"Запись",44,top+8,220,36,19,ink,true);
  Txt(g,"Расшифровка",right+22,top+12,190,40,20,ink,true);
  Txt(g,"Язык записи",44,(int)(lang.Top/scale)-24,280,22,14,dim,true);
  Txt(g,"Модель Whisper",44,(int)(models.Top/scale)-24,280,22,14,dim,true);
  int mid=top+146;
  if(peaks==null)Txt(g,input.Text==""?"MP4, MKV, MOV, MP3, WAV и другие":"Аудиодорожка появится после запуска",44,mid-15,280,30,13,dim,false,true);
  else for(int i=0;i<peaks.Length;i++){
   float t=i/(peaks.Length-1f),a=1+(float)peaks[i]*18;
   using(var p=new Pen(Mix(mint,violet,t),2)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,46+t*275,mid-a,46+t*275,mid+a);}
  }
  using(var p=new Pen(line,2)){
   g.DrawLine(p,right+22,top+66,w-46,top+66);
   g.DrawLine(p,right+22,end-107,w-46,end-107);
   if(shown>0){p.Color=mint;p.Width=3;g.DrawLine(p,right+22,end-107,right+22+(w-right-68)*shown/100,end-107);}
  }
  if(!logging&&!copy.Enabled){
   int y=(top+end)/2-12;
   Glyph(g,"wave",(right+w-24)/2-23,y-67,46,mint);
   Txt(g,cancellation!=null?"Идёт обработка…":result==null?"Здесь появится текст":"Речь не обнаружена",right,y-6,w-right-24,34,21,ink,true,true);
   Txt(g,"Запись обрабатывается на вашем компьютере",right,y+30,w-right-24,26,15,dim,false,true);
  }
 }

 async Task TranscribeAsync() {
  if(cancellation!=null) return;
  if(!File.Exists(input.Text)) {ShowError("Сначала выберите запись."); return;}
  if(String.IsNullOrWhiteSpace(destination.Text)) {ShowError("Укажите папку для результатов."); return;}
  if(Components.Missing(root,separate) && MessageBox.Show(this,"Загрузить недостающие компоненты с GitHub в папку приложения? FFmpeg занимает около 115 МБ, разделение голосов — ещё 70 МБ. Условия приведены в THIRD-PARTY-NOTICES.txt.","MeetingText",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
  var o=new TranscriptionOptions {Preview=true,InputPath=input.Text,OutputDirectory=destination.Text,ModelId=ModelId(),Language=LanguageId(),SaveAudio=saveAudio,Separate=separate,Count=count};
  cancellation=new CancellationTokenSource(); SetBusy(true); details.Clear(); watch.Restart(); timer.Start(); elapsed.Text="00:00:00"; target=0;
  try {
   var job=cancellation; var reporter=new Progress<ProgressUpdate>(delegate(ProgressUpdate p) {
    if(IsDisposed||job!=cancellation||job.IsCancellationRequested) return; if(p.Peaks==null)state.Text=p.Message??p.Stage;
    if(p.Peaks!=null){peaks=p.Peaks;file.small=length=p.Duration+"   ·   "+length.Split('·').Last().Trim();file.Invalidate();Invalidate();return;}
     if(p.Percent>=0) {target=Math.Max(0,Math.Min(100,p.Percent));}
    if(!String.IsNullOrWhiteSpace(p.Message)) {if(details.TextLength>60000) details.Text=details.Text.Substring(details.TextLength-40000); details.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+p.Message+Environment.NewLine);}
   });
   result=await new Transcriber(root).RunAsync(o,reporter,cancellation.Token);
   RenderText(); copy.Enabled=saveAs.Enabled=!String.IsNullOrWhiteSpace(result.Text); folder.Enabled=true; target=100;
   state.Text=String.IsNullOrWhiteSpace(result.Text)?"Обработка завершена. Речь не обнаружена.":"Готово. TXT и SRT сохранены.";
   details.AppendText(Environment.NewLine+"TXT: "+result.TextPath+Environment.NewLine+"SRT: "+result.SrtPath+Environment.NewLine);
  } catch(OperationCanceledException) {state.Text="Обработка отменена"; target=0; details.AppendText("Отменено пользователем."+Environment.NewLine);}
  catch(Exception ex) {state.Text="Не удалось завершить обработку"; target=0; details.AppendText(ex.Message+Environment.NewLine); if(!closeAfterCancel) ShowError(ex.Message);}
  finally {timer.Stop(); watch.Stop(); elapsed.Text=watch.Elapsed.ToString(@"hh\:mm\:ss"); cancellation.Dispose(); cancellation=null; SetBusy(false);  if(closeAfterCancel) Close();}
 }
 void CancelWork() {if(cancellation!=null) {start.Enabled=false; state.Text="Остановка обработки…"; cancellation.Cancel();}}
 void OnFormClosing(object sender,FormClosingEventArgs e) {if(cancellation!=null) {e.Cancel=true; closeAfterCancel=true; CancelWork();} else {timer.Dispose(); tips.Dispose();}}
 void SaveTranscript() {if(result==null) return; using(var d=new SaveFileDialog {Title="Сохранить текст для ИИ",Filter="Текст UTF-8 (*.txt)|*.txt",FileName="Расшифровка.txt",DefaultExt="txt",AddExtension=true}) {if(d.ShowDialog(this)!=DialogResult.OK) return; try {File.WriteAllText(d.FileName,result.Text,new UTF8Encoding(true)); state.Text="Текст сохранён: "+d.FileName;} catch(Exception ex) {ShowError(ex.Message);}}}
 void OpenFolder(string p) {try {Process.Start(new ProcessStartInfo {FileName=p,UseShellExecute=true});} catch(Exception ex) {ShowError(ex.Message);}}
 void ShowError(string m) {MessageBox.Show(this,m,"MeetingText",MessageBoxButtons.OK,MessageBoxIcon.Information);}
}
}
