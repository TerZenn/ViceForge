#if DEBUG
partial class Manager{
 void TestRunnerTools(string root,Action<bool,string> check){
  var dir=Directory.CreateDirectory(Path.Combine(root,"tools")).FullName;
  TestControlsUpdate(dir,check);
  var p=new Profile("Test",dir,"Larp",@"bin\larp.exe");
  Directory.CreateDirectory(p.Runner);
  using var json=JsonDocument.Parse("""{"filters":{"AMD+Windows":{"testers":15,"gta":{"fps":52}}},"byVendor":{"AMD":{"reports":34,"fps":40},"Intel":{"reports":0,"fps":66}}}""");
  var speeds=ReadPaces(json.RootElement);
  var pc=new PcHardware(22631,true,true,32,[new("AMD","card",12)]);
  check(speeds.Count==2&&Prediction(pc,null,speeds,[]).Contains("52 FPS")&&Prediction(pc,null,null,[]).Contains("unavailable"),"hardware-specific estimates and no unsupported claims");
  var sample=new RunSample(RunId(p),"1",Rig(pc),DateTime.UtcNow,"Window",600,10);
  var file=Path.Combine(dir,"stats.json");
  WriteMetrics(file,new([sample,sample with{Seconds=20}]));
  var runs=ReadMetrics(file).Runs;
  check(Prediction(pc,null,speeds,runs.ToArray()).Contains("40 FPS"),"weighted measured FPS overrides estimate after restart");
  try{PresentRate(new(file,"invalid"),55,CancellationToken.None).GetAwaiter().GetResult();check(false,"changed counter");}
  catch(IOException ex){check(ex.Message.StartsWith("Counter changed"),"refuse changed counter before launch");}
  var csv=new PresentStream(55);
  csv.Accept("Application,ProcessID,SwapChainAddress,MsBetweenPresents");
  for(int i=0;i<300;i++){csv.Accept("game.exe,55,A,20");csv.Accept("game.exe,56,A,10");}
  csv.Accept("game.exe,55,B,400");csv.Accept("game.exe,55,A,NaN");
  check(csv.Best.frames==300&&Math.Abs(csv.Best.seconds-6)<.001,"PresentMon filters unrelated processes and secondary chains");
  check(TitleRate("Runner | 68.5 fps, 14.6 ms/frame")==68.5&&TitleRate("FPS: 59,2")==59.2&&TitleRate("1280 x 720")==0,"window FPS decimal and absent");
  var log=Path.Combine(p.Runner,"larp.log");
  File.WriteAllText(log,"60 fps\n");var watcher=new RunnerLog(Path.Combine(dir,p.Exe));
  File.AppendAllText(log,"FPS limit: 50 fps\nFPS: 4");
  check(watcher.Read()==0,"old and partial log frames ignored");
  File.AppendAllText(log,"2\n");
  check(watcher.Read()==42&&watcher.Read()==0,"log samples read once");
  File.WriteAllText(log,"35 fps\n");check(watcher.Read()==35,"rotated logs");
  check(BindingPath(p)==null,"no configuration invented");
  var ini=Path.Combine(p.Runner,"bindings.ini");var before="\uFEFF# keep\r\nA = Shift, Enter   # jump\r\nSensitivity = 0.135\r\nHorn = N\r\n";
  File.WriteAllText(ini,"A = Shift\r\n  \t[Car]\r\nB = Space");
  try{BindText(ini);check(false,"indented section allowed");}
  catch(IOException){check(File.ReadAllText(ini).Contains("[Car]"),"indented sections refused without changing bindings");}
  File.WriteAllText(ini,before);
  var after=RewriteKeys(before,new(){{"A","Space, F2"}});
  check(after==before.Replace("Shift, Enter","Space, F2")&&BindingPath(p)==ini,"retain BOM, whitespace, comments and unrelated settings");
  foreach(var bad in new[]{"R\nEnabled=1","A, B","none, X","invalid"}){
   try{RewriteKeys(before,new(){{"Horn",bad}});check(false,"invalid input accepted");}catch(IOException){}
  }
  ReplaceKeys(ini,before,after);
  check(BindText(ini)==after&&BindText(ini+PreviousKeys)==before,"save bindings with original backup");
  try{ReplaceKeys(ini,before,before+"X");check(false,"stale edit");}catch(IOException){}
  ReplaceKeys(ini,after,BindText(ini+PreviousKeys));
  check(BindText(ini)==before&&BindText(ini+PreviousKeys)==after,"restore and preserve undo");
  var prior=metrics;metrics=new([]);
  var other=new Profile("Other",Directory.CreateDirectory(Path.Combine(dir,"other")).FullName,"Custom","other.exe");
  var otherFile=Path.Combine(other.Dir,"bindings.ini");File.WriteAllText(otherFile,before);
  var win=ToolsPanel([p,other],p);
  var dock=(DockPanel)win.Content;var tabs=(WrapPanel)dock.Children[0];var list=(StackPanel)((ScrollViewer)dock.Children[1]).Content;
  void Click(int i)=>((Button)tabs.Children[i]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Click(1);
  var grid=list.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single();
  ((TextBox)((DockPanel)grid.Children[0]).Children[1]).Text="F2";
  Click(0);check(BindText(ini)==before&&list.Children.OfType<TextBlock>().Any(x=>x.Text.Contains("No readings")),"controls cancel back to stats without writes");
  win.ShowInTaskbar=false;win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=-5000;win.Show();
  Click(1);
  var edit=list.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single();
  ((TextBox)((DockPanel)edit.Children[0]).Children[1]).Text="F2";
  void Respond(string label){
   win.Dispatcher.InvokeAsync(()=>{
    var box=win.OwnedWindows.Cast<Window>().First(w=>w.IsVisible);
    IEnumerable<Button> Buttons(DependencyObject obj){
     if(obj is Button b)yield return b;
     foreach(var child in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>())
      foreach(var button in Buttons(child))yield return button;
    }
    var button=Buttons(box).FirstOrDefault(b=>Equals(b.Content,label));
    if(button==null){box.Close();return;}
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   },System.Windows.Threading.DispatcherPriority.Background);
  }
  void Apply(int index,bool confirm){
   Respond(confirm?"Yes":"No");
   if(confirm)Respond("OK");
   ((Button)list.Children.OfType<WrapPanel>().Last().Children[index]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }
  Respond("No");
  ((Button)list.Children.OfType<WrapPanel>().First().Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  check(win.Tag==null&&win.IsVisible&&BindText(ini)==before,"declining TrueKeys stays in Controls without changing bindings");
  Apply(0,false);check(BindText(ini)==before,"decline binding save");
  Apply(0,true);check(BindText(ini)==before.Replace("Shift, Enter","F2"),"confirm save and refresh actions");
  Apply(1,true);check(BindText(ini)==before,"restore from controls and return to editor");
  list.Children.OfType<ComboBox>().Single().SelectedItem=other;
  var another=list.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single();
  ((TextBox)((DockPanel)another.Children[0]).Children[1]).Text="F3";
  Apply(0,true);check(BindText(ini)==before&&BindText(otherFile)==before.Replace("Shift, Enter","F3"),"only selected runner changes after switching controls");
  Respond("Yes");
  ((Button)list.Children.OfType<WrapPanel>().First().Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  check(!win.IsVisible&&Equals(win.Tag,other),"TrueKeys handoff targets selected runner only after consent");
  metrics=prior;
 }
}
#endif
