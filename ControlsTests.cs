#if DEBUG
using System.IO.Compression;
partial class Manager{
 static void TestControlsUpdate(string root,Action<bool,string> check){
  var cfg=new Config();var folder=Directory.CreateDirectory(Path.Combine(root,"custom")).FullName;
  var exe=Path.Combine(folder,"TestRunner.exe");File.WriteAllBytes(exe,[]);
  var custom=RegisterRunner(exe,cfg);RegisterRunner(exe,cfg);
  check(custom.Family=="Custom"&&LaunchTarget(custom)==exe&&cfg.CustomExecutables.Count==1,"unlisted runner registration is additive and idempotent");
  var primary=Path.Combine(folder,"vodka.exe");var front=Path.Combine(folder,"vodka-launcher.exe");
  File.WriteAllBytes(primary,[]);File.WriteAllBytes(front,[]);
  check(RegisterRunner(primary,cfg)==RegisterRunner(front,cfg)&&cfg.LauncherRoots.Count==1&&cfg.CustomExecutables.Count==1,"selecting game or frontend maps to one known runner");
  File.Delete(primary);File.Delete(front);File.Delete(exe);
  var pad=new PadState{Buttons=4096,LT=64};
  check(PadPressed(pad,"A",4096)&&!PadPressed(pad,"B",8192)&&PadPressed(pad,"LT",0)&&!PadPressed(pad,"RT",0)&&StickKey("Look",-32768,0)=="LookLeft","XInput buttons, trigger threshold and stick directions");
  var input=new TextBox{Text="Space"};var preview=(StackPanel)PadPreview(new(Paths){{"A",input}});
  var drawing=(Canvas)((Viewbox)preview.Children[1]).Child;
  drawing.Children.OfType<Button>().Single(b=>Equals(b.Content,"A")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  input.Text="Enter";
  check(((TextBlock)preview.Children[2]).Text.Contains("Enter"),"select controller button and update preview live");
  var keys=PadKeys.ToDictionary(k=>k.ToLowerInvariant(),k=>new TextBox{Text="Space"},Paths);
  var live=(StackPanel)PadPreview(keys);
  var canvas=(Canvas)((Viewbox)live.Children[1]).Child;
  var update=(Action<PadState>)live.Tag;
  var caption=(TextBlock)live.Children[2];
  var caps=canvas.Children.OfType<Button>().ToDictionary(System.Windows.Automation.AutomationProperties.GetName,Paths);
  check(caps.Count==16,"all controller hit targets available");
  foreach(var (key,_,x,y,mask) in PadLayout){
   var button=caps[key];
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   keys[key].Text="F4";
   check(caption.Text.Contains("F4")&&caps.Values.Count(b=>Math.Abs(Canvas.GetLeft(b)+b.Width/2-x)<b.Width/2&&Math.Abs(Canvas.GetTop(b)+b.Height/2-y)<b.Height/2)==1,"unique control and case-insensitive caption / "+key);
   update(new PadState{Buttons=(ushort)mask,LT=(byte)(key=="LT"?31:0),RT=(byte)(key=="RT"?31:0)});
   check(button.Background==System.Windows.Media.Brushes.Turquoise&&caps.Values.Count(b=>b.Background==System.Windows.Media.Brushes.Turquoise)==1,"live press / "+key);
   update(default);
  }
  update(new PadState{LX=short.MinValue,LY=short.MaxValue,RT=30});
  var offset=(System.Windows.Media.TranslateTransform)caps["LS"].RenderTransform;
  check(caption.Text.StartsWith("MoveLeft")&&offset.X<0&&offset.Y<0&&Math.Sqrt(offset.X*offset.X+offset.Y*offset.Y)<12.01&&caps["RT"].Background!=System.Windows.Media.Brushes.Turquoise,"diagonal stick range and trigger dead zone");
  update(new PadState{RY=short.MinValue,Buttons=4097});
  check(caption.Text.StartsWith("A ")&&caps["DpadUp"].Background==System.Windows.Media.Brushes.Turquoise,"simultaneous input");
  update(default);
  check(caps.Values.All(b=>b.Background!=System.Windows.Media.Brushes.Turquoise)&&((System.Windows.Media.TranslateTransform)caps["RS"].RenderTransform).Y==0,"disconnect clears live presses and recenters sticks");
  canvas.Measure(new Size(640,405));canvas.Arrange(new Rect(0,0,640,405));canvas.UpdateLayout();
  var frame=new System.Windows.Media.Imaging.RenderTargetBitmap(640,405,96,96,System.Windows.Media.PixelFormats.Pbgra32);
  frame.Render(canvas);
  if(Environment.GetEnvironmentVariable("VF_PREVIEW")=="1"){
   var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
   png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
   using var file=File.Create("obj/controller109.png");png.Save(file);
  }
  var asset=new Asset("truekeys-0.6.3-windows.zip","https://github.com/FiveNine/truekeys/releases/download/v0.6.3/truekeys-0.6.3-windows.zip",100,"sha256:"+new string('a',64));
  var release=new ReleaseData("v0.6.3",null,[asset]);
  check(KeysAsset(release)==asset,"official TrueKeys Windows ZIP only");
  foreach(var bad in new[]{asset with{digest=null},asset with{browser_download_url="https://example.org/"+asset.name}}){
   try{KeysAsset(release with{assets=[bad]});check(false,"bad asset");}catch(IOException){}
  }
  for(int stop=0;stop<=3;stop++){
   var order="";
   var result=KeysConsent(()=>{order+="D";return stop!=0;},()=>{order+="R";return Task.FromResult(stop!=1);},()=>{order+="A";return stop!=2;},()=>{order+="I";return Task.CompletedTask;}).GetAwaiter().GetResult();
   check(result==(stop==3)&&order=="DRAI"[..(stop+1)],"TrueKeys consent and installation sequence / "+order);
  }
  var stage=Directory.CreateDirectory(Path.Combine(root,"keys")).FullName;
  string Archive(string name,params string[] names){
   var path=Path.Combine(stage,name+".zip");
   using var writer=ZipFile.Open(path,ZipArchiveMode.Create);
   foreach(var entry in names){using var stream=writer.CreateEntry(entry).Open();stream.WriteByte(42);}
   return path;
  }
  foreach(var bad in new[]{Archive("paths","../truekeys.exe","truekeys.dll"),Archive("missing","truekeys.exe"),Archive("extra","truekeys.exe","truekeys.dll","other.dll")}){
   try{ExtractKeys(bad,stage);check(false,"unsafe TrueKeys package");}catch(IOException){}
  }
  var pair=ExtractKeys(Archive("release","truekeys.exe","truekeys.dll","LICENSE.txt","THIRD-PARTY.txt"),stage);
  check(pair.All(File.Exists)&&pair.Length==2&&!File.Exists(Path.Combine(root,"truekeys.exe")),"TrueKeys staging and archive rejection");
  var command=KeysCommand(pair[0],@"D:\Example game",false);
  check(!command.UseShellExecute&&command.ArgumentList.SequenceEqual(["--install",@"D:\Example game"])&&KeysCommand(pair[0],root,true).ArgumentList[0]=="--uninstall","installer receives one explicitly selected folder and no runner override");
  var rows=ParseSessions("""
  {"sessions":[
  {"port":"vodka-continued","os":"windows","sid":"a","avg":60,"measured":61,"machine":"NVIDIA GeForce RTX 3080 · AMD Ryzen 7 9700X 8-Core Processor · 31 GB"},
  {"port":"vodka-continued","os":"windows","sid":"a","avg":10,"measured":60},
  {"port":"vodka-continued","os":"windows","sid":"b","avg":40,"measured":40,"machine":"RTX 3080 · Ryzen 7 9700X · 32 GB"},
  {"port":"vodka-continued","os":"windows","avg":20,"measured":90,"machine":"RTX 3080 Ti · Ryzen 7 9700X · 32 GB"},
  {"port":"vodka-continued","os":"linux","avg":10,"measured":60},
  {"port":"suspect","name":"Suspect (Native)","os":"windows","avg":20,"measured":20}]}
  """);
  var gpu=new Adapter("NVIDIA","NVIDIA GeForce RTX 3080",10);
  var estimate=SessionEstimate(rows,BoardPort(Sources[0]),gpu,ProcessorModel("AMD Ryzen 7 9700X 8-Core Processor"),32);
  check(rows.Length==4&&estimate.Contains("50 FPS")&&estimate.Contains("Similar PC")&&estimate.Contains("n=2"),"FPS matches GPU, CPU and RAM while excluding duplicate, different model and Linux reports");
  check(SessionEstimate(rows,"vodka-continued",gpu,"",0).Contains("Same GPU")&&SessionEstimate(rows,"suspect",gpu,"",0)==""&&SessionEstimate(rows,"suspect-native",gpu,"",0).Contains("All Windows"),"separate runner versions and label broad samples");
  check(HistoricalPaces("""{"builds":{"vodka":{"status":"retired","testers":5,"gta":{"fps":28}}}}""")["vodka"]["All systems"].Fps==28,"historical FPS separate from active publisher list");
  check(RaceKey(RacePublisher(Sources[5])+"@relay.example")==RacePublisher(Sources[5]),"stable runner identity across relay changes");
 }
}
#endif
