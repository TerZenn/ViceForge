using System.Net;
partial class Manager{
 static string SearchKey(string text)=>Regex.Replace(text.ToLowerInvariant(),"[^a-z0-9]","");
 static bool Matches(Item item,string query){
  var text=item.Name+" "+item.Detail+" "+item.State+" "+item.Repo+" "+item.ListingId+" "+item.Alias+" "+(item.AvId==""?"":"https://aviary.at/mods/"+item.AvId+"/");
  var key=SearchKey(query.Split('#').Last());
  return text.Contains(query,StringComparison.OrdinalIgnoreCase)||(key.Length>0&&SearchKey(text).Contains(key));
 }
 static bool GitLab(string repo)=>repo.StartsWith("gitlab.com/",StringComparison.Ordinal)&&LabPath(repo[11..]);
 static Item Listing(JsonElement node,string id,string name,string forge,string url,string repo){
  var host=forge.Trim().ToLowerInvariant();
  var key="listing:"+id;
  var detail=(host==""?"Portwatch":host)+" • "+id;
  if(url!=""&&Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.UserInfo==""&&uri.IsDefaultPort){
   var path=uri.AbsolutePath.Trim('/');
   detail=uri.Host+"/"+path;
   if(uri.Host=="github.com"&&(host==""||host=="github")&&RepoValue(url,false) is string github)key=github;
   if(uri.Host=="gitlab.com"&&(host==""||host=="gitlab")&&LabPath(path))key="gitlab.com/"+path;
  }else if(url==""&&host=="gitlab"&&LabPath(repo)){
   key="gitlab.com/"+repo;detail=key;
  }else if(url==""&&(host==""||host=="github")&&RepoValue(repo,true) is string github){
   key=github;detail="github.com/"+github;
  }
  return new Item{Stats=Ranking.Read(node),Description=PortText(node),ListingId=id,Name=string.IsNullOrWhiteSpace(name)?id:name,Repo=key,Art=CoverField(node),Hints=Targets(node),Detail=detail,State=ValidRepo(key)?"Portwatch":GitLab(key)?"GitLab":"Listing only"};
 }
 void OpenListing(object sender,RoutedEventArgs args){
  if((busy&&SetupIdle)||Rows.SelectedItem is not Item item||item.ListingId==""&&item.AvId=="")return;
  if(item.AvId!=""&&item.ListingId!=""&&sender is Button button){
   var menu=new ContextMenu{PlacementTarget=button};
   foreach(var site in new[]{"Portwatch","aVIary"}){
    var option=new MenuItem{Header=site};
    option.Click+=(_,_)=>OpenListing(site,args);menu.Items.Add(option);
   }
   menu.IsOpen=true;return;
  }
  try{
   var av=item.ListingId==""||sender is "aVIary";
   var host=av?"aviary.at":"portwatch-vi.xyz";
   var url="https://"+host+"/mods/"+(av?Uri.EscapeDataString(item.AvId)+"/":"#"+Uri.EscapeDataString(item.ListingId));
   ShowPage(this,url,av?"aVIary":"Portwatch","CatalogBrowser",address=>CatalogPage(address,host));
  }
  catch(Exception ex){Say(ex.Message);}
 }
 // Windows paths cannot contain '|'. Keep confirmations independent of release versions.
 static string WorkingKey(Profile p,Item i)=>Identity(p)+"|"+i.Repo+"|"+i.Key;
 bool ConfirmedHere(Profile p,Item i)=>!i.Core&&cfg.Working.Contains(WorkingKey(p,i),Paths);
 void SetWorking(Profile p,Item item,bool value){
  foreach(var member in Members(item).Where(m=>!m.Core&&Paths.Equals(m.Repo,item.Repo))){
   var key=WorkingKey(p,member);
   cfg.Working.RemoveAll(k=>Paths.Equals(k,key)||Paths.Equals(k,member.Key));
   if(value)cfg.Working.Add(key);
  }
 }
 void UpgradeWorking(Profile p){
  // Older builds only stored paths. Avoid guessing when profiles share a folder.
  if(!cfg.Working.Any(k=>!k.Contains('|'))||Profiles.Items.OfType<Profile>().Concat(detectedProfiles).Any(other=>
   !Paths.Equals(Identity(other),Identity(p))&&(Paths.Equals(other.Dir,p.Dir)||Paths.Equals(other.Runner,p.Runner))))return;
  bool changed=false;
  foreach(var item in installed.Where(i=>!i.Core&&cfg.Working.Contains(i.Key,Paths))){
   SetWorking(p,item,true);
   changed=true;
  }
  if(changed)Save();
 }
 bool ConfirmedReview(Profile p,string repo,Item? target,bool local,string? destination){
  if(local||repo==""||profile!=p||cfg.Working.Count==0)return false;
  if(target!=null)return installed.Contains(target)&&Paths.Equals(target.Repo,repo)&&ConfirmedHere(p,target);
  return installed.Any(i=>Paths.Equals(i.Repo,repo)&&ConfirmedHere(p,i)&&
   Paths.Equals(Path.GetDirectoryName(i.Key),destination));
 }
 void ConfirmWorks(object sender,RoutedEventArgs args){
  if(busy||profile==null||Rows.SelectedItem is not Item it||online)return;
  try{
   var mark=!ConfirmedHere(profile,it);
   var prior=cfg.Working.ToList();
   SetWorking(profile,it,mark);
   try{Save();}catch{cfg.Working=prior;throw;}
   Describe();Display();Rows.SelectedItem=it;Hero(it);
   Say(it.DisplayName+(mark?" marked working on ":" removed local confirmation for ")+profile.Label);
  }catch(Exception e){Say(e.Message);}
 }
 void Describe(){
  foreach(var mod in installed){
   var match=mod.Repo!=""?catalog.FirstOrDefault(r=>r.Tracks(mod.Repo)):catalog.FirstOrDefault(r=>MatchMod(mod,r));
   mod.Detail=mod.BaseDetail+(match==null?"":"   /   "+match.Name);
   mod.Warning=profile!=null&&ConfirmedHere(profile,mod)?"Confirmed by you on "+profile?.Family:"";
  }
 }
 string Compatibility(Item row){
  var local=installed.FirstOrDefault(m=>row.Tracks(m.Repo)||m.Repo==""&&MatchMod(m,row));
  var warning=WarningFor(profile?.Family??"",row.Hints+" "+row.Name);
  if(local==null)return warning;
  var status=local.Repo==""?"Filename match":"Installed";
  return status+" • "+(profile!=null&&ConfirmedHere(profile,local)?"Confirmed by you on "+profile?.Family:warning);
 }
}

