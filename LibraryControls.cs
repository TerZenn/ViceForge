partial class Manager {
 bool expanded;
 static string Identity(Profile p)=>p.Family+"|"+p.Dir+"|"+p.Exe;
 bool IsPreferred(Profile p)=>Paths.Equals(cfg.Preferred,Identity(p));
 void DefaultLauncher(object sender,RoutedEventArgs e){
  var prior=cfg.Preferred;
  try{
   if(profile==null)throw new IOException("Choose a launcher first.");
   cfg.Preferred=IsPreferred(profile)?"":Identity(profile);
   Save();
   DefaultButton.Content=IsPreferred(profile)?"Clear default":"Set as default";
   Say(IsPreferred(profile)?"Default launcher / "+profile.Label+" / "+profile.Dir:"Default launcher cleared.");
  }catch(Exception ex){cfg.Preferred=prior;Say(ex.Message);}
 }
 void OpenModFolder(object sender,RoutedEventArgs e){
  try{
   if(profile==null)throw new IOException("Choose a launcher first.");
   var path=!online&&Rows.SelectedItem is Item it&&installed.Contains(it)?Path.GetDirectoryName(it.PathName):profile.Roots.FirstOrDefault(Directory.Exists);
   if(path==null||!Directory.Exists(path))throw new IOException("No mod folder found for this launcher.");
   Guard(path);
   Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb="open"});
  }catch(Exception ex){Say(ex.Message);}
 }
 void SwitchComponents(object sender,RoutedEventArgs e){var key=(Rows.SelectedItem as Item)?.Key;expanded=!expanded;Display();
  if(Rows.Items.Cast<Item>().FirstOrDefault(i=>i.Key==key||!expanded&&Members(i).Any(m=>m.Key==key)) is Item match)Rows.SelectedItem=match;}
 string InstallGroup(Item item){
  var info=cfg.Data.GetValueOrDefault(item.Key);
  if(info==null||info.Inferred||info.Hash==""||!Paths.Equals(info.Hash,item.Hash))return "";
  if(!string.IsNullOrEmpty(info.Batch))return info.Batch;
  if(profile==null||info.Repo=="")return "";
  var setup=cfg.Setups.LastOrDefault(s=>s.ExitCode==0&&Paths.Equals(s.Runner,profile.Runner)&&
   Paths.Equals(s.Source,info.Repo)&&SameTag(s.Version,info.Version)&&s.Files.Any(f=>
   f.Change is "Added" or "Changed"&&Paths.Equals(f.Path,item.Key)&&Paths.Equals(f.Hash,info.Hash)));
  return setup==null?"":"setup-"+setup.When.Ticks;
 }
 List<Item> Members(Item row){
  if(row.Core||row.PackageId!=""||row.Hash=="")return [row];
  var batch=InstallGroup(row);
  if(batch!=""){
   var peers=installed.Where(i=>!i.Core&&i.PackageId==""&&i.Enabled==row.Enabled&&InstallGroup(i)==batch).ToList();
   if(peers.Count>1&&peers.DistinctBy(i=>i.Key,Paths).Count()==peers.Count)return peers;
  }
  var m=cfg.Comparisons.FirstOrDefault(x=>Paths.Equals(x.Key,row.Key));
  if(m==null)return [row];
  var entries=m.Files.Where(f=>f.Entry&&f.State=="Matched").ToList();
  if(entries.Count<2)return [row];
  var group=installed.Where(i=>!i.Core&&i.PackageId==""&&i.Enabled==row.Enabled&&
   entries.Any(f=>Paths.Equals(f.Key,i.Key)&&Paths.Equals(f.Hash,i.Hash))&&
   cfg.Comparisons.Any(x=>Paths.Equals(x.Key,i.Key)&&Paths.Equals(x.Digest,m.Digest)&&Paths.Equals(x.Repo,m.Repo)&&x.Files.SequenceEqual(m.Files))).ToList();
  return group.Contains(row)&&group.DistinctBy(x=>x.Key,Paths).Count()==group.Count?group:[row];
 }
 IEnumerable<Item> VisibleMods(){
  if(expanded)return installed;
  return installed.Where(i=>Members(i)[0]==i);
 }
 async Task ToggleGroup(Item row){
  var p=Ready();
  var moves=new List<(string From,string To,string Hash)>();
  foreach(var i in Members(row)){
   GuardShared(i);VerifyPlugin(p,i);
   var dest=i.Enabled?i.Key+".disabled":i.Key;
   Guard(dest);
   if(File.Exists(dest)||Directory.Exists(dest))throw new IOException("Destination already exists / "+dest);
   var hash=await FileHashAsync(i.PathName);
   if(!Paths.Equals(hash,i.Hash))throw new IOException("Component changed / "+i.Name);

   moves.Add((i.PathName,dest,hash));
  }
  if(!await CheckBatch(moves.Where(x=>x.From.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase)).Select(x=>(Path.GetFileName(x.To),x.Hash))))return;
  if(Ready()!=p)throw new IOException("Launcher changed.");
  var done=new Stack<(string From,string To)>();
  try{
   foreach(var move in moves){
    Guard(move.From);Guard(move.To);
    if(!Paths.Equals(await FileHashAsync(move.From),move.Hash))throw new IOException("Component changed.");
    File.Move(move.From,move.To);done.Push((move.From,move.To));
   }
   Say("Moved "+done.Count+" components together.");
  }catch{
   foreach(var move in done)try{File.Move(move.To,move.From);}catch(Exception ex){Say("Restore failed / "+ex.Message);}
   throw;
  }
 }
}
