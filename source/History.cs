using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MeetingText {
sealed partial class MainForm {
 const string MediaFilter="Видео и аудио|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.wmv;*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg;*.opus;*.wma;*.mpeg;*.mpg;*.ts|Все файлы|*.*";
 const string HistoryHeader="# MeetingText history 3";
 bool historyReadOnly,VersionsOnly;
 string[] currentEntry;

 // v1/v2 rows contain only the transcript and input paths. Keep those rows
 // intact rather than guessing which model produced an older transcript.
 const int ModelKey=2,Device=3,Seconds=4,Language=5,Voices=6,Participants=7,Wav=8,Mode=9,Revision=10;
 static readonly string[] HistoryLanguages={"ru","auto","en"};
 static bool Local(string path){
  return path!=null && Regex.IsMatch(path,@"^[a-zA-Z]:[\\/][^:*?""<>|\x00-\x1F]+\z");
 }
 static bool SamePath(string a,string b){
  return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
 }
 static bool SameRecording(string[] a,string[] b){
  return b!=null && (SamePath(a[0],b[0]) || a[1]!="" && SamePath(a[1],b[1]));
 }
 static bool ValidMetadata(string[] a){
  int countValue,version;
  double time;
  return a.Length==Revision+1 && Array.IndexOf(modelKeys,a[ModelKey])>=0 &&
   (a[Device]=="CPU"||a[Device]=="GPU") &&
   Double.TryParse(a[Seconds],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out time) && time>=0 && time<TimeSpan.MaxValue.TotalSeconds-1 &&
   Array.IndexOf(HistoryLanguages,a[Language])>=0 && (a[Voices]=="1"||a[Voices]=="0") &&
   Int32.TryParse(a[Participants],NumberStyles.None,CultureInfo.InvariantCulture,out countValue) && countValue<=50 &&
   (a[Wav]=="1"||a[Wav]=="0") && (a[Mode]=="0"||a[Mode]=="1"||a[Mode]=="2") &&
   Int32.TryParse(a[Revision],NumberStyles.None,CultureInfo.InvariantCulture,out version) && version>0 && version<Int32.MaxValue-100;
 }
 void ReadHistory(){
  bool indexed=false;
  if(File.Exists(IndexPath)){
   Components.CheckPath(IndexPath);
   if(new FileInfo(IndexPath).Length>1024*1024)throw new InvalidDataException();
   using(var reader=File.OpenText(IndexPath)){
    string line=reader.ReadLine();
    indexed=line==HistoryHeader || line=="# MeetingText history 2";
    if(indexed)line=reader.ReadLine();
    else if(line!=null && line.StartsWith("# MeetingText history ",StringComparison.Ordinal))throw new InvalidDataException();
    for(;line!=null && entries.Count<100;line=reader.ReadLine()){
     var a=line.Split('\t');
     if(a.Length<2||!Local(a[0])||a[1]!=""&&!Local(a[1])||
        Path.GetFileName(a[0])!="transcript.txt"||!File.Exists(a[0])||entries.Any(x=>SamePath(x[0],a[0])))continue;
     entries.Add(ValidMetadata(a)?a:new[]{a[0],a[1]});
    }
   }
  }
  // An indexed history is authoritative even when the user has cleared it.
  if(indexed || !Directory.Exists(destination.Text))return;
  foreach(var dir in Directory.EnumerateDirectories(destination.Text).OrderByDescending(Directory.GetLastWriteTimeUtc).Take(100)){
   if(entries.Count==100)break;
   string txt=Path.Combine(dir,"transcript.txt");
   if(Local(txt)&&File.Exists(txt)&&entries.All(a=>!SamePath(a[0],txt)))entries.Add(new[]{txt,""});
  }
 }
 string[] NewHistoryEntry(){
  var source=input.Text;
  var previous=entries.Where(a=>SamePath(a[1],source)).ToList();
  int last=previous.Where(a=>a.Length>Revision).Select(a=>Int32.Parse(a[Revision],CultureInfo.InvariantCulture)).DefaultIfEmpty().Max();
  int number=Math.Max(previous.Count,last)+1;
  return new[]{result.TextPath,source,ModelId(),result.UsedCuda?"GPU":"CPU",
   result.ProcessingSeconds.ToString("0.000",CultureInfo.InvariantCulture),LanguageId(),separate?"1":"0",
   count.ToString(CultureInfo.InvariantCulture),saveAudio?"1":"0",deviceMode.ToString(CultureInfo.InvariantCulture),number.ToString(CultureInfo.InvariantCulture)};
 }
 void RestoreOptions(string[] a){
  if(a.Length==2)return;
  model=Array.IndexOf(modelKeys,a[ModelKey]);
  language=Array.IndexOf(HistoryLanguages,a[Language]);
  separate=a[Voices]=="1";count=Int32.Parse(a[Participants],CultureInfo.InvariantCulture);
  saveAudio=a[Wav]=="1";deviceMode=Int32.Parse(a[Mode],CultureInfo.InvariantCulture);
  if(deviceMode==2 && devicesReady && DeviceChoice.Card==null)deviceMode=0;
  result.UsedCuda=a[Device]=="GPU";result.ProcessingSeconds=Double.Parse(a[Seconds],CultureInfo.InvariantCulture);
 }
 static string RunSummary(string[] a){
  var duration=ShortClock(Math.Round(Double.Parse(a[Seconds],CultureInfo.InvariantCulture)));
  return modelNames[Array.IndexOf(modelKeys,a[ModelKey])]+" · "+a[Device]+" · "+duration;
 }
 string ResultSummary(){
  return result==null?"":currentEntry==null||currentEntry.Length==2?"Из истории":RunSummary(currentEntry);
 }
 static string EntryDescription(string[] a){
  string date="";
  try{date=File.GetCreationTime(a[0]).ToString("dd.MM.yyyy HH:mm");}
  catch(IOException){}catch(UnauthorizedAccessException){}
  return a.Length==2?date:"Версия "+a[Revision]+" · "+RunSummary(a)+" · "+date;
 }
 int VersionCount(){return entries.Count(a=>SameRecording(a,currentEntry));}
 int HistoryCount{get{return VersionsOnly?VersionCount():entries.Count;}}
 int HistoryIndex(int row){
  if(!VersionsOnly)return row;
  for(int n=0;n<entries.Count;n++)if(SameRecording(entries[n],currentEntry)&&row--==0)return n;
  return entries.Count;
 }
 void ShowVersions(){
  if(result==null||cancellation!=null)return;
  Pause();VersionsOnly=true;browsing=true;logging=false;RefreshUI();historyList.AutoScrollPosition=System.Drawing.Point.Empty;
 }
 void RelinkSource(string path){
  var updated=entries.Select(a=>(string[])a.Clone()).ToList();
  foreach(var a in updated)if(SameRecording(a,currentEntry))a[1]=path;
  WriteHistory(updated);
  entries.Clear();entries.AddRange(updated);currentEntry[1]=path;
  input.Text=path;historyName=Path.GetFileName(path);ProbeInput();RefreshUI();
 }
 bool EnsureRepeatSource(){
  if(File.Exists(input.Text))return true;
  if(result==null||currentEntry==null)return false;
  using(var picker=new OpenFileDialog{Title="Найдите исходную запись «"+EntryName(currentEntry)+"»",Filter=MediaFilter,CheckFileExists=true,RestoreDirectory=true}){
   if(picker.ShowDialog(this)!=DialogResult.OK)return false;
   string selected=picker.FileName;
   if(!Local(selected)||!File.Exists(selected)){ShowError("Выберите доступный локальный файл.");return false;}
   if(MessageBox.Show(this,"Использовать эту запись для повторной расшифровки и обновить путь у всех её версий в истории?\r\n\r\n"+selected+
       "\r\n\r\nПрежние тексты и аудиофайлы сохранятся.","MeetingText",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,
       MessageBoxDefaultButton.Button2)!=DialogResult.OK)return false;
   try{RelinkSource(selected);}
   catch(Exception ex){ShowError("Не удалось обновить историю. "+ex.Message);return false;}
   return true;
  }
 }
}
}
