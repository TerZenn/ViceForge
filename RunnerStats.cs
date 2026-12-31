using System.Globalization;
partial class Manager{
 record Pace(double Fps,int Reports);
 static Dictionary<string,Pace> ReadPaces(JsonElement b){
  var result=new Dictionary<string,Pace>(Paths);
  JsonElement Child(JsonElement x,string k)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(k,out var v)?v:default;
  double Num(JsonElement x,string k)=>Child(x,k) is {ValueKind:JsonValueKind.Number} n&&n.TryGetDouble(out double f)?f:0;
  void Add(string label,JsonElement row,bool filtered=false){
   double n=Num(row,filtered?"testers":"reports"),fps=Num(filtered?Child(row,"gta"):row,"fps");
   if(n is >=1 and <=10000000&&fps is >=1 and <=1000)result[label]=new(fps,(int)n);
  }
  foreach(var gpu in new[]{"NVIDIA","AMD","Intel"}){
   Add(gpu+" + Windows",Child(Child(b,"filters"),gpu+"+Windows"),true);
   Add(gpu,Child(Child(b,"byVendor"),gpu));
  }
  Add("Windows",Child(Child(b,"byOs"),"Windows"));
  Add("All systems",b,true);
  return result;
 }
 record RunSample(string Id,string Version,string PC,DateTime When,string Method,long Frames,double Seconds){
  public double Average=>Frames/Seconds;
 }
 record CounterTool(string File,string Hash);
 record Metrics(List<RunSample> Runs,CounterTool? Counter=null,bool Record=true);
 static readonly string MetricsPath=Path.Combine(Path.GetDirectoryName(Settings)!,"runner-stats.json");
 static Metrics ReadMetrics(string path){
  if(File.Exists(path)&&new FileInfo(path).Length<=4000000){
   var m=JsonSerializer.Deserialize<Metrics>(File.ReadAllBytes(path));
   if(m?.Runs!=null&&m.Runs.All(r=>r!=null&&r.Seconds>=1&&r.Average is >0 and <=1001))return m;
   throw new IOException("Invalid runner history.");
  }
  return new([]);
 }
 Metrics? metrics;
 Metrics HistoryData{
  get{
   if(metrics==null)try{metrics=ReadMetrics(MetricsPath);}catch(Exception ex){metrics=new([]);Say("Runner history unavailable / "+ex.Message);}
   return metrics;
  }
 }
 static void WriteMetrics(string path,Metrics data){
  Guard(path);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
  var temp=path+"."+Guid.NewGuid().ToString("N");
  try{File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(data));File.Move(temp,path,true);}
  finally{File.Delete(temp);}
 }
 bool KeepMetrics(Metrics m){
  try{WriteMetrics(MetricsPath,m);metrics=m;return true;}
  catch(Exception ex){Say("Could not save runner stats / "+ex.Message);return false;}
 }
 static string RunId(Profile p)=>ImageKey(Identity(p).ToUpperInvariant());
 static string Rig(PcHardware pc)=>ImageKey(pc.Summary+"|"+Environment.ProcessorCount);
 static double MeanFps(IEnumerable<RunSample> samples)=>samples.Sum(x=>(double)x.Frames)/samples.Sum(x=>x.Seconds);
 static string Prediction(PcHardware pc,HardwareRule? rule,Dictionary<string,Pace>? speeds,RunSample[] own){
  if(own.Length>0)return $"This PC  /  {MeanFps(own):0.#} FPS average  ·  {own.Length} recorded session(s)";
  var gpu=pc.Cards.Where(g=>rule?.Vendors==null||rule.Vendors.Contains(g.Vendor)).OrderByDescending(g=>g.Memory).FirstOrDefault()?.Vendor;
  foreach(var key in new[]{gpu+" + Windows",gpu??"","Windows","All systems"})
   if(speeds?.TryGetValue(key,out var v)==true)return $"{v.Fps:0.#} FPS  ·  {key} (n={v.Reports})";
  return "FPS estimate unavailable";
 }
 string CardSpeed(Profile? p,string version,Source? source,HardwareRule? rule,RaceResult? reports){
  var pc=ThisPC.Value;
  var own=p==null?[]:HistoryData.Runs.Where(r=>r.Id==RunId(p)&&r.PC==Rig(pc)&&r.Version==version).ToArray();
  List<string> lines=[];
  if(own.Length>0)lines.Add(Prediction(pc,rule,null,own));
  if(source!=null){
   var port=BoardPort(source);
   var card=pc.Cards.Where(c=>rule?.Vendors==null||rule.Vendors.Contains(c.Vendor)).OrderByDescending(c=>c.Memory).FirstOrDefault();
   var sessions=SessionEstimate(sharedRuns,port,card,CpuName.Value,pc.Ram);
   if(sessions!="")lines.Add(sessions);
   var speeds=reports?.Speeds??archivedSpeeds.GetValueOrDefault(port);
   if(speeds?.Count>0){
    var extra=source.Repo=="DKSus17/Suspect"?" (variant unspecified)":reports==null?" (historical)":"";
    lines.Add("Portwatch"+extra+"  /  "+Prediction(pc,rule,speeds,[]));
   }
  }
  return lines.Count==0?"FPS estimate unavailable":string.Join("\n",lines);
 }
 static double TitleRate(string title){
  var m=Regex.Match(title,@"(?i)(?:\bFPS\s*[:=]\s*(?<r>\d{1,4}(?:[.,]\d+)?)|(?<![\d.,])(?<r>\d{1,4}(?:[.,]\d+)?)\s*FPS\b)");
  return double.TryParse(m.Groups["r"].Value.Replace(',','.'),CultureInfo.InvariantCulture,out double f)&&f is >=1 and <=1000?f:0;
 }
 // Track each swap chain independently. Prefer the chain with the most frames.
 class PresentStream(int pid){
  int id=-1,ms=-1,chain=-1;
  readonly Dictionary<string,(long frames,double seconds)> counts=[];
  public void Accept(string line){
   var fields=line.Split(',');
   if(line.StartsWith("Application,",StringComparison.OrdinalIgnoreCase)){
    id=Array.IndexOf(fields,"ProcessID");ms=Array.IndexOf(fields,"MsBetweenPresents");chain=Array.IndexOf(fields,"SwapChainAddress");return;
   }
   if(id<0||ms<0||chain<0||fields.Length<=Math.Max(id,Math.Max(ms,chain))||
     !int.TryParse(fields[id],out var n)||n!=pid||!double.TryParse(fields[ms],CultureInfo.InvariantCulture,out var delta)||delta is not (>=1 and <=60000))return;
   var key=fields[chain];if(!counts.ContainsKey(key)&&counts.Count>=128)return;
   var v=counts.GetValueOrDefault(key);counts[key]=(v.frames+1,v.seconds+delta/1000);
  }
  public (long frames,double seconds) Best=>counts.Values.OrderByDescending(x=>x.frames).FirstOrDefault();
 }
 static async Task<(long frames,double seconds)> PresentRate(CounterTool tool,int pid,CancellationToken token){
  Guard(tool.File);
  using var hold=File.Open(tool.File,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(Convert.ToHexString(SHA256.HashData(hold))!=tool.Hash)throw new IOException("Counter changed. Select the trusted executable again.");
  var info=new ProcessStartInfo(tool.File,$"--process_id {pid} --session_name VF{Guid.NewGuid():N} --output_stdout --no_console_stats --terminate_on_proc_exit --v1_metrics"){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(tool.File)!
  };
  using var child=Process.Start(info)??throw new IOException("Frame counter did not start.");
  var csv=new PresentStream(pid);
  try{
   while(await child.StandardOutput.ReadLineAsync(token) is string line)csv.Accept(line);
  }catch(OperationCanceledException){}
  finally{if(!child.HasExited)child.Kill();}
  return csv.Best;
 }
 readonly Dictionary<string,CancellationTokenSource> watches=new();
 static Process? FindGame(string path,DateTime since){
  Process? found=null;
  foreach(var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))){
   try{if(found==null&&proc.StartTime.ToUniversalTime()>=since&&Paths.Equals(proc.MainModule?.FileName,path))found=proc;}
   catch{}
   if(found!=proc)proc.Dispose();
  }
  return found;
 }
 static async Task<(long frames,double seconds,string method)> Observe(string path,int front,DateTime since,CounterTool? tool,CancellationToken token,Action<string> log){
  int grace=60;
  while(grace>0){
   using var game=FindGame(path,since);
   if(game!=null){
    using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
    double frames=0;int samples=0;int fromLog=0;
    var readings=new RunnerLog(path);
    async Task<(long frames,double seconds)> Capture(){
     try{return await PresentRate(tool!,game.Id,stop.Token);}
     catch(Exception ex){log("PresentMon unavailable / "+ex.Message);return default;}
    }
    Task<(long frames,double seconds)>? capture=null;
    try{
     for(int i=0;!game.HasExited;i++){
      await Task.Delay(1000,token);game.Refresh();
      if(game.HasExited)break;
      var logged=readings.Read();
      if(i<15)continue;
      if(tool!=null&&capture==null)capture=Capture();
      var fps=TitleRate(game.MainWindowTitle);
      if(fps==0&&logged>0){fps=logged;fromLog++;}
      if(fps>0){frames+=fps;samples++;}
     }
    }finally{
     if(capture!=null&&!capture.IsCompleted)await Task.WhenAny(capture,Task.Delay(1500));
     stop.Cancel();
    }
    if(capture!=null){
     var data=await capture;
     if(data.seconds>=5)return(data.frames,data.seconds,"PresentMon");
     log("PresentMon returned too few frames. Check counter permissions. Trying window readings.");
    }
    return((long)Math.Round(frames),samples,fromLog==0?"Window":fromLog==samples?"Runner log":"Window + log");
   }
   try{using var app=Process.GetProcessById(front);if(app.HasExited)grace--;}catch(ArgumentException){grace--;}
   await Task.Delay(1000,token);
  }
  return default;
 }
 async void WatchRun(Profile p,int pid,DateTime since){
  var id=RunId(p);
  if(!HistoryData.Record||watches.ContainsKey(id))return;
  using var cancel=new CancellationTokenSource();watches[id]=cancel;
  void End(object? sender,EventArgs args)=>cancel.Cancel();
  Closed+=End;
  try{
   var pc=Rig(ThisPC.Value);var version=Identify(p).version;
   var path=Path.Combine(p.Runner,Profile.Frontends.GetValueOrDefault(Path.GetFileName(p.Exe),Path.GetFileName(p.Exe)));
   var tool=HistoryData.Counter;
   var result=await Task.Run(()=>Observe(path,pid,since,tool,cancel.Token,s=>Dispatcher.InvokeAsync(()=>Say(s))));
   if(cancel.IsCancellationRequested)return;
   if(result.seconds<5){Say("No FPS recorded / Keep the game open for 21+ seconds. If no FPS is reported, see Stats & controls.");return;}
   var row=new RunSample(id,version,pc,DateTime.UtcNow,result.method,result.frames,result.seconds);
   if(KeepMetrics(HistoryData with{Runs=HistoryData.Runs.Prepend(row).GroupBy(x=>x.Id).SelectMany(g=>g.Take(20)).Take(2000).ToList()})){
    Say($"{p.Family} / {row.Average:0.#} FPS average ({result.method})");RenderBuilds();
   }
  }catch(OperationCanceledException){}catch(Exception ex){Say("Runner stats / "+ex.Message);}
  finally{Closed-=End;watches.Remove(id);}
 }
}
