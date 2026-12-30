using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Manager{
 List<Profile> detectedProfiles=[];
 bool IsHidden(Profile p)=>cfg.HiddenProfiles.Contains(Identity(p),Paths);
 void SetHidden(Profile p,bool hidden,Action save){
  var prior=cfg.HiddenProfiles;
  var preferred=cfg.Preferred;
  cfg.HiddenProfiles=prior.Where(k=>!Paths.Equals(k,Identity(p))).ToList();
  if(hidden){
   cfg.HiddenProfiles.Add(Identity(p));
   if(IsPreferred(p))cfg.Preferred="";
  }
  try{save();}catch{cfg.HiddenProfiles=prior;cfg.Preferred=preferred;throw;}
 }
 void ChangeVisibility(Profile p,bool hide){
  if(busy)return;
  if(hide&&IsPreferred(p)&&!Confirm("Hide "+p.Label+" and clear it as the default? Its files and mods will stay in place."))return;
  try{
   var selected=profile;
   SetHidden(p,hide,Save);
   ApplyProfileFilter(selected??(hide?null:p),hide&&(selected==null||IsHidden(selected)));
   Say((hide?"Hidden":"Restored")+" / "+p.Label+" / "+p.Runner);
  }catch(Exception ex){Say(ex.Message);}
 }
 void HideProfile(object sender,RoutedEventArgs e){
  if(sender is Button{DataContext:Profile p})ChangeVisibility(p,true);
 }
 void ShowHidden(object sender,RoutedEventArgs e){
  if(busy)return;
  var menu=new ContextMenu{Template=(ControlTemplate)FindResource("LibraryPopup"),PlacementTarget=HiddenButton,
   Placement=PlacementMode.Top,MinWidth=HiddenButton.ActualWidth,MaxHeight=295,
   Background=new SolidColorBrush(Color.FromRgb(26,33,54)),Foreground=Brushes.AliceBlue,BorderBrush=Brushes.SlateGray,Padding=new Thickness(5)};
  foreach(var p in detectedProfiles.Where(IsHidden)){
   var entry=new MenuItem{Header="Restore  "+p.Family+"  /  "+p.LocationLabel,ToolTip=LaunchTarget(p),Style=(Style)FindResource("OptionEntry")};
   entry.Click+=(_,_)=>ChangeVisibility(p,false);menu.Items.Add(entry);
  }
  if(menu.HasItems)menu.IsOpen=true;
 }
}
