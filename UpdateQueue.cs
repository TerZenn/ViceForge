partial class Manager {
 bool BatchEligible(Profile p,Item item){
  if(item.PackageId!=""||!ConfirmedReview(p,item.Repo,item,false,null))return false;
  return Members(item).All(m=>ConfirmedHere(p,m)&&Paths.Equals(m.Repo,item.Repo)&&
   cfg.Data.TryGetValue(m.Key,out var record)&&!record.Inferred&&Paths.Equals(record.Repo,item.Repo));
 }
 static bool SingleBuild(Profile p,Asset[] assets){
  if(assets.Length!=1||AssetPriority(p,assets[0].name) is not (1 or 2))return false;
  var family=p.Family=="Vodka"?"Vodka|vise":Regex.Escape(p.Family);
  var name=assets[0].name;
  return !Regex.IsMatch(name,"vodka|vise|victory|larp|scarlett|americas|pengvin|darner|tequila",RegexOptions.IgnoreCase)||Regex.IsMatch(name,family,RegexOptions.IgnoreCase);
 }
 bool SameEntries(Profile p,Item item,List<Part> parts){
  if(!BatchEligible(p,item))return false;
  var entries=parts.Where(part=>part.Plugin).ToArray();
  return entries.All(part=>part.Previous!="")&&Members(item).Select(m=>m.Key).ToHashSet(Paths).SetEquals(entries.Select(part=>part.Key));
 }
 static bool ViseSource(string repo)=>Paths.Equals(repo,"letilav0/VISE")||Paths.Equals(repo,"aviary:vise");
 static bool ViseLoader(Item item)=>item.Core&&Paths.Equals(Path.GetFileName(item.Key),"vise_core.dll");
 static bool ViseCompanion(Item item)=>ViseSource(item.Repo)&&!ViseLoader(item);
 static bool Updatable(Item item)=>Supported(item.Repo)&&!ViseCompanion(item)&&(!item.Core||ViseLoader(item));
 bool BundledRunnerPart(Item item)=>ViseCompanion(item)&&UpdateTarget(item)!=null;
 Item? UpdateTarget(Item item){
  if(!ViseCompanion(item))return Updatable(item)?item:null;
  if(profile==null)return null;
  var core=Path.Combine(profile.Runner,"vise_core.dll");
  var matches=installed.Where(i=>ViseLoader(i)&&i.Enabled&&ViseSource(i.Repo)&&Paths.Equals(i.Key,core)).ToArray();
  return matches.Length==1?matches[0]:null;
 }
 static bool Newer(Item item)=>item.Update.StartsWith("Update ",StringComparison.Ordinal);
 List<Item> UpdateQueue(){
  var queue=new List<Item>();
  var seen=new HashSet<string>(Paths);
  foreach(var i in installed){
   if(!Updatable(i)||!Newer(i)||!seen.Add(i.Key))continue;
   var group=Members(i);
   if(group.Any(member=>!Newer(member)||!Paths.Equals(member.Repo,i.Repo)))continue;
   foreach(var member in group)seen.Add(member.Key);
   queue.Add(i);
  }
  return queue;
 }
 void UpdateControls(){
  if(SelectedUpdate==null||Rows==null)return;
  var selection=Rows.SelectedItem as Item;
  ModMenu.IsEnabled=selection!=null&&!online;
  SelectedUpdate.IsEnabled=SetupIdle&&!online&&selection!=null&&UpdateTarget(selection)!=null;
  var count=UpdateQueue().Count;
  AllUpdates.Content=count==0?"Update all":$"Update all ({count})";
  AllUpdates.IsEnabled=SetupIdle&&profile!=null&&installed.Any(Updatable);
 }
 async Task ReviewOne(Item target,bool batch=false){
  if((online&&!batch)||!installed.Contains(target))throw new IOException("Select a linked mod or the VISE runner.");
  target=UpdateTarget(target)??throw new IOException("No linked update target. Use Discover Mods to review the runner bundle.");
  if(!target.Core){
   GuardShared(target);
   if(cfg.Data.GetValueOrDefault(target.Key)?.Inferred==true&&!Confirm($"Verify that {target.Repo} is the correct source for {target.Name}. This link was inferred from the filename. Continue?"))return;
  }
  await Deploy(target.Repo,target.Core?null:target,batch?target.Version:null);
 }
 async Task ProcessQueue(Profile runner,List<Item> queue,Func<Item,Task> review,Func<bool> keepGoing){
  int complete=0,attempted=0;
  foreach(var original in queue){
   if(profile!=runner)throw new IOException("Launcher changed. Update queue stopped.");
   var now=installed.Where(i=>Paths.Equals(i.Key,original.Key)).ToList();
   if(now.Count!=1||now[0].Repo!=original.Repo||!Newer(now[0])||!Updatable(now[0]))continue;
   var item=now[0];
   var oldVersion=item.Version;
   attempted++;
   Say($"Updating {attempted} of {queue.Count} / {item.DisplayName}");
   try{
    await review(item);
    var after=installed.FirstOrDefault(i=>Paths.Equals(i.Key,item.Key)&&Paths.Equals(i.Repo,item.Repo));
    if(after!=null&&Compare(oldVersion,after.Version).StartsWith("Update ")){complete++;continue;}
    Say("No version change confirmed / "+item.Name);
   }catch(Exception ex){Say(item.Name+" / "+ex.Message);Notice(this,ex.Message,"Update blocked / "+item.DisplayName,MessageBoxButton.OK,MessageBoxImage.Warning);}
   if(attempted<queue.Count&&!keepGoing())break;
  }
  Say($"Update review finished. {complete} of {queue.Count} version changes confirmed.");
 }
 async void UpdateAll(object sender,RoutedEventArgs e)=>await Run(async()=>{
  if(online)return;
  var runner=Ready();
  if(cached||DateTime.UtcNow>=freshUntil)await Load();
  await Check();
  var queue=UpdateQueue();
  if(queue.Count==0){Say("No available updates confirmed. Check the log for unavailable sources.");return;}
  var lines=queue.Select(i=>$"{(BatchEligible(runner,i)?"Auto if matched":"Review")}   /   {i.DisplayName}   /   {i.Version} → {i.Update[7..]}   /   {i.Repo}").ToArray();
  if(!Preview("Update all",runner.Label+"\n"+runner.Runner+"\nIncludes hidden results. Confirmed mods update automatically when the build and components match. Other updates and required installers need review.\n"+(vtKey==""?"Automatic VirusTotal hash checks use keyless access.":"Flagged or unavailable VirusTotal results block installation."),lines,"Start updates",false,out _))return;
  await ProcessQueue(runner,queue,i=>ReviewOne(i,true),()=>Confirm("This update was skipped or could not be confirmed. Continue with the remaining updates?"));
  UpdateControls();
 });
}
