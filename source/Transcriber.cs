using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
namespace MeetingText
{
    public class TranscriptionOptions
    {
        public bool Preview;
        public string InputPath, OutputDirectory, ModelId = "base", Language = "ru";
        public bool SaveAudio, Separate; public int Count;
    }
    public class TranscriptionResult { public Dialogue Speakers; public string TemporaryAudio; public string TextPath, SrtPath, AudioPath, Text; }
    public class ProgressUpdate { public string Stage, Message; public int Percent; public string FileLabel,Amount; public double[] Peaks; public string Duration; }
    internal sealed class DownloadPlan {
        readonly IProgress<ProgressUpdate> progress;
        long total,completed,size;
        string name;
        internal DownloadPlan(long bytes,IProgress<ProgressUpdate> sink){total=bytes;progress=sink;}
        internal void Start(string file,long bytes){name=file;size=bytes;total=Math.Max(total,completed+bytes);Report(0);}
        internal static string MB(long bytes){return (bytes/1000000.0).ToString("0.0")+" МБ";}
        internal void Report(long bytes){
            if(progress==null||total==0)return;
            long done=completed+Math.Min(size,bytes);
            int pct=(int)(done*100/total);
            string amount=MB(done)+" из "+MB(total)+"   ·   осталось "+MB(total-done);
            progress.Report(new ProgressUpdate{Stage="Загрузка",Percent=pct,FileLabel=name,Amount=amount,Message=name+"   ·   "+pct+" %   ·   "+amount});
        }
        internal void Finish(long bytes){Report(bytes);completed+=size;}
    }
    public sealed class Transcriber
    {
        private readonly string root;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(true);
        private static readonly Regex WhisperProgress = new Regex(@"progress\s*=\s*(\d+)%", RegexOptions.Compiled);
        private static readonly Regex MediaDuration = new Regex(@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Dictionary<string, ModelInfo> Models = new Dictionary<string, ModelInfo>(StringComparer.Ordinal)
        {
            { "base", new ModelInfo(147951465L, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe") },
            { "small", new ModelInfo(487601967L, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b") },
            { "large-v3-turbo", new ModelInfo(1624555275L, "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69") },
            { "medium", new ModelInfo(1533763059L, "6c14d5adee5f86394037b4e4e8b59f1673b6cee10e3cf0b11bbdbee79c156208") }
        };
        public Transcriber(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) throw new ArgumentException("Не указана папка приложения.");
            this.root = Path.GetFullPath(root);
        }
        public async Task<TranscriptionResult> RunAsync(TranscriptionOptions options, IProgress<ProgressUpdate> progress, CancellationToken token)
        {
            if (options == null) throw new ArgumentNullException("options");
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrWhiteSpace(options.InputPath) || !File.Exists(options.InputPath))
                throw new InvalidOperationException("Файл не найден. Выберите существующую запись видео или аудио.");
            if (!Models.ContainsKey(options.ModelId ?? "")) throw new InvalidOperationException("Выберите модель base, small, medium или large-v3-turbo.");
            if (options.Language != "ru" && options.Language != "en" && options.Language != "auto")
                throw new InvalidOperationException("Выберите русский, английский язык или автоопределение.");
            if (String.IsNullOrWhiteSpace(options.OutputDirectory)) throw new InvalidOperationException("Выберите папку для результата.");
            Components.CheckFolders(root);
            string terms = Glossary.Read(root);
            string prompt = Glossary.Prompt(terms);
            var correct = Glossary.Corrector(terms);
            string input = Path.GetFullPath(options.InputPath);
            string outputRoot = Path.GetFullPath(options.OutputDirectory);
            string ffmpeg = Path.Combine(root, "bin", "ffmpeg.exe");
            string whisper = Path.Combine(root, "bin", "whisper-cli.exe");
            if (!File.Exists(whisper))
                throw new InvalidOperationException("Не найдены компоненты в папке bin. Распакуйте весь архив приложения, сохраняя папки.");
            string jobId = Guid.NewGuid().ToString("N");
            string relativeJob = Path.Combine("temp", jobId);
            string job = Path.Combine(root, relativeJob);
            string published = null;
            bool completed = false;
            var files = new Components.ReadLocks();
            try
            {
                Directory.CreateDirectory(job);
                Directory.CreateDirectory(outputRoot);
                string probe = Path.Combine(outputRoot, ".meetingtext-write-" + jobId);
                using (File.Create(probe)) { }
                File.Delete(probe);
                var plan=new DownloadPlan(RequiredBytes(root,options.Separate,options.ModelId),progress);
                await Components.Ensure(root,job,options.Separate,plan,progress,token).ConfigureAwait(false);
                await Components.CheckTools(root,options.Separate,files,token).ConfigureAwait(false);
                await EnsureModelAsync(options.ModelId, files, plan, progress, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                Report(progress, "Аудио", -1, "Извлекаю звук из записи…");
                double duration = 0;
                int lastAudioPercent = -1;
                object audioProgressLock = new object();
                Action<string, bool> audioOutput = delegate(string line, bool isError)
                {
                    lock (audioProgressLock)
                    {
                        Match m = MediaDuration.Match(line);
                        if (m.Success)
                            duration = Double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600
                                + Double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60
                                + Double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                        if (!isError && duration > 0 && line.StartsWith("out_time_us=", StringComparison.Ordinal))
                        {
                            long micros;
                            if (Int64.TryParse(line.Substring(12), out micros))
                            {
                                int percent = Math.Max(0, Math.Min(100, (int)(micros / 1000000.0 / duration * 100)));
                                if (percent != lastAudioPercent)
                                {
                                    lastAudioPercent = percent;
                                    Report(progress, "Аудио", percent, "Извлекаю звук: " + percent + "%");
                                }
                            }
                        }
                    }
                };
                string audioRelative = Path.Combine(relativeJob, "audio.wav");
                string audio = Path.Combine(job, "audio.wav");
                ProcessResult extract = await RunProcessAsync(ffmpeg, new[] {
                    "-hide_banner", "-nostdin", "-nostats", "-y", "-protocol_whitelist", "file,pipe", "-i", input,
                    "-map", "0:a:0", "-vn", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le",
                    "-progress", "pipe:1", audioRelative
                }, audioOutput, token).ConfigureAwait(false);
                if (extract.ExitCode != 0 || !File.Exists(audio) || new FileInfo(audio).Length <= 44)
                {
                    if (extract.Diagnostics.IndexOf("matches no streams", StringComparison.OrdinalIgnoreCase) >= 0
                        || extract.Diagnostics.IndexOf("does not contain any stream", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new InvalidOperationException("В выбранном файле нет звуковой дорожки. Выберите запись со звуком.");
                    throw new InvalidOperationException("Не удалось извлечь звук. Проверьте, что запись открывается в проигрывателе и на диске достаточно места.\r\n\r\n" + extract.Diagnostics);
                }
                token.ThrowIfCancellationRequested();
                if(options.Preview && progress!=null) {
                    try { PreviewAudio(audio,progress,token); }
                    catch(IOException) { /* Preview is optional. */ }
                }
                Report(progress, "Текст", 0, "Распознаю речь. Скорость зависит от длины записи и модели…");
                string relativePrefix = Path.Combine(relativeJob, "transcript");
                int lastTextPercent = -1;
                object textProgressLock = new object();
                string rawText = Path.Combine(job, "transcript.txt");
                string rawSrt = Path.Combine(job, "transcript.srt");
                bool silent=await Task.Run(()=>IsSilent(audio,token),token).ConfigureAwait(false);
                if(!silent){
                    var arguments = new List<string> {
                        "-m", Path.Combine("models", "ggml-" + options.ModelId + ".bin"),
                        "-f", audioRelative, "-l", options.Language, "-otxt", "-osrt", "-of", relativePrefix,
                        "-ml", options.Separate ? "1" : "0", "-sow", "-pp", "-ng", "-t", Math.Max(1, Math.Min(8, Environment.ProcessorCount)).ToString(CultureInfo.InvariantCulture)
                    };
                    if(prompt.Length!=0)arguments.AddRange(new[]{"--prompt",prompt,"--carry-initial-prompt"});
                    ProcessResult recognition = await RunProcessAsync(whisper, arguments.ToArray(), delegate(string line, bool isError)
                    {
                        Match match = WhisperProgress.Match(line);
                        if (match.Success)
                        {
                            int percent;
                            if (Int32.TryParse(match.Groups[1].Value, out percent))
                            {
                                percent = Math.Max(0, Math.Min(100, percent));
                                lock (textProgressLock)
                                {
                                    if (percent != lastTextPercent)
                                    {
                                        lastTextPercent = percent;
                                        Report(progress, "Текст", percent, "Распознаю речь: " + percent + "%");
                                    }
                                }
                            }
                        }
                    }, token).ConfigureAwait(false);
                    if (recognition.ExitCode != 0 || !File.Exists(rawText) || !File.Exists(rawSrt))
                        throw new InvalidOperationException("Распознавание не завершилось. Попробуйте модель base и закройте другие тяжёлые приложения.\r\n\r\n" + recognition.Diagnostics);
                    token.ThrowIfCancellationRequested();
                }
                string text = silent?"":CleanText(File.ReadAllText(rawText, Encoding.UTF8));
                string srt = silent?"":File.ReadAllText(rawSrt, Encoding.UTF8);
                Dialogue dialogue=null;
                if(options.Separate && text.Length>0) {
                    if(options.Count<0 || options.Count>50) throw new InvalidOperationException("Укажите от 1 до 50 участников или выберите Авто.");
                    Report(progress,"Голоса",-1,"Определяю участников…");
                    var lines=new List<string>();
                    var run=await RunProcessAsync(Path.Combine(root,"bin","sherpa-onnx-offline-speaker-diarization.exe"),
                        new[]{options.Count==0?"--clustering.cluster-threshold=0.9":"--clustering.num-clusters="+options.Count,
                        "--segmentation.pyannote-model=models/model.onnx","--embedding.model=models/nemo_en_titanet_small.onnx",audioRelative},
                        delegate(string line,bool err) {
                            if(line.Contains("speaker_")) lock(lines) lines.Add(line);
                            var pm=Regex.Match(line,@"progress (\d+)\.");
                            if(pm.Success) Report(progress,"Голоса",int.Parse(pm.Groups[1].Value),"Разделяю по говорящим • "+pm.Groups[1].Value+"%");
                        },token).ConfigureAwait(false);
                    if(run.ExitCode!=0) throw new InvalidOperationException("Ошибка разделения голосов. Проверьте папки bin и models или отключите разделение. "+run.Diagnostics);
                    dialogue=Dialogue.Align(lines,srt);
                    dialogue.Correct(correct);
                    text=dialogue.Render(); srt=dialogue.Subtitles();
                } else if(terms.Length>0) {
                    text=correct(text);
                    srt=Glossary.CorrectSrt(srt,correct);
                }
                Report(progress, "Сохранение", -1, "Сохраняю текст и таймкоды…");
                string safeName = SafeName(Path.GetFileNameWithoutExtension(input));
                published = Path.Combine(outputRoot, safeName + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + "_" + jobId.Substring(0, 8));
                Directory.CreateDirectory(published);
                string txtPath = Path.Combine(published, "transcript.txt");
                string srtPath = Path.Combine(published, "transcript.srt");
                File.WriteAllText(txtPath, text, Utf8);
                File.WriteAllText(srtPath, srt, Utf8);
                string audioPath = null;
                if (options.SaveAudio)
                {
                    audioPath = Path.Combine(published, "audio.wav");
                    await CopyFileAsync(audio, audioPath, token).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
                string preview=null;
                if(options.Preview && !options.SaveAudio){
                    preview=Path.Combine(root,"temp",jobId+".wav");
                    File.Move(audio,preview);
                }
                completed = true;
                Report(progress, "Готово", 100, text.Length == 0 ? "Речь не обнаружена. Созданы пустые файлы результата." : "Готово. Текст сохранён.");
                return new TranscriptionResult { TemporaryAudio=preview, Speakers=dialogue, TextPath = txtPath, SrtPath = srtPath, AudioPath = audioPath, Text = text };
            }
            catch (OperationCanceledException) { throw; }
            catch (UnauthorizedAccessException ex)
            {
                throw new InvalidOperationException("Нет доступа для записи. Перенесите папку приложения в Документы или выберите доступную папку для результата.", ex);
            }
            finally
            {
                files.Dispose();
                TryDeleteDirectory(job);
                if (!completed && published != null) TryDeleteDirectory(published);
            }
        }
        internal async Task<string> Replay(string input,CancellationToken token){
            Components.CheckFolders(root);
            string folder=Path.Combine(root,"temp");
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".wav");
            using(var files=new Components.ReadLocks())
            try{
                await Components.CheckTools(root,false,files,token).ConfigureAwait(false);
                var status=await RunProcessAsync(Path.Combine(root,"bin","ffmpeg.exe"),
                    new[]{"-nostdin","-loglevel","error","-protocol_whitelist","file,pipe","-i",input,
                          "-map","0:a:0","-vn","-ac","1","-ar","16000","-c:a","pcm_s16le",path},
                    delegate(string line,bool err){},token).ConfigureAwait(false);
                if(status.ExitCode!=0)throw new IOException("Не удалось открыть аудио исходной записи.");
                token.ThrowIfCancellationRequested();
                return path;
            }catch{try{File.Delete(path);}catch(IOException){} throw;}
        }
        internal static long RequiredBytes(string root,bool speakers,string id){
            return Components.MissingBytes(root,speakers)+(File.Exists(Path.Combine(root,"models","ggml-"+id+".bin"))?0:Models[id].Size);
        }
        private async Task EnsureModelAsync(string id, Components.ReadLocks files, DownloadPlan plan, IProgress<ProgressUpdate> progress, CancellationToken token)
        {
            ModelInfo info = Models[id];
            string directory = Path.Combine(root, "models");
            Directory.CreateDirectory(directory);
            string target = Path.Combine(directory, "ggml-" + id + ".bin");
            if (File.Exists(target))
            {
                Report(progress, "Модель", -1, "Проверяю модель " + id + "…");
                files.Hold(target);
                bool valid = await Task.Run(delegate { return VerifyModel(target, info, token); }, token).ConfigureAwait(false);
                if (valid) return;
                throw new InvalidOperationException("Файл модели повреждён: " + target + ". Удалите этот файл и повторите запуск: приложение скачает проверенную копию.");
            }
            string partial = target + "." + Guid.NewGuid().ToString("N") + ".part";
            plan.Start("Whisper "+id,info.Size);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromMinutes(120);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("MeetingTextPortable/1.0");
                    string url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-" + id + ".bin";
                    using (HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        using (Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (FileStream destination = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
                        {
                            byte[] buffer = new byte[131072];
                            long received = 0;
                            long lastReport = 0;
                            int count;
                            using (token.Register(delegate { try { source.Dispose(); } catch { } }))
                            {
                                while ((count = await source.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) != 0)
                                {
                                    await destination.WriteAsync(buffer, 0, count, token).ConfigureAwait(false);
                                    received += count;
                                    if (received > info.Size) throw new InvalidDataException("Размер модели не соответствует ожидаемому.");

                                    if (received-lastReport>=524288 || received==info.Size)
                                    {
                                        lastReport = received;
                                        plan.Report(received);
                                    }
                                }
                            }
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                Report(progress, "Модель", -1, "Проверяю целостность загруженной модели…");
                bool downloadedValid = await Task.Run(delegate { return VerifyModel(partial, info, token); }, token).ConfigureAwait(false);
                if (!downloadedValid) throw new InvalidDataException("Контрольная сумма модели не совпала. Повторите загрузку.");
                token.ThrowIfCancellationRequested();
                if (!File.Exists(target)) File.Move(partial, target);
                files.Hold(target);
                if (!await Task.Run(()=>VerifyModel(target,info,token),token).ConfigureAwait(false))
                    throw new InvalidDataException("Проверка установленной модели не пройдена.");
            }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                if (ex is OperationCanceledException) throw new InvalidOperationException("Сервер модели не ответил вовремя. Проверьте интернет и повторите загрузку.", ex);
                if (ex is HttpRequestException || ex is WebException || ex is InvalidDataException)
                    throw new InvalidOperationException("Не удалось скачать модель. Проверьте доступ к huggingface.co и повторите запуск. " + ex.Message, ex);
                throw;
            }
            finally { TryDeleteFile(partial); }
        }
        private async Task<ProcessResult> RunProcessAsync(string executable, string[] arguments, Action<string, bool> onLine, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ProcessStartInfo start = new ProcessStartInfo(executable, JoinArguments(arguments));
            start.WorkingDirectory = root;
            start.UseShellExecute = false;
            start.EnvironmentVariables["PATH"] = Environment.SystemDirectory;
            start.EnvironmentVariables.Remove("GGML_BACKEND_PATH");
            start.EnvironmentVariables.Remove("FFREPORT");
            start.CreateNoWindow = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;
            StringBuilder diagnostics = new StringBuilder();
            using (Process process = new Process())
            {
                process.StartInfo = start;
                try
                {
                    Components.CheckLibraries(root);
                    if (!process.Start()) throw new InvalidOperationException("Не удалось запустить компонент распознавания.");
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    throw new InvalidOperationException("Не удалось запустить " + Path.GetFileName(executable) + ". Нужна 64-разрядная Windows и все файлы из папки bin.", ex);
                }
                using (token.Register(delegate { TryKill(process); }))
                {
                    Task stdout = ReadLinesAsync(process.StandardOutput, false, onLine, diagnostics);
                    Task stderr = ReadLinesAsync(process.StandardError, true, onLine, diagnostics);
                    Task exit = Task.Run(delegate { process.WaitForExit(); });
                    try { await Task.WhenAll(stdout, stderr, exit).ConfigureAwait(false); }
                    catch
                    {
                        TryKill(process);
                        try { process.WaitForExit(); } catch { }
                        token.ThrowIfCancellationRequested();
                        throw;
                    }
                    token.ThrowIfCancellationRequested();
                    if(unchecked((uint)process.ExitCode)==0xC0000135) throw new InvalidOperationException("Не найдена библиотека. Проверьте Microsoft Visual C++ x64 и файлы bin. См. README.md.");
                    return new ProcessResult { ExitCode = process.ExitCode, Diagnostics = diagnostics.ToString().Trim() };
                }
            }
        }
        private static async Task ReadLinesAsync(StreamReader reader, bool isError, Action<string, bool> onLine, StringBuilder diagnostics)
        {
            string line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                // Transcript stdout is deliberately not retained in diagnostics.
                if (isError)
                {
                    lock (diagnostics)
                    {
                        diagnostics.AppendLine(line);
                        if (diagnostics.Length > 6000) diagnostics.Remove(0, diagnostics.Length - 6000);
                    }
                }
                if (onLine != null) onLine(line, isError);
            }
        }
        private static bool VerifyModel(string path, ModelInfo info, CancellationToken token)
        {
            Components.CheckPath(path);
            if (new FileInfo(path).Length != info.Size) return false;
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576))
            {
                byte[] buffer = new byte[1048576];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return String.Equals(BitConverter.ToString(sha.Hash).Replace("-", ""), info.Hash, StringComparison.OrdinalIgnoreCase);
            }
        }
        private static async Task CopyFileAsync(string source, string target, CancellationToken token)
        {
            using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true))
            using (FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
                await input.CopyToAsync(output, 131072, token).ConfigureAwait(false);
        }
        private static string CleanText(string text)
        {
            List<string> lines = new List<string>();
            foreach (string line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string clean = line.Trim().TrimStart('\uFEFF');
                if (clean.Length > 0) lines.Add(clean);
            }
            return lines.Count == 0 ? "" : String.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine;
        }
        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimEnd('.');
            if (name.Length == 0) name = "recording";
            return name.Length > 60 ? name.Substring(0, 60) : name;
        }
        private static string JoinArguments(string[] args)
        {
            string[] quoted = new string[args.Length];
            for (int i = 0; i < args.Length; i++) quoted[i] = QuoteArgument(args[i]);
            return String.Join(" ", quoted);
        }
        // Windows CommandLineToArgvW quoting, including trailing backslashes.
        private static string QuoteArgument(string value)
        {
            StringBuilder result = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '\"') { result.Append('\\', backslashes * 2 + 1); result.Append(c); }
                else { result.Append('\\', backslashes); result.Append(c); }
                backslashes = 0;
            }
            result.Append('\\', backslashes * 2);
            return result.Append('\"').ToString();
        }
        // FFmpeg emits mono PCM16 at 16 kHz. Sample short windows across the track
        // so the preview reads at most ~2 MB even for multi-hour recordings.
        // Called only on FFmpeg output, mono PCM16. Never classify quiet speech by volume.
        private static bool IsSilent(string path,CancellationToken token){
            using(var f=File.OpenRead(path))
            using(var reader=new BinaryReader(f)){
                f.Position=12;
                while(f.Position+8<=f.Length){
                    var tag=reader.ReadUInt32();long size=reader.ReadUInt32();
                    if(tag!=0x61746164){f.Position+=size+(size&1);continue;}
                    var buffer=new byte[65536];
                    while(size>0){
                        token.ThrowIfCancellationRequested();
                        int n=f.Read(buffer,0,(int)Math.Min(buffer.Length,size));
                        if(n==0)break;
                        for(int i=0;i<n;i++)if(buffer[i]!=0)return false;
                        size-=n;
                    }
                    return true;
                }
                return false;
            }
        }
        internal static void PreviewAudio(string path,IProgress<ProgressUpdate> progress,CancellationToken token) {
            using(var f=File.OpenRead(path))
            using(var reader=new BinaryReader(f)){
                f.Position=12;
                while(f.Position+8<=f.Length){
                    var tag=reader.ReadUInt32();long size=reader.ReadUInt32();
                    if(tag!=0x61746164){f.Position+=size+(size&1);continue;}
                    long start=f.Position,samples=Math.Min(size,f.Length-start)/2;
                    if(samples<=0)return;
                    var peaks=new double[80];double max=1;
                    for(int i=0;i<80;i++){
                        token.ThrowIfCancellationRequested();
                        long first=samples*i/80,n=samples*(i+1)/80-first;
                        int window=(int)Math.Min(2048,n/5);
                        for(int j=0;j<5;j++){
                            f.Position=start+2*(first+(n-window)*j/4);
                            var data=reader.ReadBytes(window*2);
                            double sum=0;
                            for(int k=0;k+1<data.Length;k+=2){
                                double v=BitConverter.ToInt16(data,k);sum+=v*v;
                            }
                            peaks[i]=Math.Max(peaks[i],Math.Sqrt(sum));
                        }
                        max=Math.Max(max,peaks[i]);
                    }
                    for(int i=0;i<80;i++)peaks[i]=Math.Sqrt(peaks[i]/max);
                    progress.Report(new ProgressUpdate{Peaks=peaks,Duration=TimeSpan.FromSeconds(samples/16000d).ToString(@"hh\:mm\:ss")});
                    return;
                }
            }
        }

        private static void Report(IProgress<ProgressUpdate> progress, string stage, int percent, string message)
        {
            if (progress != null) progress.Report(new ProgressUpdate { Stage = stage, Percent = percent, Message = message });
        }
        private static void TryKill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private sealed class ModelInfo
        {
            public readonly long Size;
            public readonly string Hash;
            public ModelInfo(long size, string hash) { Size = size; Hash = hash; }
        }
        private sealed class ProcessResult { public int ExitCode; public string Diagnostics; }
    }
}
