using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;

namespace MeetingText {
 internal static class Glossary {
  internal static string Parse(string text){
   var terms=text.Split('\r','\n').Select(x=>x.Trim()).Where(x=>x.Length!=0)
    .Select(x=>String.Join("=",x.Split('=').Select(part=>part.Trim())))
    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(terms.Length>40 || String.Join(", ",terms).Length>400 ||
      terms.Any(x=>x.Length>80||x.Any(Char.IsControl)))
    throw new InvalidDataException("Словарь — до 40 строк, по 80 символов. Всего до 400 знаков с разделителями.");
   if(terms.Any(t=>t.Split('=').Length>2||t.Split('=').Any(x=>String.IsNullOrWhiteSpace(x))))
    throw new InvalidDataException("Для замены используйте запись «как слышится = как писать».");
   var keys=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(string term in terms){
    var pair=term.Split('=');
    string key=pair[0],value=pair.Last(),other;
    if(keys.TryGetValue(key,out other)&&!String.Equals(other,value,StringComparison.OrdinalIgnoreCase))
     throw new InvalidDataException("Для «"+key+"» указаны разные замены. Оставьте одну.");
    keys[key]=value;
   }
   return String.Join(Environment.NewLine,terms);
  }
  static string[] Terms(string text){
   return text.Split(new[]{Environment.NewLine},StringSplitOptions.RemoveEmptyEntries);
  }
  // The pinned Windows CLI reads narrow argv. Only pass lossless UTF-8 bytes.
  internal static string Prompt(string text){
   var values=Terms(text).Select(x=>x.Split('=').Last().Trim()).Distinct();
   var encoded=new System.Collections.Generic.List<string>();
   foreach(var term in values){
    var bytes=Encoding.UTF8.GetBytes(term);
    string arg=Encoding.Default.GetString(bytes);
    if(Encoding.Default.GetBytes(arg).SequenceEqual(bytes))encoded.Add(arg);
   }
   return String.Join(", ",encoded);
  }
  internal static Func<string,string> Corrector(string text){
   var map=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(string line in Terms(text)){
    var fields=line.Split('=');
    string term=fields.Last().Trim();
    map[fields.First().Trim()]=term;
    if(!map.ContainsKey(term))map.Add(term,term);
   }
   if(map.Count==0)return x=>x;
   var pattern=new Regex(@"(?<![\p{L}\p{N}_])(?:"+String.Join("|",map.Keys.OrderByDescending(x=>x.Length).Select(Regex.Escape))+@")(?![\p{L}\p{N}_])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   return input=>pattern.Replace(input,m=>map.ContainsKey(m.Value)?map[m.Value]:m.Value);
  }
  internal static string CorrectSrt(string srt,Func<string,string> fix){
   var lines=srt.Replace("\r\n","\n").Split('\n');
   bool words=false;
   for(int i=0;i<lines.Length;i++){
    if(String.IsNullOrWhiteSpace(lines[i]))words=false;
    else if(words)lines[i]=fix(lines[i]);
    else if(lines[i].Contains(" --> "))words=true;
   }
   return String.Join(Environment.NewLine,lines);
  }
  internal static string Read(string root){
   string path=Path.Combine(root,"glossary.txt");
   if(!File.Exists(path))return "";
   return Parse(ReadText(path));
  }
  internal static string ReadText(string path){
   Components.CheckPath(path);
   byte[] buffer=new byte[4097];
   int n=0;
   using(var stream=File.OpenRead(path)){
    while(n<buffer.Length){
     int read=stream.Read(buffer,n,buffer.Length-n);if(read==0)break;n+=read;
    }
   }
   if(n>4096)throw new InvalidDataException("Слишком большой файл словаря. Допускается до 4 КБ.");
   int offset=n>=3&&buffer[0]==0xef&&buffer[1]==0xbb&&buffer[2]==0xbf?3:0;
   try{return new UTF8Encoding(false,true).GetString(buffer,offset,n-offset);}
   catch(DecoderFallbackException){throw new InvalidDataException("Сохраните словарь в формате TXT с кодировкой UTF-8.");}
  }
  internal static string Import(string current,string content,bool merge){
   string incoming=Parse(content);
   if(incoming.Length==0)throw new InvalidDataException("В файле нет слов для импорта.");
   return merge?Parse(current+Environment.NewLine+incoming):incoming;
  }
  internal static void Export(string path,string content,string activePath){
   if(!String.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Выберите файл с расширением .txt.");
   if(String.Equals(Path.GetFullPath(path),Path.GetFullPath(activePath),StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Выберите другой файл для экспорта. Для изменения рабочего словаря нажмите «Сохранить».");
   string text=Parse(content);
   if(text.Length==0)throw new InvalidDataException("Добавьте слова для экспорта.");
   if(File.Exists(path))Components.CheckPath(path);
   Save(path,text);
  }
  internal static void Save(string path,string text){
   string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllText(tmp,text,new UTF8Encoding(false));
    if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
 }
 [DataContract] internal class Release {
  [DataMember] public string tag_name {get;set;}
  [DataMember] public bool draft {get;set;}
  [DataMember] public bool prerelease {get;set;}
  [DataMember] public Asset[] assets {get;set;}
  [DataContract] internal class Asset {
   [DataMember] public string name {get;set;}
   [DataMember] public string state {get;set;}
  }
  internal static readonly Version Current=typeof(Release).Assembly.GetName().Version;
  internal static string Parse(Stream stream){
   var r=(Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);
   if(r==null||r.draft||r.prerelease||!Regex.IsMatch(r.tag_name??"",@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))
    throw new InvalidDataException();
   string number=r.tag_name.Substring(1);
   if(new Version(number)<=Current)return null;
   string zip="MeetingText-"+number+"-Portable-win-x64.zip";
   if(r.assets==null||!r.assets.Any(a=>a!=null&&a.name==zip&&a.state=="uploaded"))
    throw new InvalidDataException();
   return r.tag_name;
  }
  internal static async Task<string> Latest(){
   System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
   using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})){
    client.Timeout=TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize=524288;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("MeetingText/"+Current.ToString(3));
    using(var response=await client.GetAsync("https://api.github.com/repos/g-pett/MeetingText/releases/latest").ConfigureAwait(false)){
     response.EnsureSuccessStatusCode();
     using(var data=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))return Parse(data);
    }
   }
  }
 }
 sealed partial class MainForm {
  Tile glossary,updates;
  string updatePath{get{return Path.Combine(root,"updates.txt");}}
  bool weekly,checking;
  string skipped="",available;
  long checkedTicks;
  void SaveUpdates(){
   Glossary.Save(updatePath,(weekly?"1":"0")+"\n"+checkedTicks+"\n"+skipped);
  }
  void SetupPreferences(){
   glossary=Add("Словарь","button","book",EditTerms);
   updates=Add("","chrome","info",ShowAbout);
   updates.AccessibleName="О программе";
   UpdateIndicators();
   try{
    if(File.Exists(updatePath)){
     var lines=File.ReadAllLines(updatePath);
     if(lines.Length>=2){
      weekly=lines[0]=="1";
      Int64.TryParse(lines[1],out checkedTicks);
      if(lines.Length>2)skipped=lines[2];
     }
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   try{if(Glossary.Read(root)!="")glossary.Text="Словарь •";}catch(Exception){state.Text="Проверьте glossary.txt";}
   var schedule=new System.Windows.Forms.Timer{Interval=3600000};
   schedule.Tick+=delegate{CheckDue();};
   FormClosed+=delegate{schedule.Dispose();};
   Shown+=delegate{schedule.Start();CheckDue();};
   Activated+=delegate{CheckDue();};
  }
  void CheckDue(){
   long now=DateTime.UtcNow.Ticks;
   if(Visible&&weekly&&!checking&&cancellation==null&&(checkedTicks<=0||checkedTicks>now||now-checkedTicks>=TimeSpan.TicksPerDay*7))
    CheckUpdates(false);
  }
  Action refreshAbout;
  string updateStatus="";
  void UpdateIndicators(){
   if(IsDisposed)return;
   updates.Invalidate();
   tips.SetToolTip(updates,available==null?"О программе · версия и обновления":"О программе · доступно обновление "+available);
   if(refreshAbout!=null)refreshAbout();
  }
  async void CheckUpdates(bool manual){
   if(checking||IsDisposed)return;
   checking=true;updateStatus="Проверяю последнюю версию на GitHub…";UpdateIndicators();
   checkedTicks=DateTime.UtcNow.Ticks;
   try{
    string tag=await Release.Latest();
    if(IsDisposed)return;
    available=manual||tag!=skipped?tag:null;
    updateStatus=available==null?"Новых доступных версий нет.":"Доступна версия "+available;
   }catch(Exception){
    checkedTicks=DateTime.UtcNow.AddDays(-6).Ticks;
    updateStatus="GitHub недоступен. Повторите проверку позже.";
   }finally{
    checking=false;
    if(!IsDisposed){
     if(weekly)try{SaveUpdates();}catch(Exception){weekly=false;state.Text="Не удалось сохранить дату проверки";}
     UpdateIndicators();
    }
   }
  }
  sealed class SmoothLabel:Label {
   protected override void OnPaint(PaintEventArgs e){
    var g=e.Graphics;
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    using(var brush=new SolidBrush(ForeColor))
    using(var fmt=new StringFormat{
      Alignment=TextAlign==ContentAlignment.MiddleRight?StringAlignment.Far:StringAlignment.Near,
      LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,
      FormatFlags=AutoEllipsis?StringFormatFlags.NoWrap:0})
     g.DrawString(Text,Font,brush,ClientRectangle,fmt);
   }
  }
  sealed class SheetWindow:Form {
   internal int TitleHeight;
   protected override void WndProc(ref Message m){
    base.WndProc(ref m);
    if(m.Msg==0x84&&m.Result==(IntPtr)1&&PointToClient(new Point(unchecked((int)m.LParam.ToInt64()))).Y<TitleHeight)
     m.Result=(IntPtr)2;
   }
  }
  Form Sheet(string title,int width,int height){
   var window=new SheetWindow{Text=title,TitleHeight=P(55),StartPosition=FormStartPosition.CenterParent,
    FormBorderStyle=FormBorderStyle.None,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,
    ShowIcon=false,AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(P(width),P(height)),
    BackColor=card,ForeColor=ink,Font=Font};
   using(var shape=Round(0,0,window.Width,window.Height,P(16)))window.Region=new Region(shape);
   window.Paint+=delegate(object sender,PaintEventArgs e){
    e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    using(var pen=new Pen(line,Math.Max(1f,scale)))
    using(var path=Round(1,1,window.Width-3,window.Height-3,P(16)))e.Graphics.DrawPath(pen,path);
   };
   var close=new Tile{Text="",kind="chrome",icon="close",host=this,AccessibleName="Закрыть",DialogResult=DialogResult.Cancel,TabIndex=100};
   Place(close,width-50,10,38,38);window.Controls.Add(close);
   return window;
  }
  Label Caption(Control window,string text,int x,int y,int w,int h,Color color,int size=14,bool bold=false){
   var label=new SmoothLabel{Text=text,UseMnemonic=false,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,
    Bounds=new Rectangle(P(x),P(y),P(w),P(h)),Font=Face(P(size),bold?FontStyle.Bold:FontStyle.Regular)};
   if(window is SheetWindow&&y<50)label.Width=Math.Min(label.Width,window.Width-P(x+57));
   window.Controls.Add(label);return label;
  }
  Tile DialogButton(Form window,string text,string icon,int x,int y,int width,string kind="button"){
   var button=new Tile{Text=text,kind=kind,icon=icon,host=this,AccessibleName=text,TabIndex=window.Controls.Count};
   Place(button,x,y,width,46);window.Controls.Add(button);return button;
  }
  internal Form CreateNames(string[] names){
   int height=173+Math.Min(names.Length,6)*47;
   var window=Sheet("Имена участников",530,height);
   Caption(window,"Имена участников",22,13,455,37,ink,19,true);
   Caption(window,"Имена появятся в тексте и в файле TXT.",23,52,478,26,dim,13);
   var panel=new Panel{Name="Participants",AutoScroll=true,Bounds=new Rectangle(P(22),P(89),P(486),P(height-166))};
   window.Controls.Add(panel);
   StyleScroll(panel);
   for(int i=0;i<names.Length;i++){
    string label="Участник "+(i+1);
    Caption(panel,label,0,i*47,139,36,dim);
    var area=new Panel{BackColor=field,Bounds=new Rectangle(P(141),P(i*47),P(316),P(36)),TabIndex=i};
    var box=new TextBox{AccessibleName=label,Text=names[i],MaxLength=80,BackColor=field,ForeColor=ink,
     BorderStyle=BorderStyle.None,Bounds=new Rectangle(P(10),P(8),P(296),P(24))};
    area.Controls.Add(box);panel.Controls.Add(area);
   }
   var cancel=DialogButton(window,"Отмена","",158,height-64,114);
   cancel.DialogResult=DialogResult.Cancel;window.CancelButton=cancel;
   var save=DialogButton(window,"Сохранить в TXT","save",281,height-64,226,"main");
   save.DialogResult=DialogResult.OK;window.AcceptButton=save;
   return window;
  }
  void ShowAbout(){
   using(var window=CreateAbout()){
    try{window.ShowDialog(this);}
    finally{refreshAbout=null;}
   }
  }
  Form CreateAbout(){
   var window=Sheet("О программе",550,444);
   window.Paint+=delegate(object sender,PaintEventArgs e){
    var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    var snap=g.Save();g.TranslateTransform(3,3);g.ScaleTransform(.86f,.86f);Brand(g);g.Restore(snap);
    Glyph(g,"shield",25,100,20,mint);
    using(var pen=new Pen(line))g.DrawLine(pen,24,179,526,179);
   };
   Caption(window,"MeetingText",92,19,260,34,ink,23,true);
   Caption(window,"Версия "+Release.Current.ToString(3)+"  ·  Windows x64  ·  g-pett",93,51,414,26,dim,13);
   Caption(window,"Локально на компьютере",51,94,452,31,mint,15,true);
   Caption(window,"Аудио, видео и расшифровки остаются на вашем ПК. Интернет нужен для загрузки компонентов и проверки обновлений.",23,126,503,45,dim,13);
   Caption(window,"Обновления",23,187,492,32,ink,17,true);
   var status=Caption(window,"",23,220,497,32,dim,13);
   var toggle=DialogButton(window,"Проверять раз в неделю","",24,252,502,"toggle");
   var check=DialogButton(window,"Проверить обновления","update",24,305,239);
   var download=DialogButton(window,"Открыть выпуск","save",275,305,251);
   var skip=DialogButton(window,"Пропустить эту версию","close",24,378,239);
   var done=DialogButton(window,"Закрыть","",363,378,163,"main");
   done.DialogResult=DialogResult.OK;window.CancelButton=done;
   refreshAbout=delegate{
    if(window.IsDisposed)return;
    status.Text=updateStatus==""?"При проверке GitHub получает IP-адрес и версию приложения.":updateStatus;
    toggle.active=weekly;toggle.Invalidate();
    check.Enabled=toggle.Enabled=!checking;
    skip.Visible=download.Visible=available!=null;
    skip.Enabled=download.Enabled=!checking;
   };
   refreshAbout();
   toggle.Click+=delegate{
    if(!weekly&&MessageBox.Show(window,"Проверять версию на GitHub раз в неделю при открытии приложения? GitHub получит IP-адрес и версию программы.","Обновления",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    weekly=!weekly;
    try{SaveUpdates();}catch(Exception ex){weekly=!weekly;MessageBox.Show(window,ex.Message,"Обновления");}
    UpdateIndicators();CheckDue();
   };
   check.Click+=delegate{CheckUpdates(true);};
   download.Click+=delegate{
    if(available==null)return;
    try{Process.Start(new ProcessStartInfo("https://github.com/g-pett/MeetingText/releases/tag/"+available){UseShellExecute=true});}
    catch(Exception ex){MessageBox.Show(window,ex.Message,"Обновления");}
   };
   skip.Click+=delegate{
    string old=skipped;skipped=available;
    try{SaveUpdates();available=null;updateStatus="Выпуск пропущен. При ручной проверке он будет виден.";UpdateIndicators();}
    catch(Exception ex){skipped=old;MessageBox.Show(window,ex.Message,"Обновления");}
   };
   return window;
  }
  void EditTerms(){
   try{using(var dialog=CreateDictionary())dialog.ShowDialog(this);}
   catch(Exception ex){ShowError(ex.Message);}
  }
  Form CreateDictionary(){
   string path=Path.Combine(root,"glossary.txt");
   string original="",problem=null;
   try{if(File.Exists(path))original=Glossary.ReadText(path);}
   catch(InvalidDataException ex){problem=ex.Message;}
   var dialog=Sheet("Словарь MeetingText",616,514);
   Caption(dialog,"Имена, названия и термины",22,13,570,37,ink,19,true);
   Caption(dialog,"Введите по одному термину на строку. Для замены используйте знак «=».",23,55,572,26,dim,13);
   Caption(dialog,"Митинг текст = MeetingText",23,81,565,24,mint,14,true);
   var box=new TextBox{Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,MaxLength=4096,
    BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.None,Text=original,
    AccessibleName="Словарь",Bounds=new Rectangle(P(35),P(133),P(546),P(179))};
   dialog.Controls.Add(box);
   StyleScroll(box);
   dialog.Paint+=delegate(object sender,PaintEventArgs e){
    var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    Box(g,23,120,569,205,12,field,box.Focused?mint:line);
   };
   box.GotFocus+=delegate{dialog.Invalidate();};box.LostFocus+=delegate{dialog.Invalidate();};
   var info=Caption(dialog,"",23,328,570,41,dim,13);
   var alert=Caption(dialog,"TXT в UTF-8. Изменения применятся после сохранения.",23,372,565,44,dim,13);
   var import=DialogButton(dialog,"Импорт TXT","import",23,446,133);
   var export=DialogButton(dialog,"Экспорт TXT","save",163,446,136);
   var cancel=DialogButton(dialog,"Отмена","",328,446,106);
   var ok=DialogButton(dialog,"Сохранить","check",441,446,152,"main");
   cancel.DialogResult=DialogResult.Cancel;dialog.CancelButton=cancel;
   Action update=delegate{
    try{
     var text=Glossary.Parse(box.Text);
     info.Text=(text==""?0:text.Split('\n').Length)+" из 40 строк   ·   "+text.Length+" из 400 знаков   ·   до 80 в строке";
     info.ForeColor=dim;ok.Enabled=true;export.Enabled=text.Length>0;
    }catch(InvalidDataException ex){info.Text=ex.Message;info.ForeColor=Pair("ffb48c","9a3e17");ok.Enabled=export.Enabled=false;}
   };
   box.TextChanged+=delegate{update();alert.Text="TXT в UTF-8. Изменения применятся после сохранения.";};
   update();
   if(problem!=null){
    alert.Text=problem+" Исправьте glossary.txt или загрузите другой словарь.";
    alert.ForeColor=Pair("ffb48c","9a3e17");ok.Enabled=false;
   }
   import.Click+=delegate{
    using(var picker=new OpenFileDialog{Title="Импорт словаря",Filter="Словарь UTF-8 (*.txt)|*.txt",RestoreDirectory=true}){
     if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
     try{
      string incoming=Glossary.Import("",Glossary.ReadText(picker.FileName),false);
      bool merge=false;
      if(!String.IsNullOrWhiteSpace(box.Text)){
       using(var mode=Sheet("Импорт словаря",464,166)){
        Caption(mode,"Как добавить слова?",19,12,419,36,ink,17,true);
        Caption(mode,"Проверьте результат перед сохранением.",20,49,423,26,dim,13);
        DialogButton(mode,"Дополнить","plus",20,98,149,"main").DialogResult=DialogResult.Yes;
        DialogButton(mode,"Заменить","replace",176,98,138).DialogResult=DialogResult.No;
        var abort=DialogButton(mode,"Отмена","",321,98,122);abort.DialogResult=DialogResult.Cancel;mode.CancelButton=abort;
        var choice=mode.ShowDialog(dialog);
        if(choice!=DialogResult.Yes&&choice!=DialogResult.No)return;
        merge=choice==DialogResult.Yes;
       }
      }
      box.Text=Glossary.Import(box.Text,incoming,merge);
      alert.Text="Список загружен. Проверьте его и нажмите «Сохранить».";
     }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Не удалось импортировать словарь");}
    }
   };
   export.Click+=delegate{
    using(var picker=new SaveFileDialog{Title="Экспорт словаря",Filter="Словарь UTF-8 (*.txt)|*.txt",FileName="Словарь MeetingText.txt",RestoreDirectory=true,DefaultExt="txt",OverwritePrompt=true}){
     if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
     try{Glossary.Export(picker.FileName,box.Text,path);alert.Text="Словарь экспортирован. Рабочий словарь остался без изменений.";}
     catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Не удалось экспортировать словарь");}
    }
   };
   ok.Click+=delegate{
    try{
     string text=Glossary.Parse(box.Text);
     if(problem!=null&&MessageBox.Show(dialog,"Не удалось прочитать glossary.txt. Заменить его содержимым редактора?","Словарь",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
     if(text==""&&original!=""&&MessageBox.Show(dialog,"Очистить рабочий словарь?","Словарь",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
     Glossary.Save(path,text);glossary.Text=text==""?"Словарь":"Словарь •";dialog.DialogResult=DialogResult.OK;
    }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Словарь");}
   };
   dialog.Shown+=delegate{box.Focus();box.Select(box.TextLength,0);};
   return dialog;
  }
 }
}
