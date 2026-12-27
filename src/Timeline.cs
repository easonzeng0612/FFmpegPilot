using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class ConverterApp {
 sealed class Wave {
  public int[] peaks=new int[65536];
  public int count,max;
  public double length,left,right,origin,span;
 }
 Wave selectionWave;

 // Stream PCM and coalesce neighbouring peaks as needed. Memory stays bounded.
 Wave ReadWave(string file){
  const int rate=12000;
  var info=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg","bin","ffmpeg.exe"),
   "-v error -nostdin -i "+Q(file)+" -map 0:a:0 -ac 1 -ar "+rate+" -f s16le pipe:1"){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  var wave=new Wave();
  using(var p=Process.Start(info)){
   active=p;
   try{
    if(cancel)throw new OperationCanceledException();
    var errors=p.StandardError.ReadToEndAsync();
    var stream=p.StandardOutput.BaseStream;
    byte[] buffer=new byte[32768];
    long samples=0,step=12;
    int n,carry=0;
    while((n=stream.Read(buffer,carry,buffer.Length-carry))>0){
     n+=carry;
     for(int i=0;i+1<n;i+=2){
      if(samples==step*wave.peaks.Length){
       for(int j=0;j<wave.peaks.Length/2;j++)wave.peaks[j]=Math.Max(wave.peaks[2*j],wave.peaks[2*j+1]);
       Array.Clear(wave.peaks,wave.peaks.Length/2,wave.peaks.Length/2);
       step*=2;
      }
      int value=Math.Abs((int)(short)(buffer[i]|buffer[i+1]<<8));
      int bin=(int)(samples++/step);
      if(value>wave.peaks[bin])wave.peaks[bin]=value;
      if(value>wave.max)wave.max=value;
     }
     carry=n%2;if(carry!=0)buffer[0]=buffer[n-1];
    }
    p.WaitForExit();
    if(cancel)throw new OperationCanceledException();
    if(p.ExitCode!=0||samples==0)throw new Exception(L("无法读取音频波形。","Cannot decode audio. ")+errors.Result);
    wave.count=(int)((samples+step-1)/step);
    wave.span=wave.right=wave.length=samples/(double)rate;
    return wave;
   }finally{
    active=null;
    if(!p.HasExited)try{p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   }
  }
 }
 static string Stamp(double s,bool precise){
  var t=TimeSpan.FromMilliseconds(Math.Round(s*1000));
  return ((long)t.TotalMinutes).ToString("00")+":"+t.Seconds.ToString("00")+(precise?"."+t.Milliseconds.ToString("000"):"");
 }
 sealed class Timeline:FrameworkElement {
  public Wave data;
  public Action changed;
  public double playhead=-1;
  public Brush ink,accent,surface,highlight;
  double anchor;
  int drag;
  double WidthPx {get{return Math.Max(1,ActualWidth-16);}}
  double X(double t){return 8+(t-data.origin)*WidthPx/data.span;}
  double Fraction(double x){return Math.Max(0,Math.Min(1,(x-8)/WidthPx));}
  double TimeAt(double x){return data.origin+Fraction(x)*data.span;}
  public Timeline(){
   QueryCursor+=delegate(object sender,QueryCursorEventArgs e){
    if(data==null||!IsEnabled)return;
    e.Cursor=CursorAt(e.GetPosition(this).X,IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed);
    e.Handled=true;
   };
  }
  int HandleAt(double x){
   double a=Math.Abs(x-X(data.left)),b=Math.Abs(x-X(data.right));
   return Math.Min(a,b)<=9?(a<=b?1:2):0;
  }
  public Cursor CursorAt(double x,bool dragging){
   if(dragging&&drag!=0)return drag==3?Cursors.Cross:Cursors.SizeWE;
   return HandleAt(x)==0?Cursors.Arrow:Cursors.SizeWE;
  }
  public void RefreshPointer(){
   if(IsMouseOver||IsMouseCaptured)Mouse.UpdateCursor();
  }
  public Action<double,double,double> zoom;
  public bool WheelZoom(ModifierKeys keys,int delta,double x){
   if((keys&ModifierKeys.Alt)==0||delta==0)return false;
   zoom(Math.Pow(2,-delta/240.0),TimeAt(x),Fraction(x));
   return true;
  }
  protected override void OnPreviewMouseWheel(MouseWheelEventArgs e){
   if(WheelZoom(Keyboard.Modifiers,e.Delta,e.GetPosition(this).X))e.Handled=true;
   else base.OnPreviewMouseWheel(e);
  }
  public void Begin(double x){
   anchor=TimeAt(x);
   drag=HandleAt(x);
   if(drag==0)drag=3;
  }
  public void MoveTo(double x){
   double t=TimeAt(x),min=Math.Min(0.01,data.length);
   if(drag==1)data.left=Math.Max(0,Math.Min(data.right-min,t));
   if(drag==2)data.right=Math.Min(data.length,Math.Max(data.left+min,t));
   if(drag==3){
    data.left=Math.Min(Math.Max(0,data.length-min),Math.Min(t,anchor));
    data.right=Math.Min(data.length,Math.Max(data.left+min,Math.Max(t,anchor)));
   }
   changed();
  }
  protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
   if(e.ClickCount==2){data.left=0;data.right=data.length;changed();RefreshPointer();e.Handled=true;return;}
   Begin(e.GetPosition(this).X);
   if(!CaptureMouse())drag=0;
   RefreshPointer();e.Handled=true;
  }
  protected override void OnMouseMove(MouseEventArgs e){
   if(!IsMouseCaptured)return;
   if(e.LeftButton==MouseButtonState.Released){ReleaseMouseCapture();return;}
   MoveTo(e.GetPosition(this).X);
  }
  protected override void OnLostMouseCapture(MouseEventArgs e){
   drag=0;
   base.OnLostMouseCapture(e);
   Mouse.UpdateCursor();
  }
  protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
   if(IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}
  }
  protected override void OnRender(DrawingContext dc){
   double w=ActualWidth,h=ActualHeight;
   if(w<30)return;
   dc.DrawRoundedRectangle(surface,null,new Rect(0,0,w,h),7,7);
   double l=X(data.left),r=X(data.right),mid=(h+25)/2;
   dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
   dc.DrawRectangle(highlight,null,new Rect(l,25,r-l,h-25));
   int ticks=Math.Max(2,(int)(WidthPx/100));
   for(int i=0;i<=ticks;i++){
    double t=data.origin+data.span*i/ticks;
    var label=new FormattedText(Stamp(t,Math.Abs(t-Math.Round(t))>0.0005),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),11,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    dc.DrawText(label,new Point(Math.Max(7,Math.Min(w-label.Width-7,X(t)-label.Width/2)),4));
    dc.DrawLine(new Pen(ink,1),new Point(X(t),19),new Point(X(t),23));
   }
   var on=new Pen(accent,1.65);var off=new Pen(ink,1.25);
   for(double x=8;x<=w-8;x+=2.5){
    int from=Math.Min(data.count-1,(int)(TimeAt(x)*data.count/data.length));
    int to=Math.Min(data.count,(int)Math.Ceiling(TimeAt(x+2.5)*data.count/data.length));
    int peak=data.peaks[from];
    for(int i=from+1;i<to;i++)peak=Math.Max(peak,data.peaks[i]);
    double amp=Math.Max(0.8,peak*(h-36)/2/Math.Max(1,data.max));
    dc.DrawLine(x>=l&&x<=r?on:off,new Point(x,mid-amp),new Point(x,mid+amp));
   }
   foreach(double x in new[]{l,r}){
    if(x<7||x>w-7)continue;
    dc.DrawLine(new Pen(accent,2),new Point(x,24),new Point(x,h));
    dc.DrawRoundedRectangle(accent,null,new Rect(x-5,mid-14,10,28),4,4);
    dc.DrawLine(new Pen(surface,2),new Point(x,mid-6),new Point(x,mid+6));
   }
   if(playhead>=0)dc.DrawLine(new Pen(Brushes.OrangeRed,2),new Point(X(playhead),19),new Point(X(playhead),h));
   dc.Pop();
  }
 }
 Action endPreview;
 void StopListening(){if(endPreview!=null)endPreview();}
 void Listen(Timeline view,Button button){
  if(endPreview!=null){StopListening();return;}
  var wave=view.data;
  string args="-nodisp -autoexit -vn -ss "+Num(wave.left)+" -t "+Num(wave.right-wave.left)+" -i "+Q(firstFile.file);
  try{
   var p=Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg","bin","ffplay.exe"),args){UseShellExecute=false,CreateNoWindow=true});
   var watch=Stopwatch.StartNew();
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
   var title=button.Content;
   button.Content=L("■  停止","■  Stop");
   endPreview=delegate{
    endPreview=null;timer.Stop();button.Content=title;
    if(!p.HasExited)try{p.Kill();}catch(InvalidOperationException){}
    p.Dispose();view.playhead=-1;view.InvalidateVisual();
   };
   timer.Tick+=delegate{
    if(p.HasExited){
     if(p.ExitCode!=0)ToolMessage(L("无法试听，请检查音频设备。","Check the audio device."));
     StopListening();return;
    }
    view.playhead=Math.Min(wave.right,wave.left+watch.Elapsed.TotalSeconds);
    view.InvalidateVisual();
   };
   timer.Start();
  }catch(Exception ex){ToolMessage(ex.Message);}
 }
 void BuildTimeline(){
  var wave=selectionWave;
  var view=new Timeline{data=wave,Height=114,ink=Muted,accent=(Brush)w.Resources["Link"],
   surface=(Brush)w.Resources["Soft"],highlight=new SolidColorBrush(dark?Color.FromRgb(66,63,108):Color.FromRgb(218,217,255))};
  var times=TextLine("");
  times.FontFamily=new FontFamily("Consolas");times.Foreground=view.accent;times.FontWeight=FontWeights.Bold;
  var total=TextLine("");
  var labels=new DockPanel{Margin=new Thickness(0,0,0,7)};
  DockPanel.SetDock(total,Dock.Right);labels.Children.Add(total);labels.Children.Add(times);
  fields.Children.Add(labels);fields.Children.Add(view);
  var scroll=new ScrollBar{Orientation=Orientation.Horizontal,Minimum=0,Margin=new Thickness(0,4,0,0)};
  fields.Children.Add(scroll);
  view.changed=delegate{
   StopListening();EditReady();view.InvalidateVisual();
   times.Text=Stamp(wave.left,true)+"  –  "+Stamp(wave.right,true);
   total.Text=L("选中  ","Duration  ")+Stamp(wave.right-wave.left,true);
  };
  view.zoom=delegate(double scale,double anchor,double fraction){
   wave.span=Math.Min(wave.length,Math.Max(Math.Max(0.2,wave.length/128),wave.span*scale));
   if(wave.span>=wave.length*(1-1e-12))wave.span=wave.length;
   double origin=Math.Max(0,Math.Min(wave.length-wave.span,anchor-wave.span*fraction));
   scroll.Maximum=wave.length-wave.span;scroll.ViewportSize=wave.span;
   scroll.LargeChange=wave.span*0.8;scroll.SmallChange=wave.span/10;scroll.Value=wave.origin=origin;
   scroll.Visibility=wave.span<wave.length?Visibility.Visible:Visibility.Collapsed;
   view.InvalidateVisual();
   view.RefreshPointer();
  };
  Action<double> zoom=delegate(double scale){
   double center=(wave.left+wave.right)/2;
   if(center<wave.origin||center>wave.origin+wave.span)center=wave.origin+wave.span/2;
   view.zoom(scale,center,0.5);
  };
  view.zoom(1,wave.origin,0);
  scroll.ValueChanged+=delegate{wave.origin=scroll.Value;view.InvalidateVisual();view.RefreshPointer();};
  var row=new DockPanel{Margin=new Thickness(0,7,0,6)};
  var actions=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
  Button play=null;
  play=Small(L("▶  试听选区","▶  Play"),()=>Listen(view,play));
  actions.Children.Add(play);
  actions.Children.Add(Small(L("全选","All"),delegate{wave.left=0;wave.right=wave.length;zoom(256);view.changed();}));
  actions.Children.Add(Small("−",()=>zoom(2)));actions.Children.Add(Small("+",()=>zoom(0.5)));
  view.ToolTip=L("按住 Alt 滚动滚轮，以鼠标位置为中心缩放","Hold Alt and scroll to zoom at the pointer");
  row.Children.Add(TextLine(L("拖选片段，拉动两端微调 · Alt + 滚轮缩放","Drag to trim · Alt + wheel to zoom")));
  fields.Children.Add(row);view.changed();
 }
}
