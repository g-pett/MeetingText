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
 readonly List<Tile> removeButtons=new List<Tile>();
 Tile clear;
 string downloadInfo,historyName;
 bool downloading;
 void WriteHistory(List<string[]> list){
  string tmp=IndexPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllLines(tmp,new[]{"# MeetingText history 2"}.Concat(list.Take(100).Select(a=>String.Join("\t",a))));
   if(File.Exists(IndexPath))File.Replace(tmp,IndexPath,null);else File.Move(tmp,IndexPath);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void Forget(int idx,bool confirm){
  if(idx>=entries.Count||entries.Count==0)return;
  string question=idx<0?"Очистить всю историю?":"Убрать из истории «"+EntryName(entries[idx])+"»?";
  if(confirm&&MessageBox.Show(this,question+"\r\n\r\nЗаписи, TXT, SRT и WAV останутся на диске.","MeetingText",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  var kept=entries.ToList();
  if(idx<0)kept.Clear();else kept.RemoveAt(idx);
  try{WriteHistory(kept);}catch(Exception ex){ShowError("Не удалось сохранить историю. "+ex.Message);return;}
  entries.Clear();entries.AddRange(kept);page=Math.Min(page,Math.Max(0,(entries.Count-1)/6));RefreshUI();
 }
 string OutputPath(){return result==null?destination.Text:Path.GetDirectoryName(result.TextPath);}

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
  clear=Add("Очистить историю","button","trash",()=>Forget(-1,true));
  for(int n=0;n<6;n++){
   int idx=n;
   var del=Add("","chrome","trash",()=>Forget(page*6+idx,true));
   del.AccessibleName="Убрать из истории";tips.SetToolTip(del,"Убрать из истории, сохранив файлы");removeButtons.Add(del);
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
   bool indexed=File.Exists(IndexPath)&&File.ReadLines(IndexPath).FirstOrDefault()=="# MeetingText history 2";
   if(File.Exists(IndexPath))entries.AddRange(File.ReadLines(IndexPath).Skip(indexed?1:0).Take(100).Select(x=>x.Split('\t')).Where(x=>x.Length==2&&Local(x[0])&&Local(x[1])&&Path.GetFileName(x[0])=="transcript.txt"&&File.Exists(x[0])));
   if(!indexed&&Directory.Exists(destination.Text))foreach(var dir in Directory.EnumerateDirectories(destination.Text).OrderByDescending(x=>Directory.GetLastWriteTimeUtc(x)).Take(100)){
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
  if(entries.Count>100)entries.RemoveRange(100,entries.Count-100);
  try{WriteHistory(entries);}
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
   historyName=EntryName(a);state.Text="Открыто из истории";LoadAudio(r.AudioPath);RefreshUI();RenderText();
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
   else if(p.Y<P(68))m.Result=(IntPtr)2;
  }
 }
 void LayoutExtra(int w){
  Place(glossary,w-642,13,132,42);Place(updates,w-502,13,151,42);
  Place(recent,w-343,13,132,42);Place(theme,w-196,13,44,42);
  Place(mini,w-135,14,40,40);Place(maxi,w-91,14,40,40);Place(quit,w-47,14,40,40);
  int x=right+22,width=w-x-46;
  Place(motion,w-92,top+12,42,42);Place(clear,w-252,top+12,206,42);
  Place(play,x,top+78,132,46);
  int rowHeight=Math.Min(70,(end-top-148)/6);
  for(int i=0;i<rows.Count;i++){
   int y=browsing?top+77+rowHeight*i:end-210+i*63;
   Place(rows[i],x,y,browsing?width-50:width,browsing?rowHeight-3:62);
   Place(removeButtons[i],x+width-44,y+(rowHeight-47)/2,42,42);
  }
  Place(back,x,end-67,120,42);Place(next,w-166,end-67,120,42);
  Place(drop,x,top+82,width,end-top-(entries.Count==0?207:325));
  transcript.SetBounds(P(x),P(top+139),P(width),P(end-top-257));
 }
 void ExtraUI(){
  bool busy=cancellation!=null,empty=!busy&&result==null&&!logging&&!browsing;
  glossary.Enabled=!busy;
  recent.Text=browsing?"Вернуться":"История";recent.Enabled=!busy;
  clear.Visible=browsing&&entries.Count>0;
  for(int i=0;i<removeButtons.Count;i++)removeButtons[i].Visible=browsing&&page*6+i<entries.Count;
  motion.kind="chrome";motion.AccessibleName="Анимация";
  theme.kind="chrome";theme.AccessibleName=modes[mode];tips.SetToolTip(theme,"Тема · "+modes[mode]);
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
  if(result!=null||browsing)foreach(var b in new[]{lang,models,cuda,voices,number,wav,output})b.Enabled=false;
  if(result!=null&&!busy&&!browsing){
   output.Enabled=true;output.Text="Папка «Результаты»";
   tips.SetToolTip(output,"Открыть папку результата: "+OutputPath());
   if(historyName!=null)file.Text=historyName;
  }
  start.kind=busy?"button":"main";
  if(!busy&&(result!=null||browsing)){start.Enabled=true;start.Text="Новая запись";start.icon="plus";}
  if(!busy&&result==null&&input.Text==""){start.Enabled=true;start.Text="Выбрать файл";start.icon="plus";}
  play.Visible=!browsing&&!logging&&result!=null;play.Enabled=!preparing&&(audio!=null||File.Exists(input.Text));
  if(play.Visible&&!play.Enabled&&!preparing)play.Text="Нет аудио";
  Arrange();
 }
 void ResetView(){
  StopAudio();browsing=false;input.Clear();details.Clear();length="";peaks=null;elapsed.Text="";state.Text="Выберите запись";SetBusy(true);
 }
 bool parallelJob;
 float speechDone,voiceDone;
 void UpdateStage(ProgressUpdate p){
  if(p.Stage=="Повтор"){
   speechDone=p.Percent;
   shown=target=8+(parallelJob ? .6f*speechDone+.3f*voiceDone:(analyzeVoices ? .76f:.9f)*speechDone);
   stage=p.Percent==0?"Повтор на CPU":"Речь распознана на CPU";return;
  }
  if(p.Stage=="Параллельно"){parallelJob=true;stage="Речь и голоса";return;}
  if(parallelJob && (p.Stage=="Текст"||p.Stage=="Голоса")){
   float percent=Math.Min(100,Math.Max(0,p.Percent));
   if(p.Stage=="Текст")speechDone=percent;else voiceDone=percent;
   stage="Речь "+speechDone+"%  ·  Голоса "+voiceDone+"%";
   target=Math.Max(target,8+.6f*speechDone+.3f*voiceDone);
   return;
  }
  if(p.Amount!=null){
   downloading=true;downloadInfo=p.Amount;stage="Загрузка · "+p.FileLabel;
   shown=target=p.Percent;return;
  }
  if(downloading&&(p.Stage=="Проверка"||p.Stage=="Модель")){stage=p.Message;return;}
  if(downloading){downloading=false;shown=target=0;}
  float n=Math.Min(100,Math.Max(0,p.Percent))*.01f;
  switch(p.Stage){
   case "Аудио":stage="Извлекаю аудио";target=Math.Max(target,8*n);break;
   case "Текст":stage="Распознаю речь";target=Math.Max(target,8+(analyzeVoices?76:90)*n);break;
   case "Голоса":stage="Разделяю голоса";target=Math.Max(target,84+14*n);break;
   case "Сохранение":stage="Сохраняю результат";target=98;break;
   case "Готово":target=100;break;
   default:stage=p.Stage;break;
  }
 }
 void Wave(Graphics g,int x,int y,int width){
  float endX=x+width*Math.Max(.005f,shown/100);
  if(shown<1&&!downloading){
   for(int i=-18;i<=18;i++){
    float a=3+(float)Math.Abs(Math.Cos(i*.19+phase)*Math.Cos(i*.085)*26);
    using(var p=new Pen(Mix(mint,violet,(i+18)/36f),2))g.DrawLine(p,x+width/2+i*6,y+18-a,x+width/2+i*6,y+18+a);
   }
  }
  string digits=((int)Math.Round(shown)).ToString();
  int span=digits.Length*39;
  if(shown<1&&!downloading)Txt(g,"…",x,y-159,width,78,58,ink,true,true);
  else{
   Txt(g,digits,x+(width-span)/2-36,y-166,span+30,91,65,ink,true,true);
   Txt(g,"%",x+(width+span)/2-21,y-129,62,49,35,mint,true,true);
  }
  if(downloading)Txt(g,downloadInfo,x,y-54,width,26,13,dim,false,true);
  Txt(g,stage,x,y-85,width,30,15,ink,true,true);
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
      double a=Math.Min(1,(endX-x)/160)*Math.Sin(Math.PI*z)*(22*Math.Sin(z*13-phase*1.6+k*4)+14*Math.Sin(z*23+phase*.9-k*3)+29*(k-.5));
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
   for(int i=56;i>=6;i-=3){b.Color=Color.FromArgb(6,mint);g.FillEllipse(b,endX-i,y-i,2*i,2*i);}
   b.Color=mint;g.FillEllipse(b,endX-6,y-6,12,12);b.Color=Color.White;g.FillEllipse(b,endX-3,y-3,6,6);
  }
  if(downloading){Txt(g,"Загрузка компонентов   ·   Обработка начнётся автоматически",x,y+79,width,28,13,dim,false,true);return;}
  string[] parts=analyzeVoices?new[]{"Аудио","Речь","Голоса","Экспорт"}:new[]{"Аудио","Речь","Экспорт"};
  int active=target>=98?parts.Length-1:analyzeVoices&&(parallelJob||target>=84)?2:target>=8?1:0;
  int off=x+(width-parts.Length*103)/2;
  for(int i=0;i<parts.Length;i++){
   Txt(g,parts[i],off+103*i,y+79,103,28,12,i<=active?mint:dim,false,true);
   if(i>0)using(var pen=new Pen(line,2))g.DrawLine(pen,off+103*i-9,y+94,off+103*i+9,y+94);
  }
 }

 [DllImport("winmm.dll")]
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 static extern uint waveOutGetNumDevs();
 string audio,temporary;
 bool playing,opened,preparing;
 CancellationTokenSource decoding;
 System.Windows.Media.MediaPlayer player;
 int duration,position;
 void Pause(){
  if(playing && player!=null && opened)player.Pause();
  playing=false;play.icon="play";play.Text="Слушать";play.Invalidate();
 }
 void ClosePlayer(){
  var old=player;
  player=null;opened=false;Pause();
  if(old!=null)old.Close();
 }
 void StopAudio(){
  if(decoding!=null){decoding.Cancel();decoding=null;}
  preparing=false;ClosePlayer();
  if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
  audio=temporary=null;duration=position=0;
 }
 void StartPlayback(){
  if(!playing||!opened)return;
  player.Position=TimeSpan.FromMilliseconds(position);
  player.Play();
  timer.Start();
 }
 void PlaybackError(){
  ClosePlayer();
  state.Text=waveOutGetNumDevs()==0?"Подключите наушники или колонки и повторите попытку.":"Не удалось воспроизвести WAV. Проверьте файл и устройство вывода.";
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
  if(result==null||preparing||closeAfterCancel)return;
  if(waveOutGetNumDevs()==0){PlaybackError();return;}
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
     }finally{if(decoding==job){decoding=null;preparing=false;RefreshUI();if(closeAfterCancel)BeginInvoke(new Action(Close));}}
    }
   }
   if(audio==null||!Local(audio)||!File.Exists(audio))throw new IOException("Нет локального WAV для воспроизведения.");
   position=Math.Max(0,Math.Min(ms,duration-1));
   playing=true;play.Text="Пауза";play.icon="pause";play.Invalidate();
   if(player!=null){StartPlayback();return;}
   var current=new System.Windows.Media.MediaPlayer();
   player=current;
   current.MediaOpened+=delegate{
    if(player!=current)return;
    try{
     opened=true;
     if(current.NaturalDuration.HasTimeSpan)duration=(int)current.NaturalDuration.TimeSpan.TotalMilliseconds;
     StartPlayback();
    }catch(Exception){PlaybackError();}
   };
   current.MediaEnded+=delegate{
    if(player!=current)return;
    ClosePlayer();position=0;Invalidate();
   };
   current.MediaFailed+=delegate{if(player==current)PlaybackError();};
   current.Open(new Uri(Path.GetFullPath(audio)));
  }catch(OperationCanceledException){}
  catch(Exception ex){if(!IsDisposed){ClosePlayer();state.Text=ex.Message;}}
 }
 void PlaybackTick(){
  if(!opened||player==null)return;
  try{
   position=(int)player.Position.TotalMilliseconds;
   Invalidate(new Rectangle(P(right+158),P(top+70),ClientSize.Width-P(right+200),P(60)));
  }catch(Exception){PlaybackError();}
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
