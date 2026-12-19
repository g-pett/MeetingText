using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Windows.Forms;
using System.Drawing;
namespace MeetingText {
public sealed class Dialogue {
 class Turn { public double Start,End; public int Id; public string Words; }
 readonly List<Turn> turns=new List<Turn>();
 public string[] Names;
 static string Stamp(double seconds) {
  var t=TimeSpan.FromSeconds(seconds);
  return ((int)t.TotalHours).ToString("00")+t.ToString(@"\:mm\:ss");
 }
 public static Dialogue FromText(string text){
  var d=new Dialogue();var names=new List<string>();
  foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
   var m=Regex.Match(line,@"^\[(\d\d:\d\d:\d\d)\] (.+?): (.*)$");
   TimeSpan stamp;
   if(!m.Success||!TimeSpan.TryParseExact(m.Groups[1].Value,@"hh\:mm\:ss",null,out stamp))return null;
   string name=m.Groups[2].Value;
   if(!names.Contains(name))names.Add(name);
   d.turns.Add(new Turn{Start=stamp.TotalSeconds,Id=names.IndexOf(name),Words=m.Groups[3].Value});
  }
  d.Names=names.ToArray();return names.Count==0?null:d;
 }
 public static string Timed(string path,string fallback){
  try{
   var b=new StringBuilder();
   foreach(Match m in Regex.Matches(File.ReadAllText(path),@"(?m)^(\d\d:\d\d:\d\d)[,.]\d+ --> [^\n]+\n((?:[^\r\n]+(?:\r?\n|$))+)")){
    b.Append(m.Groups[1].Value).Append("   ").AppendLine(m.Groups[2].Value.Trim()).AppendLine();
   }
   if(b.Length>0)return b.ToString();
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return fallback;
 }
 public string Styled(params Color[] palette) {
  var b=new StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Meeting UI;}{\f1 Consolas;}}{\colortbl;");
  foreach(var c in palette)b.Append(@"\red"+c.R+@"\green"+c.G+@"\blue"+c.B+";");
  b.Append(@"}\viewkind4\uc1 ");
  foreach(var t in turns){
   b.Append(@"\pard\sa90\f1\fs20\cf2 "+Stamp(t.Start)+@"  \f0\fs24\b\cf"+(3+t.Id%2)+" ");
   Escape(b,"●  "+Names[t.Id]);
   b.Append(@"\b0\line\cf1\fs25 ");
   Escape(b,t.Words);
   b.Append(@"\sa260\par ");
  }
  return b.Append("}").ToString();
 }
 static void Escape(StringBuilder b,string s){
  foreach(char c in s){
   if(c>126)b.Append(@"\u"+(short)c+"?");
   else if(c=='\\'||c=='{'||c=='}')b.Append('\\').Append(c);
   else b.Append(c<' '?' ':c);
  }
 }
 internal void Correct(Func<string,string> fix){
  foreach(var t in turns)t.Words=fix(t.Words);
 }
 public string Render() {
  var b=new StringBuilder();
  foreach(var t in turns) b.AppendLine("["+Stamp(t.Start)+"] "+Names[t.Id]+": "+t.Words);
  return b.ToString();
 }
 public string Subtitles() {
  var b=new StringBuilder(); int i=0;
  foreach(var t in turns) {
   b.AppendLine((++i).ToString());
   b.AppendLine(Stamp(t.Start)+","+((int)Math.Round(t.Start*1000)%1000).ToString("000")+" --> "+Stamp(t.End)+","+((int)Math.Round(t.End*1000)%1000).ToString("000"));
   b.AppendLine(t.Words).AppendLine();
  }
  return b.ToString();
 }
 public static Dialogue Align(List<string> lines,string srt,bool single=false) {
  var d=new Dialogue();
  var segments=new List<Turn>();
  var ids=new Dictionary<string,int>();
  if(single){
   ids.Add("0",0);
   segments.Add(new Turn{Start=0,End=double.MaxValue,Id=0});
  }
  foreach(string line in lines) {
   var m=Regex.Match(line,@"^\s*([\d.]+)\s+--\s+([\d.]+)\s+speaker_(\d+)");
   if(!m.Success) continue;
   string key=m.Groups[3].Value;
   if(!ids.ContainsKey(key)) ids.Add(key,ids.Count);
   segments.Add(new Turn{Start=double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),End=double.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture),Id=ids[key]});
  }
  if(segments.Count==0) throw new InvalidOperationException("Не удалось различить голоса. Попробуйте отключить разделение или выбрать автоматический режим.");
  segments.Sort((a,b)=>a.Start.CompareTo(b.Start));
  int k=0;
  foreach(string block in srt.Replace("\r","").Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries)) {
   var parts=block.Trim().Split('\n');
   if(parts.Length<3) continue;
   var times=parts[1].Replace(',','.').Split(new[]{" --> "},StringSplitOptions.None);
   double a=TimeSpan.Parse(times[0],CultureInfo.InvariantCulture).TotalSeconds;
   double b=TimeSpan.Parse(times[1],CultureInfo.InvariantCulture).TotalSeconds;
   string word=string.Join(" ",parts.Skip(2)).Trim();
   if(word.Length==0) continue;
   double mid=(a+b)/2;
   while(k+1<segments.Count) {
    var prev=segments[k];var next=segments[k+1];
    double boundary=(prev.End+next.Start)/2;
    // A word timestamp may start just before a change of voice. Allow a small
    // lead only after a completed sentence and across a short, distinct pause.
    double gap=next.Start-prev.End;
    bool leadsPause=gap>=0.15 && gap<=0.75 && a>=prev.End-0.25 && b>=prev.End &&
                    char.IsUpper(word[0]);
    if(prev.Id!=next.Id && (a>=prev.End || leadsPause) && a<=next.Start && d.turns.Count>0 &&
       d.turns.Last().Id==prev.Id && Regex.IsMatch(d.turns.Last().Words,@"[.!?…]$"))
        boundary=Math.Min(boundary,a);
    if(mid<boundary) break;
    k++;
   }
   int id=segments[k].Id;
   var last=d.turns.LastOrDefault();
   if(last==null || last.Id!=id || a-last.End>2 || a-last.Start>=12)
    d.turns.Add(new Turn{Start=a,End=b,Id=id,Words=word});
   else { last.Words+=(Regex.IsMatch(word,@"^[.,!?;:…]")?"":" ")+word; last.End=b; }
  }
  d.Names=Enumerable.Range(1,ids.Count).Select(i=>"Участник "+i).ToArray();
  return d;
 }
 public bool Rename(IWin32Window owner,string path) {
  using(var f=new Form {Text="Имена участников",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(500,350),Font=((Form)owner).Font,BackColor=((Form)owner).BackColor,ForeColor=((Form)owner).ForeColor}) {
   var panel=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
   var boxes=new List<TextBox>();
   for(int i=0;i<Names.Length;i++){
    panel.Controls.Add(new Label{Text="Участник "+(i+1),Left=16,Top=18+i*40,Width=140});
    var box=new TextBox{Text=Names[i],Left=165,Top=14+i*40,Width=285,MaxLength=80};
    boxes.Add(box);panel.Controls.Add(box);
   }
   var save=((MainForm)owner).SaveNames();
   f.Controls.Add(panel);f.Controls.Add(save);f.AcceptButton=save;
   if(f.ShowDialog(owner)!=DialogResult.OK) return false;
   var old=Names;
   Names=boxes.Select((x,i)=>string.IsNullOrWhiteSpace(x.Text)?"Участник "+(i+1):x.Text.Trim()).ToArray();
   string tmp=path+"."+Guid.NewGuid().ToString("N");
   try { File.WriteAllText(tmp,Render(),new UTF8Encoding(true)); File.Replace(tmp,path,null); }
   catch {Names=old;File.Delete(tmp);throw;}
   return true;
  }
 }
}
}
