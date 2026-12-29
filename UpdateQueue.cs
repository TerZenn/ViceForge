partial class Manager {
 static bool Updatable(Item item)=>Supported(item.Repo)&&(!item.Core||Paths.Equals(Path.GetFileName(item.Key),"vise_core.dll"));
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
  SelectedUpdate.IsEnabled=!online&&selection!=null&&Updatable(selection);
  var count=UpdateQueue().Count;
  AllUpdates.Content=count==0?"Update all":$"Update all ({count})";
  AllUpdates.IsEnabled=profile!=null&&installed.Any(Updatable);
 }
 async Task ReviewOne(Item target,bool batch=false){
  if(online||!installed.Contains(target)||!Updatable(target))throw new IOException("Select a linked mod or the VISE runner.");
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
   Say($"Reviewing {attempted} of {queue.Count} / {item.DisplayName}");
   try{
    await review(item);
    var after=installed.FirstOrDefault(i=>Paths.Equals(i.Key,item.Key)&&Paths.Equals(i.Repo,item.Repo));
    if(after!=null&&Compare(oldVersion,after.Version).StartsWith("Update ")){complete++;continue;}
    Say("No version change confirmed / "+item.Name);
   }catch(Exception ex){Say(item.Name+" / "+ex.Message);}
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
  var lines=queue.Select(i=>$"{i.DisplayName}   /   {i.Version} → {i.Update[7..]}   /   {i.Repo}").ToArray();
  if(!Preview("Update all",runner.Label+"\n"+runner.Runner+"\nReview each update in turn, including mods hidden by search. You can stop after any skipped or failed update.",lines,"Start review",false,out _))return;
  await ProcessQueue(runner,queue,i=>ReviewOne(i,true),()=>Confirm("This update was skipped or could not be confirmed. Continue with the remaining updates?"));
  UpdateControls();
 });
}
