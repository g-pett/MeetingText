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
 public string Styled(params Color[] palette) {
  var b=new StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}{\colortbl;");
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
 public static Dialogue Align(List<string> lines,string srt) {
  var d=new Dialogue();
  var segments=new List<Turn>();
  var ids=new Dictionary<string,int>();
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
    if(prev.Id!=next.Id && a>=prev.End && a<=next.Start && d.turns.Count>0 &&
       Regex.IsMatch(d.turns.Last().Words,@"[.!?…]$")) boundary=Math.Min(boundary,a);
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
  using(var f=new Form {Text="Имена участников",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(500,350),Font=new Font("Segoe UI",10)}) {
   var panel=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
   var boxes=new List<TextBox>();
   for(int i=0;i<Names.Length;i++){
    panel.Controls.Add(new Label{Text="Участник "+(i+1),Left=16,Top=18+i*40,Width=140});
    var box=new TextBox{Text=Names[i],Left=165,Top=14+i*40,Width=285,MaxLength=80};
    boxes.Add(box);panel.Controls.Add(box);
   }
   var save=new Button{Text="Сохранить имена в TXT",Dock=DockStyle.Bottom,Height=44,DialogResult=DialogResult.OK};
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
