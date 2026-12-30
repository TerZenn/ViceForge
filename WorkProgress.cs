using System.Windows.Media;
partial class Manager{
 sealed class ProgressCanceled(CancellationToken token):OperationCanceledException("Canceled by user.",token);
 // Keep the modal dispatcher responsive. Closing during work requests cancellation
 // and waits for the worker to release any files before the caller cleans up.
 T WithProgress<T>(string title,Func<CancellationToken,IProgress<(string label,double? fraction)>,T> work)
  =>WithWorker<T>(title,(token,progress)=>Task.FromResult(work(token,progress)));
 T WithWorker<T>(string title,Func<CancellationToken,IProgress<(string label,double? fraction)>,Task<T>> work,bool onUI=false){
  using var cancelWork=new CancellationTokenSource();
  var w=new Window{Title=title,Owner=this,Width=560,Height=232,MinWidth=420,MinHeight=210,
   Background=Background,Foreground=Foreground,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  var panel=new StackPanel{Margin=new Thickness(22)};w.Content=panel;
  var status=new TextBlock{Text="Preparing…",TextTrimming=TextTrimming.CharacterEllipsis,FontSize=15};
  var bar=new ProgressBar{Height=10,IsIndeterminate=true,Maximum=1,Foreground=Brushes.Turquoise,Background=Brushes.DarkSlateGray,Margin=new Thickness(0,18,0,18)};
  var stop=BuildButton("Cancel",w.Close);stop.IsCancel=true;stop.HorizontalAlignment=HorizontalAlignment.Right;
  panel.Children.Add(status);panel.Children.Add(bar);panel.Children.Add(stop);
  bool done=false;Exception? failure=null;T result=default!;
  w.Closing+=(_,e)=>{
   if(done)return;
   e.Cancel=true;stop.IsEnabled=false;status.Text="Canceling…";cancelWork.Cancel();
  };
  var progress=new Progress<(string label,double? fraction)>(update=>{
   if(done||cancelWork.IsCancellationRequested)return;
   status.Text=update.label;bar.IsIndeterminate=!update.fraction.HasValue;
   if(update.fraction is double value)bar.Value=value;
  });
  bool started=false;
  w.ContentRendered+=async(_,_)=>{
   if(started)return;
   started=true;
   try{
    cancelWork.Token.ThrowIfCancellationRequested();
    result=onUI?await work(cancelWork.Token,progress):await Task.Run(()=>work(cancelWork.Token,progress));
   }
   catch(Exception ex){failure=ex;}
   finally{done=true;w.Close();}
  };
  ShowPopup(w);
  if(cancelWork.IsCancellationRequested)throw new ProgressCanceled(cancelWork.Token);
  if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
  return result;
 }
 ListBox PreviewRows(string[] lines){
  var list=new ListBox{Style=(Style)FindResource(typeof(ListBox)),ItemsSource=lines,FontFamily=new FontFamily("Consolas"),FontSize=12};
  ScrollViewer.SetCanContentScroll(list,true);
  ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Auto);
  VirtualizingPanel.SetIsVirtualizing(list,true);
  VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
  return list;
 }
}
