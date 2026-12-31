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
  ("LT","LT",148,29,0),("RT","RT",492,29,0),("LB","LB",158,60,256),("RB","RB",482,60,512),
  ("LS","LS",160,188,64),("RS","RS",400,280,128),
  ("DpadUp","▲",240,239,1),("DpadDown","▼",240,301,2),("DpadLeft","◀",209,270,4),("DpadRight","▶",271,270,8),
  ("View","❐",275,175,32),("Menu","☰",365,175,16),
  ("Y","Y",480,131,32768),("A","A",480,213,4096),("X","X",438,172,16384),("B","B",522,172,8192)
 ];
 static SolidColorBrush PadInk(string hex)=>new((Color)ColorConverter.ConvertFromString("#"+hex));
 static Canvas ControllerShell(){
  var board=new Canvas{Width=640,Height=405};
  var line=PadInk("C5D2E2");var body=PadInk("151C29");
  void Shape(string path,Brush? fill=null){
   board.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=fill,Stroke=line,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round});
  }
  void Ring(int x,int y,int r){
   var circle=new System.Windows.Shapes.Ellipse{Width=r*2,Height=r*2,Fill=body,Stroke=line,StrokeThickness=2};
   Canvas.SetLeft(circle,x-r);Canvas.SetTop(circle,y-r);board.Children.Add(circle);
  }
  Shape("M 85,85 L 128,18 C 137,5 164,8 169,21 L 177,42 H 463 L 471,21 C 476,8 503,5 512,18 L 555,85 Z",body);
  Shape("M 89,81 Q 96,41 167,37 C 224,33 195,52 234,52 H 406 C 445,52 416,33 473,37 Q 544,41 551,81 Z",body);
  Shape("M 92,77 Q 120,49 194,50 Q 209,50 213,60 Q 219,64 234,64 H 406 Q 421,64 427,60 Q 431,50 446,50 Q 520,49 548,77 M 234,52 V 76 M 406,52 V 76");
  Shape("M 91,83 C 153,67 240,73 320,73 C 400,73 487,67 549,83 C 560,86 620,257 621,308 C 627,386 561,411 518,383 C 474,357 458,340 424,340 Q 320,337 216,340 C 182,340 166,357 122,383 C 79,411 13,386 19,308 C 20,257 80,86 91,83 Z",body);
  Ring(320,114,22);
  Shape("M 305,105 L 312,105 320,117 328,105 335,105 320,128 Z",line);
  Shape("M 309,200 H 331 Q 337,200 337,208 Q 337,216 331,216 H 309 Q 303,216 303,208 Q 303,200 309,200 Z M 320,212 V 204 M 316,208 L 320,204 324,208");
  foreach(var (x,y) in new[]{(160,174),(400,266)}){
   Ring(x,y,46);Ring(x,y+4,42);Ring(x,y+9,37);
  }
  Ring(240,268,47);
  Shape("M 224,254 V 233 Q 240,221 256,233 V 254 H 279 Q 292,270 279,286 H 256 V 310 Q 240,321 224,310 V 286 H 201 Q 188,270 201,254 Z M 224,254 H 256 V 286 H 224 Z");
  foreach(var (key,_,x,y,_) in PadLayout.Where(p=>p.Mask>=4096))Ring(x,y,22);
  return board;
 }
 static readonly ControlTemplate PadCap=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
  <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
   <Border CornerRadius="{TemplateBinding Tag}" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="2">
    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
   </Border>
  </ControlTemplate>
  """);
 static string StickKey(string stem,int x,int y)=>stem+(Math.Abs(x)>Math.Abs(y)?x>0?"Right":"Left":y>0?"Up":"Down");
 static bool PadPressed(PadState state,string key,int mask)=>key switch{
  "LT"=>state.LT>30,"RT"=>state.RT>30,_=>(state.Buttons&mask)!=0
 };
 static FrameworkElement PadPreview(Dictionary<string,TextBox> fields){
  var box=new StackPanel();
  var board=ControllerShell();
  var status=new TextBlock{Foreground=Brushes.LightSteelBlue,HorizontalAlignment=HorizontalAlignment.Center,Text="Connect an XInput controller for live input"};
  var caption=new TextBlock{Foreground=Brushes.Turquoise,FontSize=15,TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center,Text="Select a control to see its binding"};
  var buttons=new Dictionary<string,Button>(Paths);
  var silver=PadInk("CCD7E6");
  var accent=PadInk("FF79B7");
  var dark=PadInk("151C29");
  string active="",last="";
  PadState state=default;
  void Paint(){
   foreach(var (key,_,_,_,mask) in PadLayout){
    var b=buttons[key];
    bool down=PadPressed(state,key,mask);
    bool chosen=Paths.Equals(key,active)||(key=="LS"&&active.StartsWith("Move",StringComparison.OrdinalIgnoreCase))||(key=="RS"&&active.StartsWith("Look",StringComparison.OrdinalIgnoreCase));
    b.Background=down?Brushes.Turquoise:key is "LS" or "RS"?dark:Brushes.Transparent;
    b.BorderBrush=down?Brushes.White:chosen||b.IsMouseOver?accent:key is "LS" or "RS" or "View" or "Menu" or "A" or "B" or "X" or "Y"?silver:Brushes.Transparent;
    b.Foreground=down?Brushes.Black:chosen?accent:silver;
   }
  }
  void Select(string key,bool jump=false){
   active=key;
   caption.Text=fields.TryGetValue(key,out var input)?key+"   →   "+input.Text:key+"   /   No editable binding in this runner";
   Paint();
   if(jump&&input!=null){input.BringIntoView();input.Focus();input.SelectAll();}
  }
  foreach(var (key,label,x,y,_) in PadLayout){
   var button=BuildButton(label,()=>Select(key,true));
   var (width,height,radius,size)=key switch{
    "LT" or "RT"=>(42,21,10,12),"LB" or "RB"=>(68,21,10,12),
    "LS" or "RS"=>(50,50,25,13),"View" or "Menu"=>(30,30,15,16),
    "A" or "B" or "X" or "Y"=>(39,39,20,27),_=>(28,28,6,11)
   };
   button.Template=PadCap;button.Tag=new CornerRadius(radius);button.Width=width;button.Height=height;
   button.Margin=new Thickness(0);button.Padding=new Thickness(0);button.FontSize=size;button.FontWeight=FontWeights.SemiBold;
   button.ToolTip=key;System.Windows.Automation.AutomationProperties.SetName(button,key);
   button.MouseEnter+=(_,_)=>Select(key);button.MouseLeave+=(_,_)=>Paint();
   button.GotKeyboardFocus+=(_,_)=>Select(key);
   Canvas.SetTop(button,y-height/2d);Canvas.SetLeft(button,x-width/2d);
   board.Children.Add(button);buttons.Add(key,button);
  }
  Paint();
  foreach(var (key,field) in fields){
   field.GotKeyboardFocus+=(_,_)=>Select(key);
   field.TextChanged+=(_,_)=>{if(Paths.Equals(active,key))Select(key);};
  }
  box.Children.Add(status);box.Children.Add(new Viewbox{Child=board,Height=300,Stretch=Stretch.Uniform});box.Children.Add(caption);
  var pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
  void Update(PadState next){
   state=next;
   string pressed="";
   foreach(var (key,_,_,_,mask) in PadLayout){
    bool down=PadPressed(state,key,mask);
    if(down)pressed=key;
    if(key is "LS" or "RS"){
     int dx=key=="LS"?state.LX:state.RX,dy=key=="LS"?state.LY:state.RY;
     double scale=12/Math.Max(32768,Math.Sqrt((double)dx*dx+(double)dy*dy));
     buttons[key].RenderTransform=new TranslateTransform(dx*scale,-dy*scale);
     if(!down&&Math.Max(Math.Abs(dx),Math.Abs(dy))>16000)pressed=StickKey(key=="LS"?"Move":"Look",dx,dy);
    }
   }
   if(pressed!=""&&pressed!=last)Select(pressed);else Paint();
   last=pressed;
  }
  int previous=-1;
  pulse.Tick+=(_,_)=>{
   if(!box.IsVisible||Window.GetWindow(box)?.IsActive!=true)return;
   PadState next=default;uint slot=0;
   try{while(slot<4&&ReadGamepad(slot,out next)!=0)slot++;}
   catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException){
    pulse.Stop();Update(default);status.Text="Live input unavailable. Select a control to inspect it.";return;
   }
   if(slot==previous&&next.Packet==state.Packet)return;
   previous=(int)slot;
   status.Text=slot<4?$"Live input  /  Controller {slot+1}":"Connect an XInput controller for live input";
   Update(slot==4?default:next);
  };
#if DEBUG
  box.Tag=(Action<PadState>)Update;
#endif
  box.Loaded+=(_,_)=>pulse.Start();box.Unloaded+=(_,_)=>pulse.Stop();
  return box;
 }
}

