partial class Manager{
 const string RaceBase="https://portwatch-vi.xyz/data/";
 record RaceResult(double Score,int Testers,bool Playable,string[]? Filters=null){
  public string Title {get;init;}="";
  public Dictionary<string,Pace>? Speeds {get;init;}
  public bool Supports(string gpu,string os)=>Filters?.Contains(gpu!=""&&os!=""?gpu+"+"+os:gpu+os)==true;
 }
 static string[] PlayableFilters(JsonElement b){
  if(!b.TryGetProperty("filters",out var filters)||filters.ValueKind!=JsonValueKind.Object)return [];
  List<string> keys=[];
  foreach(var gpu in new[]{"","NVIDIA","AMD","Intel"})
   foreach(var os in new[]{"","Windows","Linux"}){
    var key=gpu!=""&&os!=""?gpu+"+"+os:gpu+os;
    if(key!=""&&filters.TryGetProperty(key,out var entry)&&entry.ValueKind==JsonValueKind.Object&&
       entry.TryGetProperty("lab",out var lab)&&lab.ValueKind==JsonValueKind.Object&&
       lab.TryGetProperty("playable",out var ok)&&ok.ValueKind==JsonValueKind.True)keys.Add(key);
   }
  return keys.ToArray();
 }
 Dictionary<string,RaceResult> race=new(Paths);
 static string RacePublisher(Source source)=>source.Repo switch{
  "ClemEsBot1/vodka-continued"=>"codefloe.com/ClemEsBot1/vodka-continued",
  "TrustNo1/Darner"=>"rad:z3ULDktgDAGeQZNxJa1e6gfoNzFzt",
  "InternalEXE/coroq"=>"rad:z4UZCHMaBaq3yLXwHoG1q5DXVQL5U",
  "wingvindev/WingVIn"=>"rad:z3LpR11DDTA6XyYrPfBAXGt4DGCho",
  "ByBogdy/victory-bogdy"=>"rad:zAcnoYcDAjaT2pVwiEwrtdHZ2DRk",
  _=>source.Hub?"git.gtahub.st/"+source.Repo:source.Repo
 };
 // Combine known alternate publisher IDs without changing the approved download URL.
 static string RaceKey(string repo){
  // Radicle repository IDs remain stable when the relay changes.
  if(repo.StartsWith("rad:",StringComparison.Ordinal))repo=repo.Split('@')[0];
  foreach(var s in Sources){
   var key=RacePublisher(s);
   if((s.Hub&&Paths.Equals(repo,"git.gtahub.st/"+s.Repo))||Paths.Equals(repo,s.Repo)||StringComparer.Ordinal.Equals(repo,key))return key;
  }
  return repo;
 }
 static Dictionary<string,RaceResult> ReadRace(string community,string tracker){
  using var scores=JsonDocument.Parse(community);
  using var history=JsonDocument.Parse(tracker);
  var removed=new HashSet<string>(Paths);
  var retiredRepos=new HashSet<string>(Paths);
  foreach(var row in history.RootElement.GetProperty("nukedBuilds").EnumerateArray()){
   removed.Add(FieldOf(row,"lab"));retiredRepos.Add(RaceKey(FieldOf(row,"repo")));
  }
  var results=new Dictionary<string,RaceResult>(Paths);
  foreach(var pair in scores.RootElement.GetProperty("builds").EnumerateObject()){
   var b=pair.Value;
   if(b.ValueKind!=JsonValueKind.Object||removed.Contains(pair.Name)||FieldOf(b,"status")!="testing")continue;
   var repo=FieldOf(b,"repo");
   if(repo.Length is 0 or >200||retiredRepos.Contains(RaceKey(repo))||!b.TryGetProperty("lab",out var lab)||lab.ValueKind!=JsonValueKind.Object||
      !lab.TryGetProperty("score",out var points)||points.ValueKind!=JsonValueKind.Number||!points.TryGetDouble(out var score)||score is <0 or >100||
      !b.TryGetProperty("testers",out var testers)||testers.ValueKind!=JsonValueKind.Number||!testers.TryGetInt32(out int count)||count<0)continue;
   repo=RaceKey(repo);
   var item=new RaceResult(score,count,lab.TryGetProperty("playable",out var flag)&&flag.ValueKind==JsonValueKind.True,PlayableFilters(b));
   string title=FieldOf(b,"name");
   if(!Regex.IsMatch(title,@"\A[\p{L}\p{N} ._()+-]{1,70}\z"))title="";
   if(!results.TryGetValue(repo,out var prior)||prior.Testers<count)results[repo]=item with{Speeds=ReadPaces(b),Title=title};
  }
  return results;
 }
 bool CanFetch(Source s)=>Available(s)&&(s.Review==null||catalogOnline);
 RaceResult? RaceFor(Source s)=>race.GetValueOrDefault(RacePublisher(s));
 KeyValuePair<string,RaceResult>[] TopRunners()=>race.Where(p=>p.Value.Testers>0&&p.Value.Score>0)
  .OrderByDescending(p=>p.Value.Score).ThenByDescending(p=>p.Value.Testers).ThenBy(p=>p.Key,Paths).Take(10).ToArray();
 async Task RefreshRace(){
  try{
   using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
   var data=await Task.WhenAll(Http.GetStringAsync(RaceBase+"community.json",timeout.Token),Http.GetStringAsync(RaceBase+"tracker.json",timeout.Token));
   (race,archivedSpeeds)=await Task.Run(()=>(ReadRace(data[0],data[1]),HistoricalPaces(data[0])));
  }catch(Exception ex){race.Clear();archivedSpeeds.Clear();Say("Portwatch Race unavailable / "+ex.Message);}
 }
}
