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
 // Embedded in the executable. Never trust a manifest from the user's working directory.
 static readonly Dictionary<string,string> Trusted=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
  {"bin/whisper-cli.exe","331dba46d6427105d2b802cdbc7eae916ea1c5abf9b0d3b5cfe460d8db8e4366"},
  {"bin/whisper.dll","034396d75bb5720c1851674ff64a96192b58f6927b68d334ebd254ce6cad9674"},
  {"bin/ggml-base.dll","bede0d6b2d387236ecd2b5dd676d51c8984b5b6e0ae461a12174e9c01345c5f0"},
  {"bin/ggml-cpu-alderlake.dll","d8f5c56ea490394eeae8b271650f2647aecd039a542d6df9e0140726e62a4603"},
  {"bin/ggml-cpu-cannonlake.dll","74127b40abd4f595d9db6af0fa313a02e18ff42fc228bfa05281e7c788dd4507"},
  {"bin/ggml-cpu-cascadelake.dll","4b11c427b844eeac87529af9a8d94b35aad2024666beb2a35e59fe3077e4b81e"},
  {"bin/ggml-cpu-haswell.dll","1306b1014c8118d27234d8ddc0e66ced1f8c8476bf85071595fd182ea9b7263b"},
  {"bin/ggml-cpu-icelake.dll","2b4dc4c66e7d8fe2807283816e9cf3b7f7d0556f59df34069871e37eab8aed40"},
  {"bin/ggml-cpu-sandybridge.dll","04edbdebc01a1d421062a960881a4f34d520d99693999518243f332406444c6e"},
  {"bin/ggml-cpu-skylakex.dll","1774714cf93621406ff35344b54715619a83242ae3e331e44d98a3b35ce801be"},
  {"bin/ggml-cpu-sse42.dll","f060318772c4c2dbac312bbfff6ea700b85dbc502bb38585a7186d06d549301a"},
  {"bin/ggml-cpu-x64.dll","4b4b05caba40d4309b5d710ef74c59ba190516b8489f27bdb1ba11ae33c6e9d3"},
  {"bin/ggml.dll","31fe18616d872af9b6134b47a6dff8072ae4ecbe5df0273f4f8dc36766c9db8e"},
  {"fonts/MeetingUI-Display.ttf","155d51091723cfa3ea796974c53b281cf2761722458cafeb56ae15a6b1c3aaaa"},
  {"fonts/MeetingUI-Bold.ttf","0f2623ec8fc9540153f9dcb65410f036179654c88d45e5dfa2290eaa8e711849"},
  {"fonts/MeetingUI-Regular.ttf","572a378ea6b37e40bde2f34aca4fe10b25b393f6900f9fc9e51aab71e2366f71"},
  {"bin/ffmpeg.exe","3256173f3f8bffd7df12227c68adf68025edb1832273a9530688a7bb1ed8edec"},
  {"bin/onnxruntime_providers_shared.dll","ba645bf03bd60df622cf27d6111d1359506a90d0e3b5558f0a271f0b560cf97c"},
  {"bin/onnxruntime.dll","b9dba35ec85d49c0186332c19a01601ae598ede701b79dcc70de50d4dba36fa6"},
  {"bin/sherpa-onnx-offline-speaker-diarization.exe","2d54729dd81beee32b49d6cd285d829594cdd35a0a55fd472a3a79c25bca7874"},
  {"models/model.onnx","220ad67ca923bef2fa91f2390c786097bf305bceb5e261d4af67b38e938e1079"},
  {"models/nemo_en_titanet_small.onnx","ad4a1802485d8b34c722d2a9d04249662f2ece5d28a7a039063ca22f515a789e"},

 };
 internal static void CheckFolders(string root){
  CheckPath(root);
  foreach(string name in new[]{"bin","models","temp","fonts"}){
   string dir=Path.Combine(root,name);
   if(Directory.Exists(dir))CheckPath(dir);
  }
 }
 internal static void CheckPath(string path){
  if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
   throw new IOException("Ссылка вместо компонента: "+Path.GetFileName(path));
 }
 internal static void Verify(string root,string relative){
  string path=Path.Combine(root,relative);
  CheckPath(Path.GetDirectoryName(path));
  CheckPath(path);
  using(var f=File.OpenRead(path))
  using(var sha=SHA256.Create()){
   string actual=BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
   if(!actual.Equals(Trusted[relative],StringComparison.OrdinalIgnoreCase))
    throw new IOException("Нарушена целостность "+relative+". Распакуйте проверенный архив в новую папку.");
  }
 }
 // Keep verified files read-only until the last child process has exited.
 internal sealed class ReadLocks : IDisposable {
  readonly List<FileStream> held=new List<FileStream>();
  internal void Hold(string path){
   CheckPath(Path.GetDirectoryName(path));
   CheckPath(path);
   held.Add(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read));
  }
  public void Dispose(){
   foreach(var file in held)file.Dispose();
   held.Clear();
  }
 }
 internal static void CheckLibraries(string root){
   foreach(string folder in new[]{root,Path.Combine(root,"bin")}){
    CheckPath(folder);
    foreach(string dll in Directory.EnumerateFiles(folder,"*.dll")){
     if(folder==root||!Trusted.ContainsKey("bin/"+Path.GetFileName(dll)))
      throw new IOException("Посторонняя библиотека: "+Path.GetFileName(dll)+". Распакуйте архив в новую папку.");
    }
   }
 }
 internal static Task CheckTools(string root,bool speakers,ReadLocks files,CancellationToken token){
  return Task.Run(delegate{
   CheckLibraries(root);
   foreach(string name in Trusted.Keys){
    token.ThrowIfCancellationRequested();
    if(name.StartsWith("fonts/"))continue;
    bool optional=name.StartsWith("bin/onnx")||name.StartsWith("bin/sherpa")||name.StartsWith("models/");
    if(optional&&!speakers&&!File.Exists(Path.Combine(root,name)))continue;
    files.Hold(Path.Combine(root,name));
    Verify(root,name);
   }
  },token);
 }
 const string Repo="https://github.com/k2-fsa/sherpa-onnx/releases/download/";
 static readonly string[][] Packages={
  new[]{"FFmpeg","https://github.com/GyanD/codexffmpeg/releases/download/9.0.2/ffmpeg-9.0.2-essentials_build.zip","60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba","bin","ffmpeg-9.0.2-essentials_build/bin/ffmpeg.exe"},
  new[]{"sherpa-onnx",Repo+"v1.12.20/sherpa-onnx-v1.12.20-win-x64-shared-no-tts.tar.bz2","C10A095DF39D10D48D97E22D9297EBD3BC12CCA80EC3BE70EB71F7A5B4A2F6C3","bin","sherpa-onnx-v1.12.20-win-x64-shared-no-tts/bin/sherpa-onnx-offline-speaker-diarization.exe","sherpa-onnx-v1.12.20-win-x64-shared-no-tts/bin/onnxruntime.dll","sherpa-onnx-v1.12.20-win-x64-shared-no-tts/bin/onnxruntime_providers_shared.dll"},
  new[]{"pyannote",Repo+"speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2","24615EE884C897D9D2BA09BB4D30DA6BB1B15E685065962DB5B02E76E4996488","models","sherpa-onnx-pyannote-segmentation-3-0/model.onnx"},
  new[]{"TitaNet",Repo+"speaker-recongition-models/nemo_en_titanet_small.onnx","AD4A1802485D8B34C722D2A9D04249662F2ECE5D28A7A039063CA22F515A789E","models","nemo_en_titanet_small.onnx"}
 };
 // Sizes of the exact SHA-256 pinned downloads, before extraction.
 internal static readonly long[] Bytes={114768076,23161059,6958444,40257283};
 internal static long MissingBytes(string root,bool speakers){
  return Packages.Take(speakers?4:1).Select((p,i)=>p.Skip(4).Any(x=>!File.Exists(Path.Combine(root,p[3],Path.GetFileName(x))))?Bytes[i]:0L).Sum();
 }
 internal static bool Missing(string root,bool speakers) {
  return Packages.Take(speakers?4:1).Any(p=>p.Skip(4).Any(x=>!File.Exists(Path.Combine(root,p[3],Path.GetFileName(x)))));
 }
 internal static async Task Ensure(string root,string job,bool speakers,DownloadPlan plan,IProgress<ProgressUpdate> progress,CancellationToken token) {
  foreach(var p in Packages.Take(speakers?4:1)){
   string dest=Path.Combine(root,p[3]);
   if(p.Skip(4).All(x=>File.Exists(Path.Combine(dest,Path.GetFileName(x))))) continue;
   Directory.CreateDirectory(dest);
   string file=Path.Combine(job,Path.GetFileName(p[1]));
   bool downloaded=false;
   try {
    ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
    using(var client=new HttpClient(new HttpClientHandler{UseCookies=false})){
     client.DefaultRequestHeaders.UserAgent.ParseAdd("MeetingText/1.4.1");
     plan.Start(p[0],Bytes[Array.IndexOf(Packages,p)]);
     using(var response=await client.GetAsync(p[1],HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
      response.EnsureSuccessStatusCode();
      using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
      using(var cancel=token.Register(()=>stream.Dispose()))
      using(var output=File.Create(file)){
       var buffer=new byte[131072]; int n;long last=0;
       while((n=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0){
        output.Write(buffer,0,n);
        if(output.Length>160000000) throw new InvalidDataException();
        if(progress!=null && output.Length-last>=524288){
         last=output.Length;
         plan.Report(last);
        }
       }
      }
     }
    }
    plan.Finish(new FileInfo(file).Length);downloaded=true;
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
