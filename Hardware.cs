using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
partial class Manager{
 record Adapter(string Vendor,string Name,double Memory);
 record PcHardware(int Build,bool X64,bool Avx,double Ram,Adapter[] Cards){
  public string Summary=>$"Windows {(Build>=22000?11:10)} ({Build})  /  {(X64?"x64":"non-x64")}  /  {(Avx?"AVX2":"No AVX2")}  /  "+(Ram>0?$"{Ram:0.#} GB RAM":"RAM unknown")+"  /  "+
   (Cards.Length==0?"GPU unknown":string.Join(" + ",Cards.Distinct().Select(g=>g.Name+(g.Memory>0?$" ({g.Memory:0.#} GB dedicated)":""))));
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct AdapterDesc{
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Name;
  public uint Vendor,Device,SubSystem,Revision;
  public nuint Video,SystemMemory,Shared;
  public long Luid;
  public uint Flags;
 }
 [DllImport("dxgi.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 static extern int CreateDXGIFactory1(ref Guid iid,out nint factory);
 [DllImport("kernel32.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);
 [StructLayout(LayoutKind.Sequential)]
 struct MemoryStatus{
  public uint Size,Load;
  public ulong Total,Available,PageFile,FreePageFile,Virtual,FreeVirtual,Extended;
 }
 [DllImport("kernel32.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
 delegate int NextAdapter(nint factory,uint index,out nint adapter);
 delegate int DescribeAdapter(nint adapter,out AdapterDesc desc);
 static T ComMethod<T>(nint ptr,int slot) where T:Delegate=>
  Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),slot*IntPtr.Size));
 static PcHardware DetectPcHardware(){
  var cards=new List<Adapter>();double ram=0;
  try{if(GetPhysicallyInstalledSystemMemory(out var kb))ram=kb/1048576d;}catch(EntryPointNotFoundException){}
  if(ram==0){
   var status=new MemoryStatus{Size=(uint)Marshal.SizeOf<MemoryStatus>()};
   if(GlobalMemoryStatusEx(ref status))ram=status.Total/1073741824d;
  }
  try{
   var iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
   if(CreateDXGIFactory1(ref iid,out var factory)>=0){
    try{
     var next=ComMethod<NextAdapter>(factory,12); // IDXGIFactory1.EnumAdapters1
     for(uint i=0;i<64;i++){
      if(next(factory,i,out var ptr)<0)break;
      try{
       var describe=ComMethod<DescribeAdapter>(ptr,10); // IDXGIAdapter1.GetDesc1
       if(describe(ptr,out var d)<0||(d.Flags&2)!=0)continue;
       cards.Add(new(d.Vendor switch{0x10de=>"NVIDIA",0x1002=>"AMD",0x8086=>"Intel",_=>"Unknown"},d.Name,(double)d.Video/1073741824));
      }finally{Marshal.Release(ptr);}
     }
    }finally{Marshal.Release(factory);}
   }
  }catch(Exception ex){Debug.WriteLine(ex.Message);cards.Clear();}
  return new(Environment.OSVersion.Version.Build,RuntimeInformation.OSArchitecture==Architecture.X64,Avx2.IsSupported,ram,cards.ToArray());
 }
 static readonly Lazy<PcHardware> ThisPC=new(DetectPcHardware);
 record HardwareRule(string OS="Windows",string[]? Vendors=null,int MinBuild=0,int RamGB=0,int VideoGB=0,bool NeedsAvx2=false,bool RTX=false){
  public bool Valid=>OS is "Windows" or "Linux" && MinBuild>=0&&RamGB>=0&&VideoGB>=0&&
   (Vendors==null||Vendors.Length is >0 and <=3 && Vendors.All(v=>v is "AMD" or "NVIDIA" or "Intel"))&&(!RTX||Vendors is ["NVIDIA"]);
  public string Label=>string.Join(" / ",new[]{OS+(MinBuild>0?" "+MinBuild+"+":""),
   RTX?"GeForce RTX":string.Join(", ",Vendors??[]),RamGB>0?$"{RamGB} GB RAM":"",VideoGB>0?$"{VideoGB} GB VRAM":"",NeedsAvx2?"AVX2":""}.Where(x=>x!=""));
 }
 static HardwareRule RuleFor(Source s)=>s.Review?.Requirements??(s.Repo switch{
  "SandBar-developer/VIctory-SandBar"=>new HardwareRule("Windows",["NVIDIA"],RamGB:32,NeedsAvx2:true,RTX:true),
  "DKSus17/Suspect" when s.Family=="Suspect Classic"=>new HardwareRule("Windows",["NVIDIA"]),
  "DKSus17/Suspect"=>new HardwareRule("Windows",["NVIDIA","AMD","Intel"]),
  "iceboerg00/larp-amd" or "VGLALALA/vodka-rdna"=>new HardwareRule("Windows",["AMD"]),
  _ when Regex.IsMatch(s.Name,"^peng?vin$",RegexOptions.IgnoreCase)=>new HardwareRule("Linux"),
  _=>new HardwareRule()
 });
 record Fit(bool Blocked,bool Match,string Message);
 static Fit Assess(PcHardware pc,HardwareRule r,RaceResult? results,string package=""){
  Fit Stop(string why)=>new(true,false,"Incompatible - "+why);
  Fit Unknown(string why)=>new(false,false,"Check before downloading - "+why);
  if(r.OS!="Windows")return Stop(r.OS+" only");
  if(!pc.X64)return Unknown("Windows x64 build. Native x64 CPU not detected.");
  if(pc.Build<r.MinBuild)return Stop("requires Windows build "+r.MinBuild+" or later");
  if(r.NeedsAvx2&&!pc.Avx)return Stop("AVX2 unavailable");
  if(r.RamGB>0&&pc.Ram>0&&pc.Ram<r.RamGB-0.5)return Stop($"requires {r.RamGB} GB RAM");
  var cards=pc.Cards.Where(g=>r.Vendors==null||r.Vendors.Contains(g.Vendor)).ToArray();
  if(cards.Length==0)return pc.Cards.Length==0||pc.Cards.Any(g=>g.Vendor=="Unknown")?Unknown("GPU could not be verified"):Stop("requires "+string.Join(" or ",r.Vendors!));
  if(r.RTX){
   if(cards.All(g=>g.Name.Contains("GTX",StringComparison.OrdinalIgnoreCase)))return Stop("requires GeForce RTX");
   cards=cards.Where(g=>Regex.IsMatch(g.Name,@"GeForce\s+RTX\s+[2-9]\d{3}",RegexOptions.IgnoreCase)).ToArray();
   if(cards.Length==0)return Unknown("GeForce RTX 20 or newer required");
  }
  if(r.VideoGB>0&&!cards.Any(g=>g.Memory>=r.VideoGB-0.5))
   return cards.Any(g=>g.Memory==0)?Unknown("VRAM unknown"):Stop($"requires {r.VideoGB} GB dedicated GPU memory");
  if(r.RamGB>0&&pc.Ram==0)return Unknown("RAM unknown");
  if(pc.Ram<r.RamGB||r.VideoGB>0&&!cards.Any(g=>g.Memory>=r.VideoGB))return Unknown("confirm installed memory before continuing");
  var labels=new[]{"AMD","Intel","NVIDIA"}.Where(v=>Regex.IsMatch(package,@"(?:^|[-_. ])"+v+@"(?=[-_. ]|$)",RegexOptions.IgnoreCase)).ToArray();
  if(labels.Length>0&&!cards.Any(g=>labels.Contains(g.Vendor)))return Unknown("package labeled "+string.Join("/",labels)+" does not match detected graphics");
  if(r.RTX)return new(false,true,"RTX detected - check SSD, drivers and Resizable BAR. Full memory mode needs Windows 11 24H2+ and RTX 30+.");
  if(r.Vendors!=null)return new(false,true,"Listed requirements match this PC");
  var card=cards.FirstOrDefault(g=>results?.Supports(g.Vendor,"Windows")==true);
  return card==null?Unknown("no playable Windows report for this GPU vendor"):new(false,true,"Playable reports for Windows + "+card.Vendor+" (community)");
 }
 static bool ShowHardware(HardwareRule r,RaceResult? lab,string gpu,string os){
  if(r.Vendors!=null&&gpu!=""&&!r.Vendors.Contains(gpu))return false;
  if(os!=""&&os!=r.OS)return r.OS=="Windows"&&lab?.Supports(gpu,os)==true;
  return gpu==""||r.Vendors!=null||lab?.Supports(gpu,os)==true;
 }
 void HardwareChanged(object sender,RoutedEventArgs e)=>RenderBuilds();
}