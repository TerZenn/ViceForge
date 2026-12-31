using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;

partial record Profile {
 public string Initial=>Family.Length==0?"?":Family[..1];
 public string LocationLabel=>Path.GetPathRoot(Dir)+"  ·  "+Path.GetFileName(Dir);
 public ImageSource? LauncherIcon=>LauncherArtwork.Read(Path.Combine(Dir,Exe));
 public bool HasLauncherIcon=>LauncherIcon!=null;
}

static class LauncherArtwork {
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
 static extern uint ExtractIconEx(string path,int index,out IntPtr large,IntPtr small,uint count);
 [DllImport("user32.dll")]
 static extern bool DestroyIcon(IntPtr handle);
 static readonly Dictionary<string,(long Stamp,BitmapSource? Image)> cache=new(StringComparer.OrdinalIgnoreCase);
 public static BitmapSource? Read(string path){
  IntPtr icon=IntPtr.Zero;
  try{
   var file=new FileInfo(path);
   if(!file.Exists||file.Attributes.HasFlag(FileAttributes.ReparsePoint))return null;
   var stamp=file.LastWriteTimeUtc.Ticks;
   if(cache.TryGetValue(path,out var saved)&&saved.Stamp==stamp)return saved.Image;
   BitmapSource? image=null;
   if(ExtractIconEx(path,0,out icon,IntPtr.Zero,1)==1&&icon!=IntPtr.Zero){
    image=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
    image.Freeze();
   }
   cache[path]=(stamp,image);
   return image;
  }catch{return null;}
  finally{if(icon!=IntPtr.Zero)DestroyIcon(icon);}
 }
}

partial class Item {
 public string RowDetail {
  get {
   if(Key=="")return Detail;
   var bits=Detail.Split("   /   ",StringSplitOptions.RemoveEmptyEntries);
   var version=Version==""?"Version unknown":Version.StartsWith("v",StringComparison.OrdinalIgnoreCase)?Version:"v"+Version;
   var location=GroupName!=""&&bits.Length>0?bits[0].Split(" / ")[0]:Core?"Protected":Path.GetFileName(Path.GetDirectoryName(Key));
   var source=Repo.Split('/').Last().Replace("aviary:","");
   return string.Join("   ·   ",new[]{version,location,GroupName==""?source:""}.Where(s=>!string.IsNullOrEmpty(s)));
  }
 }
}

partial class Manager {
 ContextMenu LibraryMenu(bool mod){
  var menu=new ContextMenu{Template=(ControlTemplate)FindResource("LibraryPopup"),
   Background=new SolidColorBrush(Color.FromRgb(26,33,54)),Foreground=Brushes.AliceBlue,
   BorderBrush=Brushes.SlateGray,Padding=new Thickness(5),MinWidth=205,Placement=PlacementMode.Top};
  void Add(string title,RoutedEventHandler handler,bool enabled=true,string? help=null){
   var entry=new MenuItem{Header=title,IsEnabled=enabled&&(SetupIdle||handler==ShowAssociated||handler==SwitchComponents||handler==SetupHistory),ToolTip=help,Style=(Style)FindResource("OptionEntry")};
   entry.Click+=handler;menu.Items.Add(entry);
  }
  if(mod){
   var it=Rows.SelectedItem as Item;
   var editable=it is {Core:false};
   Add("Associated files",ShowAssociated,it!=null);
   Add("Scan selected",ScanOne,it!=null);
   Add("Link to mod",Link,editable);
   Add(it!=null&&profile!=null&&ConfirmedHere(profile,it)?"Remove local confirmation":"Mark as working locally",ConfirmWorks,editable,
    "Skip compatibility prompts for this mod on this profile only. File checks still run.");
   menu.Items.Add(new Separator{Template=(ControlTemplate)FindResource("LibraryDivider")});
   Add("Move to Trash…",DeleteMod,editable);
  }else{
   Add("Check for updates",Updates);
   Add("Mod lists",ModLists);
   Add("Compare ZIPs",CompareZips);
   Add("Scan profile",ScanAll);
   menu.Items.Add(new Separator{Template=(ControlTemplate)FindResource("LibraryDivider")});
   Add(expanded?"Group components":"Show components",SwitchComponents);
   Add("Setup history",SetupHistory);
   Add("Trash",ViewTrash);
  }
  return menu;
 }
 void MoreActions(object sender,RoutedEventArgs e){
  if((busy&&SetupIdle)||online)return;
  var menu=LibraryMenu(sender==ModMenu);
  menu.PlacementTarget=(Button)sender;menu.IsOpen=true;
 }
}
