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
 int mode;
 readonly List<Tile> removeButtons=new List<Tile>();
 Panel historyList;
 Tile clear;
 string downloadInfo,historyName;
 bool downloading;
 void WriteHistory(List<string[]> list){
  if(historyReadOnly)throw new IOException("Существующая история не была прочитана. Проверьте файл history.tsv.");
  if(File.Exists(IndexPath))Components.CheckPath(IndexPath);
  string tmp=IndexPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllLines(tmp,new[]{HistoryHeader}.Concat(list.Take(100).Select(a=>String.Join("\t",a))));
   if(File.Exists(IndexPath))File.Replace(tmp,IndexPath,null);else File.Move(tmp,IndexPath);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void Forget(int idx,bool confirm){
  if(idx>=entries.Count||entries.Count==0)return;
  string question=idx<0?"Очистить всю историю?":"Убрать из истории «"+EntryName(entries[idx])+"»?\r\n"+EntryDescription(entries[idx]);
  if(confirm&&MessageBox.Show(this,question+"\r\n\r\nЗаписи, TXT, SRT и WAV останутся на диске.","MeetingText",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  var kept=entries.ToList();
  if(idx<0)kept.Clear();else kept.RemoveAt(idx);
  try{WriteHistory(kept);}catch(Exception ex){ShowError("Не удалось сохранить историю. "+ex.Message);return;}
  entries.Clear();entries.AddRange(kept);RefreshUI();
 }
 string OutputPath(){return result==null?destination.Text:Path.GetDirectoryName(result.TextPath);}

 bool browsing;
 Tile recent,drop,latestRow,play,mini,maxi,quit;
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
  recent=Add("История","theme","history",delegate{browsing=!browsing;VersionsOnly=false;logging=false;Pause();RefreshUI();if(browsing)historyList.AutoScrollPosition=Point.Empty;});
  drop=Add("Выбрать файл","drop","plus",()=>file.PerformClick());
  clear=Add("Очистить историю","button","trash",delegate{
   if(VersionsOnly){VersionsOnly=false;RefreshUI();historyList.AutoScrollPosition=Point.Empty;}
   else Forget(-1,true);
  });
  historyList=new Panel{AutoScroll=true,BackColor=card,TabStop=true,Visible=false,AccessibleName="История и версии"};
  Controls.Add(historyList);
  StyleScroll(historyList);
  latestRow=Add("","entry","wave",()=>Reopen(0));
  play=Add("","chrome","play",delegate{if(playing)Pause();else Seek(position);});
  play.AccessibleName="Слушать";tips.SetToolTip(play,"Слушать");
  SetupEditor();
  tips.SetToolTip(transcript,"Нажмите на реплику, чтобы прослушать её");
  try{ReadHistory();}
  catch(Exception){historyReadOnly=true;state.Text="Не удалось прочитать историю. Проверьте файл history.tsv.";}
  Resize+=delegate{
   if(WindowState==FormWindowState.Minimized)timer.Stop();
   else if(cancellation!=null||playing)timer.Start();
  };
 }
 void Remember(){
  currentEntry=NewHistoryEntry();
  entries.RemoveAll(a=>SamePath(a[0],result.TextPath));
  entries.Insert(0,currentEntry);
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
   var a=entries[i];string srt=Path.ChangeExtension(a[0],".srt");
   Components.CheckPath(Path.GetDirectoryName(a[0]));
   Components.CheckPath(a[0]);
   if(File.Exists(srt))Components.CheckPath(srt);
   string wavPath=Path.Combine(Path.GetDirectoryName(a[0]),"audio.wav");
   if(File.Exists(wavPath))Components.CheckPath(wavPath);
   string txt=File.ReadAllText(a[0]);
   var r=new TranscriptionResult{TextPath=a[0],Text=txt,SrtPath=srt,AudioPath=File.Exists(wavPath)?wavPath:null,Speakers=Dialogue.FromText(txt)};
   StopAudio();result=r;input.Text=a[1];peaks=null;length="Из истории";elapsed.Text="";
   currentEntry=a;RestoreOptions(a);
   VersionsOnly=browsing=logging=false;details.Clear();shown=target=100;
   historyName=EntryName(a);state.Text=File.Exists(input.Text)?ResultSummary():"Для повторной расшифровки выберите исходник при запуске";
   LoadAudio(r.AudioPath);ProbeInput();RefreshUI();RenderText();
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
   else if(p.Y<P(56))m.Result=(IntPtr)2;
  }
 }
 void LayoutExtra(int w){
  Place(glossary,w-518,7,132,42);
  Place(recent,w-378,7,132,42);
  Place(updates,w-240,7,40,42);Place(theme,w-196,7,44,42);
  Place(mini,w-135,8,40,40);Place(maxi,w-91,8,40,40);Place(quit,w-47,8,40,40);
  int x=right+22,width=w-x-46;
  Place(clear,w-252,top+12,206,42);
  Place(play,x,top+78,132,46);
  historyList.SetBounds(P(x),P(top+77),P(width),P(Math.Max(60,end-top-138)));
  LayoutHistoryRows();
  Place(latestRow,x,end-210,width,62);
  Place(drop,x,top+82,width,end-top-(entries.Count==0?207:325));
  LayoutEditor(w);
 }
 void ExtraUI(){
  bool busy=cancellation!=null,empty=!busy&&result==null&&!logging&&!browsing;
  glossary.Enabled=!busy;
  recent.Text=browsing?"Вернуться":"История";recent.Enabled=!busy;
  clear.Visible=browsing&&(entries.Count>0||VersionsOnly);
  clear.Text=VersionsOnly?"Вся история":"Очистить историю";clear.icon=VersionsOnly?"history":"trash";
  historyList.Visible=browsing&&HistoryCount>0;
  if(browsing)RefreshHistoryRows();
  theme.kind="chrome";theme.AccessibleName=modes[mode];tips.SetToolTip(theme,"Тема · "+modes[mode]);
  empty=empty&&input.Text=="";
  drop.Visible=empty;
  latestRow.Visible=empty&&entries.Count>0;
  if(latestRow.Visible)SetHistoryLabel(latestRow,entries[0]);
  if(logging)names.Visible=copy.Visible=folder.Visible=saveAs.Visible=false;
  if(browsing){transcript.Visible=details.Visible=names.Visible=copy.Visible=folder.Visible=saveAs.Visible=state.Visible=elapsed.Visible=log.Visible=false;}
  else{state.Visible=elapsed.Visible=true;}
  if(browsing)foreach(var b in new[]{lang,models,voices,number,wav,output})b.Enabled=false;
  if(result!=null&&!busy&&!browsing){
   output.Enabled=true;output.Text="Папка «Результаты»";
   tips.SetToolTip(output,"Открыть папку результата: "+OutputPath());
   if(historyName!=null)file.Text=historyName;
  }
  start.kind=busy?"button":"main";
  if(!busy&&result!=null){start.Enabled=true;start.Text="Расшифровать заново";start.icon="update";}
  if(!busy&&result==null&&input.Text==""){start.Enabled=true;start.Text="Выбрать файл";start.icon="plus";}
  if(!busy&&browsing){start.Enabled=true;start.Text="Новая запись";start.icon="plus";}
  play.Visible=!browsing&&!logging&&result!=null;play.Enabled=!preparing&&(audio!=null||File.Exists(input.Text));
  if(play.Visible&&!play.Enabled&&!preparing)tips.SetToolTip(play,"Нет аудио");
  EditorControls();
  Arrange();
 }
 void SetHistoryLabel(Tile tile,string[] entry){
  tile.Text=EntryName(entry);tile.small=EntryDescription(entry);
  tile.AccessibleName=tile.Text+" · "+tile.small;tips.SetToolTip(tile,tile.Text+"\n"+tile.small);
 }
 void RefreshHistoryRows(){
  int total=HistoryCount;
  historyList.SuspendLayout();
  try{
   while(rows.Count<total){
    int index=rows.Count;
    var row=new Tile{kind="entry",icon="wave",host=this};
    var remove=new Tile{kind="chrome",icon="trash",host=this,AccessibleName="Убрать из истории"};
    row.Click+=delegate{Reopen(HistoryIndex(index));};
    remove.Click+=delegate{Forget(HistoryIndex(index),true);};
    tips.SetToolTip(remove,"Убрать из истории, сохранив файлы");
    rows.Add(row);removeButtons.Add(remove);historyList.Controls.Add(row);historyList.Controls.Add(remove);
   }
   for(int i=0;i<rows.Count;i++){
    bool visible=i<total;rows[i].Visible=removeButtons[i].Visible=visible;
    if(visible){SetHistoryLabel(rows[i],entries[HistoryIndex(i)]);rows[i].Invalidate();removeButtons[i].Invalidate();}
   }
   historyList.BackColor=card;
  }finally{historyList.ResumeLayout();}
 }
 void LayoutHistoryRows(){
  if(historyList==null||!browsing)return;
  int total=HistoryCount,shift=-historyList.AutoScrollPosition.Y;
  int rowStep=P(70);
  historyList.SuspendLayout();
  try{
   historyList.AutoScrollPosition=Point.Empty;
   bool scroll=total*rowStep>historyList.Height;
   int logicalWidth=(int)((historyList.Width-(scroll?SystemInformation.VerticalScrollBarWidth:0))/scale);
   for(int i=0;i<Math.Min(total,rows.Count);i++){
    Place(rows[i],0,i*70,logicalWidth-48,65);
    Place(removeButtons[i],logicalWidth-43,i*70+12,39,42);
   }
   historyList.AutoScrollMinSize=new Size(0,total*rowStep);
  }finally{historyList.ResumeLayout();}
  historyList.AutoScrollPosition=new Point(0,Math.Max(0,Math.Min(shift,total*rowStep-historyList.ClientSize.Height)));
 }
 void ResetView(){
  StopAudio();browsing=false;VersionsOnly=false;input.Clear();StopProbe();inputSeconds=0;details.Clear();length="";peaks=null;elapsed.Text="";state.Text="Выберите запись";SetBusy(true);
 }
 bool parallelJob;
 float speechDone,voiceDone;
 double etaSeconds,etaStamp,reportStamp,lastStep;
 int activeStep;
 void ResetProgress(){
  parallelJob=false;speechDone=voiceDone=0;
  etaSeconds=-1;etaStamp=reportStamp=lastStep=0;activeStep=0;downloadInfo="";
 }
 void AdvanceProgress(){
  // Ease toward the last observed position. Never advance on a stalled engine.
  double now=watch.Elapsed.TotalSeconds;
  double dt=Math.Max(0,now-lastStep);lastStep=now;
  double lag=downloading?.17:Math.Min(2.2,Math.Max(.35,(now-reportStamp)*.5));
  shown+=(target-shown)*(float)(1-Math.Exp(-dt/lag));
  if(Math.Abs(target-shown)<.02)shown=target;
 }
 string EtaLabel(){
  if(cancellation!=null&&cancellation.IsCancellationRequested)return "Останавливаю…";
  if(activeStep==3)return "Завершаю сохранение";
  double elapsed=watch.Elapsed.TotalSeconds-etaStamp;
  if(etaSeconds<0||elapsed>Math.Min(60,Math.Max(12,etaSeconds*.4)))return "Уточняю оставшееся время…";
  double left=etaSeconds-elapsed;
  if(left<=0)return "Уточняю оставшееся время…";
  if(left<10)return "Осталось около 10 с";
  if(left<120)return "Осталось ≈ "+(int)(Math.Ceiling(left/5)*5)+" с";
  return "Осталось ≈ "+(int)Math.Ceiling(left/60)+" мин";
 }
 void UpdateStage(ProgressUpdate p){
  reportStamp=watch.Elapsed.TotalSeconds;
  if(p.Amount!=null){
   if(!downloading)Invalidate();
   downloading=true;downloadInfo=p.Amount;stage="Загрузка · "+p.FileLabel;
   if(p.BytesPerSecond>0)downloadSpeed=p.BytesPerSecond;
   target=Math.Min(100,Math.Max(0,p.Percent));return;
  }
  if(downloading&&(p.Stage=="Проверка"||p.Stage=="Модель")){stage=p.Message;downloadInfo="Проверяю загруженные файлы";return;}
  if(downloading){downloading=false;shown=target=0;Invalidate();}
  if(p.Overall>=0)target=Math.Max(target,(float)Math.Min(99,p.Overall));
  if(p.Overall>=0){etaSeconds=p.Remaining;etaStamp=reportStamp;}
  if(p.Stage=="Повтор"&&p.Percent==0)shown=target=(float)Math.Max(0,p.Overall);
  if(p.Stage=="Параллельно"){parallelJob=true;activeStep=1;stage="Распознаю речь и разделяю голоса";return;}
  if(parallelJob&&(p.Stage=="Текст"||p.Stage=="Голоса")){
   float percent=Math.Min(100,Math.Max(0,p.Percent));
   if(p.Stage=="Текст")speechDone=percent;else voiceDone=percent;
   activeStep=speechDone>=100?2:1;
   stage="Речь "+speechDone+"%  ·  Голоса "+voiceDone+"%";return;
  }
  switch(p.Stage){
   case "Повтор":etaSeconds=-1;stage=p.Percent==0?"Повтор на CPU":"Речь распознана на CPU";speechDone=p.Percent;break;
   case "Аудио":stage="Извлекаю аудио";break;
   case "Текст":activeStep=1;stage="Распознаю речь";break;
   case "Голоса":activeStep=2;stage="Разделяю голоса";break;
   case "Сохранение":activeStep=3;stage="Сохраняю результат";target=99;break;
   case "Готово":activeStep=3;stage="Результат сохранён";target=shown=100;break;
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
  string digits=((int)Math.Floor(shown)).ToString();
  int span=digits.Length*39;
  if(shown<1&&!downloading)Txt(g,"…",x,y-159,width,78,58,ink,true,true);
  else{
   Txt(g,digits,x+(width-span)/2-36,y-166,span+30,91,65,ink,true,true);
   Txt(g,"%",x+(width+span)/2-21,y-129,62,49,35,mint,true,true);
  }
  if(downloading)Txt(g,downloadInfo,x,y-54,width,26,12,dim,false,true);
  Txt(g,stage,x,y-85,width,30,15,ink,true,true);
  using(var p=new Pen(line,2)){
   g.DrawLine(p,x,y+18,x+width,y+18);
   for(float a=endX+8;a<x+width;a+=5){
    float h=(float)Math.Abs(11*Math.Sin(a*.11)*Math.Cos(a*.029))+2;
    g.DrawLine(p,a,y+18-h,a,y+18+h);
   }
  }
  y+=18;
  var clip=g.Save();
  g.SetClip(new RectangleF(x-20,y-64,width+40,128),CombineMode.Intersect);
  DrawRibbon(g,x,y,endX,1,true);
  g.Restore(clip);
  if(downloading){Txt(g,"После загрузки начнётся обработка",x,y+79,width,28,13,dim,false,true);return;}
  string[] parts=analyzeVoices?new[]{"Аудио","Речь","Голоса","Экспорт"}:new[]{"Аудио","Речь","Экспорт"};
  int active=activeStep==3?parts.Length-1:activeStep;
  int off=x+(width-parts.Length*103)/2;
  for(int i=0;i<parts.Length;i++){
   Txt(g,parts[i],off+103*i,y+65,103,28,12,i<=active||parallelJob&&i==2?mint:dim,false,true);
   if(i>0)using(var pen=new Pen(line,2))g.DrawLine(pen,off+103*i-9,y+79,off+103*i+9,y+79);
  }
  Txt(g,EtaLabel(),x,y+97,width,28,14,ink,true,true);
 }
 void DrawRibbon(Graphics g,int x,int y,float endX,float amplitude,bool processing){
  using(var brush=new LinearGradientBrush(new PointF(x,y),new PointF(endX,y),violet,mint)){
   brush.InterpolationColors=new ColorBlend{Colors=new[]{violet,Pair("59bbff","2777ba"),mint},Positions=new[]{0f,.52f,1f}};
   var pts=new PointF[121];
   using(var p=new Pen(brush,1)){
    if(endX-x>4)for(int j=0;j<15;j++){
     double k=j/14d;
     for(int i=0;i<121;i++){
      double z=i/120d;
      double a=Math.Min(1,(endX-x)/160)*Math.Sin(Math.PI*z)*(22*Math.Sin(z*13-phase*1.6+k*4)+14*Math.Sin(z*23+phase*.9-k*3)+29*(k-.5));
      pts[i]=new PointF(x+(endX-x)*i/120,y+amplitude*(float)a);
     }
     g.DrawLines(p,pts);
    }
    p.Width=processing?3:1.2f;g.DrawLine(p,x,y,endX,y);
   }
  }
  using(var b=new SolidBrush(mint)){
   for(int i=0;i<88;i++){
    double age=(i*.618+phase*(.085+.035*Math.Sin(i)))%1,amp=Math.Sin(age*Math.PI),a=age*6+i*37+phase*.57;
    float u=(float)(endX-age*(processing?Math.Min(endX-x,220):endX-x)+Math.Sin(a)*amp*15);
    float v=(float)(y+amplitude*amp*(12+44*Math.Sin(i*4.32))*Math.Cos(a));
    b.Color=Color.FromArgb((int)(amp*195),i%3==0?violet:mint);
    float d=(float)(2+Math.Sin(i));if(u>x)g.FillEllipse(b,u,v,d,d);
   }
   if(!processing)return;
   float glow=Math.Min(27,Math.Max(8,Math.Min(endX-x+12,g.VisibleClipBounds.Right-endX)));
   for(float i=glow;i>=6;i-=3){b.Color=Color.FromArgb(6,mint);g.FillEllipse(b,endX-i,y-i,2*i,2*i);}
   b.Color=mint;g.FillEllipse(b,endX-6,y-6,12,12);b.Color=Color.White;g.FillEllipse(b,endX-3,y-3,6,6);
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
  playing=false;play.icon="play";play.AccessibleName="Слушать";tips.SetToolTip(play,"Слушать");play.Invalidate();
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
  audio=temporary=null;duration=position=0;scrubbing=false;
 }
 void StartPlayback(){
  if(!playing||!opened)return;
  player.Position=TimeSpan.FromMilliseconds(position);
  player.SpeedRatio=playbackRate;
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
    preparing=true;play.Enabled=false;EditorControls();state.Text="Готовлю аудио…";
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
   position=Math.Max(0,Math.Min(ms,duration-1));HighlightPlayback(true);Invalidate();
   playing=true;play.AccessibleName="Пауза";tips.SetToolTip(play,"Пауза");play.icon="pause";play.Invalidate();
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
    ClosePlayer();position=0;HighlightPlayback(false);Invalidate();
   };
   current.MediaFailed+=delegate{if(player==current)PlaybackError();};
   current.Open(new Uri(Path.GetFullPath(audio)));
  }catch(OperationCanceledException){}
  catch(Exception ex){if(!IsDisposed){ClosePlayer();state.Text=ex.Message;}}
 }
 void PlaybackTick(){
  if(!opened||player==null)return;
  try{
   if(scrubbing)return;
   position=(int)player.Position.TotalMilliseconds;
   HighlightPlayback(true);InvalidatePlayer();
  }catch(Exception){PlaybackError();}
 }
 static string Clock(int ms){var t=TimeSpan.FromMilliseconds(ms);return (int)t.TotalMinutes+":"+t.Seconds.ToString("00");}
 void Player(Graphics g,int w){
  int x=right+130,y=top+95;
  Txt(g,Clock(position),x,y-15,50,30,13,mint,true,true);
  Txt(g,duration>0?Clock(duration):inputSeconds>0?ShortClock(inputSeconds):"–:–",w-183,y-15,53,30,13,dim,true,true);
  int span=Math.Max(1,w-183-x-50);
  float fraction=MediaLength==0?0:position/(float)MediaLength;
  using(var pen=new Pen(line,2)){
   pen.StartCap=pen.EndCap=LineCap.Round;
   for(int i=0;i<span;i+=4){
    float h=peaks==null?1:1+14*(float)peaks[i*peaks.Length/span];
    pen.Color=i<span*fraction?mint:dim;
    g.DrawLine(pen,x+50+i,y-h,x+50+i,y+h);
   }
   pen.Color=mint;float cursor=x+50+span*fraction;g.DrawLine(pen,cursor,y-17,cursor,y+17);
   using(var brush=new SolidBrush(mint))g.FillEllipse(brush,cursor-3,y-20,6,6);
  }
 }
 int MediaLength {get{return duration>0?duration:(int)Math.Max(0,Math.Min(Int32.MaxValue,inputSeconds*1000));}}
 bool scrubbing;
 void MovePlayback(int delta){SetPosition((long)position+delta);}
 void SetPosition(long value){
  if(MediaLength<=0)return;
  position=(int)Math.Max(0,Math.Min(MediaLength-1,value));
  if(player!=null&&opened)player.Position=TimeSpan.FromMilliseconds(position);
  HighlightPlayback(true);InvalidatePlayer();
 }
 void DragPosition(int x){float start=right+180,span=ClientSize.Width/scale-183-start;if(span>0)SetPosition((long)(MediaLength*(x/scale-start)/span));}
 void InvalidatePlayer(){Invalidate(new Rectangle(P(right+128),P(top+72),Math.Max(1,P((int)(ClientSize.Width/scale)-128)-P(right+128)),P(47)));}
 protected override void OnMouseDown(MouseEventArgs e){
  base.OnMouseDown(e);
  float x=e.X/scale;
  if(e.Button==MouseButtons.Left&&play.Visible&&play.Enabled&&MediaLength>0&&x>=right+180&&x<=ClientSize.Width/scale-183&&Math.Abs(e.Y/scale-top-95)<23){scrubbing=true;Capture=true;DragPosition(e.X);}
 }
 protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(scrubbing)DragPosition(e.X);}
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(scrubbing){DragPosition(e.X);scrubbing=false;Capture=false;}}
 protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)scrubbing=false;}
}
}
