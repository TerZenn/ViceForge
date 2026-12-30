using System.IO.Compression;

partial class Manager {
 static bool SourceTree(string path){
  var chunks=path.Split('\\');
  return chunks.SkipLast(1).Any(x=>Regex.IsMatch(x,@"^(source|src|__MACOSX|\.git)$",RegexOptions.IgnoreCase));
 }
 static bool SkipTool(string path)=>SourceTree(path)||Installer(path)||Regex.IsMatch(path,@"\.(ps1|psm1|cpp|hpp|c|h|cs|sln|vcxproj|pdb)$",RegexOptions.IgnoreCase);
 // Only discard setup branches outside a declared mod tree. Keep e.g. scripts/demo/tools.
 static bool UtilityBranch(string name){
  var dirs=name.Split('\\').SkipLast(1);
  bool utility=false;
  foreach(var dir in dirs){
   if(dir.ToLowerInvariant() is "mods" or "plugins" or "scripts" or "packages" or "modstore" or ".disabled")return false;
   if(dir.EndsWith("_Studio",StringComparison.OrdinalIgnoreCase))utility=true;
   if(dir.ToLowerInvariant() is "tools" or "utilities" or "utils" or "installer" or "installers" or "setup")utility=true;
  }
  return utility;
 }
 static HashSet<string> BundledUtilities(IEnumerable<string> names){
  var candidates=names.Where(n=>!SkipTool(n)&&!UtilityBranch(n)).ToArray();
  bool hasPayload=candidates.Any(n=>Paths.Equals(Path.GetFileName(n),Manifest)||
   Binary(n)&&!Protected(Path.GetFileName(n))||
   ScriptEntry(Path.GetFileName(n))&&(ScriptTree(n)||!n.Contains('\\')));
  return hasPayload?new HashSet<string>(names.Where(UtilityBranch),Paths):new HashSet<string>(Paths);
 }
 static bool Lua(string path)=>Paths.Equals(Path.GetExtension(path),".lua");
 static bool Rhai(string path)=>Paths.Equals(Path.GetExtension(path),".rhai");
 static bool ScriptEntry(string name)=>Script(name)||Rhai(name)||Paths.Equals(name,"main.lua");
 static bool ViseName(string file)=>Path.GetFileName(file).StartsWith("vise-",StringComparison.OrdinalIgnoreCase);
 static string Suggested(Profile p,string asset,string hints){
  if(ViseName(asset)||Regex.IsMatch(hints,@"\b(vise|viceasi)\b",RegexOptions.IgnoreCase))return p.Plugins;
  if(Regex.IsMatch(hints,@"\b(vicehook|kerosene|vicore|a6modloader)\b",RegexOptions.IgnoreCase))return p.Native("");
  if(p.Vise&&!p.NativeRoots().Any(Directory.Exists))return p.Plugins;
  return p.Roots[0];
 }
 static bool ScriptTree(string name)=>name.Split('\\').SkipLast(1).Contains("scripts",Paths);
 static List<Part> LooseLayout(Dictionary<string,ZipArchiveEntry> files,Profile p,string folder,string stage,string? expected){
  var result=new List<Part>();
  var seen=new HashSet<string>(Paths);
  var vise=files.Keys.Any(n=>n.Split('\\').SkipLast(1).Contains("plugins",Paths));
  var lua=files.Keys.Any(x=>Lua(x)&&Paths.Equals(Path.GetFileName(x),"main.lua"));
  var scripts=vise?Path.Combine(p.Runner,"scripts"):p.ScriptDir(folder,lua);
  if(!vise&&(lua||files.Keys.Any(n=>Regex.IsMatch(n,@"(^|\\)mods\\scripts\\",RegexOptions.IgnoreCase))))scripts=Path.Combine(p.Native(folder),"scripts");
  foreach(var name in files.Keys){
   var pieces=name.Split('\\');
   if(pieces.Any(d=>Paths.Equals(d,"ModStore")))throw new InvalidDataException("Reserved location: "+name);
   int marker=Array.FindIndex(pieces,0,pieces.Length-1,s=>Paths.Equals(s,"scripts")||Paths.Equals(s,"plugins")||Paths.Equals(s,"mods"));
   if(marker<0&&!Binary(name)&&!Script(name)&&!Rhai(name)&&!Lua(name)){
    // Some VISE menus resolve fonts relative to both the runner and scripts.
    if(vise&&pieces.Length>1&&Regex.IsMatch(name,@"\.(ttf|otf)$",RegexOptions.IgnoreCase)
       &&files.ContainsKey(@"scripts\"+pieces[0]+".luau")&&files.ContainsKey(@"scripts\"+name)){
     var font=Path.Combine(p.Runner,name);Guard(font);
     if(!seen.Add(font))throw new InvalidDataException("Duplicate font destination.");
     result.Add(new(Path.Combine(stage,name),font,false));
    }
    continue;
   }
   var rel=pieces[(marker+1)..];
   string root;
   bool entry=false;
   if(ScriptTree(name)||Script(name)||Lua(name)||Rhai(name)){
    var i=Array.FindIndex(pieces,s=>Paths.Equals(s,"scripts"));
    var rhai=i<0&&Rhai(name)||i>0&&Paths.Equals(pieces[i-1],"RhaiHook");
    root=rhai?Path.Combine(p.Native(folder),"RhaiHook","scripts"):scripts;
    rel=i>=0?pieces[(i+1)..]:[Path.GetFileName(name)];
    if(i<0&&pieces.Length>1)throw new InvalidDataException("Missing scripts folder for "+name);
    if(Binary(name))throw new InvalidDataException("Unexpected binary in scripts: "+name);
    entry=rel.Length==1&&(Script(name)||Rhai(name))||rel.Length==2&&Paths.Equals(rel[1],"main.lua")&&!Paths.Equals(rel[0],"lib");
   }else{
    root=marker<0?folder:Paths.Equals(pieces[marker],"plugins")?p.Plugins:p.Native(folder);
    if(Binary(name)){
     if(Protected(Path.GetFileName(name)))throw new InvalidDataException("Protected plugin: "+name);
     if(rel.Length!=1)throw new InvalidDataException("Check nested dependency: "+name);
     entry=true;
    }
   }
   if(rel.Length==0)throw new InvalidDataException("Missing script name.");
   var key=Path.Combine(root,Path.Combine(rel));Guard(key);
   if(!seen.Add(key))throw new InvalidDataException("Conflicting ZIP entries for "+key);
   result.Add(new(Path.Combine(stage,name),key,entry));
  }
  if(!result.Any(x=>x.Plugin))throw new InvalidDataException("No supported hook entry point. Check the mod instructions.");
  if(expected!=null&&!result.Any(x=>x.Plugin&&Paths.Equals(x.Key,expected)))throw new InvalidDataException("Update lacks the selected plugin or script.");
  return result;
 }
}
