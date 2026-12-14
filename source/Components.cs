using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.IO.Compression;
using System.Collections.Generic;
using System.Text;
using ICSharpCode.SharpZipLib.BZip2;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Linq;
namespace MeetingText {
internal static class Components {
 const string Repo="https://github.com/k2-fsa/sherpa-onnx/releases/download/";
 static readonly string[][] Packages={
  new[]{"FFmpeg","https://github.com/GyanD/codexffmpeg/releases/download/9.0.2/ffmpeg-9.0.2-essentials_build.zip","60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba","bin","ffmpeg-9.0.2-essentials_build/bin/ffmpeg.exe"},
  new[]{"sherpa-onnx",Repo+"v1.12.20/sherpa-onnx-v1.12.20-win-x64-shared-no-tts.tar.bz2","C10A095DF39D10D48D97E22D9297EBD3BC12CCA80EC3BE70EB71F7A5B4A2F6C3","bin","sherpa-onnx-v1.12.20-win-x64-shared-no-tts/bin/sherpa-onnx-offline-speaker-diarization.exe","sherpa-onnx-v1.12.20-win-x64-shared-no-tts/bin/onnxruntime.dll","sherpa-onnx-v1.12.20-win-x64-shared-no-tts/bin/onnxruntime_providers_shared.dll"},
  new[]{"pyannote",Repo+"speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2","24615EE884C897D9D2BA09BB4D30DA6BB1B15E685065962DB5B02E76E4996488","models","sherpa-onnx-pyannote-segmentation-3-0/model.onnx"},
  new[]{"TitaNet",Repo+"speaker-recongition-models/nemo_en_titanet_small.onnx","AD4A1802485D8B34C722D2A9D04249662F2ECE5D28A7A039063CA22F515A789E","models","nemo_en_titanet_small.onnx"}
 };
 internal static bool Missing(string root,bool speakers) {
  return Packages.Take(speakers?4:1).Any(p=>p.Skip(4).Any(x=>!File.Exists(Path.Combine(root,p[3],Path.GetFileName(x)))));
 }
 internal static async Task Ensure(string root,string job,bool speakers,IProgress<ProgressUpdate> progress,CancellationToken token) {
  foreach(var p in Packages.Take(speakers?4:1)){
   string dest=Path.Combine(root,p[3]);
   if(p.Skip(4).All(x=>File.Exists(Path.Combine(dest,Path.GetFileName(x))))) continue;
   Directory.CreateDirectory(dest);
   string file=Path.Combine(job,Path.GetFileName(p[1]));
   bool downloaded=false;
   try {
    ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
    using(var client=new HttpClient()){
     client.DefaultRequestHeaders.UserAgent.ParseAdd("MeetingText/1.2.0");
     if(progress!=null) progress.Report(new ProgressUpdate{Stage="Загрузка",Percent=-1,Message="Загрузка с GitHub • "+p[0]});
     using(var response=await client.GetAsync(p[1],HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
      response.EnsureSuccessStatusCode();
      using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
      using(var cancel=token.Register(()=>stream.Dispose()))
      using(var output=File.Create(file)){
       var buffer=new byte[131072]; int n;long last=0;
       while((n=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0){
        output.Write(buffer,0,n);
        if(output.Length>160000000) throw new InvalidDataException();
        if(progress!=null && output.Length-last>=1048576){
         last=output.Length;
         progress.Report(new ProgressUpdate{Stage="Загрузка",Percent=-1,Message=p[0]+" • "+last/1048576+" МБ"});
        }
       }
      }
     }
    }
    downloaded=true;
    if(progress!=null) progress.Report(new ProgressUpdate{Stage="Проверка",Percent=-1,Message="Проверка и распаковка • "+p[0]});
    await Task.Run(()=>Install(file,dest,p,token),token).ConfigureAwait(false);
   }catch(Exception ex){
    token.ThrowIfCancellationRequested();
    string reason=downloaded ? "Не удалось распаковать или сохранить "+p[0]+". " : "Не удалось загрузить "+p[0]+". ";
    string hint=p[0]=="FFmpeg" ? "" : " Для обычной расшифровки снимите галочку «Разделять по говорящим».";
    throw new IOException(reason+ex.Message+hint,ex);
   }
  }
 }
 static void Install(string file,string dest,string[] p,CancellationToken token) {
  using(var sha=SHA256.Create()) using(var s=File.OpenRead(file))
   if(!string.Equals(BitConverter.ToString(sha.ComputeHash(s)).Replace("-",""),p[2],StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Ошибка SHA256.");
  // Only process pinned archives after SHA256 verification. Archive names
  // are matched exactly, and never used as destination paths.
  string dir=Path.GetDirectoryName(file);
  var wanted=new HashSet<string>(p.Skip(4),StringComparer.Ordinal);
  if(file.EndsWith(".zip")){
   using(var stream=File.OpenRead(file))
   using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
    foreach(string name in wanted){
     var entry=zip.GetEntry(name);
     if(entry==null) throw new InvalidDataException("Нет файла "+name);
     using(var input=entry.Open())
     using(var output=File.Create(Path.Combine(dir,Path.GetFileName(name))))
      Transfer(input,output,entry.Length,token);
    }
   }
  } else if(file.EndsWith(".tar.bz2")){
   using(var stream=File.OpenRead(file))
   using(var tar=new BZip2InputStream(stream)){
    byte[] header=new byte[512];
    while(wanted.Count>0){
     int pos=0;
     while(pos<header.Length){
      token.ThrowIfCancellationRequested();
      int read=tar.Read(header,pos,header.Length-pos);
      if(read==0) throw new EndOfStreamException();
      pos+=read;
     }
     if(header[0]==0) throw new InvalidDataException("Нет файла "+wanted.First());
     string name=Encoding.ASCII.GetString(header,0,100).TrimEnd('\0');
     string prefix=Encoding.ASCII.GetString(header,345,155).TrimEnd('\0');
     if(prefix.Length>0) name=prefix+"/"+name;
     long size=Convert.ToInt64(Encoding.ASCII.GetString(header,124,12).Trim(' ','\0'),8);
     if((header[156]==0 || header[156]=='0') && wanted.Remove(name)){
      using(var output=File.Create(Path.Combine(dir,Path.GetFileName(name))))
       Transfer(tar,output,size,token);
     } else Transfer(tar,Stream.Null,size,token);
     Transfer(tar,Stream.Null,(512-size%512)%512,token);
    }
   }
  }
  foreach(var member in p.Skip(4)){
   token.ThrowIfCancellationRequested();
   string name=Path.GetFileName(member);
   string target=Path.Combine(dest,name);
   if(!File.Exists(target)) File.Move(Path.Combine(dir,name),target);
  }
 }
 static void Transfer(Stream input,Stream output,long left,CancellationToken token){
  if(left==0) return;
  byte[] buffer=new byte[(int)Math.Min(65536,left)];
  while(left>0){
   token.ThrowIfCancellationRequested();
   int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,left));
   if(n==0) throw new EndOfStreamException("Архив обрывается раньше ожидаемого.");
   output.Write(buffer,0,n);
   left-=n;
  }
 }
}
}
