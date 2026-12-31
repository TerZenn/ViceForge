using System.Windows.Media;
using System.Windows.Input;
partial class Manager{
 void ResetLog(object sender,MouseButtonEventArgs e){
  AppFrame.RowDefinitions[1].Height=new GridLength(5,GridUnitType.Star);
  AppFrame.RowDefinitions[3].Height=new GridLength(1,GridUnitType.Star);
  e.Handled=true;
 }
 // Keep runner-based identities stable for saved profiles and mod ownership.
 static Profile CustomProfile(string file)=>new(Path.GetFileNameWithoutExtension(file)+" / Custom",Path.GetDirectoryName(file)!,"Custom",Path.GetFileName(file));
 static string LaunchTarget(Profile p){
  var direct=Path.Combine(p.Dir,p.Exe);
  if(p.Family=="Custom"||Profile.Frontends.ContainsKey(p.Exe))return direct;
  foreach(var folder in new[]{p.Dir,p.Runner}.Distinct(Paths))
   foreach(var name in Profile.FrontNames(p.Exe)){
    var candidate=Path.Combine(folder,name);
    if(File.Exists(candidate))return candidate;
   }
  return direct;
 }
 static ProcessStartInfo LaunchInfo(Profile p){
  if(!Path.IsPathFullyQualified(p.Dir)||Path.GetExtension(p.Exe).ToLowerInvariant()!=".exe"||!(p.Family=="Custom"&&p.Exe==Path.GetFileName(p.Exe))&&!Profile.At(p.Runner).Concat(Profile.FrontOnly(p.Runner)).Any(q=>Paths.Equals(Identity(q),Identity(p))))
   throw new IOException("Launcher unavailable. Use Find launchers to update this profile.");
  var file=Path.GetFullPath(LaunchTarget(p));
  Guard(file);
  if(!File.Exists(file))throw new IOException("Launcher missing: "+file+". Check the launcher installation.");
  return new ProcessStartInfo(file){WorkingDirectory=Path.GetDirectoryName(file)!,UseShellExecute=false};
 }
 void LaunchProfile(object sender,RoutedEventArgs e){
  if(busy||profile is not Profile p)return;
  try{
   var info=LaunchInfo(p);

   if((p.Family=="Custom"||p.Family.StartsWith("Vodka")&&Paths.Equals(info.FileName,Path.Combine(p.Dir,p.Exe))&&!Profile.Frontends.ContainsKey(p.Exe))&&!Confirm("Start this executable directly? It may open the game without a launcher window.\n"+info.FileName))return;
   using var process=Process.Start(info)??throw new IOException("Windows did not start the launcher.");
   Say("Started "+p.Family+" / "+info.FileName);
   WatchRun(p,process.Id,DateTime.UtcNow.AddSeconds(-3));
  }catch(Exception ex){Say("Launch failed / "+ex.Message);Notice(this,ex.Message,"Cannot launch "+p.Family);}
 }
 int taps;
 long lastTap;
 bool LogoTap(long now){
  taps=now-lastTap>600?1:taps+1;
  lastTap=now;
  if(taps<3)return false;
  taps=0;return true;
 }
 void BrandClick(object sender,MouseButtonEventArgs e){
  e.Handled=true;
  if(!busy&&LogoTap(Environment.TickCount64))ShowPopup(BlackjackWindow());
 }
 sealed class Round{
  readonly Queue<int> deck;
  public List<int> Player=[],Dealer=[];
  public string Result="";
  public bool Done=>Result!="";
  public static int Score(IEnumerable<int> cards){
   int total=0,aces=0;
   foreach(int card in cards){int rank=card%13+1;if(rank==1)aces++;total+=Math.Min(rank,10);}
   return total+(aces>0&&total<=11?10:0);
  }
  public Round(int[]? order=null){
   if(order==null){order=Enumerable.Range(0,52).ToArray();Random.Shared.Shuffle(order);}
   deck=new(order);
   for(int i=0;i<2;i++){Player.Add(deck.Dequeue());Dealer.Add(deck.Dequeue());}
   if(Score(Player)==21||Score(Dealer)==21)
    Result=Score(Player)==Score(Dealer)?"Push • two blackjacks":Score(Player)==21?"Blackjack! You win":"Dealer blackjack";
  }
  public void Hit(){
   if(Done)return;
   Player.Add(deck.Dequeue());
   if(Score(Player)>21)Result="You bust • dealer wins";
   else if(Score(Player)==21)Stand();
  }
  public void Stand(){
   if(Done)return;
   while(Score(Dealer)<17)Dealer.Add(deck.Dequeue());
   int d=Score(Dealer),p=Score(Player);
   Result=d>21?"Dealer busts • you win":p==d?"Push • tie":p>d?"You win":"Dealer wins";
  }
 }
 Window BlackjackWindow(){
  var w=new Window{Owner=this,Title="Midnight Blackjack",Width=800,Height=510,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,Icon=Icon,ShowInTaskbar=false};
  var table=new StackPanel{Margin=new Thickness(26,18,26,12)};
  var layout=new Grid();
  layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(298)});
  layout.ColumnDefinitions.Add(new ColumnDefinition());
  w.Content=layout;
  Grid.SetColumn(table,1);layout.Children.Add(table);
  var portrait=new Grid{ClipToBounds=true};
  layout.Children.Add(portrait);
  var art=new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/MidnightDealer.png"));
  var dealer=new Image{Source=art,Stretch=Stretch.UniformToFill};
  RenderOptions.SetBitmapScalingMode(dealer,BitmapScalingMode.HighQuality);
  System.Windows.Automation.AutomationProperties.SetName(dealer,"Ruby, the blackjack dealer");
  portrait.Children.Add(dealer);
  var shade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
  shade.GradientStops.Add(new GradientStop(Colors.Transparent,.56));
  shade.GradientStops.Add(new GradientStop(Color.FromArgb(232,19,12,39),.84));
  shade.GradientStops.Add(new GradientStop(Color.FromRgb(12,13,29),1));
  portrait.Children.Add(new Border{Background=shade});
  var bio=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(22,0,15,22)};
  bio.Children.Add(new TextBlock{Text="RUBY  \u2665",FontSize=29,FontWeight=FontWeights.Black,Foreground=Brushes.HotPink});
  bio.Children.Add(new TextBlock{Text="BLACKJACK DEALER   /   ESCORT",FontSize=12,FontWeight=FontWeights.Bold,Foreground=Brushes.Turquoise});
  var line=new TextBlock{FontSize=15,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.WhiteSmoke,Margin=new Thickness(0,7,0,0)};
  bio.Children.Add(line);portrait.Children.Add(bio);
  TextBlock Label(string text,double size,Brush color){
   var t=new TextBlock{Text=text,FontSize=size,Foreground=color,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center};
   table.Children.Add(t);return t;
  }
  WrapPanel Hand(){
   var row=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,7,0,10)};
   table.Children.Add(new Viewbox{Child=row,Height=100,StretchDirection=StretchDirection.DownOnly});return row;
  }
  Label("MIDNIGHT   ♠   BLACKJACK",23,Brushes.HotPink);
  Label("Dealer stands on 17",13,Brushes.LightSteelBlue).Margin=new Thickness(0,1,0,12);
  var house=Label("",15,Brushes.Turquoise);var upper=Hand();
  var player=Label("",15,Brushes.Turquoise);var lower=Hand();
  var status=Label("",18,Brushes.WhiteSmoke);
  var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,10)};
  table.Children.Add(actions);
  Label("I'll make my own with black jack and hookers",15,Brushes.LightSteelBlue);
  Button ActionButton(string name){
   var b=new Button{Content=name,Style=(Style)FindResource(typeof(Button)),MinWidth=100};
   actions.Children.Add(b);return b;
  }
  var hit=ActionButton("Hit");var stand=ActionButton("Stand");var deal=ActionButton("Deal again");
  var round=new Round();
  void Draw(Panel row,List<int> cards,bool hide){
   row.Children.Clear();
   foreach(int card in cards){
    bool back=hide&&row.Children.Count==1;
    var suit="♠♥♦♣"[card/13];
    var rank=card%13==9?"10":"A23456789TJQK"[card%13].ToString();
    row.Children.Add(new Border{Width=62,Height=82,Margin=new Thickness(4,0,4,0),CornerRadius=new CornerRadius(7),
     BorderBrush=back?Brushes.HotPink:Brushes.White,BorderThickness=new Thickness(2),Background=back?Brushes.MidnightBlue:Brushes.AliceBlue,
     Child=new TextBlock{Text=back?"VFL":rank+"\n"+suit,FontSize=back?17:23,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
      Foreground=back?Brushes.Turquoise:suit is '♥' or '♦'?Brushes.Crimson:Brushes.MidnightBlue}});
   }
  }
  void Render(){
   Draw(upper,round.Dealer,!round.Done);Draw(lower,round.Player,false);
   house.Text=round.Done?"DEALER   "+Round.Score(round.Dealer):"DEALER";
   player.Text="YOU   "+Round.Score(round.Player);
   line.Text=!round.Done?(round.Player.Count==2?"My time costs extra. The cards are free.":"Feeling lucky, sweetheart?"):
    round.Result.StartsWith("Push")?"Even. Buy me a drink instead.":
    round.Result.Contains("You win")||round.Result.Contains("you win")?"Keep the chips. I take tips.":"House wins. Care for another?";
   status.Text=round.Done?round.Result:"Hit or stand?";
   hit.IsEnabled=stand.IsEnabled=!round.Done;deal.IsEnabled=round.Done;
  }
  hit.Click+=(_,_)=>{round.Hit();Render();};
  stand.Click+=(_,_)=>{round.Stand();Render();};
  deal.Click+=(_,_)=>{round=new Round();Render();};
  Render();return w;
 }
}
