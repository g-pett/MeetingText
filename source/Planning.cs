using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MeetingText {
 sealed partial class MainForm {
  static readonly string[] modelKeys={"base","small","medium","large-v3-turbo"};
  static readonly string[] modelNames={"Base","Small","Medium","Large V3 Turbo"};
  static readonly string[] presets={"Экономно","Быстро","Баланс","Детально"};
  static readonly string[] uses={"Короткие заметки на слабом ПК","Черновик и короткие записи","Интервью и длинные обсуждения","Сложная речь и термины"};
  static readonly string[] symbols={"cpu","bolt","wave","spark"};
  readonly Tile[] devices=new Tile[3],plans=new Tile[3];
  readonly TimeEstimate[] estimates=new TimeEstimate[4];
  readonly long[] needed=new long[4];
  readonly bool[] onGpu=new bool[4];
  Tile alternatives,versions;
  CancellationTokenSource probing;
  double inputSeconds,downloadSpeed;
  bool runningGpu;
  bool InPlan {get{return input.Text!=""&&cancellation==null&&!browsing&&!logging&&result==null;}}
  int VisibleModel(int row){return row==0&&model==0?0:row+1;}
  string EngineLabel(){
   if(cancellation!=null)return runningGpu?DeviceChoice.Card:"Процессор · CPU";
   if(!devicesReady&&deviceMode!=1)return "Проверяю устройства…";
   return onGpu[model]?DeviceChoice.Card:"Процессор · CPU";
  }
  void SetupPlanning(){
   for(int i=0;i<3;i++){
    int index=i;
    devices[i]=Add(new[]{"Авто","CPU","GPU"}[i],"device","",delegate{deviceMode=index;RefreshUI();});
    plans[i]=Add("","plan","",delegate{model=VisibleModel(index);RefreshUI();});
   }
   alternatives=Add("Другие модели","more","tune",delegate{
    int extra=model==0?1:0;
    ShowOptions(alternatives,new[]{ModelOption(extra)},new[]{symbols[extra]},-1,delegate(int i){model=extra;RefreshUI();},420);
   });
   models=Add("","retry","update",delegate{
    var order=new[]{1,2,3,0};
    ShowOptions(models,order.Select(i=>ModelOption(i)).ToArray(),order.Select(i=>symbols[i]).ToArray(),Array.IndexOf(order,model),
     delegate(int i){model=order[i];RefreshUI();},440);
   });
   versions=Add("Все версии","button","history",ShowVersions);
   Activated+=delegate{if(InPlan)timer.Start();};
  }
  void StopProbe(){
   var old=probing;probing=null;
   if(old!=null)old.Cancel();
  }
  async void ProbeInput(){
   StopProbe();inputSeconds=0;
   string path=input.Text;
   if(!File.Exists(path))return;
   var job=probing=new CancellationTokenSource();
   try{
    double seconds=await Forecast.ProbeAsync(root,path,job.Token);
    if(job!=probing||IsDisposed||Disposing||path!=input.Text)return;
    if(seconds>0&&seconds<TimeSpan.MaxValue.TotalSeconds){
     inputSeconds=seconds;
     string size=(new FileInfo(path).Length/1000000d).ToString("0.#")+" МБ";
     length=ShortClock(seconds)+"   ·   "+size;
    }
   }catch(OperationCanceledException){}
   catch(Exception){/* Metadata is optional. Actual decoding still validates the input. */}
   finally{
    if(job==probing){probing=null;if(!IsDisposed&&!Disposing)RefreshUI();}
    job.Dispose();
   }
  }
  static string ShortClock(double seconds){
   var t=TimeSpan.FromSeconds(Math.Max(0,Math.Floor(seconds)));
   return (t.TotalHours>=1?(int)t.TotalHours+":":"")+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");
  }
  static string SizeLabel(long bytes){
   return bytes>=1000000000?(bytes/1e9).ToString("0.##")+" ГБ":Math.Ceiling(bytes/1e6)+" МБ";
  }
  string ModelOption(int i){
   return modelNames[i]+"  ·  "+estimates[i].Range+(needed[i]>0?"  ·  ↓ "+SizeLabel(needed[i]):"");
  }
  string TransferLabel(int i){
   if(needed[i]==0)return "Всё готово к запуску";
   string size="Скачать до "+SizeLabel(needed[i]);
   if(downloadSpeed<=0)return size+" · время по скорости сети";
   double remaining=needed[i]/downloadSpeed;
   if(remaining>86400)return size+" · больше суток";
   return size+" · ещё ≈ "+(remaining>=60?Math.Ceiling(remaining/60)+" мин":Math.Max(1,Math.Ceiling(remaining))+" с");
  }
  void RefreshPlanning(){
   bool busy=cancellation!=null,repeat=result!=null&&!browsing&&!logging;
   for(int i=0;i<3;i++){
    devices[i].Enabled=!busy&&!browsing&&(i!=2||devicesReady&&DeviceChoice.Card!=null);
    devices[i].active=deviceMode==i;
    tips.SetToolTip(devices[i],i==0?"Учитывать модель, голоса и время прошлых запусков":i==1?"Использовать процессор":
     (devicesReady&&DeviceChoice.Card!=null?DeviceChoice.Card:"Для GPU нужна NVIDIA с CUDA 12.4 и памятью от 4 ГБ"));
    plans[i].Visible=InPlan;
   }
   if(!busy)for(int i=0;i<4;i++){
    bool gpu=onGpu[i]=devicesReady&&(deviceMode==2||deviceMode==0&&DeviceChoice.PreferCuda(root,modelKeys[i],analyzeVoices,inputSeconds));
    needed[i]=Transcriber.RequiredBytes(root,analyzeVoices,modelKeys[i],gpu);
    if(inputSeconds>0&&devicesReady)
     estimates[i]=DeviceChoice.Estimate(root,modelKeys[i],analyzeVoices,gpu,inputSeconds);
   }
   alternatives.Visible=InPlan;models.Visible=repeat;versions.Visible=repeat;
   if(InPlan||repeat){
    if(inputSeconds<=0||!devicesReady){
     for(int i=0;i<4;i++)estimates[i]=new TimeEstimate{Range="—"};
    }
    if(InPlan){
     for(int i=0;i<plans.Length;i++){
      var b=plans[i];int id=VisibleModel(i);
      b.Tag=id;b.Text=presets[id]+" · "+modelNames[id];b.active=id==model;
      b.AccessibleName=b.Text+" · "+uses[id]+" · "+estimates[id].Range+" · "+TransferLabel(id);
      tips.SetToolTip(b,modelNames[id]+" · "+(onGpu[id]?"GPU":"CPU")+"\n"+TransferLabel(id)+"\nОбъём включает недостающие компоненты.");
     }
     if(ContainsFocus)timer.Start();
    }else{
     models.Text=ModelOption(model);
     models.AccessibleName="Повторная расшифровка · "+models.Text;
     tips.SetToolTip(models,"Выберите другую модель. Предыдущий текст останется в истории.\n"+TransferLabel(model));
     versions.Text="Все версии ("+VersionCount()+")";versions.Enabled=VersionCount()>0;
    }
   }
   if(InPlan){
    elapsed.Visible=false;state.Visible=false;
   }
  }
  int PlanTop {get{return end-57-3*PlanRowHeight-16;}}
  int PlanRowHeight {get{return Math.Max(66,Math.Min(81,(end-top)/9));}}
  int WaveCenter {get{return (PlanTop-45+top+66)/2+47;}}
  Rectangle PlanWaveBounds(){
   return new Rectangle(P(right+20),P(WaveCenter-50),ClientSize.Width-P(right+62),P(100));
  }
  void PlacePlanning(int x,int y,int w){
   for(int i=0;i<3;i++){
    Place(devices[i],x+i*84,y+229,80,40);
    Place(plans[i],right+22,PlanTop+i*PlanRowHeight,w-right-67,PlanRowHeight-5);
   }
   Place(alternatives,w-207,PlanTop-43,165,36);
   Place(models,right+22,end-164,w-right-67,45);
   if(InPlan)Place(log,right+22,end-49,110,41);
   if(result!=null&&!browsing&&!logging){
    Place(versions,right+22,end-57,155,42);
    Place(log,right+184,end-57,107,42);
    Place(folder,w-344,end-57,146,42);Place(saveAs,w-192,end-57,148,42);
   }
  }
  void PaintChoice(Graphics g,Tile b,int w,int h,bool focus){
   Color fg=b.Enabled?ink:dim;
   Color edge=focus?violet:Mix(line,mint,b.active?.78f:b.hover*.55f);
   if(b.kind=="device"){
    Box(g,1,1,w-3,h-4,9,b.active?Mix(field,mint,.09f):field,edge);
    Txt(g,b.Text,0,0,w,h-3,13,b.active&&b.Enabled?mint:fg,true,true);
   }else if(b.kind=="more"){
    if(b.over||focus)Box(g,1,1,w-3,h-3,9,field,edge);
    CenterAction(g,b.Text,b.icon,w,h,13,16,b.over?mint:dim,b.over?mint:dim,false);
   }else if(b.kind=="retry"){
    Box(g,1,1,w-3,h-4,10,field,edge);
    Glyph(g,b.icon,15,h/2-10,17,mint);
    Txt(g,b.Text,41,0,w-86,h-4,14,fg,true);Glyph(g,"down",w-32,h/2-10,18,dim);
   }else if(b.Tag!=null){
    int id=(int)b.Tag;
    Color color=id==1?Pair("6fc4ff","126eae"):id==2?violet:mint;
    Color bg=Mix(card,mint,(b.active?.075f:0)+b.hover*.045f);
    Box(g,1,1,w-3,h-4,12,bg,edge);
    Color shade=Mix(bg,color,.1f);
    Box(g,15,h/2-19,35,35,10,shade,shade);
    Glyph(g,symbols[id],23,h/2-11,19,color);
    Txt(g,b.Text,62,h/2-24,w-293,23,15,ink,true);
    Txt(g,uses[id],62,h/2-1,w-293,21,13,dim);
    RightText(g,estimates[id]==null?"—":estimates[id].Range,w-48,h/2-24,186,23,15,b.active?mint:ink,true);
    RightText(g,needed[id]==0?"Установлено":"Скачать до "+SizeLabel(needed[id]),w-48,h/2-1,186,21,12,dim);
    if(b.active){
     using(var a=new SolidBrush(mint))g.FillEllipse(a,w-32,h/2-10,18,18);
     Glyph(g,"check",w-30,h/2-8,14,card);
    }else using(var p=new Pen(Mix(line,dim,.32f),1.4f))g.DrawEllipse(p,w-32,h/2-10,18,18);
   }
  }
  static void RightText(Graphics g,string value,int rightEdge,int y,int width,int h,int size,Color color,bool bold=false){
   using(var font=Face(size,bold?FontStyle.Bold:FontStyle.Regular))
   using(var brush=new SolidBrush(color))
   using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=StringAlignment.Far,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
    g.DrawString(value,font,brush,new RectangleF(rightEdge-width,y,width,h),fmt);
  }
  void PaintPlanning(Graphics g,int w){
   int y=(int)(devices[0].Top/scale);
   Txt(g,"Устройство",33,y-25,250,22,13,dim);
   Glyph(g,"cpu",36,y+47,16,mint);Txt(g,EngineLabel(),57,y+43,229,24,12,dim);
   using(var pen=new Pen(line))g.DrawLine(pen,35,y+82,282,y+82);
   int x=right+22,width=w-right-67;
   if(browsing){
    if(HistoryCount<=6){
     LocalBadge(g,x,end-53);
     RightText(g,"Сохранено версий  ·  "+HistoryCount,w-46,end-53,265,31,13,dim);
    }
    return;
   }
   if(logging)return;
   if(cancellation!=null){
    RightText(g,modelNames[model]+"   ·   "+(runningGpu?"GPU":"CPU"),w-46,top+12,320,40,13,dim,true);
    LocalBadge(g,x+129,end-52);
   }else if(result!=null){
    Txt(g,"Повторная расшифровка",x,end-198,255,28,14,ink,true);
    RightText(g,"Предыдущая версия сохранится",w-46,end-198,width-260,28,12,dim);
   }else if(InPlan){
    var estimate=estimates[model]??new TimeEstimate();
    bool known=estimate.Seconds>0;
    RightText(g,inputSeconds>0?"Длительность  ·  "+ShortClock(inputSeconds):probing==null?"Длительность неизвестна":"Длительность уточняется",w-46,top+12,280,40,13,dim);
    int center=x+width/2,baseline=WaveCenter-100;
    string label=estimate.Measured?"Время по прошлым запускам":"Предварительное время обработки";
    Txt(g,label,x,baseline-24,width,26,14,dim,false,true);
    if(known){
     string value=estimate.Range.Trim();
     int split=value.LastIndexOf(' ');
     string digits=split>0?value.Substring(0,split):value;
     string unit=split>0?value.Substring(split+1):"";
     using(var f=Face(54,FontStyle.Bold)){
      int size=(int)Math.Ceiling(g.MeasureString(digits,f).Width);
      int st=center-(size+(unit==""?0:57))/2;
      Txt(g,digits,st,baseline-6,size+8,69,54,ink,true);
      if(unit!="")Txt(g,unit,st+size-5,baseline+18,100,40,24,mint,true);
     }
    }else Txt(g,probing!=null||!devicesReady?"Оцениваю время…":"Уточню после извлечения звука",x,baseline+3,width,46,22,ink,true,true);
    DrawPlanWave(g,w);
    Txt(g,"Режим распознавания",x,PlanTop-44,300,36,16,ink,true);
    if(!log.Visible){
     LocalBadge(g,x,end-43);
    }else Txt(g,state.Text,x+118,end-43,200,30,12,dim);
    RightText(g,TransferLabel(model),w-46,end-43,width-(log.Visible?313:225),31,12,needed[model]==0?dim:mint);
   }else LocalBadge(g,x,end-51);
  }
  void LocalBadge(Graphics g,int x,int y){
   Glyph(g,"shield",x,y+7,17,mint);
   Txt(g,"Локально на компьютере",x+23,y,217,31,13,dim);
  }
  void DrawPlanWave(Graphics g,int w){
   int x=right+26,width=w-75-right,y=WaveCenter;
   DrawRibbon(g,x,y,x+width,.80f,false);
  }
 }
}
