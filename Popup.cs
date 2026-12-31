using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Shell;
partial class Manager{
 bool? ShowPopup(Window win){
  var body=(UIElement)win.Content;
  win.Content=null;
  win.Icon=Icon;
  win.ResizeMode=ResizeMode.CanResize;
  win.MinWidth=Math.Max(win.MinWidth,Math.Min(win.Width,460));
  win.MinHeight=Math.Max(win.MinHeight,150);
  if(!double.IsNaN(win.Height))win.Height+=22;
  win.MaxHeight=Math.Min(win.MaxHeight,SystemParameters.WorkArea.Height);
  win.MaxWidth=SystemParameters.WorkArea.Width;
  WindowChrome.SetWindowChrome(win,new WindowChrome{CaptionHeight=48,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
  var frame=new DockPanel();
  var bar=new DockPanel{Height=48,Margin=new Thickness(14,0,6,0)};
  DockPanel.SetDock(bar,Dock.Top);frame.Children.Add(bar);
  var controls=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(controls,Dock.Right);bar.Children.Add(controls);
  bar.Children.Add(new TextBlock{Text=win.Title,Foreground=Brushes.Turquoise,VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=14});
  Button Control(string name,string geometry,Action action){
   var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse(geometry),Width=13,Height=13,Stroke=Brushes.LightSteelBlue,StrokeThickness=1.4};
   var b=new Button{Content=icon,Tag=name,ToolTip=name,Style=(Style)FindResource("CaptionControl")};
   AutomationProperties.SetName(b,name);b.Click+=(_,_)=>action();controls.Children.Add(b);return b;
  }
  Control("Minimize","M0,6 L12,6",()=>SystemCommands.MinimizeWindow(win));
  const string square="M1,1 H12 V12 H1 Z";
  var toggle=Control("Maximize",square,()=>{if(win.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(win);else SystemCommands.MaximizeWindow(win);});
  Control("Close","M1,1 L12,12 M12,1 L1,12",win.Close);
  win.StateChanged+=(_,_)=>{
   if(win.WindowState==WindowState.Minimized)return;
   bool max=win.WindowState==WindowState.Maximized;
   frame.Margin=new Thickness(max?8:0);
   var label=max?"Restore":"Maximize";
   toggle.ToolTip=label;AutomationProperties.SetName(toggle,label);
   ((System.Windows.Shapes.Path)toggle.Content).Data=Geometry.Parse(max?"M1,4 H9 V12 H1 Z M4,4 V1 H12 V9 H9":square);
  };
  frame.Children.Add(body);win.Content=frame;
  return win.ShowDialog();
 }
 MessageBoxResult Notice(Window owner,string message,string title="Vice Forge Launcher",MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.None,MessageBoxResult fallback=MessageBoxResult.No,string yes="Yes",string no="No",string? reviewLabel=null,Action<Window>? review=null){
  var win=ToolWindow(owner,title);
  var panel=new StackPanel{Margin=new Thickness(20)};
  win.Content=panel;
  panel.Children.Add(new ScrollViewer{MaxHeight=SystemParameters.WorkArea.Height*.55,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,FontSize=15,Margin=new Thickness(0,0,0,18)}});
  var row=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};panel.Children.Add(row);
  var result=buttons==MessageBoxButton.YesNo?MessageBoxResult.No:MessageBoxResult.OK;
  void Choice(string caption,MessageBoxResult answer,bool primary){
   var b=BuildButton(caption,()=>{result=answer;win.Close();});
   b.IsDefault=primary;row.Children.Add(b);
   if(primary)win.ContentRendered+=(_,_)=>b.Focus();
  }
  if(review!=null&&reviewLabel!=null)row.Children.Add(BuildButton(reviewLabel,()=>review(win)));
  if(buttons==MessageBoxButton.YesNo){Choice(yes,MessageBoxResult.Yes,false);Choice(no,MessageBoxResult.No,true);}
  else Choice("OK",MessageBoxResult.OK,true);
  ShowPopup(win);return result;
 }
}
