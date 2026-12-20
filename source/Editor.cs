using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
namespace MeetingText {
 internal sealed class Cue {
  internal string Timing, Words, Speaker;
  internal int Start, End, Offset, Length;
  internal string Stamp {get{return Timing.Substring(0,8);}}
 }
 internal sealed class CueDocument {
  internal List<Cue> Rows=new List<Cue>();
  internal bool Labeled;
  internal static CueDocument Parse(string srt,string txt,bool labeled){
   var d=new CueDocument{Labeled=labeled};
   foreach(string block in Regex.Split(srt.Trim(),@"(?:\r?\n){2,}")){
    string[] p=block.Replace("\r","").Split('\n');
    if(p.Length<3)throw new InvalidDataException("Некорректный SRT.");
    var m=Regex.Match(p[1],@"^(\d\d:\d\d:\d\d,\d{3}) --> (\d\d:\d\d:\d\d,\d{3})$");
    if(!m.Success)throw new InvalidDataException("Некорректный таймкод.");
    int start=(int)TimeSpan.Parse(m.Groups[1].Value.Replace(',','.'),CultureInfo.InvariantCulture).TotalMilliseconds;
    int end=(int)TimeSpan.Parse(m.Groups[2].Value.Replace(',','.'),CultureInfo.InvariantCulture).TotalMilliseconds;
    if(start<0||end<=start||d.Rows.Count>0&&start<d.Rows.Last().Start)throw new InvalidDataException("Некорректный диапазон.");
    d.Rows.Add(new Cue{Timing=p[1],Start=start,End=end,Words=String.Join(" ",p.Skip(2)).Trim()});
   }
   if(labeled){
    var lines=txt.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    if(lines.Length!=d.Rows.Count)throw new InvalidDataException("TXT и SRT не совпадают.");
    for(int i=0;i<lines.Length;i++){
     var m=Regex.Match(lines[i],@"^\[(\d\d:\d\d:\d\d)\] (.+?): (.*)$");
     if(!m.Success||m.Groups[1].Value!=d.Rows[i].Stamp||m.Groups[3].Value!=d.Rows[i].Words)throw new InvalidDataException("TXT и SRT не совпадают.");
     d.Rows[i].Speaker=m.Groups[2].Value;
    }
   }else if(Regex.Replace(txt.Trim(),@"\s+"," ")!=Regex.Replace(String.Join(" ",d.Rows.Select(c=>c.Words)).Trim(),@"\s+"," ")){
    throw new InvalidDataException("TXT и SRT не совпадают.");
   }
   return d;
  }
  internal string Text(){return String.Join(Environment.NewLine,Rows.Select(c=>Labeled?"["+c.Stamp+"] "+c.Speaker+": "+c.Words:c.Words))+Environment.NewLine;}
  internal string Srt(){var b=new StringBuilder();int i=0;foreach(var c in Rows)b.AppendLine((++i).ToString()).AppendLine(c.Timing).AppendLine(c.Words).AppendLine();return b.ToString();}
  internal static void Save(string txt,string srt,string text,string subs){
   Components.CheckPath(txt);Components.CheckPath(srt);
   string id="."+Guid.NewGuid().ToString("N"), a=txt+id,b=srt+id,backup=txt+id+".bak";
   bool replaced=false,done=false;
   try{
    File.WriteAllText(a,text,new UTF8Encoding(true));File.WriteAllText(b,subs,new UTF8Encoding(true));
    File.Replace(a,txt,backup);replaced=true;File.Replace(b,srt,null);done=true;
   }catch{if(replaced&&!done)File.Replace(backup,txt,null);throw;}
   finally{
    foreach(string p in new[]{a,b})try{File.Delete(p);}catch(IOException){}catch(UnauthorizedAccessException){}
    if(done)try{File.Delete(backup);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
 }
 sealed partial class MainForm {
  CueDocument doc;
  TranscriptionResult editorResult;
  readonly Stack<Tuple<int,string>> undoText=new Stack<Tuple<int,string>>();
  readonly SearchTextBox finder=new SearchTextBox();
  Panel finderShell;
  sealed class SearchTextBox:TextBox {
   internal Color HintColor;
   protected override void WndProc(ref Message m){
    base.WndProc(ref m);
    if(m.Msg!=0x000F&&m.Msg!=0x0317&&m.Msg!=0x0318)return;
    if(TextLength!=0||Focused||!IsHandleCreated||IsDisposed)return;
    if(m.Msg==0x000F){
     using(var g=CreateGraphics())DrawHint(g);
    }else if((m.Msg==0x0317||m.Msg==0x0318)&&m.WParam!=IntPtr.Zero){
     using(var g=Graphics.FromHdc(m.WParam))DrawHint(g);
    }
   }
   void DrawHint(Graphics g){
    TextRenderer.DrawText(g,"Найти в расшифровке…",Font,ClientRectangle,HintColor,BackColor,
     TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
   }
  }
  Tile skipBack,skipForward,followCue,speedCue,editCue,undoCue,prevMatch,nextMatch;
  Label matchCount;
  bool followPlayback=true,editMode;
  double playbackRate=1;
  int hoverRow=-1,activeRow=-1,matchIndex=-1;
  readonly List<int> matches=new List<int>();
  sealed class CueTextBox:RichTextBox {
   internal Action<Graphics> DrawFrames;
   internal Func<Point,bool> IsCue;
   [DllImport("user32.dll")] static extern bool HideCaret(IntPtr handle);
   protected override void WndProc(ref Message m){
    if(m.Msg==0x0020&&ReadOnly&&IsCue!=null){
     Point point=PointToClient(System.Windows.Forms.Cursor.Position);
     if(ClientRectangle.Contains(point)){
      System.Windows.Forms.Cursor.Current=IsCue(point)?Cursors.Hand:Cursors.Default;
      m.Result=(IntPtr)1;return;
     }
    }
    base.WndProc(ref m);
    if(ReadOnly&&Focused&&(m.Msg==0x0007||m.Msg==0x0201||m.Msg==0x0202||m.Msg==0x0200||m.Msg==0x0100||m.Msg==0x0101))HideCaret(Handle);
    if(DrawFrames==null||!IsHandleCreated||IsDisposed)return;
    if(m.Msg==0x000F){
     using(var g=CreateGraphics())DrawFrames(g);
    }else if(m.Msg==0x0318||m.Msg==0x0317){
     if(m.WParam!=IntPtr.Zero)using(var g=Graphics.FromHdc(m.WParam))DrawFrames(g);
    }
   }
  }
  [StructLayout(LayoutKind.Sequential)] struct ScrollPoint{public int X,Y;}
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,ref ScrollPoint point);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,string text);
  void SetupEditor(){
   transcript.DrawFrames=DrawCueFrames;
   transcript.IsCue=p=>RowAt(p)>=0;
   transcript.VScroll+=delegate{transcript.Invalidate();};
   skipBack=Add("","chrome","back5",()=>MovePlayback(-5000));skipForward=Add("","chrome","forward5",()=>MovePlayback(5000));
   followCue=Add("","chrome","follow",delegate{followPlayback=!followPlayback;EditorControls();if(followPlayback){HighlightPlayback(false);if(activeRow>=0)ScrollRow(activeRow);}});
   speedCue=Add("1×","button","",delegate{
    var rates=new[]{.75,1,1.25,1.5,2};
    ShowOptions(speedCue,new[]{"0,75×","1×","1,25×","1,5×","2×"},null,Array.IndexOf(rates,playbackRate),delegate(int i){playbackRate=rates[i];if(player!=null)player.SpeedRatio=playbackRate;EditorControls();},120);
   });
   editCue=Add("","chrome","pencil",delegate{editMode=!editMode;EditorControls();state.Text=editMode?"Нажмите реплику для правки":"Нажмите реплику для прослушивания";});
   undoCue=Add("","chrome","undo",UndoCue);
   prevMatch=Add("","chrome","left",()=>CycleMatch(-1));nextMatch=Add("","chrome","right",()=>CycleMatch(1));
   finderShell=new Panel{BackColor=card};
   finderShell.Paint+=delegate(object sender,PaintEventArgs e){
    var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    int w=(int)(finderShell.Width/scale),h=(int)(finderShell.Height/scale);
    Box(g,1,1,w-3,h-3,9,field,finder.Focused?Mix(line,mint,.55f):line);
    Glyph(g,"search",10,(h-17)/2,17,dim);
   };
   Controls.Add(finderShell);
   finder.BorderStyle=BorderStyle.None;finder.AccessibleName="Поиск по расшифровке";finderShell.Controls.Add(finder);
   finderShell.Click+=delegate{finder.Focus();};
   finder.GotFocus+=delegate{UpdateFinderHint();};finder.LostFocus+=delegate{UpdateFinderHint();};
   matchCount=new SmoothLabel{AutoEllipsis=true};Controls.Add(matchCount);
   finder.TextChanged+=delegate{UpdateFinderHint();FindMatches(true);};
   finder.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){CycleMatch(e.Shift?-1:1);e.SuppressKeyPress=true;}};
   foreach(var p in new[]{Tuple.Create(skipBack,"Назад на 5 секунд"),Tuple.Create(skipForward,"Вперёд на 5 секунд"),Tuple.Create(speedCue,"Скорость воспроизведения"),Tuple.Create(undoCue,"Отменить правку"),Tuple.Create(prevMatch,"Предыдущее совпадение"),Tuple.Create(nextMatch,"Следующее совпадение")}){tips.SetToolTip(p.Item1,p.Item2);p.Item1.AccessibleName=p.Item2;}
   transcript.MouseMove+=delegate(object sender,MouseEventArgs e){int i=RowAt(e.Location);if(i!=hoverRow){hoverRow=i;PaintHighlights();}transcript.Cursor=i<0?Cursors.Default:Cursors.Hand;};
   transcript.MouseLeave+=delegate{hoverRow=-1;PaintHighlights();};
   transcript.MouseClick+=delegate(object sender,MouseEventArgs e){
    if(e.Button!=MouseButtons.Left||transcript.SelectionLength>0)return;
    int i=RowAt(e.Location);
    if(i>=0){if(editMode)EditRow(i);else Seek(doc.Rows[i].Start);return;}
    // Older or externally edited transcripts may not have a matching SRT.
    // Preserve the original timestamp navigation for them.
    if(doc!=null||result==null)return;
    int offset=transcript.GetCharIndexFromPosition(e.Location);
    if(offset>=transcript.TextLength)return;
    int first=offset==0?0:transcript.Text.LastIndexOf('\n',offset-1)+1;
    var match=Regex.Match(transcript.Text.Substring(first),@"^(\d\d:\d\d:\d\d)");
    TimeSpan stamp;
    if(match.Success&&offset<first+match.Length&&TimeSpan.TryParseExact(match.Value,@"hh\:mm\:ss",null,out stamp))Seek((int)stamp.TotalMilliseconds);
   };
   transcript.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Control&&e.KeyCode==Keys.F){finder.Focus();e.SuppressKeyPress=true;}};
  }
  void UpdateFinderHint(){
   finder.Invalidate();finderShell.Invalidate();
  }
  void LayoutEditor(int w){
   int x=right+22,width=w-x-46;
   Place(play,x,top+77,36,36);Place(skipBack,x+40,top+77,30,36);Place(skipForward,x+72,top+77,30,36);
   Place(speedCue,w-124,top+77,42,36);Place(followCue,w-79,top+77,33,36);
   int y=top+121;
   finderShell.SetBounds(P(x),P(y),P(width-202),P(36));finder.Font=Face(P(13),FontStyle.Regular);
   finder.SetBounds(P(36),Math.Max(1,(finderShell.Height-finder.PreferredHeight)/2),Math.Max(1,finderShell.Width-P(44)),finder.PreferredHeight);
   matchCount.SetBounds(P(w-245),P(y),P(64),P(36));matchCount.Font=Face(P(12),FontStyle.Regular);
   Place(prevMatch,w-180,y,31,36);Place(nextMatch,w-147,y,31,36);Place(editCue,w-114,y,31,36);Place(undoCue,w-81,y,35,36);
   transcript.SetBounds(P(x),P(top+165),P(width),P(Math.Max(60,end-top-293)));
  }
  void EditorControls(){
   if(editCue==null)return;
   bool visible=result!=null&&!browsing&&!logging&&cancellation==null;
   foreach(var b in new[]{skipBack,skipForward,speedCue,followCue,prevMatch,nextMatch,editCue,undoCue})b.Visible=visible;
   finderShell.Visible=matchCount.Visible=visible;finderShell.BackColor=card;finder.BackColor=field;finder.ForeColor=ink;finder.HintColor=dim;matchCount.BackColor=card;matchCount.ForeColor=dim;
   UpdateFinderHint();
   finder.Enabled=editCue.Enabled=doc!=null&&editorResult==result;undoCue.Enabled=finder.Enabled&&undoText.Count>0;
   prevMatch.Enabled=nextMatch.Enabled=matches.Count>0;skipBack.Enabled=skipForward.Enabled=play.Enabled;
   speedCue.Text=playbackRate.ToString("0.##",CultureInfo.CurrentCulture)+"×";
   followCue.active=followPlayback;editCue.active=editMode;
   tips.SetToolTip(followCue,followPlayback?"Автопрокрутка включена · отключить":"Автопрокрутка выключена · включить");
   tips.SetToolTip(editCue,editMode?"Режим правки · нажмите реплику":"Редактировать текст");
   followCue.AccessibleName=followPlayback?"Автопрокрутка включена":"Автопрокрутка выключена";
   editCue.AccessibleName=editMode?"Редактирование включено":"Редактировать реплику";followCue.Invalidate();editCue.Invalidate();speedCue.Invalidate();
  }
  bool RenderEditor(){
   bool changed=editorResult!=result;
   if(changed){editorResult=result;doc=null;undoText.Clear();editMode=false;hoverRow=activeRow=-1;finder.Clear();}
   try{
    if(!File.Exists(result.SrtPath)||String.IsNullOrWhiteSpace(result.Text)){doc=null;EditorControls();return false;}
    doc=CueDocument.Parse(File.ReadAllText(result.SrtPath),result.Text,result.Speakers!=null);
   }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException||ex is FormatException||ex is OverflowException))throw;doc=null;matches.Clear();MatchLabel();EditorControls();tips.SetToolTip(editCue,"Для правки необходимы совпадающие TXT и SRT");return false;}
   var view=SaveScroll();transcript.Clear();activeRow=-1;
   // Build a single RTF document so long meetings do not redraw after each cue.
   var colors=new[]{ink,dim,mint,violet};
   var rtf=new StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Meeting UI;}}{\colortbl;");
   foreach(var color in colors)rtf.Append(@"\red"+color.R+@"\green"+color.G+@"\blue"+color.B+";");
   rtf.Append(@"}\viewkind4\uc1\f0\fs21 ");
   int offset=0;
   foreach(var c in doc.Rows){
    c.Offset=offset;string title=c.Stamp+"  ";
    rtf.Append(@"\pard\li180\ri180\sb85\sa100\cf2 ");AppendRtf(rtf,title);
    if(c.Speaker!=null){string speaker="●  "+c.Speaker;rtf.Append(c.Speaker==doc.Rows[0].Speaker?@"\cf3 ":@"\cf4 ");AppendRtf(rtf,speaker);title+=speaker;}
    rtf.Append(@"\line\cf1\fs24 ");AppendRtf(rtf,c.Words);
    rtf.Append(@"\fs21\par ");
    c.Length=title.Length+1+c.Words.Length+1;offset+=c.Length;
   }
   transcript.Rtf=rtf.Append("}").ToString();
   transcript.Select(0,0);if(!changed)RestoreScroll(view);FindMatches(false);HighlightPlayback(false);EditorControls();return true;
  }
  static void AppendRtf(StringBuilder b,string text){
   foreach(char c in text){
    if(c>126)b.Append(@"\u"+(short)c+"?");
    else if(c=='\\'||c=='{'||c=='}')b.Append('\\').Append(c);
    else b.Append(c<' '?' ':c);
   }
  }
  ScrollPoint SaveScroll(){var p=new ScrollPoint();if(transcript.IsHandleCreated)SendMessage(transcript.Handle,0x04DD,IntPtr.Zero,ref p);return p;}
  void RestoreScroll(ScrollPoint p){if(transcript.IsHandleCreated)SendMessage(transcript.Handle,0x04DE,IntPtr.Zero,ref p);}
  int RowAt(Point p){
   if(doc==null||editorResult!=result||transcript.TextLength==0)return -1;
   int offset=transcript.GetCharIndexFromPosition(p);
   for(int i=0;i<doc.Rows.Count;i++){
    var c=doc.Rows[i];if(offset<c.Offset||offset>=c.Offset+c.Length)continue;
    var first=transcript.GetPositionFromCharIndex(c.Offset);var last=transcript.GetPositionFromCharIndex(c.Offset+c.Length-2);
    return p.Y>=first.Y-P(5)&&p.Y<=last.Y+P(21)?i:-1;
   }return -1;
  }
  void HighlightPlayback(bool scroll){
   if(doc==null||editorResult!=result)return;
   int lo=0,hi=doc.Rows.Count-1;
   while(lo<=hi){int middle=lo+(hi-lo)/2;if(doc.Rows[middle].Start<=position)lo=middle+1;else hi=middle-1;}
   int i=hi>=0&&position<doc.Rows[hi].End?hi:-1;
   bool changed=i!=activeRow;activeRow=i;
   if(changed)PaintHighlights();
   if(scroll&&followPlayback&&i>=0&&(changed||!playing)&&transcript.Visible)ScrollRow(i);
  }
  void ScrollRow(int i){
   var c=doc.Rows[i];var point=transcript.GetPositionFromCharIndex(c.Offset);
   if(point.Y>=0&&point.Y+transcript.Font.Height<transcript.ClientSize.Height-24)return;
   int start=transcript.SelectionStart,len=transcript.SelectionLength;
   transcript.Select(c.Offset,0);transcript.ScrollToCaret();var view=SaveScroll();transcript.Select(start,len);RestoreScroll(view);
  }
  void PaintHighlights(){if(transcript.IsHandleCreated)transcript.Invalidate();}
  void DrawCueFrames(Graphics g){
   if(doc==null||editorResult!=result||transcript.TextLength==0)return;
   var wanted=new HashSet<int>(matches);
   if(activeRow>=0)wanted.Add(activeRow);
   if(hoverRow>=0)wanted.Add(hoverRow);
   var viewport=transcript.ClientRectangle;
   if(viewport.Width<P(30)||viewport.Height<P(12))return;
   var saved=g.Save();
   g.SetClip(viewport);
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   foreach(int i in wanted){
    if(i<0||i>=doc.Rows.Count)continue;
    var c=doc.Rows[i];
    int last=Math.Min(transcript.TextLength-1,c.Offset+c.Length-2);
    if(last<c.Offset)continue;
    int titleY=transcript.GetPositionFromCharIndex(c.Offset).Y;
    int y=titleY-P(1);
    if(titleY>=0)y=Math.Max(P(1),y);
    int lastY=transcript.GetPositionFromCharIndex(last).Y;
    int bottom=lastY+P(26);
    if(i+1<doc.Rows.Count){
     int nextY=transcript.GetPositionFromCharIndex(doc.Rows[i+1].Offset).Y;
     if(nextY>lastY)bottom=Math.Min(bottom,nextY-P(3));
    }
    if(bottom<0||y>=viewport.Height||bottom-y<P(10))continue;
    Color color=i==activeRow?SelectionEdge:i==hoverRow?Mix(line,dim,.42f):matchIndex>=0&&matches[matchIndex]==i?Mix(line,violet,.6f):Mix(line,violet,.35f);
    Color tint=i==activeRow?Color.FromArgb(light?17:19,mint):i==hoverRow?Color.FromArgb(light?9:13,dim):Color.FromArgb(light?12:16,violet);
    using(var pen=new Pen(color,Math.Max(1f,scale*1.1f)))
    using(var shape=Round(P(3),y,viewport.Width-P(7),bottom-y,Math.Min(P(7),(bottom-y)/2f)))
    using(var brush=new SolidBrush(tint)){
     g.FillPath(brush,shape);
     g.DrawPath(pen,shape);
    }
   }
   g.Restore(saved);
  }
  void FindMatches(bool jump){
   matches.Clear();matchIndex=-1;string query=finder.Text.Trim();
   if(doc!=null&&editorResult==result&&query.Length>0)for(int i=0;i<doc.Rows.Count;i++){var c=doc.Rows[i];if((c.Words+" "+c.Speaker).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)matches.Add(i);}
   if(matches.Count>0)matchIndex=0;
   MatchLabel();PaintHighlights();if(jump&&matchIndex>=0)ScrollRow(matches[matchIndex]);EditorControls();
  }
  void MatchLabel(){if(matchCount!=null)matchCount.Text=finder.Text.Trim()==""?"":matches.Count==0?"0":(matchIndex+1)+" / "+matches.Count;}
  void CycleMatch(int delta){if(matches.Count==0)return;matchIndex=(matchIndex+delta+matches.Count)%matches.Count;MatchLabel();PaintHighlights();ScrollRow(matches[matchIndex]);}
  void EditRow(int i){
   Pause();var c=doc.Rows[i];
   using(var window=Sheet("Правка реплики",620,498)){
    Caption(window,"Редактировать реплику",24,12,510,37,ink,19,true);Caption(window,c.Stamp+"  ·  "+(c.Speaker??"Речь"),24,55,565,28,dim);
    var box=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Text=c.Words,BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle,Bounds=new Rectangle(P(24),P(94),P(572),P(147))};window.Controls.Add(box);
    var learn=new CheckBox{Text="Добавить исправления в словарь",ForeColor=ink,BackColor=card,AutoSize=false,Bounds=new Rectangle(P(24),P(249),P(572),P(30))};window.Controls.Add(learn);
    var term=new TextBox{Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle,Enabled=false,Bounds=new Rectangle(P(24),P(283),P(572),P(105))};window.Controls.Add(term);
    StyleScroll(box);StyleScroll(term);
    Caption(window,"Проверьте пары «как слышится = как писать», по одной на строку.",24,392,572,26,dim,12);
    string suggested="";
    Action suggest=delegate{
     if(!learn.Checked)return;
     if(term.Text.Length==0||term.Text==suggested){suggested=SuggestedReplacement(c.Words,box.Text);term.Text=suggested;}
    };
    learn.CheckedChanged+=delegate{term.Enabled=learn.Checked;suggest();};
    box.TextChanged+=delegate{suggest();};
    var cancel=DialogButton(window,"Отмена","",328,435,118);cancel.DialogResult=DialogResult.Cancel;window.CancelButton=cancel;
    var save=DialogButton(window,"Сохранить","check",453,435,143,"main");
    string replacement=null;
    save.Click+=delegate{
     if(learn.Checked){
      try{
       var lines=term.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Where(t=>!String.IsNullOrWhiteSpace(t)).ToArray();
       if(lines.Length==0||lines.Any(t=>t.Count(ch=>ch=='=')!=1))throw new InvalidDataException("Укажите по одной замене на строку: «как слышится = как писать». Или снимите галочку, чтобы сохранить только текст.");
       replacement=Glossary.Import(Glossary.Read(root),term.Text,true);
      }catch(Exception ex){ShowError(ex.Message);return;}
     }
     window.DialogResult=DialogResult.OK;
    };
    if(window.ShowDialog(this)!=DialogResult.OK)return;
    string value=Regex.Replace(box.Text.Trim(),@"\s+"," ");if(value.Length==0){ShowError("Текст реплики не может быть пустым.");return;}
    if(value==c.Words&&replacement==null)return;
    string old=c.Words;
    if(value!=old){if(!CommitRow(i,value))return;undoText.Push(Tuple.Create(i,old));}
    if(replacement!=null){
     try{string path=Path.Combine(root,"glossary.txt");if(File.Exists(path))Components.CheckPath(path);Glossary.Save(path,replacement);glossary.Text="Словарь •";state.Text="Правка сохранена · словарь обновлён";}
     catch(Exception ex){ShowError("Не удалось обновить словарь. "+ex.Message);}
    }
    EditorControls();
   }
  }
  internal static string SuggestedReplacement(string oldText,string newText){
   // Keep punctuation as alignment anchors, so a list of corrected names
   // produces separate entries even when several neighboring names change.
   const string tokens=@"[\p{L}\p{N}_]+(?:[-–][\p{L}\p{N}_]+)*|[^\s]";
   var a=Regex.Matches(oldText,tokens).Cast<Match>().ToArray();
   var b=Regex.Matches(newText,tokens).Cast<Match>().ToArray();
   if(a.Length>512||b.Length>512)return "";
   var distance=new int[a.Length+1,b.Length+1];
   for(int i=a.Length;i>=0;i--)
    for(int j=b.Length;j>=0;j--){
     if(i==a.Length)distance[i,j]=b.Length-j;
     else if(j==b.Length)distance[i,j]=a.Length-i;
     else if(a[i].Value==b[j].Value)distance[i,j]=distance[i+1,j+1];
     else distance[i,j]=1+Math.Min(distance[i+1,j+1],Math.Min(distance[i+1,j],distance[i,j+1]));
    }
   var replacements=new List<string>();
   int x=0,y=0;
   while(x<a.Length||y<b.Length){
    if(x<a.Length&&y<b.Length&&a[x].Value==b[y].Value){x++;y++;continue;}
    int startX=x,startY=y;
    while(x<a.Length||y<b.Length){
     if(x<a.Length&&y<b.Length&&a[x].Value==b[y].Value)break;
     if(x<a.Length&&y<b.Length&&distance[x,y]==1+distance[x+1,y+1]){x++;y++;}
     else if(x<a.Length&&distance[x,y]==1+distance[x+1,y])x++;
     else y++;
    }
    if(x==startX||y==startY)continue;
    if(x-startX==y-startY){
     for(int k=0;k<x-startX;k++)AddReplacement(replacements,a[startX+k].Value,b[startY+k].Value);
    }else{
     string from=oldText.Substring(a[startX].Index,a[x-1].Index+a[x-1].Length-a[startX].Index);
     string to=newText.Substring(b[startY].Index,b[y-1].Index+b[y-1].Length-b[startY].Index);
     AddReplacement(replacements,from,to);
    }
   }
   return String.Join(Environment.NewLine,replacements.Distinct(StringComparer.OrdinalIgnoreCase));
  }
  static void AddReplacement(List<string> result,string from,string to){
   from=from.Trim();to=to.Trim();
   if(from==to||from.Length+to.Length+1>80||from.Contains("=")||to.Contains("="))return;
   if(!Regex.IsMatch(from,@"[\p{L}\p{N}]")||!Regex.IsMatch(to,@"[\p{L}\p{N}]"))return;
   result.Add(from+" = "+to);
  }
  bool CommitRow(int i,string value){
   var c=doc.Rows[i];string old=c.Words;c.Words=value;
   try{string text=doc.Text();CueDocument.Save(result.TextPath,result.SrtPath,text,doc.Srt());result.Text=text;if(doc.Labeled)result.Speakers=Dialogue.FromText(text);RenderText();state.Text="Правка сохранена в TXT и SRT";return true;}
   catch(Exception ex){c.Words=old;ShowError(ex.Message);return false;}
  }
  void UndoCue(){if(undoText.Count==0)return;var entry=undoText.Peek();if(CommitRow(entry.Item1,entry.Item2))undoText.Pop();EditorControls();}
 }
}
