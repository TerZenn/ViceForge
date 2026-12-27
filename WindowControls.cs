using System.Windows.Automation;
using System.Windows.Media;
partial class Manager{
 void MinimizeApp(object sender,RoutedEventArgs e)=>SystemCommands.MinimizeWindow(this);
 void ToggleSize(object sender,RoutedEventArgs e){
  if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);
  else SystemCommands.MaximizeWindow(this);
 }
 void CloseApp(object sender,RoutedEventArgs e)=>Close();
 protected override void OnStateChanged(EventArgs e){
  base.OnStateChanged(e);
  if(SizeButton==null||WindowState==WindowState.Minimized)return;
  bool max=WindowState==WindowState.Maximized;
  string label=max?"Restore":"Maximize";
  AutomationProperties.SetName(SizeButton,label);
  SizeButton.ToolTip=label;
  SizeIcon.Data=Geometry.Parse(max?"M1,4 H9 V12 H1 Z M4,4 V1 H12 V9 H9":"M1,1 H12 V12 H1 Z");
  AppFrame.Margin=max?new Thickness(30,22,26,28):new Thickness(22,14,18,20);
 }
}
