using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;
partial class Manager{
 [StructLayout(LayoutKind.Sequential)]
 struct PadState{
  public uint Packet;
  public ushort Buttons;
  public byte LT,RT;
  public short LX,LY,RX,RY;
 }
 [DllImport("xinput1_4.dll",EntryPoint="XInputGetState"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 static extern uint ReadGamepad(uint slot,out PadState state);
 static readonly (string Key,string Label,int X,int Y,int Mask)[] PadLayout=[
  ("LT","LT",99,14,0),("RT","RT",459,14,0),("LB","LB",99,49,256),("RB","RB",459,49,512),
  ("LS","LS",110,111,64),("RS","RS",363,166,128),
  ("DpadUp","▲",191,132,1),("DpadDown","▼",191,196,2),("DpadLeft","◀",151,164,4),("DpadRight","▶",231,164,8),
  ("View","View",224,88,32),("Menu","Menu",334,88,16),
  ("Y","Y",454,74,32768),("A","A",454,144,4096),("X","X",410,109,16384),("B","B",498,109,8192)
 ];
 static string StickKey(string stem,int x,int y)=>stem+(Math.Abs(x)>Math.Abs(y)?x>0?"Right":"Left":y>0?"Up":"Down");
 static bool PadPressed(PadState state,string key,int mask)=>key switch{
  "LT"=>state.LT>30,"RT"=>state.RT>30,_=>(state.Buttons&mask)!=0
 };
 static FrameworkElement PadPreview(Dictionary<string,TextBox> fields){
  var box=new StackPanel();
  var board=new Canvas{Width=560,Height=260};
  var shell=new System.Windows.Shapes.Path{Fill=new SolidColorBrush(Color.FromRgb(24,35,58)),Stroke=Brushes.SteelBlue,StrokeThickness=2,
   Data=Geometry.Parse("M 98,35 C 42,35 34,94 10,219 Q 9,275 58,247 L 131,198 Q 176,241 230,211 L 331,211 Q 391,242 429,198 L 502,247 Q 551,275 550,219 C 526,94 518,35 462,35 Q 280,62 98,35 Z")};
  board.Children.Add(shell);
  var status=new TextBlock{Foreground=Brushes.LightSteelBlue,HorizontalAlignment=HorizontalAlignment.Center,Text="Controller preview  ·  Connect an Xbox-compatible pad for live input"};
  var caption=new TextBlock{Foreground=Brushes.Turquoise,FontSize=15,TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center,Text="Select a button to find its binding"};
  var buttons=new Dictionary<string,Button>(Paths);
  string active="";
  void Select(string key,bool jump=false){
   active=key;
   caption.Text=fields.TryGetValue(key,out var input)?key+"   →   "+input.Text:key+"   /   No editable binding in this runner";
   if(jump&&input!=null){input.BringIntoView();input.Focus();input.SelectAll();}
  }
  foreach(var (key,label,x,y,mask) in PadLayout){
   var button=BuildButton(label,()=>Select(key,true));
   button.Width=key is "View" or "Menu"?62:39;button.Height=30;
   button.Margin=new Thickness(0);button.Padding=new Thickness(0);button.FontSize=13;
   button.ToolTip=key;button.MouseEnter+=(_,_)=>Select(key);
   Canvas.SetTop(button,y-15);Canvas.SetLeft(button,x-button.Width/2);
   board.Children.Add(button);buttons.Add(key,button);
  }
  foreach(var (key,field) in fields){
   field.GotKeyboardFocus+=(_,_)=>Select(key);
   field.TextChanged+=(_,_)=>{if(active==key)Select(key);};
  }
  box.Children.Add(status);box.Children.Add(new Viewbox{Child=board,Height=219,Stretch=Stretch.Uniform});box.Children.Add(caption);
  var pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
  var idle=new SolidColorBrush(Color.FromRgb(43,57,82));var selected=new SolidColorBrush(Color.FromRgb(146,45,109));
  string last="";
  pulse.Tick+=(_,_)=>{
   if(!box.IsVisible||Window.GetWindow(box)?.IsActive!=true)return;
   PadState state=default;uint slot=0;
   try{while(slot<4&&ReadGamepad(slot,out state)!=0)slot++;}
   catch(DllNotFoundException){pulse.Stop();return;}catch(EntryPointNotFoundException){pulse.Stop();return;}
   if(slot==4)state=default;
   status.Text=slot<4?$"Live input  /  Controller {slot+1}":"Preview  /  Connect an XInput controller for live input";
   var pressed="";
   foreach(var (key,_,x,y,mask) in PadLayout){
    var b=buttons[key];bool down=PadPressed(state,key,mask);
    if(down)pressed=key;
    b.Background=down?Brushes.Turquoise:active==key?selected:idle;b.Foreground=down?Brushes.Black:Brushes.WhiteSmoke;
    if(key is "LS" or "RS"){
     int dx=key=="LS"?state.LX:state.RX,dy=key=="LS"?state.LY:state.RY;
     b.RenderTransform=new TranslateTransform(dx/2400d,-dy/2400d);
     if(!down&&Math.Max(Math.Abs(dx),Math.Abs(dy))>16000)pressed=StickKey(key=="LS"?"Move":"Look",dx,dy);
    }
   }
   if(pressed!=""&&pressed!=last)Select(pressed);
   last=pressed;
  };
  box.Loaded+=(_,_)=>pulse.Start();box.Unloaded+=(_,_)=>pulse.Stop();
  return box;
 }
}
