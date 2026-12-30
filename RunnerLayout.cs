partial record Profile {
 internal static readonly Dictionary<string,string> Runners=new(StringComparer.OrdinalIgnoreCase){
  ["suspect-native.exe"]="Suspect Native",["suspect-classic.exe"]="Suspect Classic",["coroq-engine.exe"]="Coroq",
  ["wingvin.exe"]="WingVIn",["foxhound.exe"]="FoxHound",["vodka.exe"]="Vodka",["vodka-continued.exe"]="Vodka Continued",["vodka-rdna.exe"]="Vodka RDNA",
  ["larp.exe"]="Larp",["larp-amd.exe"]="Larp",["victory.exe"]="VIctory",["victory-amd.exe"]="VIctory",
  ["victory-nvidia.exe"]="VIctory",["victory-intel.exe"]="VIctory",["revictory.exe"]="ReVIctory",
  ["darner.exe"]="Darner",["tequila.exe"]="Tequila",["aura.exe"]="Aura",["vesper.exe"]="Vesper",
  ["shadder.exe"]="Shadder",["minixs.exe"]="MiniXS",["ScarlettLauncher.exe"]="Scarlett"
 };
 internal static bool IsAmericasManager(string path)=>Regex.IsMatch(Path.GetFileName(path),@"\AAmericas[ _-]?Launcher(?:[ _-]v?\d+(?:\.\d+)*)?\.exe\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 public string Runner=>Path.GetDirectoryName(Path.Combine(Dir,Exe))!;
 public string Plugins=>Path.Combine(Runner,"plugins");
 public bool Vise=>File.Exists(Path.Combine(Runner,"vise_core.dll"));
 public static bool BinRunner(string path,string name)=>Runners.TryGetValue(name,out var family)&&family=="Larp"&&Path.GetFileName(path).Equals("bin",StringComparison.OrdinalIgnoreCase);
 public static IEnumerable<string> FrontNames(string exe){
  var stem=Path.GetFileNameWithoutExtension(exe);
  if(stem.EndsWith("launcher",StringComparison.OrdinalIgnoreCase))yield break;
  foreach(var suffix in new[]{"-launcher","_launcher","Launcher"," Launcher"})yield return stem+suffix+".exe";
 }
 public static readonly Dictionary<string,string> Frontends=Runners.Keys.SelectMany(n=>FrontNames(n).Select(f=>(f,n))).ToDictionary(x=>x.f,x=>x.n,StringComparer.OrdinalIgnoreCase);
 public static bool NativeVersion(string name)=>Regex.IsMatch(name,@"\ASuspect-Native-\d+\.\d+\.\d+(?:[-.][a-z0-9]+)*\.exe\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 public static IEnumerable<Profile> At(string folder){
  if(!Directory.Exists(folder))yield break;
  if(!File.Exists(Path.Combine(folder,"suspect-native.exe"))){
   var native=Directory.EnumerateFiles(folder,"Suspect-Native-*.exe",new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}).Where(f=>NativeVersion(Path.GetFileName(f))).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
   if(native!=null)yield return new("Suspect Native / "+Path.GetFileName(folder),folder,"Suspect Native",Path.GetFileName(native));
  }
  foreach(var (name,family) in Runners){
   if(!File.Exists(Path.Combine(folder,name)))continue;
   if(family=="Coroq"&&Path.GetFileName(folder).Equals("native",StringComparison.OrdinalIgnoreCase)&&Directory.GetParent(folder) is {} parent){
    yield return new("Coroq / "+parent.Name,parent.FullName,family,Path.Combine("native",name));continue;
   }
   if(family=="Larp"&&!BinRunner(folder,name)&&File.Exists(Path.Combine(folder,"bin",name)))continue;
   var bin=BinRunner(folder,name);
   var root=bin?Path.GetDirectoryName(folder)!:folder;
   yield return new(family+" / "+Path.GetFileName(root),root,family,bin?Path.Combine("bin",name):name);
  }
 }
 public static IEnumerable<Profile> FrontOnly(string folder){
  if(!Directory.Exists(folder))yield break;
  foreach(var (front,core) in Frontends){
   if(!File.Exists(Path.Combine(folder,front))||File.Exists(Path.Combine(folder,core))||File.Exists(Path.Combine(folder,"bin",core)))continue;
   var family=Runners[core];
   yield return new(family+" / "+Path.GetFileName(folder),folder,family,front);
  }
 }
 public static IEnumerable<Profile> KnownRunners(){
  var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  foreach(var path in new[]{"larp-more-better","CNF-Larp-Community","CNF-Larp-AMD","tequila-n",@"Suspect\classic",@"Suspect\native",@"Coroq\native","GimzzyLarp","wingvin","vodka-continued","victory","darner","revictory","minixs","VODKA",@"AmericasLauncher\sources\vodka\target\release"}){
   var root=Path.Combine(local,path);
   foreach(var dir in new[]{root,Path.Combine(root,"bin")})foreach(var p in At(dir).Concat(FrontOnly(dir)))yield return p;
  }
 }
 static bool Same(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
 public string[] NativeRoots(){
  if(Family is "Americas" or "Scarlett")return [];
  var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  string User(string family)=>Path.Combine(local,family,"mods");
  var beside=Path.Combine(Runner,"mods");
  var top=Path.Combine(Dir,"mods");
  string[] choices=Family switch{
   "Darner"=>[User("darner")],
   "VIctory" when Same(Exe,"victory.exe")=>[User("victory")],
   "ReVIctory"=>[beside,User("revictory")],
   "Larp"=>[top,beside,User("larp")],
   "Vodka"=>[beside,User("VODKA")],
   "Vodka RDNA"=>[Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"app.vglalala.vodka-rdna","mods"),beside],
   "MiniXS"=>[User("minixs"),beside],
   _=>[beside]
  };
  return choices.Distinct(StringComparer.OrdinalIgnoreCase)
   .Where((x,i)=>i==0||Directory.Exists(x)||Family=="Larp"&&Same(x,beside))
   .OrderByDescending(x=>File.Exists(Path.Combine(x,"ViceHook.dll"))||File.Exists(Path.Combine(x,"AudacityHook.dll")))
   .ThenByDescending(Directory.Exists).ToArray();
 }
 public string[] Folders=>Family=="Americas"?[]:NativeRoots().Append(Plugins).Select(Relative).ToArray();
 public string Relative(string path){
  var rel=Path.GetRelativePath(Dir,path);
  return rel.StartsWith("..\\")||Path.IsPathRooted(rel)?path:rel;
 }
 public string[] Roots=>Folders.Select(d=>Path.Combine(Dir,d)).ToArray();
 public string Native(string selected)=>NativeRoots().FirstOrDefault(x=>Same(x,selected))??NativeRoots().FirstOrDefault()??Plugins;
 public string ScriptDir(string selected,bool lua=false){
  var mods=Native(selected);
  var vice=File.Exists(Path.Combine(mods,"ViceHook.dll"))||File.Exists(Path.Combine(mods,"ViceLuau.asi"))||File.Exists(Path.Combine(mods,"ViceLua.asi"));
  return Path.Combine(vice&&(lua||!Vise||Same(selected,mods))?mods:Runner,"scripts");
 }
 public string[] ManagedFolders(){
  if(Family=="Americas")return [];
  var dirs=Roots.ToList();
  foreach(var root in NativeRoots().Append(Runner).Distinct(StringComparer.OrdinalIgnoreCase)){
   var scripts=Path.Combine(root,"scripts");
   dirs.Add(scripts);
   dirs.Add(Path.Combine(root,"RhaiHook","scripts"));
   if(!Directory.Exists(scripts)||File.GetAttributes(scripts).HasFlag(FileAttributes.ReparsePoint))continue;
   foreach(var sub in Directory.EnumerateDirectories(scripts,"*",new EnumerationOptions{AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=true}))
    if((File.Exists(Path.Combine(sub,"main.lua"))||File.Exists(Path.Combine(sub,"main.lua.disabled"))||File.Exists(Path.Combine(sub,".disabled","main.lua")))&&!Same(Path.GetFileName(sub),"lib")&&!Same(Path.GetFileName(sub),"disabled")&&!Path.GetFileName(sub).StartsWith('.'))dirs.Add(sub);
  }
  return dirs.Distinct(StringComparer.OrdinalIgnoreCase).Select(Relative).ToArray();
 }
 public string HookLabel=>string.Join(" + ",new[]{Vise?"VISE":null,NativeRoots().Any(d=>File.Exists(Path.Combine(d,"ViceHook.dll")))?"ViceHook":null,
  NativeRoots().Any(d=>File.Exists(Path.Combine(d,"AudacityHook.dll")))?"AudacityHook":null,
  NativeRoots().Any(d=>File.Exists(Path.Combine(d,"RhaiHook.asi")))?"RhaiHook":null,
  File.Exists(Path.Combine(Runner,"ViceASI.ini"))?"ViceASI":null}.Where(x=>x!=null).DefaultIfEmpty("No recognized hook"));
}
