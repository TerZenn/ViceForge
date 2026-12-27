using System.Net;
partial class Manager{
 static string SearchKey(string text)=>Regex.Replace(text.ToLowerInvariant(),"[^a-z0-9]","");
 static bool Matches(Item item,string query){
  var text=item.Name+" "+item.Detail+" "+item.State+" "+item.Repo+" "+item.ListingId;
  var key=SearchKey(query.Split('#').Last());
  return text.Contains(query,StringComparison.OrdinalIgnoreCase)||(key.Length>0&&SearchKey(text).Contains(key));
 }
 static bool GitLab(string repo)=>repo.StartsWith("gitlab.com/",StringComparison.Ordinal)&&ValidRepo(repo[11..]);
 static Item Listing(JsonElement node,string id,string name,string forge,string url,string repo){
  var host=forge.Trim().ToLowerInvariant();
  var key="listing:"+id;
  var detail=(host==""?"Portwatch":host)+" • "+id;
  if(url!=""&&Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.UserInfo==""&&uri.IsDefaultPort){
   var path=uri.AbsolutePath.Trim('/');
   detail=uri.Host+"/"+path;
   if(uri.Host=="github.com"&&(host==""||host=="github")&&RepoValue(url,false) is string github)key=github;
   if(uri.Host=="gitlab.com"&&(host==""||host=="gitlab")&&ValidRepo(path))key="gitlab.com/"+path;
  }else if(url==""&&(host==""||host=="github")&&RepoValue(repo,true) is string github){
   key=github;detail="github.com/"+github;
  }
  return new Item{ListingId=id,Name=string.IsNullOrWhiteSpace(name)?id:name,Repo=key,Art=CoverField(node),Hints=Targets(node),Detail=detail,State=ValidRepo(key)?"Portwatch":GitLab(key)?"GitLab":"Listing only"};
 }
 void OpenListing(object sender,RoutedEventArgs args){
  if(busy||Rows.SelectedItem is not Item item||item.ListingId=="")return;
  try{Process.Start(new ProcessStartInfo("https://portwatch-vi.xyz/mods/#"+Uri.EscapeDataString(item.ListingId)){UseShellExecute=true});}
  catch(Exception ex){Say(ex.Message);}
 }
 async Task<ReleaseData> GitLabLatest(string repo){
  var project=Uri.EscapeDataString(repo[11..]);
  using var res=await Http.GetAsync("https://gitlab.com/api/v4/projects/"+project+"/releases/permalink/latest");
  if(res.StatusCode==HttpStatusCode.NotFound)throw new Exception("GitLab has no public release for "+repo+". The installed file remains linked.");
  res.EnsureSuccessStatusCode();
  using var doc=JsonDocument.Parse(await res.Content.ReadAsStringAsync());
  var tag=doc.RootElement.GetProperty("tag_name").GetString()??throw new InvalidDataException("No GitLab release tag.");
  Say(repo+" • "+tag+" • release tracking only");
  return new ReleaseData(tag,doc.RootElement.TryGetProperty("description",out var desc)?desc.ToString():"",[]);
 }
 void ConfirmWorks(object sender,RoutedEventArgs args){
  if(busy||profile==null||Rows.SelectedItem is not Item it||online)return;
  try{
   var list=cfg.Working;
   if(!list.Remove(it.Key))list.Add(it.Key);
   Save();Describe();Display();Rows.SelectedItem=it;Hero(it);
   Say(it.Name+(list.Contains(it.Key)?" • marked working on ":" • removed local confirmation for ")+profile.Label);
  }catch(Exception e){Say(e.Message);}
 }
 void Describe(){
  foreach(var mod in installed){
   var match=mod.Repo!=""?catalog.FirstOrDefault(r=>r.Repo==mod.Repo):catalog.FirstOrDefault(r=>MatchMod(mod,r));
   mod.Detail=mod.BaseDetail+(match==null?"":"   /   "+match.Name);
   mod.Warning=cfg.Working.Contains(mod.Key)?"Confirmed by you on "+profile?.Family:"";
  }
 }
 string Compatibility(Item row){
  var local=installed.FirstOrDefault(m=>m.Repo==row.Repo||m.Repo==""&&MatchMod(m,row));
  var warning=WarningFor(profile?.Family??"",row.Hints+" "+row.Name);
  if(local==null)return warning;
  var status=local.Repo==""?"Filename match":"Installed";
  return status+" • "+(cfg.Working.Contains(local.Key)?"Confirmed by you on "+profile?.Family:warning);
 }
}

