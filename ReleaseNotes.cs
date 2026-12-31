using System.Windows.Media;
using System.Windows.Shell;

partial class Manager {
 static string NotesFolder=>Path.Combine(Path.GetDirectoryName(Settings)!,"ReleaseNotes","Public");
 static IEnumerable<string> History()=>typeof(Manager).Assembly.GetManifestResourceNames()
  .Where(n=>n.StartsWith("ViceForge.Notes.")&&n.EndsWith(".txt")).Select(n=>n["ViceForge.Notes.".Length..^4]).OrderByDescending(v=>Version.Parse(v));
 static string NotesText(string? version=null){
  using var stream=typeof(Manager).Assembly.GetManifestResourceStream("ViceForge.Notes."+(version??AppVersion)+".txt")
   ??throw new InvalidDataException("Release notes are missing.");
  using var reader=new StreamReader(stream);
  return reader.ReadToEnd().Trim();
 }
 static bool ShowOnce(string folder,string version,Action show){
  var marker=Path.Combine(folder,version+".seen");
  if(File.Exists(marker))return false;
  show();
  Directory.CreateDirectory(folder);
  File.WriteAllText(marker,"");
  return true;
 }
 void FirstLaunch(object? sender,EventArgs args){
  ContentRendered-=FirstLaunch;
  autoReady=true;StartWatching();QueueLinks();_ = CheckBuilds(false);
  try{if(History().Contains(AppVersion))ShowOnce(NotesFolder,AppVersion,()=>ShowNotes(false));}
  catch(Exception ex){Say("Release notes / "+ex.Message);}
  if(IsVisible&&detectedProfiles.Count==0)Say("Select Find launchers or Add unlisted runner to get started.");
  if(IsVisible)_ = CheckLauncherUpdate(false);
 }
 bool CanOpenHistory()=>!checkingLauncher&&History().Any()&&!OwnedWindows.Cast<Window>().Any(w=>w.IsVisible);
 void OpenNotes(object sender,RoutedEventArgs e){if(CanOpenHistory())ShowNotes(true);}
 void ShowNotes(bool history){
  var dialog=new Window{
   Owner=this,Title="Vice Forge Launcher "+AppVersion+" — Release notes",ShowInTaskbar=false,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=536,SizeToContent=SizeToContent.Height,
   Background=Background,Foreground=Foreground,ResizeMode=ResizeMode.NoResize,FontFamily=FontFamily
  };

  var panel=new StackPanel{Margin=new Thickness(28,24,28,22)};
  dialog.Content=new Border{BorderBrush=Brushes.SlateGray,BorderThickness=new Thickness(1),Child=panel};
  panel.Children.Add(new TextBlock{Text="VICE FORGE LAUNCHER    /    v"+AppVersion,Foreground=Brushes.Turquoise,FontWeight=FontWeights.Bold,FontSize=13});
  panel.Children.Add(new TextBlock{Text=history?"Release history":"What’s new",FontWeight=FontWeights.Bold,FontSize=29,Margin=new Thickness(0,4,0,4)});
  var body=new StackPanel();
  panel.Children.Add(new ScrollViewer{Content=body,MaxHeight=Math.Min(350,SystemParameters.WorkArea.Height*0.5),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  foreach(var version in history?History():new[]{AppVersion}){
  if(history)body.Children.Add(new TextBlock{Text="v"+version,Foreground=Brushes.Turquoise,FontSize=21,Margin=new Thickness(0,22,0,0)});
  foreach(var entry in Regex.Split(NotesText(version),@"\r?\n\s*\r?\n")){
   var lines=entry.Split('\n',2);
   body.Children.Add(new TextBlock{Text=lines[0].Trim(),FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Brushes.HotPink,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,16,0,5)});
   if(lines.Length>1)body.Children.Add(new TextBlock{Text=lines[1],TextWrapping=TextWrapping.Wrap,FontSize=14,LineHeight=21});
  }
  }
  var done=new Button{Content="Got it",IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Style=(Style)FindResource(typeof(Button)),Margin=new Thickness(0,22,0,0),Padding=new Thickness(25,10,25,10)};
  done.Click+=(_,_)=>dialog.Close();
  var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  var security=new Button{Content="Defender protection history",Style=(Style)FindResource(typeof(Button)),Margin=new Thickness(0,22,10,0)};
  security.Click+=(_,_)=>{
   try{Process.Start(new ProcessStartInfo("windowsdefender://history"){UseShellExecute=true});}
   catch(Exception ex){Notice(dialog,ex.Message);}
  };
  buttons.Children.Add(security);
  bool requested=false;
  var check=BuildButton("Check for updates",()=>{requested=true;dialog.Close();});
  check.Style=(Style)FindResource(typeof(Button));
  check.Margin=new Thickness(0,22,10,0);
  check.IsEnabled=!checkingLauncher;
  if(history)buttons.Children.Add(check);
  buttons.Children.Add(done);panel.Children.Add(buttons);
  ShowPopup(dialog);
  if(requested)_ = CheckLauncherUpdate(true);
 }
}
