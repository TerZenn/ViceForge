partial class Manager{
 const string RaceBase="https://portwatch-vi.xyz/data/";
 record RaceResult(double Score,int Testers,bool Playable);
 Dictionary<string,RaceResult> race=new(Paths);
 static string RacePublisher(Source source)=>source.Repo switch{
  "ClemEsBot1/vodka-continued"=>"codefloe.com/ClemEsBot1/vodka-continued",
  "TrustNo1/Darner"=>"rad:z3ULDktgDAGeQZNxJa1e6gfoNzFzt@oak.radicle.garden",
  _=>source.Hub?"git.gtahub.st/"+source.Repo:source.Repo
 };
 static Dictionary<string,RaceResult> ReadRace(string community,string tracker){
  using var scores=JsonDocument.Parse(community);
  using var history=JsonDocument.Parse(tracker);
  var removed=new HashSet<string>(Paths);
  var retiredRepos=new HashSet<string>(Paths);
  foreach(var row in history.RootElement.GetProperty("nukedBuilds").EnumerateArray()){
   removed.Add(FieldOf(row,"lab"));retiredRepos.Add(FieldOf(row,"repo"));
  }
  var results=new Dictionary<string,RaceResult>(Paths);
  foreach(var pair in scores.RootElement.GetProperty("builds").EnumerateObject()){
   var b=pair.Value;
   if(b.ValueKind!=JsonValueKind.Object||removed.Contains(pair.Name)||FieldOf(b,"status")!="testing")continue;
   var repo=FieldOf(b,"repo");
   if(repo.Length is 0 or >200||retiredRepos.Contains(repo)||!b.TryGetProperty("lab",out var lab)||lab.ValueKind!=JsonValueKind.Object||
      !lab.TryGetProperty("score",out var points)||points.ValueKind!=JsonValueKind.Number||!points.TryGetDouble(out var score)||score is <0 or >100||
      !b.TryGetProperty("testers",out var testers)||testers.ValueKind!=JsonValueKind.Number||!testers.TryGetInt32(out int count)||count<0)continue;
   var item=new RaceResult(score,count,lab.TryGetProperty("playable",out var flag)&&flag.ValueKind==JsonValueKind.True);
   if(!results.TryGetValue(repo,out var prior)||prior.Testers<count)results[repo]=item;
  }
  return results;
 }
 bool CanFetch(Source s)=>Available(s)&&(s.Review==null||
  catalogOnline&&race.TryGetValue(s.Repo,out var result)&&result is {Playable:true,Testers:>=3});
 async Task RefreshRace(){
  try{
   using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
   var data=await Task.WhenAll(Http.GetStringAsync(RaceBase+"community.json",timeout.Token),Http.GetStringAsync(RaceBase+"tracker.json",timeout.Token));
   race=await Task.Run(()=>ReadRace(data[0],data[1]));
  }catch(Exception ex){race.Clear();Say("Portwatch Race unavailable / "+ex.Message);}
 }
}
