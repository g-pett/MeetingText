using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;
[assembly: AssemblyTitle("MeetingText — Встреча в текст")]
[assembly: AssemblyVersion("1.1.2.0")]
namespace MeetingText {
static class Program {
 [STAThread] static int Main(string[] args) {
  string root=AppDomain.CurrentDomain.BaseDirectory;
  if(args.Length>0 && args[0]=="--transcribe") {
   try {
    if(args.Length<3) throw new ArgumentException("Usage: --transcribe input output [--model base|small|medium] [--language ru|en|auto] [--save-audio]");
    var o=new TranscriptionOptions {InputPath=Path.GetFullPath(args[1]),OutputDirectory=Path.GetFullPath(args[2])};
    for(int i=3;i<args.Length;i++) {
     if(args[i]=="--model" && i+1<args.Length) o.ModelId=args[++i];
     else if(args[i]=="--language" && i+1<args.Length) o.Language=args[++i];
     else if(args[i]=="--speakers" && i+1<args.Length) {o.Separate=true; string n=args[++i];o.Count=n=="auto"?0:int.Parse(n);}
     else if(args[i]=="--save-audio") o.SaveAudio=true;
     else throw new ArgumentException("Unknown argument: "+args[i]);
    }
    var r=new Transcriber(root).RunAsync(o,new ConsoleProgress(),CancellationToken.None).GetAwaiter().GetResult();
    Console.WriteLine(r.TextPath); return 0;
   } catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
  }
  Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
  Application.Run(new MainForm(root)); return 0;
 }
 class ConsoleProgress:IProgress<ProgressUpdate> { public void Report(ProgressUpdate p) {Console.WriteLine(p.Stage+" "+p.Percent+"% "+p.Message);} }
}
sealed class MainForm:Form {
 readonly string root;
 readonly TextBox input=new TextBox(), destination=new TextBox(), transcript=new TextBox(), details=new TextBox();
 readonly ComboBox language=new ComboBox(),model=new ComboBox();
 readonly CheckBox separate=new CheckBox();
 readonly ComboBox count=new ComboBox();
 readonly Button names=new Button();
 readonly CheckBox saveAudio=new CheckBox();
 readonly Button browse=new Button(),browseOutput=new Button(),start=new Button(),cancel=new Button(),copy=new Button(),saveAs=new Button(),folder=new Button();
 readonly Label state=new Label(),elapsed=new Label(),modelInfo=new Label();
 readonly ProgressBar progress=new ProgressBar();
 readonly Stopwatch watch=new Stopwatch();
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 readonly ToolTip tips=new ToolTip();
 readonly Color navy=Color.FromArgb(22,37,60),teal=Color.FromArgb(0,113,103),muted=Color.FromArgb(88,101,119);
 CancellationTokenSource cancellation; TranscriptionResult result; bool closeAfterCancel;
 public MainForm(string appRoot) {
  root=appRoot; Text="MeetingText — Встреча в текст"; StartPosition=FormStartPosition.CenterScreen;
  ClientSize=new Size(1000,800); MinimumSize=new Size(860,760); Font=new Font("Segoe UI",10F);
  BackColor=Color.FromArgb(245,247,250); AutoScaleMode=AutoScaleMode.Dpi;
  try {Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);} catch{}
  AllowDrop=true; DragEnter+=OnDragEnter; DragDrop+=OnDrop;
  var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Margin=Padding.Empty};
  layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  foreach(int h in new[]{106,101,141,62,64}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
  layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,37)); Controls.Add(layout);
  var header=new Panel {Dock=DockStyle.Fill,BackColor=navy,Margin=Padding.Empty,Padding=new Padding(26,15,26,12)};
  header.Controls.Add(new Label {Text="Видео или аудио → расшифровка → текст для ИИ",Dock=DockStyle.Bottom,Height=29,ForeColor=Color.FromArgb(192,208,224)});
  header.Controls.Add(new Label {Text="Встреча в текст",Dock=DockStyle.Top,Height=43,Font=new Font("Segoe UI",23F,FontStyle.Bold),ForeColor=Color.White}); layout.Controls.Add(header,0,0);
  var fileArea=Grid(2,3,new Padding(24,10,24,3)); fileArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); fileArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));
  foreach(int h in new[]{25,34,24}) fileArea.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
  fileArea.Controls.Add(LabelOf("1. Запись встречи",true),0,0);
  input.ReadOnly=true; input.Dock=DockStyle.Fill; input.BackColor=Color.White; input.Margin=new Padding(0,3,10,0); input.AccessibleName="Файл записи";
  input.AllowDrop=true; input.DragEnter+=OnDragEnter; input.DragDrop+=OnDrop; fileArea.Controls.Add(input,0,1);
  Style(browse,"Выбрать файл…",false); browse.Dock=DockStyle.Fill; browse.Margin=Padding.Empty;
  browse.Click+=delegate {using(var d=new OpenFileDialog {Title="Выбрать запись встречи",Filter="Видео и аудио|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.wmv;*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg;*.opus;*.wma;*.mpeg;*.mpg;*.ts|Все файлы|*.*"}) {if(d.ShowDialog(this)==DialogResult.OK) SetInput(d.FileName);}};
  fileArea.Controls.Add(browse,1,1); var hint=LabelOf("Перетащите файл в окно. MP4, MKV, MOV, MP3, WAV и другие форматы.",false); hint.ForeColor=muted; hint.Font=new Font("Segoe UI",9F); fileArea.Controls.Add(hint,0,2); fileArea.SetColumnSpan(hint,2); layout.Controls.Add(fileArea,0,1);
  var settings=Grid(3,4,new Padding(24,2,24,0)); settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,180)); settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,165));
  foreach(int h in new[]{25,34,31,36}) settings.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
  settings.Controls.Add(LabelOf("Язык записи",true),0,0); settings.Controls.Add(LabelOf("Модель распознавания",true),1,0);
  language.DropDownStyle=ComboBoxStyle.DropDownList; language.Items.AddRange(new object[]{"Русский","Автоопределение","English"}); language.SelectedIndex=0; language.Dock=DockStyle.Fill; language.Margin=new Padding(0,0,12,0); language.AccessibleName="Язык записи";
  model.DropDownStyle=ComboBoxStyle.DropDownList; model.Items.AddRange(new object[]{"Base — быстрый старт · 141 МБ","Small — выше качество · 465 МБ","Medium — точнее, медленнее · 1,43 ГБ"}); model.SelectedIndex=0; model.Dock=DockStyle.Fill; model.Margin=Padding.Empty; model.AccessibleName="Модель распознавания";
  model.SelectedIndexChanged+=delegate {UpdateModelInfo();}; settings.Controls.Add(language,0,1); settings.Controls.Add(model,1,1); settings.SetColumnSpan(model,2);
  modelInfo.Dock=DockStyle.Fill; modelInfo.ForeColor=muted; modelInfo.Font=new Font("Segoe UI",9F); modelInfo.TextAlign=ContentAlignment.MiddleLeft;
  settings.Controls.Add(modelInfo,0,2); settings.SetColumnSpan(modelInfo,3);
  destination.Text=Path.Combine(root,"Результаты"); destination.Dock=DockStyle.Fill; destination.Margin=new Padding(0,3,10,0); destination.AccessibleName="Папка результатов";
  settings.Controls.Add(destination,0,3); settings.SetColumnSpan(destination,2); Style(browseOutput,"Папка сохранения…",false); browseOutput.Dock=DockStyle.Fill; browseOutput.Margin=Padding.Empty;
  browseOutput.Click+=delegate {using(var d=new FolderBrowserDialog {Description="Папка для расшифровок",SelectedPath=Directory.Exists(destination.Text)?destination.Text:root,ShowNewFolderButton=true}) {if(d.ShowDialog(this)==DialogResult.OK) destination.Text=d.SelectedPath;}};
  settings.Controls.Add(browseOutput,2,3); layout.Controls.Add(settings,0,2);
  var actions=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(24,9,24,5),Margin=Padding.Empty};
  Style(start,"Расшифровать",true); start.Size=new Size(190,40); start.Enabled=false; start.Margin=new Padding(0,0,10,0); start.Click+=async delegate {await TranscribeAsync();};
  Style(cancel,"Отмена",false); cancel.Size=new Size(105,40); cancel.Enabled=false; cancel.Margin=new Padding(0,0,22,0); cancel.Click+=delegate {CancelWork();};
  saveAudio.Text="Сохранить WAV"; saveAudio.AutoSize=true; saveAudio.Margin=new Padding(0,10,0,0);
  actions.Controls.Add(start); actions.Controls.Add(cancel); actions.Controls.Add(saveAudio);
  separate.Text="Разделять по говорящим"; separate.AutoSize=true; separate.Margin=new Padding(8,10,5,0);
  count.DropDownStyle=ComboBoxStyle.DropDownList; count.Width=95; count.Margin=new Padding(0,6,0,0);
  count.Items.Add("Авто"); for(int i=1;i<=50;i++) count.Items.Add(i.ToString()); count.SelectedIndex=0;
  count.Enabled=false; count.AccessibleName="Число участников"; tips.SetToolTip(count,"Число участников");
  separate.CheckedChanged+=delegate{count.Enabled=separate.Checked; UpdateModelInfo();};
  actions.Controls.Add(separate);actions.Controls.Add(count); layout.Controls.Add(actions,0,3);
  var statusArea=Grid(2,2,new Padding(24,0,24,10)); statusArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); statusArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
  statusArea.RowStyles.Add(new RowStyle(SizeType.Absolute,28)); statusArea.RowStyles.Add(new RowStyle(SizeType.Absolute,16));
  state.Text="Выберите запись или перетащите её в окно"; state.Dock=DockStyle.Fill; state.TextAlign=ContentAlignment.MiddleLeft; state.ForeColor=navy;
  elapsed.Dock=DockStyle.Fill; elapsed.TextAlign=ContentAlignment.MiddleRight; elapsed.ForeColor=muted;
  progress.Dock=DockStyle.Fill; progress.Margin=Padding.Empty; statusArea.Controls.Add(state,0,0); statusArea.Controls.Add(elapsed,1,0); statusArea.Controls.Add(progress,0,1); statusArea.SetColumnSpan(progress,2); layout.Controls.Add(statusArea,0,4);
  var resultsArea=Grid(1,2,new Padding(24,0,24,0)); resultsArea.RowStyles.Add(new RowStyle(SizeType.Absolute,44)); resultsArea.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  var resultActions=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
  Style(names,"Имена участников",false);
  names.Click+=delegate {try {if(result!=null && result.Speakers!=null && result.Speakers.Rename(this,result.TextPath)) {transcript.Text=result.Text=result.Speakers.Render();state.Text="Имена сохранены в transcript.txt";}}catch(Exception ex){ShowError(ex.Message);}};
  Style(copy,"Копировать текст",false); Style(saveAs,"Сохранить TXT как…",false); Style(folder,"Открыть результат",false);
  foreach(var b in new[]{copy,saveAs,folder,names}) {b.Size=new Size(180,34); b.Enabled=false; b.Margin=new Padding(0,0,10,0); resultActions.Controls.Add(b);}
  copy.Click+=delegate {try {if(!String.IsNullOrWhiteSpace(transcript.Text)) {Clipboard.SetText(transcript.Text); state.Text="Текст скопирован — можно вставить в ИИ";}} catch(Exception ex) {ShowError(ex.Message);}};
  saveAs.Click+=delegate {SaveTranscript();}; folder.Click+=delegate {if(result!=null) OpenFolder(Path.GetDirectoryName(result.TextPath));}; resultsArea.Controls.Add(resultActions,0,0);
  var tabs=new TabControl {Dock=DockStyle.Fill,Margin=Padding.Empty}; var textTab=new TabPage("Текст расшифровки"); var logTab=new TabPage("Ход обработки");
  ConfigureText(transcript); transcript.Font=new Font("Segoe UI",11F); ConfigureText(details); details.Font=new Font("Consolas",9F);
  textTab.Padding=new Padding(8); logTab.Padding=new Padding(8); textTab.Controls.Add(transcript); logTab.Controls.Add(details); tabs.TabPages.Add(textTab); tabs.TabPages.Add(logTab); resultsArea.Controls.Add(tabs,0,1); layout.Controls.Add(resultsArea,0,5);
  var footer=LabelOf("Локально на компьютере  ·  Без аккаунта  ·  TXT + SRT с таймкодами  ·  MeetingText 1.1.2",false); footer.ForeColor=muted; footer.Font=new Font("Segoe UI",9F); footer.Padding=new Padding(26,0,0,0); layout.Controls.Add(footer,0,6);
  tips.SetToolTip(model,"Недостающие модели скачиваются один раз. Скорость зависит от процессора."); tips.SetToolTip(saveAudio,"Моно WAV 16 кГц рядом с текстом. Около 115 МБ на час записи."); tips.SetToolTip(destination,"Каждая запись сохраняется в отдельную подпапку.");
  timer.Interval=1000; timer.Tick+=delegate {elapsed.Text=watch.Elapsed.ToString(@"hh\:mm\:ss");}; FormClosing+=OnFormClosing; UpdateModelInfo();
 }
 static TableLayoutPanel Grid(int cols,int rows,Padding padding) {return new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=cols,RowCount=rows,Padding=padding,Margin=Padding.Empty};}
 Label LabelOf(string text,bool bold) {return new Label {Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoSize=false,Font=new Font("Segoe UI",10F,bold?FontStyle.Bold:FontStyle.Regular)};}
 void Style(Button b,string text,bool primary) {b.Text=text; b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderColor=primary?teal:Color.FromArgb(205,214,224); b.BackColor=primary?teal:Color.White; b.ForeColor=primary?Color.White:navy; b.Font=new Font("Segoe UI",10F,primary?FontStyle.Bold:FontStyle.Regular); b.Cursor=Cursors.Hand; b.UseVisualStyleBackColor=false;}
 static void ConfigureText(TextBox t) {t.Dock=DockStyle.Fill; t.Multiline=true; t.ReadOnly=true; t.ScrollBars=ScrollBars.Vertical; t.BackColor=Color.White; t.BorderStyle=BorderStyle.None; t.WordWrap=true;}
 string ModelId() {return new[]{"base","small","medium"}[Math.Max(0,model.SelectedIndex)];}
 string LanguageId() {return new[]{"ru","auto","en"}[Math.Max(0,language.SelectedIndex)];}
 void UpdateModelInfo() {modelInfo.Text=Components.Missing(root,separate.Checked)?"При обработке недостающие компоненты скачаются с GitHub. Запись останется на ПК.":File.Exists(Path.Combine(root,"models","ggml-"+ModelId()+".bin"))?"Модель готова. Обработка на этом компьютере, интернет не нужен.":"При первом запуске модель скачается из Hugging Face. Запись никуда не отправляется.";}
 void OnDragEnter(object sender,DragEventArgs e) {if(cancellation==null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect=DragDropEffects.Copy;}
 void OnDrop(object sender,DragEventArgs e) {if(cancellation!=null) return; var files=e.Data.GetData(DataFormats.FileDrop) as string[]; if(files==null||files.Length==0) return; if(files.Length>1) {ShowError("Перетащите один файл. Записи обрабатываются по очереди."); return;} SetInput(files[0]);}
 void SetInput(string p) {if(!File.Exists(p)) {ShowError("Выберите существующий видео- или аудиофайл."); return;} result=null; transcript.Clear(); names.Enabled=copy.Enabled=saveAs.Enabled=folder.Enabled=false; input.Text=p; start.Enabled=true; state.Text="Готово к обработке: "+Path.GetFileName(p); tips.SetToolTip(input,p);}
 void SetBusy(bool busy) {browse.Enabled=browseOutput.Enabled=language.Enabled=model.Enabled=destination.Enabled=saveAudio.Enabled=!busy; start.Enabled=!busy&&File.Exists(input.Text); cancel.Enabled=busy; separate.Enabled=!busy;count.Enabled=!busy&&separate.Checked;names.Enabled=!busy&&result!=null&&result.Speakers!=null;}
 async Task TranscribeAsync() {
  if(cancellation!=null) return;
  if(!File.Exists(input.Text)) {ShowError("Сначала выберите запись."); return;}
  if(String.IsNullOrWhiteSpace(destination.Text)) {ShowError("Укажите папку для результатов."); return;}
  if(Components.Missing(root,separate.Checked) && MessageBox.Show(this,"Загрузить недостающие компоненты с GitHub в папку приложения? FFmpeg занимает около 115 МБ, разделение голосов — ещё 70 МБ. Условия приведены в THIRD-PARTY-NOTICES.txt.","MeetingText",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
  var o=new TranscriptionOptions {InputPath=input.Text,OutputDirectory=destination.Text,ModelId=ModelId(),Language=LanguageId(),SaveAudio=saveAudio.Checked,Separate=separate.Checked,Count=count.SelectedIndex};
  cancellation=new CancellationTokenSource(); SetBusy(true); details.Clear(); watch.Restart(); timer.Start(); elapsed.Text="00:00:00"; progress.Value=0;
  try {
   var reporter=new Progress<ProgressUpdate>(delegate(ProgressUpdate p) {
    if(IsDisposed) return; state.Text=p.Message??p.Stage;
    if(p.Percent<0) progress.Style=ProgressBarStyle.Marquee; else {progress.Style=ProgressBarStyle.Continuous; progress.Value=Math.Max(0,Math.Min(100,p.Percent));}
    if(!String.IsNullOrWhiteSpace(p.Message)) {if(details.TextLength>60000) details.Text=details.Text.Substring(details.TextLength-40000); details.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+p.Message+Environment.NewLine);}
   });
   result=await new Transcriber(root).RunAsync(o,reporter,cancellation.Token);
   transcript.Text=result.Text; copy.Enabled=saveAs.Enabled=!String.IsNullOrWhiteSpace(result.Text); folder.Enabled=true; progress.Style=ProgressBarStyle.Continuous; progress.Value=100;
   state.Text=String.IsNullOrWhiteSpace(result.Text)?"Обработка завершена. Речь не обнаружена.":"Готово. TXT и SRT сохранены; текст можно передать ИИ.";
   details.AppendText(Environment.NewLine+"TXT: "+result.TextPath+Environment.NewLine+"SRT: "+result.SrtPath+Environment.NewLine);
  } catch(OperationCanceledException) {state.Text="Обработка отменена"; progress.Style=ProgressBarStyle.Continuous; progress.Value=0; details.AppendText("Отменено пользователем."+Environment.NewLine);}
  catch(Exception ex) {state.Text="Не удалось завершить обработку"; progress.Style=ProgressBarStyle.Continuous; progress.Value=0; details.AppendText(ex.Message+Environment.NewLine); if(!closeAfterCancel) ShowError(ex.Message);}
  finally {timer.Stop(); watch.Stop(); elapsed.Text=watch.Elapsed.ToString(@"hh\:mm\:ss"); cancellation.Dispose(); cancellation=null; SetBusy(false); UpdateModelInfo(); if(closeAfterCancel) Close();}
 }
 void CancelWork() {if(cancellation!=null) {cancel.Enabled=false; state.Text="Остановка обработки…"; cancellation.Cancel();}}
 void OnFormClosing(object sender,FormClosingEventArgs e) {if(cancellation!=null) {e.Cancel=true; closeAfterCancel=true; CancelWork();} else {timer.Dispose(); tips.Dispose();}}
 void SaveTranscript() {if(result==null) return; using(var d=new SaveFileDialog {Title="Сохранить текст для ИИ",Filter="Текст UTF-8 (*.txt)|*.txt",FileName="Расшифровка.txt",DefaultExt="txt",AddExtension=true}) {if(d.ShowDialog(this)!=DialogResult.OK) return; try {File.WriteAllText(d.FileName,transcript.Text,new UTF8Encoding(true)); state.Text="Текст сохранён: "+d.FileName;} catch(Exception ex) {ShowError(ex.Message);}}}
 void OpenFolder(string p) {try {Process.Start(new ProcessStartInfo {FileName=p,UseShellExecute=true});} catch(Exception ex) {ShowError(ex.Message);}}
 void ShowError(string m) {MessageBox.Show(this,m,"MeetingText",MessageBoxButtons.OK,MessageBoxIcon.Information);}
}
}
