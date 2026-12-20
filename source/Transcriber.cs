using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
        public bool Preview, Cuda, Automatic;
        internal bool? ResolvedCuda;
        public string InputPath, OutputDirectory, ModelId = "base", Language = "ru";
        public bool SaveAudio, Separate; public int Count;
    }
    public class TranscriptionResult {
        public Dialogue Speakers;
        public string TemporaryAudio, TextPath, SrtPath, AudioPath, Text;
        public bool UsedCuda;
        public double ProcessingSeconds;
    }
    public class ProgressUpdate {
        public string Stage, Message, FileLabel, Amount, Duration;
        public int Percent;
        public double[] Peaks;
        public double Overall=-1, Remaining=-1, BytesPerSecond;
    }
    internal sealed class DownloadPlan {
        readonly IProgress<ProgressUpdate> progress;
        long total,completed,size;
        string name;
        readonly Stopwatch processing;
        internal DownloadPlan(long bytes,IProgress<ProgressUpdate> sink,Stopwatch processingClock=null){
            total=bytes;progress=sink;processing=processingClock;
        }
        internal void Start(string file,long bytes){
            if(processing!=null)processing.Stop();
            name=file;size=bytes;total=Math.Max(total,completed+bytes);
            baseline=0;last=-500;clock.Reset();Report(0);
        }
        internal static string MB(long bytes){return (bytes/1000000.0).ToString("0.0")+" МБ";}
        readonly Stopwatch clock=new Stopwatch();
        long baseline,last;
        internal void Resume(long bytes){
            baseline=bytes; last=-500; clock.Restart(); Report(bytes);
        }
        internal void Report(long bytes){
            if(progress==null||total==0)return;
            long ms=clock.ElapsedMilliseconds;
            if(ms-last<250 && bytes!=size)return;
            last=ms;
            long done=completed+Math.Min(size,bytes);
            int pct=(int)(done*100/total);
            double speed=ms<1500||bytes-baseline<262144?0:Math.Max(0,bytes-baseline)*1000.0/ms;
            string amount=MB(done)+" из "+MB(total)+"   ·   осталось "+MB(total-done);
            if(speed>0 && done<total){
                double seconds=(total-done)/speed;
                string eta=seconds>=3600?TimeSpan.FromSeconds(seconds).TotalHours.ToString("0.0")+" ч":seconds<60?Math.Ceiling(seconds)+" с":Math.Ceiling(seconds/60)+" мин";
                amount+="   ·   "+(speed<100000?(speed/1000).ToString("0.0")+" КБ/с":MB((long)speed)+"/с")+"   ·   ~"+eta;
            }
            progress.Report(new ProgressUpdate{Stage="Загрузка",Percent=pct,FileLabel=name,Amount=amount,BytesPerSecond=speed,Message=name+"   ·   "+pct+" %   ·   "+amount});
        }
        internal void Finish(long bytes){Report(bytes);completed+=size;if(processing!=null)processing.Start();}
    }
    // Only the first CUDA device is used by this build of whisper-cli.
    internal static class DeviceChoice
    {
        [DllImport("nvcuda.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int cuInit(uint flags);
        [DllImport("nvcuda.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int cuDeviceGet(out int device,int ordinal);
        [DllImport("nvcuda.dll",ExactSpelling=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int cuDeviceGetName(StringBuilder name,int length,int device);
        [DllImport("nvcuda.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int cuDeviceTotalMem_v2(out UIntPtr bytes,int device);
        [DllImport("nvcuda.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int cuDriverGetVersion(out int version);

        static readonly Lazy<string> card = new Lazy<string>(Detect);
        static string Detect(){
            try{
                int device,version;
                UIntPtr bytes;
                var name=new StringBuilder(128);
                if(cuInit(0)!=0 || cuDriverGetVersion(out version)!=0 || version<12040 ||
                   cuDeviceGet(out device,0)!=0 || cuDeviceTotalMem_v2(out bytes,device)!=0 ||
                   bytes.ToUInt64()<4UL*1024*1024*1024 || cuDeviceGetName(name,name.Capacity,device)!=0)
                    return null;
                return name.ToString();
            }catch(DllNotFoundException){return null;}
             catch(EntryPointNotFoundException){return null;}
             catch(BadImageFormatException){return null;}
        }
        internal static string Card {get{return card.Value;}}
        static readonly object sync=new object();
        static readonly HashSet<string> failed=new HashSet<string>();
        static readonly Dictionary<string,double> rates=new Dictionary<string,double>();
        static string loaded;
        static readonly Lazy<string> hardware = new Lazy<string>(delegate {
            string machine=Card+"|"+Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")+"|"+Environment.ProcessorCount;
            using(var h=SHA256.Create()){
                return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(machine)),0,8).Replace("-","");
            }
        });
        static string Key(string model,bool speakers){
            return hardware.Value+"."+model+(speakers?".voices":".speech");
        }
        // Keep timing coefficients only, never a path, recording identifier or transcript.
        static void Load(string root){
            string path=Path.Combine(root,"performance.tsv");
            if(loaded==path)return;
            loaded=path;
            rates.Clear();
            try{
                if(!File.Exists(path))return;
                Components.CheckPath(path);
                if(new FileInfo(path).Length>8192)return;
                foreach(string line in File.ReadAllLines(path)){
                    string[] parts=line.Split('\t');
                    double value;
                    if(parts.Length==2 && Regex.IsMatch(parts[0],@"^[A-F0-9]{16}\.(base|small|medium|large-v3-turbo)\.(voices|speech)\.(cpu|gpu)(\.(startup|rate|speakerRate))?$") &&
                       double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out value) && value>0 && value<100)
                        rates[parts[0]]=value;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static bool PreferCuda(string root,string model,bool speakers,double audio=0){
            if(Card==null)return false;
            lock(sync){
                if(failed.Contains(model))return false;
                Load(root);
                string key=Key(model,speakers);
                double cpu,gpu;
                if(rates.TryGetValue(key+".cpu",out cpu) && rates.TryGetValue(key+".gpu",out gpu)){
                    if(audio>0&&rates.ContainsKey(key+".cpu.rate")&&rates.ContainsKey(key+".gpu.rate"))
                        return Estimate(root,model,speakers,true,audio).Seconds<Estimate(root,model,speakers,false,audio).Seconds*.95;
                    return gpu<cpu*0.95;
                }
                return model=="medium"||model=="large-v3-turbo";
            }
        }
        internal static TimeEstimate Estimate(string root,string model,bool speakers,bool gpu,double audioSeconds){
            if(!(audioSeconds>0) || double.IsInfinity(audioSeconds))return new TimeEstimate();
            lock(sync){
                Load(root);
                string key=Key(model,speakers)+(gpu?".gpu":".cpu");
                double ratio,startup,rate,speakerRate;
                rates.TryGetValue(key,out ratio);
                rates.TryGetValue(key+".startup",out startup);
                rates.TryGetValue(key+".rate",out rate);
                rates.TryGetValue(key+".speakerRate",out speakerRate);
                return TimeEstimate.Create(model,speakers,gpu,audioSeconds,ratio,startup,rate,speakerRate);
            }
        }
        internal static void MarkFailure(string model){lock(sync)failed.Add(model);}
        static void Update(string key,double value){
            if(!(value>0 && value<100))return;
            double old;
            rates[key]=rates.TryGetValue(key,out old)?0.6*old+0.4*value:value;
        }
        internal static void Remember(string root,string model,bool speakers,bool gpu,double seconds,double audio,ProcessingProgress stages=null){
            if(audio<90 || seconds<=0)return;
            lock(sync){
                if(gpu)failed.Remove(model);
                Load(root);
                string key=Key(model,speakers)+(gpu?".gpu":".cpu");
                Update(key,seconds/audio);
                if(stages!=null){
                    if(stages.StartupSeconds>0||!gpu){
                        Update(key+".startup",stages.StartupSeconds);
                        Update(key+".rate",(stages.SpeechSeconds-stages.StartupSeconds)/audio);
                    }
                    if(speakers)Update(key+".speakerRate",stages.VoiceSeconds/audio);
                }
                try{
                    if(File.Exists(loaded))Components.CheckPath(loaded);
                    var data=new StringBuilder();
                    foreach(var pair in rates)data.AppendLine(pair.Key+"\t"+pair.Value.ToString("R",CultureInfo.InvariantCulture));
                    if(data.Length<=8192)Glossary.Save(loaded,data.ToString());
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    public sealed class Transcriber
    {
        private readonly string root;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(true);
        private static readonly Regex WhisperProgress = new Regex(@"^\s*whisper_print_progress_callback:\s*progress\s*=\s*(\d{1,3})%", RegexOptions.Compiled);
        private static readonly Regex WhisperSegment = new Regex(@"^\[\d{2,4}:\d\d:\d\d\.\d{3}\s+-->\s+(\d{2,4}):(\d\d):(\d\d\.\d{3})\]", RegexOptions.Compiled);
        private static readonly Regex MediaDuration = new Regex(@"^\s*Duration:\s*(\d{1,5}):(\d\d):(\d\d(?:\.\d{1,9})?)", RegexOptions.Compiled);
        private static double TimeInSeconds(Match m){
            return Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)*3600d
                +Int32.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture)*60
                +Double.Parse(m.Groups[3].Value,CultureInfo.InvariantCulture);
        }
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
            if(options.Separate && (options.Count<0 || options.Count>50))
                throw new InvalidOperationException("Укажите от 1 до 50 участников или выберите Авто.");
            bool analyze=options.Separate && options.Count!=1;
            bool cuda=options.ResolvedCuda ?? (options.Automatic ? DeviceChoice.PreferCuda(root,options.ModelId,analyze) : options.Cuda);
            if(cuda && DeviceChoice.Card==null)
                throw new InvalidOperationException("Нет доступной NVIDIA CUDA 12.4 с 4 ГБ видеопамяти. Выберите Авто или CPU.");
            if (!File.Exists(Path.Combine(root,"bin","whisper-cli.exe")))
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
                var processing=Stopwatch.StartNew();
                var plan=new DownloadPlan(RequiredBytes(root,analyze,options.ModelId,cuda),progress,processing);
                await Components.Ensure(root,job,analyze,plan,progress,token).ConfigureAwait(false);
                await Components.CheckTools(root,analyze,files,token).ConfigureAwait(false);
                if(cuda){
                    try{
                        await Components.PrepareCuda(root,job,files,plan,progress,token).ConfigureAwait(false);
                    }catch(Exception ex){
                        token.ThrowIfCancellationRequested();
                        // Never treat rejected files or failed integrity checks as a network problem.
                        if(!options.Automatic || !(ex is HttpRequestException || ex is WebException ||
                            ex is OperationCanceledException || ex is EndOfStreamException))throw;
                        cuda=false;
                        Report(progress,"Устройство",-1,"Не удалось загрузить CUDA. Продолжаю на CPU.");
                        processing.Start();
                        plan=new DownloadPlan(RequiredBytes(root,analyze,options.ModelId,false),progress,processing);
                    }
                }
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
                        if (isError && m.Success)duration=TimeInSeconds(m);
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
                string rawText = Path.Combine(job, "transcript.txt");
                string rawSrt = Path.Combine(job, "transcript.srt");
                bool silent=await Task.Run(()=>IsSilent(audio,token),token).ConfigureAwait(false);
                var lines=new List<string>();
                double audioSeconds=Forecast.PcmSeconds(audio,token);
                if(audioSeconds<=0)audioSeconds=Math.Max(0,(new FileInfo(audio).Length-78)/32000d);
                var clock=new Stopwatch();
                bool measured=false,successfulFirstAttempt=true;
                ProcessingProgress stages=null;
                if(!silent){
                    stages=new ProcessingProgress(progress,root,options.ModelId,analyze,cuda,audioSeconds);
                    clock.Start();
                    if(analyze && cuda && Environment.ProcessorCount>=6){
                        Report(stages,"Параллельно",0,"Распознаю речь на GPU и разделяю голоса на CPU одновременно");
                        using(var both=CancellationTokenSource.CreateLinkedTokenSource(token)){
                            var speech=RecognizeAsync(options,cuda,audioRelative,prompt,stages,both.Token);
                            var voices=DetectSpeakersAsync(options.Count,audioRelative,lines,stages,both.Token);
                            var first=await Task.WhenAny(speech,voices).ConfigureAwait(false);
                            if(first.IsFaulted || first.IsCanceled)both.Cancel();
                            await Task.WhenAll(speech,voices).ConfigureAwait(false);
                            successfulFirstAttempt=await speech.ConfigureAwait(false);
                        }
                    }else{
                        successfulFirstAttempt=await RecognizeAsync(options,cuda,audioRelative,prompt,stages,token).ConfigureAwait(false);
                        if(analyze && new FileInfo(rawText).Length>0)
                            await DetectSpeakersAsync(options.Count,audioRelative,lines,stages,token).ConfigureAwait(false);
                    }
                    clock.Stop();
                    measured=successfulFirstAttempt;
                }
                string text = silent?"":CleanText(File.ReadAllText(rawText, Encoding.UTF8));
                string srt = silent?"":LimitSubtitles(File.ReadAllText(rawSrt, Encoding.UTF8),audioSeconds);
                Dialogue dialogue=null;
                if(options.Separate && text.Length>0) {
                    dialogue=Dialogue.Align(lines,srt,options.Count==1);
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
                processing.Stop();
                if(measured && text.Length!=0)
                    DeviceChoice.Remember(root,options.ModelId,analyze,cuda,clock.Elapsed.TotalSeconds,audioSeconds,stages);
                Report(progress, "Готово", 100, text.Length == 0 ? "Речь не обнаружена. Созданы пустые файлы результата." : "Готово. Текст сохранён.");
                return new TranscriptionResult { UsedCuda=cuda && measured, ProcessingSeconds=processing.Elapsed.TotalSeconds,
                    TemporaryAudio=preview, Speakers=dialogue, TextPath = txtPath, SrtPath = srtPath, AudioPath = audioPath, Text = text };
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
        // Whisper sometimes rounds the last cue up to a whole second. A cue
        // wholly beyond the recording belongs to the last playable segment.
        internal static string LimitSubtitles(string srt,double audioSeconds){
            long end=(long)Math.Floor(audioSeconds*1000);
            if(end<=0||srt.Length==0)return srt;
            long last=0;
            bool changed=false;
            var cues=new List<string>();
            foreach(var block in Regex.Split(srt.Trim(),@"(?:\r?\n){2,}")){
                var parts=block.Split(new[]{'\n'},3);
                if(parts.Length<2)return srt;
                var times=parts[1].Trim().Replace(',','.').Split(new[]{" --> "},StringSplitOptions.None);
                TimeSpan a,b;
                if(times.Length!=2||!TimeSpan.TryParse(times[0],CultureInfo.InvariantCulture,out a)
                    ||!TimeSpan.TryParse(times[1],CultureInfo.InvariantCulture,out b))return srt;
                // Word-level output can include an empty leading cue for silence.
                if(parts.Length==2||String.IsNullOrWhiteSpace(parts[2])){changed=true;continue;}
                long start=Math.Max(last,Math.Min(end-1,a.Ticks/TimeSpan.TicksPerMillisecond));
                long stop=Math.Min(end,Math.Max(start+1,b.Ticks/TimeSpan.TicksPerMillisecond));
                string words=parts[2].TrimEnd();
                if(start>=end && cues.Count>0){
                    changed=true;
                    cues[cues.Count-1]+=" "+words.Trim();
                    continue;
                }
                if(start!=a.Ticks/TimeSpan.TicksPerMillisecond||stop!=b.Ticks/TimeSpan.TicksPerMillisecond)changed=true;
                string stamp=TimeSpan.FromMilliseconds(start).ToString(@"hh\:mm\:ss\,fff",CultureInfo.InvariantCulture)
                    +" --> "+TimeSpan.FromMilliseconds(stop).ToString(@"hh\:mm\:ss\,fff",CultureInfo.InvariantCulture);
                cues.Add((cues.Count+1)+Environment.NewLine+stamp+Environment.NewLine+words);
                last=stop;
            }
            return changed?String.Join(Environment.NewLine+Environment.NewLine,cues)+Environment.NewLine+Environment.NewLine:srt;
        }
        // Return false after a retry so a failed GPU run cannot bias either device's timings.
        async Task<bool> RecognizeAsync(TranscriptionOptions options,bool cuda,string audioRelative,string prompt,
                                        ProcessingProgress progress,CancellationToken token){
            string relativePrefix=Path.Combine(Path.GetDirectoryName(audioRelative),"transcript");
            string rawText=Path.Combine(root,relativePrefix+".txt"),rawSrt=Path.Combine(root,relativePrefix+".srt");
            bool initial=cuda;
            var arguments = new List<string> {
                "-m", Path.Combine("models", "ggml-" + options.ModelId + ".bin"),
                "-f", audioRelative, "-l", options.Language, "-otxt", "-osrt", "-of", relativePrefix,
                "-ml", options.Separate ? "1" : "0", "-sow", "-pp", "-t", Math.Max(1, Math.Min(8, Environment.ProcessorCount)).ToString(CultureInfo.InvariantCulture)
            };
            if(prompt.Length!=0)arguments.AddRange(new[]{"--prompt",prompt,"--carry-initial-prompt"});
            while(true){
                token.ThrowIfCancellationRequested();
                bool cudaActive=false;
                int lastTextPercent=0;
                var refresh=Stopwatch.StartNew();
                object textProgressLock=new object();
                string whisper=Path.Combine(root,cuda?"cuda":"bin","whisper-cli.exe");
                if(!cuda)arguments.Add("-ng");
                Report(progress,"Текст",0,cuda?"Речь · NVIDIA CUDA · "+DeviceChoice.Card:"Речь · CPU");
                ProcessResult recognition;
                try{
                    recognition = await RunProcessAsync(whisper, arguments.ToArray(), delegate(string line, bool isError)
                    {
                        if(cuda && isError && line.Contains("using CUDA0 backend"))cudaActive=true;
                        // Only the engine's stderr carries percentage messages. A transcript
                        // may literally say "progress = 100%". Read only stdout timestamps.
                        Match match=isError?WhisperProgress.Match(line):WhisperSegment.Match(line);
                        if(!match.Success || progress.AudioSeconds<=0)return;
                        double pct=isError?Int32.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture):
                            100*TimeInSeconds(match)/progress.AudioSeconds;
                        int percent=(int)Math.Min(99,pct);
                        lock(textProgressLock){
                            if(percent<=lastTextPercent || (!isError && refresh.ElapsedMilliseconds<250))return;
                            lastTextPercent=percent;
                            refresh.Restart();
                            Report(progress,"Текст",percent,"Распознаю речь: "+percent+"%");
                        }
                    }, token).ConfigureAwait(false);
                }catch(InvalidOperationException ex){
                    var win=ex.InnerException as System.ComponentModel.Win32Exception;
                    if(!cuda || !options.Automatic || win==null ||
                        (win.NativeErrorCode!=126 && win.NativeErrorCode!=127 && win.NativeErrorCode!=1114))throw;
                    recognition=new ProcessResult{ExitCode=-1,Diagnostics=win.Message};
                }
                token.ThrowIfCancellationRequested();
                bool valid=recognition.ExitCode==0 && File.Exists(rawText) && File.Exists(rawSrt);
                if(cuda && !cudaActive && valid){
                    DeviceChoice.MarkFailure(options.ModelId);
                    if(!options.Automatic)throw new IOException("CUDA не запустилась. Проверьте драйвер NVIDIA или выберите CPU.");
                    Report(progress,"Повтор",100,"Драйвер выбрал CPU. Распознавание завершено.");
                    return false;
                }
                if(valid){
                    Report(progress,"Текст",100,"Распознавание завершено");
                    return cuda==initial;
                }
                if(!cuda || !options.Automatic)
                    throw new InvalidOperationException("Распознавание не завершилось. Проверьте модель и доступную память.\r\n"+recognition.Diagnostics);
                DeviceChoice.MarkFailure(options.ModelId);
                Report(progress,"Повтор",0,"Ошибка CUDA. Повторяю распознавание на CPU.");
                File.Delete(rawText);
                File.Delete(rawSrt);
                cuda=false;
            }
        }
        async Task DetectSpeakersAsync(int count,string audioRelative,List<string> lines,
                                       IProgress<ProgressUpdate> progress,CancellationToken token){
            Report(progress,"Голоса",0,"Определяю участников…");
            int threads=Math.Max(1,Math.Min(6,Environment.ProcessorCount/2));
            int last=-1;
            var run=await RunProcessAsync(Path.Combine(root,"bin","sherpa-onnx-offline-speaker-diarization.exe"),
                new[]{"--segmentation.num-threads="+threads,"--embedding.num-threads="+Math.Min(threads,4),count==0?"--clustering.cluster-threshold=0.9":"--clustering.num-clusters="+count,
                "--segmentation.pyannote-model=models/model.onnx","--embedding.model=models/nemo_en_titanet_small.onnx",audioRelative},
                delegate(string line,bool err) {
                    if(line.Contains("speaker_")) lock(lines) lines.Add(line);
                    var pm=Regex.Match(line,@"progress (\d+)\.");
                    if(pm.Success){
                        int n=Math.Min(99,int.Parse(pm.Groups[1].Value));
                        if(n!=last){last=n;Report(progress,"Голоса",n,"Разделяю по говорящим • "+n+"%");}
                    }
                },token).ConfigureAwait(false);
            if(run.ExitCode!=0) throw new InvalidOperationException("Ошибка разделения голосов. Проверьте папки bin и models или отключите разделение. "+run.Diagnostics);
            Report(progress,"Голоса",100,"Разделение голосов завершено");
        }
        // A metadata-only fallback when the OS has no handler for the format.
        // Never install a component merely to show a forecast.
        internal async Task<double> ProbeWithFfmpeg(string path,CancellationToken token){
            string ffmpeg=Path.Combine(root,"bin","ffmpeg.exe");
            if(!File.Exists(ffmpeg))return 0;
            Components.CheckFolders(root);
            using(var files=new Components.ReadLocks())
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
                limit.CancelAfter(TimeSpan.FromSeconds(7));
                await Components.CheckTools(root,false,files,limit.Token).ConfigureAwait(false);
                double seconds=0;
                // With no output FFmpeg exits after printing input stream headers.
                await RunProcessAsync(ffmpeg,new[]{"-nostdin","-hide_banner","-protocol_whitelist","file,pipe","-i",path},
                    delegate(string line,bool err){
                        if(!err||seconds>0)return;
                        var m=MediaDuration.Match(line);
                        if(m.Success)seconds=TimeInSeconds(m);
                    },limit.Token).ConfigureAwait(false);
                return seconds;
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
        internal static long RequiredBytes(string root,bool speakers,string id,bool cuda=false){
            return (cuda?Components.CudaMissing(root):0)+Components.MissingBytes(root,speakers)+(File.Exists(Path.Combine(root,"models","ggml-"+id+".bin"))?0:Models[id].Size);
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
                string url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-" + id + ".bin";
                await Transfer.Fetch(root,url,info.Hash,info.Size,partial,plan,token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                Report(progress,"Модель",-1,"Проверяю установленную модель…");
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
                    if(Path.GetDirectoryName(executable)==Path.Combine(root,"cuda"))Components.CheckCuda(root);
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
                    if(unchecked((uint)process.ExitCode)==0xC0000135 && Path.GetDirectoryName(executable)!=Path.Combine(root,"cuda")) throw new InvalidOperationException("Не найдена библиотека. Проверьте Microsoft Visual C++ x64 и файлы bin. См. README.md.");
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
            if (progress == null)return;
            var p=new ProgressUpdate{Stage=stage,Percent=percent,Message=message};
            if(stage=="Аудио")p.Overall=Math.Max(0,percent)*.05;
            if(stage=="Сохранение")p.Overall=99;
            if(stage=="Готово"){p.Overall=100;p.Remaining=0;}
            progress.Report(p);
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
