using System.Windows.Media;
using System.Text;
partial class Manager{
 static readonly Regex BindLine=new(@"^(?<prefix>[ \t]*(?<key>[A-Za-z]+)[ \t]*=[ \t]*)(?<value>[^#;\r\n]*?)(?<tail>[ \t]*(?:[#;][^\r\n]*)?)(?=\r?$)",RegexOptions.Multiline);
 static readonly HashSet<string> SingleKeys=new("Headlights QuickThrow SwitchShoulder Dive VehicleAim Nitro Horn Handbrake AircraftYawLeft AircraftYawRight AircraftPitchForward AircraftPitchBack AircraftGear RightStickMouse".Split(),Paths);
 static readonly HashSet<string> PadKeys=new("Focus MoveUp MoveDown MoveLeft MoveRight Sprint RT LT A B X Y LB RB LS RS Menu View DpadUp DpadDown DpadLeft DpadRight LookUp LookDown LookLeft LookRight".Split(),Paths);
 static bool CanBind(string name)=>SingleKeys.Contains(name)||PadKeys.Contains(name);
 static string ValidateKeys(string action,string input){
  var parts=input.Split(',',StringSplitOptions.TrimEntries);
  if(parts.Length>(SingleKeys.Contains(action)?1:4)||parts.Distinct(Paths).Count()!=parts.Length||
    parts.Length>1&&parts.Contains("none",Paths)||parts.Any(k=>!Regex.IsMatch(k,@"\A(?:none|[A-Z0-9]|Mouse[1-5]|WheelUp|WheelDown|Num[0-9]|F(?:[1-9]|1[012])|Up|Down|Left|Right|Esc|Space|Enter|CapsLock|Ctrl|Alt|Shift|Tab|Backspace|0x[0-9a-fA-F]{2})\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)))
    throw new IOException("Check "+action+". "+(SingleKeys.Contains(action)?"Use one key.":"Use up to four different keys or none."));
  return string.Join(", ",parts);
 }
 static string BindText(string file){
  Guard(file);
  if(new FileInfo(file).Length>262144)throw new IOException("Unexpected bindings file size.");
  var text=new UTF8Encoding(false,true).GetString(File.ReadAllBytes(file));
  if(text.Contains('\0')||text.Contains("\n[")||text.TrimStart('\uFEFF',' ','\t').StartsWith('['))throw new IOException("This bindings format is unsupported.");
  return text;
 }
 static string RewriteKeys(string original,Dictionary<string,string> edits){
  var seen=new HashSet<string>(Paths);
  var changed=BindLine.Replace(original.TrimStart('\uFEFF'),m=>{
   string name=m.Groups["key"].Value;
   if(!CanBind(name)||!edits.TryGetValue(name,out var input))return m.Value;
   if(!seen.Add(name))throw new IOException("Duplicate action: "+name);
   return input==m.Groups["value"].Value?m.Value:m.Groups["prefix"].Value+ValidateKeys(name,input)+m.Groups["tail"].Value;
  });
  if(seen.Count!=edits.Count)throw new IOException("Binding names changed. Reopen controls.");
  return (original.StartsWith('\uFEFF')?"\uFEFF":"")+changed;
 }
 const string PreviousKeys=".viceforge.bak";
 static void ReplaceKeys(string file,string before,string after){
  if(before==after)return;
  Guard(file);Guard(file+PreviousKeys);
  var temp=file+"."+Guid.NewGuid().ToString("N");
  try{
   File.WriteAllText(temp,after,new UTF8Encoding(false,true));
   if(BindText(file)!=before)throw new IOException("Bindings changed on disk. Reopen controls before saving.");
   File.Replace(temp,file,file+PreviousKeys);
  }finally{File.Delete(temp);}
 }
 static string? BindingPath(Profile p)=>new[]{p.Runner,p.Dir}.Distinct(Paths).Select(x=>Path.Combine(x,"bindings.ini")).FirstOrDefault(File.Exists);
 async void RunnerTools(object sender,RoutedEventArgs e){
  if(busy)return;
  var panel=ToolsPanel(detectedProfiles.ToArray(),profile);
  ShowPopup(panel);
  if(panel.Tag is Profile request)await Run(()=>OfferTrueKeys(request));
 }
 Window ToolsPanel(Profile[] installed,Profile? selected){
  var win=ToolWindow(this,"Runner stats & controls");
  win.Width=740;win.Height=610;win.SizeToContent=SizeToContent.Manual;
  var root=new DockPanel{Margin=new Thickness(20)};
  var tabs=new WrapPanel{Margin=new Thickness(0,0,0,10)};
  DockPanel.SetDock(tabs,Dock.Top);root.Children.Add(tabs);
  var list=new StackPanel();
  var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  root.Children.Add(scroll);win.Content=root;
  void Line(string value,bool heading=false)=>list.Children.Add(new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,Foreground=heading?Brushes.Turquoise:Brushes.LightSteelBlue,FontSize=heading?17:14,Margin=new Thickness(0,heading?14:4,8,5)});
  void Reset(){list.Children.Clear();scroll.ScrollToTop();}
  bool Ask(string message)=>Notice(win,message,win.Title,MessageBoxButton.YesNo)==MessageBoxResult.Yes;
  void Save(Metrics next){
   var activeCounter=HistoryData.Counter;
   if(!KeepMetrics(next)){Notice(win,"Unable to save. See the activity log.");return;}
   if(!next.Record||next.Counter!=activeCounter)
    foreach(var c in watches.Values.ToArray())c.Cancel();
   RenderBuilds();
   Stats();
  }

  void ChooseCounter(){
   if(HistoryData.Counter!=null){if(Ask("Disconnect PresentMon? The executable will stay on disk."))Save(HistoryData with{Counter=null});return;}
   var dlg=new Microsoft.Win32.OpenFileDialog{Title="Select a trusted PresentMon console executable",Filter="PresentMon CLI|PresentMon*.exe"};
   if(dlg.ShowDialog(win)!=true)return;
   try{
    var file=dlg.FileName;Guard(file);
    if(new Uri(file).IsUnc||!Path.GetFileName(file).StartsWith("PresentMon",StringComparison.OrdinalIgnoreCase)||!Paths.Equals(Path.GetExtension(file),".exe"))throw new IOException("Select a local PresentMon CLI executable.");
    var hash=Digest(file);
    if(Ask("Run this program during future recorded games? Only approve a trusted PresentMon CLI. A matching hash checks for changes, not safety.\n\n"+file+"\nSHA-256  "+hash))Save(HistoryData with{Counter=new(file,hash)});
   }catch(Exception ex){Notice(win,ex.Message);}
  }
  void Stats(){
   Reset();var data=HistoryData;
   Line("Average FPS  /  This PC",true);
   Line("Launch here and keep Vice Forge open until exit. After 15 seconds, Vice Forge samples the window title or new runner log readings once per second. At least 5 readings are needed. Community estimates vary by GPU model and settings.");
   if(installed.Length==0)Line("Find a runner or choose an EXE to get started.");
   foreach(var p in installed){
    var runs=data.Runs.Where(x=>x.Id==RunId(p)&&x.PC==Rig(ThisPC.Value)).ToArray();
    var status=watches.ContainsKey(RunId(p))?"  ·  Monitoring":"";
    Line(p.Label+"   /   "+(runs.Length==0?"No readings":$"{MeanFps(runs):0.#} FPS  ·  {runs.Length} sessions")+status,true);
    Line(p.Dir);
    foreach(var row in runs)Line($"{row.When.ToLocalTime():g}    {row.Average:0.#} FPS    {row.Seconds:0}s    {row.Method}    {row.Version}");
   }
   Line("Recording  /  "+(data.Record?"On":"Off"),true);
   Line("Last 20 sessions per installation, stored locally. For games without FPS in the title, optionally select the official PresentMon console app. It may need Performance Log Users access. No permissions are changed.");
   if(data.Counter!=null)Line(data.Counter.File);
   var options=new WrapPanel();
   options.Children.Add(BuildButton(data.Record?"Stop recording":"Enable recording",()=>Save(HistoryData with{Record=!data.Record})));
   options.Children.Add(BuildButton(data.Counter==null?"Select PresentMon…":"Disconnect PresentMon",ChooseCounter));
   if(data.Runs.Count>0)options.Children.Add(BuildButton("Clear history",()=>{if(Ask("Clear recorded sessions for all runners on this account?"))Save(HistoryData with{Runs=[]});}));
   list.Children.Add(options);
  }
  void Controls(){
   Reset();
   if(installed.Length==0){Line("Choose a runner EXE first.");return;}
   var pick=new ComboBox{ItemsSource=installed,SelectedItem=installed.FirstOrDefault(p=>selected!=null&&Paths.Equals(Identity(p),Identity(selected)))??installed[0],Padding=new Thickness(7)};
   list.Children.Add(pick);
   pick.SelectionChanged+=(_,_)=>{selected=(Profile)pick.SelectedItem;Controls();};
   var p=(Profile)pick.SelectedItem;
   try{
    var tools=new WrapPanel{Margin=new Thickness(0,6,0,0)};
    tools.Children.Add(BuildButton("TrueKeys…",()=>{
     if(!Ask("Review TrueKeys for "+p.Label+"?\n\nIt adds native keyboard and mouse input to a supported game folder and can affect every runner sharing that folder. It is separate from controller mappings. You will choose the game folder and approve the download and installation separately."))return;
     win.Tag=p;win.Close();
    }));
    list.Children.Add(tools);
    var file=BindingPath(p);
    Line(file??p.Dir);
    if(file==null){list.Children.Add(PadPreview(new(Paths)));Line("No bindings.ini found. Start the runner once. If it uses a different layout, use its own settings.");return;}
    var original=BindText(file);
    var fields=new Dictionary<string,TextBox>(Paths);
    var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
    foreach(Match m in BindLine.Matches(original.TrimStart('\uFEFF')).OrderBy(m=>PadKeys.Contains(m.Groups["key"].Value)?0:1)){
     var key=m.Groups["key"].Value;if(!CanBind(key))continue;
     var input=new TextBox{Text=m.Groups["value"].Value,MaxLength=64};
     if(!fields.TryAdd(key,input))throw new IOException("Duplicate action: "+key);
     var row=new DockPanel{Margin=new Thickness(0,3,12,3)};
     row.Children.Add(new TextBlock{Text=key,Width=148,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.LightSteelBlue,TextWrapping=TextWrapping.Wrap});
     row.Children.Add(input);grid.Children.Add(row);
    }
    list.Children.Add(PadPreview(fields));
    if(fields.Count==0){Line("No supported actions found. Use the runner’s settings.");return;}
    Line("Controller action    →    Keyboard or mouse",true);
    Line("Type keys like W, Shift, Space, Mouse1, F2 or none. Separate alternatives with commas where supported. Close the game before saving. Switching runners or tabs discards unsaved edits.");
    list.Children.Add(grid);
    void Apply(bool undo){
     try{
      var edits=fields.ToDictionary(x=>x.Key,x=>x.Value.Text,Paths);
      var updated=undo?BindText(file+PreviousKeys):RewriteKeys(original,edits);
      if(updated==original){Notice(win,"No changes to save.");return;}
      var shared=installed.Where(other=>other!=p&&Paths.Equals(BindingPath(other),file)).Select(other=>other.Label).ToArray();
      var warning=shared.Length==0?"":"\nShared file. Also affects "+string.Join(", ",shared)+".";
      if(!Ask((undo?"Restore the previous bindings?":"Save controls for "+p.Label+"?")+"\n"+file+warning+"\nThe current file will become the backup."))return;
      ReplaceKeys(file,original,updated);Controls();Notice(win,"Bindings saved. Restart the runner to use them.");
     }catch(Exception ex){Notice(win,ex.Message,"Controls");}
    }
    var actions=new WrapPanel{Margin=new Thickness(0,12,0,0)};
    actions.Children.Add(BuildButton("Apply to selected runner",()=>Apply(false)));
    if(File.Exists(file+PreviousKeys))actions.Children.Add(BuildButton("Restore previous",()=>Apply(true)));
    list.Children.Add(actions);
   }catch(Exception ex){Line(ex.Message);}
  }
  tabs.Children.Add(BuildButton("Performance",Stats));tabs.Children.Add(BuildButton("Controls",Controls));Stats();return win;
 }
}
