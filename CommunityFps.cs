using System.Globalization;
partial class Manager{
 record PublicRun(string Port,string Gpu,string Cpu,int Ram,double Fps);
 PublicRun[] sharedRuns=[];
 Dictionary<string,Dictionary<string,Pace>> archivedSpeeds=new(Paths);
 static string BoardPort(Source s)=>s.Repo switch{
  "DKSus17/Suspect"=>s.Family=="Suspect Classic"?"suspect":"suspect-native",
  "ClemEsBot1/vodka-continued"=>"vodka-continued","skuza/vodka"=>"vodka",
  "larp-more-better/larp-more-better"=>"larp-more-better","larpcity/larp"=>"cnf",
  "iceboerg00/larp-amd"=>"larp-amd","TrustNo1/Darner"=>"darner","ReTerryDavis/ReVIctory"=>"revictory",
  "github/readmet3xt-lab--foxhound"=>"foxhound","SandBar-developer/VIctory-SandBar"=>"victory-sandbar",
  "recompdev/tequila"=>"recompdev-tequila","wingvindev/WingVIn"=>"wingvin",
  "recklessfish/CNF-Larp"=>"larpcity-cnf","ByBogdy/victory-bogdy"=>"victory-bogdy",
  "InternalEXE/coroq"=>"coroq","gimzzy/GimzzyLarp"=>"gimzzy","VGLALALA/vodka-rdna"=>"vodka-rdna",
  "Androtim/MiniXS"=>"minixs",_=>""
 };
 static string GpuModel(string name)=>Regex.Replace(name.ToUpperInvariant(),@"\b(NVIDIA|GEFORCE|AMD|RADEON|INTEL|GRAPHICS|GPU)\b|[^A-Z0-9]","");
 static string ProcessorModel(string name)=>Regex.Match(name.ToUpperInvariant(),@"\b(?:I[3579]-?\d{4,5}[A-Z]*|RYZEN\s+[3579]\s+\d{4,5}[A-Z0-9]*|ULTRA\s+[3579]\s+\d{3}[A-Z]*)\b").Value.Replace(" ","").Replace("-","");
 static string LocalCpu(){
  try{return ProcessorModel(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","") as string??"");}
  catch{return "";}
 }
 static readonly Lazy<string> CpuName=new(LocalCpu);
 static PublicRun[] ParseSessions(string json){
  using var doc=JsonDocument.Parse(json);
  var results=new List<PublicRun>();var unique=new HashSet<string>();
  foreach(var row in doc.RootElement.GetProperty("sessions").EnumerateArray().Take(1000)){
   if(row.ValueKind!=JsonValueKind.Object||!Paths.Equals(FieldOf(row,"os"),"windows"))continue;
   double Num(string k)=>row.TryGetProperty(k,out var val)&&val.ValueKind==JsonValueKind.Number&&val.TryGetDouble(out var n)?n:0;
   var fps=Num("avg");var id=FieldOf(row,"sid");var port=FieldOf(row,"port");
   if(fps is not (>=1 and <=1000)||Num("measured")<10||port.Length is 0 or >90||id!=""&&!unique.Add(id))continue;
   if(port=="suspect"){
    string name=FieldOf(row,"name");
    if(name.Contains("Native",StringComparison.OrdinalIgnoreCase))port="suspect-native";
    else if(!name.Contains("Classic",StringComparison.OrdinalIgnoreCase))continue;
   }
   var machine=FieldOf(row,"machine");
   if(machine.Length>500)continue;
   var pieces=Regex.Split(machine,@"\s+[·•|/]\s+");
   var gpu=pieces.Length>1?GpuModel(pieces[0]):"";
   int.TryParse(Regex.Match(machine,@"\b(\d{1,4})\s*GB\s*$",RegexOptions.IgnoreCase).Groups[1].Value,out int ram);
   results.Add(new(port,gpu,ProcessorModel(machine),ram,fps));
  }
  return results.ToArray();
 }
 static string SessionEstimate(IEnumerable<PublicRun> input,string port,Adapter? card,string cpu,double ram){
  if(port=="")return "";
  var rows=input.Where(x=>Paths.Equals(port,x.Port)).ToArray();
  if(rows.Length==0)return "";
  var gpu=GpuModel(card?.Name??"");
  var model=rows.Where(x=>gpu.Length>=4&&gpu.Any(char.IsDigit)&&x.Gpu==gpu).ToArray();
  var similar=model.Where(x=>cpu!=""&&cpu==x.Cpu&&ram>0&&x.Ram>0&&Math.Abs(x.Ram-ram)<=Math.Max(2,ram*.25)).ToArray();
  var used=similar.Length>0?similar:model.Length>0?model:rows;
  var match=similar.Length>0?"Similar PC estimate":model.Length>0?"Same GPU model":"All Windows PCs";
  return $"Community sessions  /  {used.Average(x=>x.Fps):0.#} FPS  ·  {match} (n={used.Length})";
 }
 async Task RefreshGameplay(){
  try{
   using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
   var json=await Http.GetStringAsync("https://vice.kirbybirdies.com/api/sessions?limit=200",stop.Token);
   sharedRuns=await Task.Run(()=>ParseSessions(json));
  }catch(Exception ex){sharedRuns=[];Say("Community FPS sessions unavailable / "+ex.Message);}
 }
 static Dictionary<string,Dictionary<string,Pace>> HistoricalPaces(string json){
  using var data=JsonDocument.Parse(json);
  var output=new Dictionary<string,Dictionary<string,Pace>>(Paths);
  foreach(var item in data.RootElement.GetProperty("builds").EnumerateObject()){
   if(item.Value.ValueKind!=JsonValueKind.Object||FieldOf(item.Value,"status")!="retired")continue;
   var speeds=ReadPaces(item.Value);
   if(speeds.Count>0)output[item.Name]=speeds;
  }
  return output;
 }
}
