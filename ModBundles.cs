using System.IO.Compression;
partial class Manager {
 static bool PhoneHost(string name)=>Regex.IsMatch(name,@"(?:^|\\)plugins\\PhoneKit\\phone-kit-host\.exe$",RegexOptions.IgnoreCase);
 static bool PhoneBundle(IEnumerable<string> paths){
  var names=paths.ToHashSet(Paths);
  return names.Any(n=>PhoneHost(n)&&names.Contains(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(n))!,"phone-kit.asi")));
 }
 static bool CarbonTree(string name)=>name.StartsWith(@"CarbonVI\",StringComparison.OrdinalIgnoreCase);
 static bool CarbonBundle(IEnumerable<string> paths)=>paths.Contains("CarbonVI.asi",Paths)&&paths.Any(CarbonTree);
 static List<Part> CarbonLayout(Dictionary<string,ZipArchiveEntry> files,Profile p,string folder,string stage,string? expected){
  var root=p.Native(folder);
  var parts=new List<Part>();
  foreach(var n in files.Keys){
   var main=Paths.Equals(n,"CarbonVI.asi");
   if(SkipTool(n)||Nested(n)||Documentation(n)&&!CarbonTree(n))continue;
   if(!main&&(!CarbonTree(n)||n.Split('\\').Contains("ModStore",Paths)||
      Regex.IsMatch(n,@"\.(com|scr|sys|cpl|lnk|url|pif|hta|msi|msp|reg|vbs|vbe|js|jse|wsf|wsh|psd1|scf|disabled)$",RegexOptions.IgnoreCase)))
    throw new InvalidDataException("Unexpected Carbon VI component: "+n);
   var dest=Path.Combine(root,SafeRelative(n));Guard(dest);
   if(main&&expected!=null&&!Paths.Equals(expected,dest))throw new InvalidDataException("Carbon VI update targets another folder.");
   parts.Add(new(Path.Combine(stage,n),dest,main));
  }
  return parts;
 }
 static void ValidateHost(string path){
  using var stream=File.OpenRead(path);
  using var pe=new System.Reflection.PortableExecutable.PEReader(stream);
  if(pe.PEHeaders.PEHeader==null||pe.PEHeaders.IsDll)throw new InvalidDataException("Invalid companion application: "+Path.GetFileName(path));
 }
}
