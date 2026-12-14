using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
namespace MeetingText {
sealed partial class MainForm {
 readonly string[] modes={"Как в системе","Светлая","Тёмная"};
 int mode,page;
 bool browsing,frozen;
 Tile recent,drop,back,next,motion,play,mini,maxi,quit;
 readonly List<Tile> rows=new List<Tile>();
 readonly List<string[]> entries=new List<string[]>();
 string stage="Подготовка";
 string IndexPath {get{return Path.Combine(root,"history.tsv");}}
 bool SystemLight(){
  try{return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))!=0;}
  catch(Exception){return false;}
 }
 void Theme(int index,bool store){
  mode=index;light=index==0?SystemLight():index==1;
  if(theme==null)return;
  RefreshUI();RenderText();
  if(store)try{File.WriteAllText(Path.Combine(root,"theme.txt"),new[]{"system","light","dark"}[mode]);}
  catch(Exception){state.Text="Тема изменена только до закрытия окна";}
 }
 void Extras(){
  FormBorderStyle=FormBorderStyle.None;
  MinimumSize=new Size(P(980),P(710));
  mini=Add("","chrome","min",()=>WindowState=FormWindowState.Minimized);
  maxi=Add("","chrome","max",Zoom);
  quit=Add("","chrome","close",Close);
  mini.AccessibleName="Свернуть";maxi.AccessibleName="Развернуть";quit.AccessibleName="Закрыть";
  recent=Add("История","theme","history",delegate{browsing=!browsing;page=0;logging=false;Pause();RefreshUI();});
  drop=Add("Выбрать файл","drop","plus",()=>file.PerformClick());
  back=Add("Назад","button","left",delegate{page--;RefreshUI();});
  next=Add("Далее","button","right",delegate{page++;RefreshUI();});
  for(int n=0;n<6;n++){
   int idx=n;
   rows.Add(Add("","entry","wave",()=>Reopen(page*6+idx)));
  }
  motion=Add("Анимация","button","pause",delegate{frozen=!frozen;RefreshUI();});
  play=Add("Слушать","button","play",delegate{if(playing)Pause();else Seek(position);});
  transcript.MouseClick+=delegate(object sender,MouseEventArgs e){
   if(e.Button!=MouseButtons.Left||transcript.SelectionLength>0)return;
   int offset=transcript.GetCharIndexFromPosition(e.Location);
   string text=transcript.Text;
   if(offset>=text.Length)return;
   int first=offset==0?0:text.LastIndexOf('\n',offset-1)+1;
   var m=Regex.Match(text.Substring(first,Math.Min(16,text.Length-first)),@"^(\d{2,}):(\d\d):(\d\d)");
   TimeSpan stamp;
   if(m.Success&&offset<first+m.Length&&TimeSpan.TryParseExact(m.Value,@"hh\:mm\:ss",null,out stamp))Seek((int)stamp.TotalMilliseconds);
  };
  tips.SetToolTip(transcript,"Нажмите на время, чтобы прослушать реплику");
  try{
   if(File.Exists(IndexPath))entries.AddRange(File.ReadLines(IndexPath).Take(100).Select(x=>x.Split('\t')).Where(x=>x.Length==2&&Local(x[0])&&Local(x[1])&&Path.GetFileName(x[0])=="transcript.txt"&&File.Exists(x[0])));
   if(Directory.Exists(destination.Text))foreach(var dir in Directory.EnumerateDirectories(destination.Text).OrderByDescending(x=>Directory.GetLastWriteTimeUtc(x)).Take(100)){
    string txt=Path.Combine(dir,"transcript.txt");
    if(File.Exists(txt)&&entries.All(a=>a[0]!=txt))entries.Add(new[]{txt,""});
   }
  }catch(Exception){state.Text="Не удалось прочитать историю";}
  Resize+=delegate{
   if(WindowState==FormWindowState.Minimized)timer.Stop();
   else if(cancellation!=null||playing)timer.Start();
  };
 }
 static bool Local(string s){return s==""||Regex.IsMatch(s,@"^[A-Za-z]:[\\/]");}
 void Remember(){
  entries.RemoveAll(a=>a[0]==result.TextPath);
  entries.Insert(0,new[]{result.TextPath,input.Text});
  try{File.WriteAllLines(IndexPath,entries.Take(100).Select(a=>String.Join("\t",a)));}
  catch(Exception){details.AppendText("История не сохранена."+Environment.NewLine);}
 }
 string EntryName(string[] a){
  return a[1]!=""?Path.GetFileName(a[1]):Regex.Replace(new FileInfo(a[0]).Directory.Name,@"_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d_[a-f0-9]{8}$","");
 }
 void Reopen(int i){
  if(i<0||i>=entries.Count||cancellation!=null)return;
  try{
   var a=entries[i];string txt=File.ReadAllText(a[0]),srt=Path.ChangeExtension(a[0],".srt");
   string wavPath=Path.Combine(Path.GetDirectoryName(a[0]),"audio.wav");
   var r=new TranscriptionResult{TextPath=a[0],Text=txt,SrtPath=srt,AudioPath=File.Exists(wavPath)?wavPath:null,Speakers=Dialogue.FromText(txt)};
   StopAudio();result=r;input.Text=a[1];peaks=null;length="Из истории";elapsed.Text="";
   browsing=logging=false;details.Clear();shown=target=100;
   state.Text="Открыто из истории";RefreshUI();RenderText();LoadAudio(r.AudioPath);
   file.Text=EntryName(a);
  }catch(Exception ex){ShowError("Не удалось открыть результат. "+ex.Message);}
 }
 void Zoom(){
  var screen=Screen.FromControl(this);var area=screen.WorkingArea;area.Offset(-screen.Bounds.Left,-screen.Bounds.Top);MaximizedBounds=area;
  WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;
 }
 protected override void WndProc(ref Message m){
  base.WndProc(ref m);
  if(m.Msg==0x1a&&mode==0&&quit!=null&&!IsDisposed&&light!=SystemLight())Theme(0,false);
  if(m.Msg==0x84&&m.Result==(IntPtr)1&&log!=null){
   Point p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
   int dx=p.X<6?-1:p.X>=ClientSize.Width-6?1:0,dy=p.Y<6?-1:p.Y>=ClientSize.Height-6?1:0;
   if(WindowState==FormWindowState.Normal&&(dx!=0||dy!=0))m.Result=(IntPtr)(dy<0?13+dx:dy>0?16+dx:dx<0?10:11);
   else if(p.Y<P(85))m.Result=(IntPtr)2;
  }
 }
 void LayoutExtra(int w){
  Place(recent,w-442,22,126,42);Place(theme,w-308,22,161,42);
  Place(mini,w-135,22,40,40);Place(maxi,w-91,22,40,40);Place(quit,w-47,22,40,40);
  int x=right+22,width=w-x-46;
  Place(motion,w-194,top+12,148,42);
  Place(play,x,top+78,132,46);
  int rowHeight=Math.Min(70,(end-top-148)/6);
  for(int i=0;i<rows.Count;i++)Place(rows[i],x,browsing?top+77+rowHeight*i:end-210+i*63,width,browsing?rowHeight-3:62);
  Place(back,x,end-67,120,42);Place(next,w-166,end-67,120,42);
  Place(drop,x,top+82,width,end-top-(entries.Count==0?207:325));
  transcript.SetBounds(P(x),P(top+139),P(width),P(end-top-257));
 }
 void ExtraUI(){
  bool busy=cancellation!=null,empty=!busy&&result==null&&!logging&&!browsing;
  recent.Text=browsing?"Вернуться":"История";recent.Enabled=!busy;
  motion.Visible=busy&&!logging;motion.icon=frozen?"play":"pause";motion.Text=frozen?"Включить":"Анимация";
  tips.SetToolTip(motion,frozen?"Возобновить анимацию":"Остановить анимацию без остановки обработки");
  drop.Visible=empty;
  for(int i=0;i<rows.Count;i++){
   int n=browsing?page*6+i:i;
   var b=rows[i];b.Visible=n<entries.Count&&(browsing||empty&&i==0);
   if(b.Visible){
    b.Text=EntryName(entries[n]);b.small=File.GetLastWriteTime(entries[n][0]).ToString("dd.MM.yyyy   ·   HH:mm");
   }
  }
  back.Visible=next.Visible=browsing&&entries.Count>6;back.Enabled=page>0;next.Enabled=(page+1)*6<entries.Count;
  if(browsing){transcript.Visible=details.Visible=names.Visible=copy.Visible=folder.Visible=saveAs.Visible=state.Visible=elapsed.Visible=log.Visible=false;}
  else{state.Visible=elapsed.Visible=true;}
  if(result!=null||browsing)foreach(var b in new[]{lang,models,voices,number,wav,output})b.Enabled=false;
  if(!busy&&(result!=null||browsing)){start.Enabled=true;start.Text="Новая запись";start.icon="plus";}
  if(!busy&&result==null&&input.Text==""){start.Enabled=true;start.Text="Выбрать файл";start.icon="plus";}
  play.Visible=!browsing&&!logging&&result!=null;play.Enabled=!preparing&&(audio!=null||File.Exists(input.Text));
  if(play.Visible&&!play.Enabled&&!preparing)play.Text="Нет аудио";
  Arrange();
 }
 void ResetView(){
  StopAudio();browsing=false;input.Clear();details.Clear();length="";peaks=null;elapsed.Text="";state.Text="Выберите запись";SetBusy(true);
 }
 void UpdateStage(ProgressUpdate p){
  float n=Math.Min(100,Math.Max(0,p.Percent))*.01f;
  switch(p.Stage){
   case "Аудио":stage="Извлекаю аудио";target=Math.Max(target,8*n);break;
   case "Текст":stage="Распознаю речь";target=Math.Max(target,8+(separate?76:90)*n);break;
   case "Голоса":stage="Разделяю голоса";target=Math.Max(target,84+14*n);break;
   case "Сохранение":stage="Сохраняю результат";target=98;break;
   case "Готово":target=100;break;
   default:stage=p.Stage;break;
  }
 }
 void Wave(Graphics g,int x,int y,int width){
  float endX=x+width*Math.Max(.005f,shown/100);
  if(shown<1){
   for(int i=-18;i<=18;i++){
    float a=3+(float)Math.Abs(Math.Cos(i*.19+phase)*Math.Cos(i*.085)*26);
    using(var p=new Pen(Mix(mint,violet,(i+18)/36f),2))g.DrawLine(p,x+width/2+i*6,y+18-a,x+width/2+i*6,y+18+a);
   }
  }
  Txt(g,shown<1?"…":((int)shown)+" %",x,y-159,width,78,58,ink,true,true);
  Txt(g,stage,x,y-85,width,30,18,ink,true,true);
  using(var p=new Pen(line,2)){
   g.DrawLine(p,x,y+18,x+width,y+18);
   for(float a=endX+8;a<x+width;a+=5){
    float h=(float)Math.Abs(11*Math.Sin(a*.11)*Math.Cos(a*.029))+2;
    g.DrawLine(p,a,y+18-h,a,y+18+h);
   }
  }
  y+=18;
  using(var brush=new LinearGradientBrush(new PointF(x,y),new PointF(endX,y),violet,mint)){
   brush.InterpolationColors=new ColorBlend{Colors=new[]{violet,Pair("59bbff","2777ba"),mint},Positions=new[]{0f,.52f,1f}};
   var pts=new PointF[121];
   using(var p=new Pen(brush,1)){
    if(endX-x>4)for(int j=0;j<15;j++){
     double k=j/14d;
     for(int i=0;i<121;i++){
      double z=i/120d;
      double a=Math.Sin(Math.PI*z)*(22*Math.Sin(z*13-phase*1.6+k*4)+14*Math.Sin(z*23+phase*.9-k*3)+29*(k-.5));
      pts[i]=new PointF(x+(endX-x)*i/120,y+(float)a);
     }
     g.DrawLines(p,pts);
    }
    p.Width=3;g.DrawLine(p,x,y,endX,y);
   }
  }
  using(var b=new SolidBrush(mint)){
   for(int i=0;i<88;i++){
    double age=(i*.618+phase*(.085+.035*Math.Sin(i)))%1,amp=Math.Sin(age*Math.PI),a=age*6+i*37+phase*.57;
    float u=(float)(endX-age*Math.Min(endX-x,220)+Math.Sin(a)*amp*15);
    float v=(float)(y+amp*(12+44*Math.Sin(i*4.32))*Math.Cos(a));
    b.Color=Color.FromArgb((int)(amp*195),i%3==0?violet:mint);
    float d=(float)(2+Math.Sin(i));if(u>x)g.FillEllipse(b,u,v,d,d);
   }
   for(int i=24;i>=6;i-=3){b.Color=Color.FromArgb(12,mint);g.FillEllipse(b,endX-i,y-i,2*i,2*i);}
   b.Color=mint;g.FillEllipse(b,endX-6,y-6,12,12);b.Color=Color.White;g.FillEllipse(b,endX-3,y-3,6,6);
  }
  string[] parts=separate?new[]{"Аудио","Речь","Голоса","Экспорт"}:new[]{"Аудио","Речь","Экспорт"};
  int active=target>=98?parts.Length-1:separate&&target>=84?2:target>=8?1:0;
  int off=x+(width-parts.Length*103)/2;
  for(int i=0;i<parts.Length;i++){
   Txt(g,parts[i],off+103*i,y+79,103,28,14,i<=active?mint:dim,true,true);
   if(i>0)using(var pen=new Pen(line,2))g.DrawLine(pen,off+103*i-9,y+94,off+103*i+9,y+94);
  }
 }

 [DllImport("winmm.dll",CharSet=CharSet.Unicode)]
 static extern int mciSendString(string command,StringBuilder output,int size,IntPtr window);
 string audio,temporary;
 bool playing,opened,preparing;
 CancellationTokenSource decoding;
 int duration,position;
 string Mci(string cmd){
  var value=new StringBuilder(160);
  int code=mciSendString(cmd,value,value.Capacity,IntPtr.Zero);
  if(code!=0)throw new IOException("Недоступно воспроизведение. Проверьте устройство вывода звука. Код "+code);
  return value.ToString();
 }
 void Pause(){
  if(playing)mciSendString("stop mtclip",null,0,IntPtr.Zero);
  playing=false;play.icon="play";play.Text="Слушать";play.Invalidate();
 }
 void StopAudio(){
  if(decoding!=null){decoding.Cancel();decoding=null;}
  preparing=false;Pause();
  if(opened)mciSendString("close mtclip",null,0,IntPtr.Zero);
  if(temporary!=null)try{File.Delete(temporary);}catch(Exception){}
  audio=temporary=null;opened=false;duration=position=0;
 }
 void LoadAudio(string path){
  audio=path;
  if(path==null){duration=0;return;}
  try{
   duration=(int)Math.Max(0,(new FileInfo(path).Length-44)/32);
   if(peaks==null)Transcriber.PreviewAudio(path,new PeaksSink(this),CancellationToken.None);
  }catch(Exception){audio=null;duration=0;}
 }
 class PeaksSink:IProgress<ProgressUpdate>{
  MainForm f;
  public PeaksSink(MainForm form){f=form;}
  public void Report(ProgressUpdate p){f.peaks=p.Peaks;f.length=p.Duration;}
 }
 async void Seek(int ms){
  if(result==null||preparing)return;
  try{
   if(audio==null){
    if(!File.Exists(input.Text)){state.Text="Для прослушивания нужен исходный файл или сохранённый WAV";return;}
    preparing=true;play.Enabled=false;state.Text="Готовлю аудио…";
    using(var job=new CancellationTokenSource()){
     decoding=job;
     string path=null;
     try{
      path=await new Transcriber(root).Replay(input.Text,job.Token);
      if(job.IsCancellationRequested){File.Delete(path);return;}
      temporary=path;LoadAudio(path);state.Text="Аудио готово";
     }finally{if(decoding==job){decoding=null;preparing=false;RefreshUI();}}
    }
   }
   if(!opened){
    Mci("open \""+audio+"\" type waveaudio alias mtclip");opened=true;
    Mci("set mtclip time format milliseconds");
    duration=int.Parse(Mci("status mtclip length"));
   }
   if(playing)Pause();
   position=Math.Max(0,Math.Min(ms,duration-1));Mci("play mtclip from "+position);
   playing=true;play.Text="Пауза";play.icon="pause";timer.Start();
  }catch(OperationCanceledException){}
  catch(Exception ex){if(!IsDisposed){Pause();state.Text=ex.Message;}}
 }
 void PlaybackTick(){
  try{
   position=int.Parse(Mci("status mtclip position"));
   if(Mci("status mtclip mode")!="playing"){Pause();position=0;}
   Invalidate(new Rectangle(P(right+158),P(top+70),ClientSize.Width-P(right+200),P(60)));
  }catch(Exception ex){Pause();state.Text=ex.Message;}
 }
 static string Clock(int ms){var t=TimeSpan.FromMilliseconds(ms);return (int)t.TotalMinutes+":"+t.Seconds.ToString("00");}
 void Player(Graphics g,int w){
  int x=right+162,y=top+99;
  Txt(g,Clock(position),x,y-15,68,30,13,mint,true,true);
  Txt(g,duration>0?Clock(duration):"–:–",w-114,y-15,68,30,13,dim,true,true);
  int span=w-114-x-68;
  float fraction=duration==0?0:position/(float)duration;
  using(var pen=new Pen(line,2)){
   pen.StartCap=pen.EndCap=LineCap.Round;
   for(int i=0;i<span;i+=4){
    float h=peaks==null?1:1+14*(float)peaks[i*peaks.Length/span];
    pen.Color=i<span*fraction?mint:dim;
    g.DrawLine(pen,x+68+i,y-h,x+68+i,y+h);
   }
   pen.Color=mint;g.DrawLine(pen,x+68+span*fraction,y-17,x+68+span*fraction,y+17);
  }
 }
 protected override void OnMouseClick(MouseEventArgs e){
  base.OnMouseClick(e);
  if(!play.Visible||duration==0||e.Button!=MouseButtons.Left)return;
  float x=e.X/scale-right-230,span=ClientSize.Width/scale-114-right-230;
  if(x>=0&&x<=span&&Math.Abs(e.Y/scale-top-99)<24)Seek((int)(duration*x/span));
 }
}
}
