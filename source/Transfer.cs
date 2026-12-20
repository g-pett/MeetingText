using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace MeetingText {
 // Only called with pinned URLs, byte lengths and SHA-256 from the application.
 internal static class Transfer {
  const int Chunk=8388608;
  const int Workers=4;
  sealed class NoRanges : Exception {}
  internal static async Task Fetch(string root,string url,string hash,long size,string destination,DownloadPlan plan,CancellationToken cancel){
   ServicePointManager.DefaultConnectionLimit=Math.Max(Workers,ServicePointManager.DefaultConnectionLimit);
   ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
   string cache=Path.Combine(root,"temp","downloads");
   Directory.CreateDirectory(cache);
   Components.CheckPath(Path.GetDirectoryName(cache));
   Components.CheckPath(cache);
   string key=Path.Combine(cache,hash.ToLowerInvariant());
   using(var guard=new FileStream(key+".lock",FileMode.OpenOrCreate,FileAccess.Read,FileShare.None))
   using(var client=new HttpClient(new HttpClientHandler{UseCookies=false})){
    client.Timeout=TimeSpan.FromSeconds(60);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("MeetingText/"+Release.Current.ToString(3));
    int count=(int)((size+Chunk-1)/Chunk);
    var paths=Enumerable.Range(0,count).Select(i=>key+"."+i+".part").ToArray();
    long[] done=new long[count];
    object sync=new object();
    Action<int,long> report=(i,n)=>{lock(sync){done[i]=n;plan.Report(done.Sum());}};
    for(int i=0;i<count;i++){
     if(!File.Exists(paths[i]))continue;
     Components.CheckPath(paths[i]);
     long len=new FileInfo(paths[i]).Length;
     if(len==Math.Min(Chunk,size-(long)i*Chunk))done[i]=len;
     else File.Delete(paths[i]);
    }
    plan.Resume(done.Sum());
    bool fallback=false;
    using(var group=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
     int next=-1;
     Func<Task> worker=async delegate{
      try{
       while(true){
        int i=Interlocked.Increment(ref next);
        if(i>=count)return;
        if(done[i]!=0)continue;
        long from=(long)i*Chunk;
        await Part(client,url,paths[i],from,Math.Min(size,from+Chunk)-1,size,true,n=>report(i,n),group.Token).ConfigureAwait(false);
       }
      }catch{group.Cancel();throw;}
     };
     var all=Task.WhenAll(Enumerable.Range(0,Math.Min(Workers,count)).Select(i=>worker()));
     try{await all.ConfigureAwait(false);}
     catch(NoRanges){fallback=true;}
    }
    cancel.ThrowIfCancellationRequested();
    if(fallback){
     plan.Resume(0);
     await Part(client,url,destination,0,size-1,size,false,plan.Report,cancel).ConfigureAwait(false);
    }else{
     using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true)){
      foreach(string part in paths){
       Components.CheckPath(part);
       using(var input=File.OpenRead(part))await input.CopyToAsync(output,131072,cancel).ConfigureAwait(false);
      }
     }
    }
    bool valid=await Task.Run(delegate{
     using(var sha=SHA256.Create())using(var stream=File.OpenRead(destination))
      return stream.Length==size && BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").Equals(hash,StringComparison.OrdinalIgnoreCase);
    },cancel).ConfigureAwait(false);
    foreach(string part in paths)File.Delete(part);
    if(!valid)throw new InvalidDataException("Ошибка SHA-256. Повторите загрузку.");
    plan.Finish(size);
   }
  }
  static async Task Part(HttpClient client,string url,string path,long from,long to,long size,bool ranged,Action<long> report,CancellationToken token){
   for(int attempt=0;;attempt++){
    token.ThrowIfCancellationRequested();
    bool created=false;
    try{
     using(var request=new HttpRequestMessage(HttpMethod.Get,url)){
      if(ranged)request.Headers.Range=new RangeHeaderValue(from,to);
      using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
       if(ranged&&(response.StatusCode==HttpStatusCode.OK||(int)response.StatusCode==416))throw new NoRanges();
       response.EnsureSuccessStatusCode();
       var range=response.Content.Headers.ContentRange;
       if(ranged&&(response.StatusCode!=HttpStatusCode.PartialContent||range==null||range.Unit!="bytes"||range.From!=from||range.To!=to||range.Length!=size))throw new NoRanges();
       if(!ranged&&response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
       using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
       using(var idle=CancellationTokenSource.CreateLinkedTokenSource(token))
       using(var registration=idle.Token.Register(()=>stream.Dispose()))
       using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true)){
        created=true;
        byte[] buffer=new byte[131072];
        long received=0;
        while(true){
         idle.CancelAfter(45000);
         int n=await stream.ReadAsync(buffer,0,buffer.Length,idle.Token).ConfigureAwait(false);
         if(n==0)break;
         received+=n;
         if(received>to-from+1)throw new InvalidDataException();
         await file.WriteAsync(buffer,0,n,token).ConfigureAwait(false);
         report(received);
        }
        if(received!=to-from+1)throw new EndOfStreamException();
       }
      }
     }
     return;
    }catch(Exception e){
     token.ThrowIfCancellationRequested();
     if(attempt>=2||!(e is HttpRequestException||e is IOException||e is OperationCanceledException||e is ObjectDisposedException))throw;
     report(0);
     if(created)File.Delete(path);

    }
    await Task.Delay(1000<<attempt,token).ConfigureAwait(false);
   }
  }
 }
}
