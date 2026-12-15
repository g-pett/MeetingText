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
    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(terms.Length>40 || String.Join(", ",terms).Length>400 ||
      terms.Any(x=>x.Length>80||x.Any(Char.IsControl)))
    throw new InvalidDataException("Словарь — до 40 строк, по 80 символов. Всего до 400 знаков с разделителями.");
   if(terms.Any(t=>t.Split('=').Length>2||t.Split('=').Any(x=>String.IsNullOrWhiteSpace(x))))
    throw new InvalidDataException("Для замены используйте запись «как слышится = как писать».");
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
   if(new FileInfo(path).Length>4096)throw new InvalidDataException("Слишком большой glossary.txt.");
   return Parse(File.ReadAllText(path, new UTF8Encoding(false,true)));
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
   updates=Add("Обновления","button","update",UpdateMenu);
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
  void UpdateMenu(){
   if(IsDisposed)return;
   string tag=available;
   var labels=new System.Collections.Generic.List<string>{"Проверить обновления · "+Release.Current.ToString(3),"Проверять раз в неделю"};
   var icons=new System.Collections.Generic.List<string>{"update","history"};
   if(tag!=null){
    labels.AddRange(new[]{"Что нового в "+tag+" · Скачать","Позже","Пропустить "+tag});
    icons.AddRange(new[]{"save","history","close"});
   }
   ShowOptions(updates,labels.ToArray(),icons.ToArray(),weekly?1:-1,delegate(int i){
    if(i==0){CheckUpdates(true);return;}
    if(i==1){
     if(!weekly&&MessageBox.Show(this,"При открытии приложения раз в неделю запрашивать версию на GitHub? GitHub увидит IP-адрес. Записи и словарь остаются на ПК.","Обновления",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
     weekly=!weekly;
     try{SaveUpdates();}catch(Exception ex){weekly=!weekly;ShowError(ex.Message);return;}
     CheckDue();return;
    }
    if(i==2){
     try{Process.Start(new ProcessStartInfo("https://github.com/g-pett/MeetingText/releases/tag/"+tag){UseShellExecute=true});}
     catch(Exception ex){ShowError(ex.Message);}
    }
    if(i==3)updates.Text="Обновления";
    if(i==4){
     try{skipped=tag;SaveUpdates();available=null;updates.Text="Обновления";}
     catch(Exception ex){ShowError(ex.Message);}
    }
   },330);
  }
  async void CheckUpdates(bool manual){
   if(checking||IsDisposed)return;
   checking=true;updates.Enabled=false;updates.Text="Проверяю…";
   checkedTicks=DateTime.UtcNow.Ticks;
   try{
    string tag=await Release.Latest();
    if(IsDisposed)return;
    available=manual||tag!=skipped?tag:null;
    if(manual&&tag==null)MessageBox.Show(this,"Более свежих стабильных версий нет.","MeetingText");
    if(manual&&tag!=null)BeginInvoke(new Action(UpdateMenu));
   }catch(Exception){
    checkedTicks=DateTime.UtcNow.AddDays(-6).Ticks;
    if(manual&&!IsDisposed)ShowError("Не удалось проверить релиз GitHub. Повторите позже. Расшифровка доступна.");
   }finally{
    checking=false;
    if(!IsDisposed){
     if(weekly)try{SaveUpdates();}catch(Exception){weekly=false;state.Text="Не удалось сохранить дату проверки";}
     updates.Enabled=true;updates.Text=available==null?"Обновления":"Новая "+available;
    }
   }
  }
  void EditTerms(){
   using(var dialog=new Form{Text="Словарь MeetingText",StartPosition=FormStartPosition.CenterParent,
    FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,
    ClientSize=new Size(P(520),P(430)),BackColor=card,ForeColor=ink,Font=Font}){
    var title=new Label{Text="Имена, названия и термины",ForeColor=mint,AutoSize=true,Location=new Point(P(24),P(20))};
    var note=new Label{Text="По одному на строку. Для замены укажите, например, «Митинг текст = MeetingText».",Bounds=new Rectangle(P(24),P(53),P(475),P(53))};
    var box=new TextBox{Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,MaxLength=440,BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle,Bounds=new Rectangle(P(24),P(108),P(472),P(205))};
    try{
     string path=Path.Combine(root,"glossary.txt");
     if(File.Exists(path))box.Text=File.ReadAllText(path);
    }catch(Exception ex){ShowError(ex.Message);return;}
    var info=new Label{Text="До 40 строк и 400 знаков. Очистите поле для отключения.",ForeColor=dim,Bounds=new Rectangle(P(24),P(321),P(475),P(42))};
    var ok=new Tile{Text="Сохранить",kind="main",icon="save",host=this};
    var cancel=new Tile{Text="Отмена",kind="button",icon="close",host=this,DialogResult=DialogResult.Cancel};
    Place(ok,331,368,165,46);Place(cancel,190,368,131,46);
    ok.Click+=delegate{
     try{
      string text=Glossary.Parse(box.Text);
      Glossary.Save(Path.Combine(root,"glossary.txt"),text);
      glossary.Text=text==""?"Словарь":"Словарь •";
      dialog.Close();
     }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Словарь");}
    };
    dialog.Controls.AddRange(new Control[]{title,note,box,info,cancel,ok});dialog.CancelButton=cancel;
    dialog.Shown+=delegate{box.Focus();box.Select(box.TextLength,0);};
    dialog.ShowDialog(this);
   }
  }
 }
}
