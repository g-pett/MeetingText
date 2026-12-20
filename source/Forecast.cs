using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MeetingText
{
    internal sealed class TimeEstimate
    {
        public double Seconds;
        public bool Measured;
        public string Range="—";
        internal double Startup, Speech, Voices;

        internal static TimeEstimate Create(string model,bool speakers,bool gpu,double audio,
                                             double ratio,double startup,double rate,double speakerRate)
        {
            // Cold-start priors from the 1.4.2 benchmarks. Deliberately wide ranges
            // until the same device, model and speaker mode have completed a job.
            bool measured=ratio>0||rate>0;
            int threads=Environment.ProcessorCount;
            double cpu=Math.Pow(8.0/Math.Min(8,threads),0.7);
            double voices=0;
            if(speakers){
                if(speakerRate<=0)speakerRate=0.076*Math.Pow(6.0/Math.Max(1,Math.Min(6,threads/2)),0.55);
                voices=audio*speakerRate;
            }
            bool parallel=speakers && gpu && threads>=6;
            double speech;
            if(rate>0){
                speech=startup+rate*audio;
            }else if(ratio>0){
                // Older performance.tsv files only measured the combined run.
                speech=Math.Max(0.5,ratio*audio-(parallel?0:voices));
            }else{
                if(gpu){
                    // The pinned CUDA backend has a substantial per-process startup.
                    startup=35;
                    rate=model=="medium"?.09:model=="large-v3-turbo"?.060:.055;
                }else{
                    startup=model=="base"?.3:model=="small"?.6:1.5;
                    rate=cpu*(model=="base"?.055:model=="small"?.16:model=="medium"?.53:.64);
                }
                speech=startup+rate*audio;
            }
            double overhead=(gpu?3:1)+(model=="medium"||model=="large-v3-turbo"?1:0)+audio*.001;
            var value=new TimeEstimate{Startup=startup,Speech=speech,Voices=voices,Measured=measured};
            value.Seconds=overhead+(parallel?Math.Max(speech,voices):speech+voices);
            double margin=value.Measured && audio>=90?.24:.45;
            double unit=value.Seconds<90?1:value.Seconds<10800?60:3600;
            double step=unit==1 && value.Seconds>=15?5:1;
            double low=Math.Max(1,Math.Floor(value.Seconds*(1-margin)/unit/step)*step);
            double high=Math.Max(low+1,Math.Ceiling(value.Seconds*(1+margin)/unit/step)*step);
            value.Range=low.ToString("0")+"–"+high.ToString("0")+(unit==1?" с":unit==60?" мин":" ч");
            return value;
        }
    }

    // Observe real child-process events, not wall-clock interpolation. The view
    // can tween towards Overall, never past the latest reported position.
    internal sealed class ProcessingProgress : IProgress<ProgressUpdate>
    {
        sealed class Phase
        {
            readonly Stopwatch clock=new Stopwatch();
            double firstFraction,firstTime;
            internal double Fraction,Seconds,Startup;
            internal void Advance(double percent){
                if(!clock.IsRunning)clock.Start();
                Fraction=Math.Max(Fraction,Math.Min(1,percent/100));
                Seconds=clock.Elapsed.TotalSeconds;
                if(firstFraction==0 && Fraction>0){firstTime=Seconds;firstFraction=Fraction;}
                // Estimate fixed warm-up from the first substantial span of work.
                // A single update (short input) cannot separate warm-up from decoding.
                if(Fraction-firstFraction>=0.15)
                    Startup=Math.Max(0,Math.Min(Seconds*.95,firstTime-firstFraction*(Seconds-firstTime)/(Fraction-firstFraction)));
                if(Fraction==1)clock.Stop();
            }
            internal double Left(double expected,double startup){
                if(Fraction>=1||expected<=0)return 0;
                double elapsed=clock.Elapsed.TotalSeconds;
                if(Fraction==0)return Math.Max(0,expected-elapsed);
                // During warm-up there is no useful rate. Delay adaptation until a
                // few windows have completed, then use measured processing speed.
                double prior=expected-startup;
                double live=(Seconds-Startup)/Fraction;
                double mix=Math.Max(0,Math.Min(1,(Fraction-firstFraction-.15)*4));
                double total=prior*(1-mix)+live*mix;
                return Math.Max(0,total*(1-Fraction)-(elapsed-Seconds));
            }
        }
        readonly object sync=new object();
        readonly string root,model;
        readonly bool speakers,parallel;
        readonly IProgress<ProgressUpdate> target;
        readonly Phase voices=new Phase();
        Phase speech=new Phase();
        TimeEstimate estimate;
        internal readonly double AudioSeconds;
        internal double SpeechSeconds {get{return speech.Seconds;}}
        internal double VoiceSeconds {get{return voices.Seconds;}}
        internal double StartupSeconds {get{return speech.Startup;}}

        internal ProcessingProgress(IProgress<ProgressUpdate> sink,string folder,string id,bool separate,bool gpu,double audio){
            target=sink;root=folder;model=id;speakers=separate;AudioSeconds=audio;
            parallel=separate && gpu && Environment.ProcessorCount>=6;
            estimate=DeviceChoice.Estimate(root,model,speakers,gpu,audio);
        }
        public void Report(ProgressUpdate p){
            lock(sync){
                if(p.Stage=="Повтор" && p.Percent==0){
                    speech=new Phase();
                    estimate=DeviceChoice.Estimate(root,model,speakers,false,AudioSeconds);
                }
                if(p.Stage=="Текст"||p.Stage=="Повтор")speech.Advance(p.Percent);
                else if(p.Stage=="Голоса")voices.Advance(p.Percent);
                double work=estimate.Speech+estimate.Voices;
                if(work>0){
                    double ratio=(speech.Fraction*estimate.Speech+voices.Fraction*estimate.Voices)/work;
                    p.Overall=5+93*ratio;
                    double speechLeft=speech.Left(estimate.Speech,estimate.Startup);
                    double voiceLeft=voices.Left(estimate.Voices,0);
                    double left=parallel?Math.Max(speechLeft,voiceLeft):speechLeft+voiceLeft;
                    p.Remaining=left>0?Math.Ceiling(left):-1;
                }
                if(target!=null)target.Report(p);
            }
        }
    }

    internal static class Forecast
    {
        // PKEY_Media_Duration is VT_UI8 in 100 ns units. Only request the
        // read-only handler for a known local media type, never a URL or shell link.
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        struct PropertyKey {internal Guid Format;internal uint Index;}
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct PropertyValue {
            [FieldOffset(0)]internal ushort Type;
            [FieldOffset(8)]internal ulong Ticks;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore {
            void GetCount(out uint count);
            void GetAt(uint index,out PropertyKey key);
            void GetValue(ref PropertyKey key,out PropertyValue value);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int SHGetPropertyStoreFromParsingName(string path,IntPtr context,uint flags,ref Guid iid,out IPropertyStore store);
        [DllImport("ole32.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int PropVariantClear(ref PropertyValue value);
        static double MediaSeconds(string path){
            var key=new PropertyKey{Format=new Guid("64440490-4C8B-11D1-8B70-080036B11A03"),Index=3};
            var iid=typeof(IPropertyStore).GUID;
            IPropertyStore store;
            if(SHGetPropertyStoreFromParsingName(path,IntPtr.Zero,1,ref iid,out store)<0 || store==null)return 0;
            var value=new PropertyValue();
            try{
                store.GetValue(ref key,out value);
                return value.Type==21 && value.Ticks<Int64.MaxValue?value.Ticks/(double)TimeSpan.TicksPerSecond:0;
            }finally{
                PropVariantClear(ref value);
                Marshal.ReleaseComObject(store);
            }
        }
        internal static double PcmSeconds(string path,CancellationToken cancel){
            using(var file=File.OpenRead(path))
            using(var reader=new BinaryReader(file)){
                if(file.Length<44 || reader.ReadUInt32()!=0x46464952)return 0; // RIFF
                file.Position=8;
                if(reader.ReadUInt32()!=0x45564157)return 0; // WAVE
                uint bytesPerSecond=0;
                for(int block=0;block<256 && file.Position+8<=file.Length;block++){
                    cancel.ThrowIfCancellationRequested();
                    uint tag=reader.ReadUInt32();
                    long size=reader.ReadUInt32(),start=file.Position;
                    if(size>file.Length-start)return 0;
                    if(tag==0x20746d66 && size>=16){
                        int format=reader.ReadUInt16();
                        if(format!=1 && format!=3 && format!=65534)return 0;
                        file.Position=start+8;
                        bytesPerSecond=reader.ReadUInt32();
                    }
                    if(tag==0x61746164 && bytesPerSecond>0)return size/(double)bytesPerSecond;
                    file.Position=start+size+(size&1);
                }
            }
            return 0;
        }
        // A raw ADTS file can have variable bitrate. Windows often estimates
        // its duration from the first packets. Count samples in complete frames.
        internal static double AdtsSeconds(string path,CancellationToken cancel){
            int[] frequencies={96000,88200,64000,48000,44100,32000,24000,22050,16000,12000,11025,8000,7350};
            using(var file=new BufferedStream(File.OpenRead(path),65536)){
                if(file.Length>256L*1024*1024)return 0;
                var header=new byte[7];
                var payload=new byte[8192];
                double seconds=0;
                while(file.Position<file.Length){
                    cancel.ThrowIfCancellationRequested();
                    if(file.Read(header,0,7)!=7||header[0]!=255||(header[1]&246)!=240)return 0;
                    int index=(header[2]>>2)&15;
                    int length=((header[3]&3)<<11)+(header[4]<<3)+(header[5]>>5);
                    if(index>=frequencies.Length||length<7||file.Read(payload,0,length-7)!=length-7)return 0;
                    seconds+=1024d*((header[6]&3)+1)/frequencies[index];
                }
                return seconds;
            }
        }
        internal static Task<double> ProbeAsync(string root,string path,CancellationToken cancel){
            return Task.Run(async delegate{
                cancel.ThrowIfCancellationRequested();
                try{
                    if(String.IsNullOrWhiteSpace(path))return 0d;
                    path=Path.GetFullPath(path);
                    if(!Regex.IsMatch(path,@"^[A-Za-z]:[\\/]")||!File.Exists(path))return 0d;
                    string ext=Path.GetExtension(path).ToLowerInvariant();
                    if(ext==".aac"){
                        double adts=AdtsSeconds(path,cancel);
                        if(adts>0)return adts;
                    }
                    if(ext==".wav"){
                        double pcm=PcmSeconds(path,cancel);
                        if(pcm>0)return pcm;
                    }
                    if(Regex.IsMatch(ext,@"^\.(mp4|mkv|mov|avi|webm|m4v|wmv|mp3|wav|m4a|aac|flac|ogg|opus|wma|mpeg|mpg|ts)$")){
                        double seconds=0;
                        try{seconds=MediaSeconds(path);}
                        catch(COMException){}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
                        cancel.ThrowIfCancellationRequested();
                        if(seconds>0)return seconds;
                    }else return 0d;
                    return await new Transcriber(root).ProbeWithFfmpeg(path,cancel).ConfigureAwait(false);
                }catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();}
                catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                catch(NotSupportedException){}catch(InvalidOperationException){}
                return 0d;
            },cancel);
        }
    }
}
