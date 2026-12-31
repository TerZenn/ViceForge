using System.Text.Json.Serialization;

partial class Manager {
 // This is a public interchange format. Never serialize local ModList or Item objects.
 record SharedMod(string Name,string Repo,string Version,bool Enabled);
 record SharedProfile(int Format,SharedMod[] Mods);
 const int ShareLimit=1024*1024;
 const string ShareFilter="Vice Forge profile|*.vfprofile";
 static readonly JsonSerializerOptions ShareOptions=new(){
  WriteIndented=true,MaxDepth=5,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
  RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,AllowDuplicateProperties=false
 };
 static bool ShareText(string s,int limit)=>s.Length<=limit&&!Regex.IsMatch(s,@"[\\/:\p{C}]");
 static bool ShareSource(string repo)=>repo.Length<=270&&(GitLab(repo)||
  Regex.IsMatch(repo,@"\Aaviary:[\w-][\w.-]{0,159}\z")||
  ValidRepo(repo)&&!repo.StartsWith("gitlab.com/",StringComparison.OrdinalIgnoreCase));
 static SharedMod ShareEntry(string name,string repo,string version,bool enabled){
  var label=Path.GetFileName(name);
  return new(ShareText(label,160)&&!string.IsNullOrWhiteSpace(label)?label:"Unnamed mod",
   ShareSource(repo)?repo:"",ShareText(version,96)?version:"",enabled);
 }
 IEnumerable<SharedMod> CurrentShare(){
  var visited=new HashSet<string>(Paths);
  foreach(var item in installed.Where(x=>!x.Core&&!BundledRunnerPart(x))){
   if(!visited.Add(item.Key))continue;
   visited.UnionWith(Members(item).Select(i=>i.Key));
   yield return ShareEntry(item.DisplayName,item.Repo,item.Version,item.Enabled);
  }
 }
 static SharedProfile ParseShare(byte[] data){
  if(data.Length>ShareLimit)throw new InvalidDataException("Profile exceeds 1 MiB.");
  var file=JsonSerializer.Deserialize<SharedProfile>(data,ShareOptions);
  if(file is not {Format:1,Mods.Length:>0 and <=500}||
     file.Mods.Any(m=>m==null||string.IsNullOrWhiteSpace(m.Name)||!ShareText(m.Name,160)||
      !ShareText(m.Version,96)||m.Repo!=""&&!ShareSource(m.Repo)))
   throw new InvalidDataException("Invalid profile. Expected 1 to 500 mods in Vice Forge format 1.");
  return file;
 }
 static string ShareLine(SharedMod m)=>$"{(m.Enabled?"On":"Off")} / {m.Name} / {(m.Version==""?"unknown version":m.Version)} / {(m.Repo==""?"unlinked":m.Repo)}";
 void ExportShare(IEnumerable<SharedMod> mods){
  var entries=mods.ToArray();
  if(entries.Length==0){Notice(this,"No mods to share. Shared loaders are excluded.");return;}
  var bytes=JsonSerializer.SerializeToUtf8Bytes(new SharedProfile(1,entries),ShareOptions);
  ParseShare(bytes);
  if(!Preview("Share mod profile","Only the details below will be shared. Review names before sending. Your files, settings, saves and credentials stay on this PC.",entries.Select(ShareLine).ToArray(),"Save profile",false,out _))return;
  var picker=new Microsoft.Win32.SaveFileDialog{Title="Save profile to share",Filter=ShareFilter,DefaultExt=".vfprofile",FileName="Mods.vfprofile",OverwritePrompt=true};
  if(picker.ShowDialog(this)!=true)return;
  if(!Paths.Equals(Path.GetExtension(picker.FileName),".vfprofile"))throw new IOException("Choose a .vfprofile filename.");
  File.WriteAllBytes(picker.FileName,bytes);
  Say($"Profile exported / {entries.Length} mods / {picker.FileName}");
 }
 record SharePlan(List<string> Lines,List<(string Repo,string Version)> Queue);
 SharePlan PlanShare(SharedProfile file){
  var lines=new List<string>();
  var queue=new List<(string Repo,string Version)>();
  var represented=new HashSet<Item>();
  var seen=new HashSet<string>(Paths);
  foreach(var m in file.Mods.OrderByDescending(x=>x.Enabled)){
   void Line(string status)=>lines.Add(status+"  /  "+ShareLine(m));
   if(m.Repo==""){Line("Unlinked • manual check");continue;}
   var matches=catalog.Where(x=>x.Live&&Discoverable(x)&&x.Tracks(m.Repo)&&Supported(x.Repo)).Take(2).ToArray();
   var row=matches.Length==1?matches[0]:null;
   var local=installed.Where(i=>Paths.Equals(i.Repo,m.Repo)||i.Repo!=""&&row?.Tracks(i.Repo)==true).ToArray();
   represented.UnionWith(local);
   if(local.Length>0){
    var issues=new List<string>();
    if(local.Any(i=>i.Enabled!=m.Enabled))issues.Add("different on/off state");
    if(local.Any(i=>m.Version==""||Compare(i.Version,m.Version)!="Current"))
     issues.Add("local version "+string.Join(", ",local.Select(i=>i.Version==""?"unknown":i.Version).Distinct()));
    Line(issues.Count==0?"Present":"Check "+string.Join(" • ",issues));continue;
   }
   if(!m.Enabled){Line("Disabled • skip");continue;}
   if(row==null){Line(matches.Length==0?"Unavailable":"Ambiguous • skip");continue;}
   if(installed.Any(i=>i.Repo==""&&MatchMod(i,row))){Line("Possible local match • link first");continue;}
   if(!seen.Add(row.Repo)){Line("Already queued");continue;}
   queue.Add((row.Repo,m.Version));
   Line("Review "+row.Name+" ("+row.Repo+")");
  }
  foreach(var i in installed.Where(i=>i.Enabled&&!i.Core&&!BundledRunnerPart(i))){
   if(represented.Contains(i))continue;
   represented.UnionWith(Members(i));
   lines.Add("Extra active mod • unchanged / "+i.DisplayName);
  }
  return new(lines,queue);
 }
 async Task ImportShare(Profile target){
  var picker=new Microsoft.Win32.OpenFileDialog{Title="Open shared profile",Filter=ShareFilter};
  if(picker.ShowDialog(this)!=true)return;
  SharedProfile file;
  using(var stream=picker.OpenFile()){
   if(stream.Length>ShareLimit)throw new InvalidDataException("Profile exceeds 1 MiB.");
   var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);file=ParseShare(bytes);
  }
  if(cached||catalog.Count==0||DateTime.UtcNow>=freshUntil)await Load();
  ReadLocal(false);
  var plan=PlanShare(file);
  string title=target.Label+" / "+target.Runner+"\n";
  if(!Preview("Compare shared profile",title+$"{plan.Queue.Count} missing active mods available for review. Each download uses a live catalog listing. Only the latest available release is offered. Check versions, dependencies and runner compatibility before playing. Existing mods stay unchanged.",
    plan.Lines.ToArray(),plan.Queue.Count==0?"Done":"Review missing mods",false,out _)||plan.Queue.Count==0)return;
  await ReviewSharedQueue(target,file,plan,Ready,(repo,v)=>Deploy(repo,null,sharedVersion:v),
   ()=>ReadLocal(false),repo=>Confirm("Installation was skipped or could not be confirmed for "+repo+". Continue with the remaining mods?"));
  RefreshAfterInstall();
  Preview("Profile comparison",title+"Check any remaining differences before joining your friends. Shared loaders and settings are separate.",PlanShare(file).Lines.ToArray(),"Done",false,out _);
 }
 async Task ReviewSharedQueue(Profile target,SharedProfile file,SharePlan plan,Func<Profile> current,
  Func<string,string,Task> review,Action refresh,Func<string,bool> more){
  foreach(var (repo,version) in plan.Queue){
   if(current()!=target)throw new IOException("Runner changed. Import stopped.");
   if(!PlanShare(file).Queue.Any(x=>x.Repo==repo))continue;
   try{await review(repo,version);}
   catch(Exception ex){Say(repo+" / "+Failure(ex));}
   refresh();
   if(!installed.Any(i=>Paths.Equals(i.Repo,repo))&&repo!=plan.Queue[^1].Repo&&!more(repo))break;
  }
 }
}
