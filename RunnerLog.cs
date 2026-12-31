using System.Text;
partial class Manager{
 // Never replay a previous session. Read only new bytes in known runner logs.
 sealed class RunnerLog{
  readonly Dictionary<string,long> offsets=new(Paths);
  public RunnerLog(string exe){
   var root=Path.GetDirectoryName(exe)!;
   foreach(var folder in new[]{root,Path.Combine(root,"logs")})
    foreach(var name in new[]{Path.GetFileNameWithoutExtension(exe),"runner","game","fps","stdout","latest"}){
     var path=Path.Combine(folder,name+".log");
     try{Guard(path);offsets[path]=File.Exists(path)?new FileInfo(path).Length:0;}catch(IOException){}catch(UnauthorizedAccessException){}
    }
  }
  public double Read(){
   double reading=0;
   foreach(var (path,offset) in offsets){
    if(!File.Exists(path))continue;
    try{
     Guard(path);
     using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
     long length=stream.Length;if(offset==length)continue;
     stream.Position=Math.Max(length<offset?0:offset,length-32768);
     var bytes=new byte[length-stream.Position];int n=stream.Read(bytes);
     int end=Array.LastIndexOf(bytes,(byte)'\n',n-1,n)+1;
     offsets[path]=end>0?stream.Position-n+end:stream.Position-n;
     if(end==0)continue;
     foreach(var line in Encoding.UTF8.GetString(bytes,0,end).Split('\n').Reverse().Take(100)){
      if(line.Length>1024||Regex.IsMatch(line,@"(?i)limit|target|config|\bcap\b|maxfps|locked|desired"))continue;
      if(TitleRate(line) is >0 and var rate){reading=rate;break;}
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return reading;
  }
 }
}
