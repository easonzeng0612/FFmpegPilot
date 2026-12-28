using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class ConverterApp {
 bool compress,hasVideo,hasAudio,building;
 long original;
 int mode,quality,codec,resolution,rate;
 TextBox amount;
 static readonly int[] rates={64,96,128,160,192,256};
 static readonly int[] scalePercent={100,75,50,25};
 TextBlock dimensionHint;
 CancellationTokenSource estimateCancel;
 string estimateFallback;
 Brush Muted {get{return (Brush)w.Resources["Subtle"];}}
 internal class Plan {
  public string options,first,description;
  public double targetBytes;
  public int videoKbps;
 }
 bool railHidden,narrowExpanded;
 bool Narrow {get{return (w.ActualWidth>0?w.ActualWidth:w.Width)<834;}}
 void UpdateRail(){
  bool compact=Narrow?!narrowExpanded:railHidden;
  Get<Border>("Rail").Width=compact?69:Narrow?150:200;
  foreach(string id in new[]{"FormatLabel","CompressLabel","SettingsLabel","QueueLabel","VideoLabel","MotionLabel","AudioLabel","SubsLabel"})
   Get<FrameworkElement>(id).Visibility=compact?Visibility.Collapsed:Visibility.Visible;
  Get<StackPanel>("Brand").Visibility=compact||Narrow?Visibility.Collapsed:Visibility.Visible;
  Btn("ToggleRail").ToolTip=compact?L("展开侧栏","Expand sidebar"):L("收起侧栏","Collapse sidebar");
 }
 void SetupCompression(){
  w.Closed+=delegate{StopEstimate();};
  Btn("ToggleRail").Click+=delegate{
   if(Narrow)narrowExpanded=!narrowExpanded;else railHidden=!railHidden;
   UpdateRail();
  };
  w.SizeChanged+=delegate{UpdateRail();};
  UpdateRail();
  Btn("FormatTab").Click+=delegate{Navigate(false);};
  Btn("CompressTab").Click+=delegate{Navigate(true);};
  Btn("Compare").Click+=delegate{CompareFrames();};
  SwitchMode(false,true);
 }
 void SwitchMode(bool enabled,bool reset){
  StopEstimate();
  compress=enabled;
  Label("PageTitle").Text=enabled?L("文件压缩","Compress"):L("格式转换","Convert");
  HighlightTab();
  Get<StackPanel>("FormatPane").Visibility=enabled?Visibility.Collapsed:Visibility.Visible;
  Get<StackPanel>("CompressPane").Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
  Btn("Go").IsEnabled=input!=null;
  Btn("Go").Content=enabled?L("压缩","Compress"):L("转换","Convert");
  if(reset){mode=codec=resolution=0;quality=1;rate=2;amount=null;}
  if(input!=null){
   string stem=Path.GetFileNameWithoutExtension(input);
   if(reset||output.Text==stem||output.Text==stem+L("_压缩","_compressed"))output.Text=enabled?stem+L("_压缩","_compressed"):stem;
  }
  UpdateBatch();
  if(enabled)BuildSettings();
  else{
   ext=choices.First(x=>x.IsChecked==true).Content.ToString().ToLowerInvariant();
   Label("Ext").Text="."+ext;
   if(input==null)Status(L("请选择要转换的文件","Choose a file to convert"));
  }
  Ready();
 }
 StackPanel Controls {get{return Get<StackPanel>("Controls");}}
 void Row(string title,UIElement control){
  var row=new DockPanel();
  row.Children.Add(new TextBlock{Text=title,Width=92,VerticalAlignment=VerticalAlignment.Center});
  row.Children.Add(control);Controls.Children.Add(row);
 }
 void SelectRow(string title,string[] labels,int current,Action<int> change){
  var grid=new UniformGrid{Rows=1,Columns=labels.Length,Margin=new Thickness(0,0,-7,0)};
  foreach(string label in labels){
   int index=grid.Children.Count;
   var item=new RadioButton{Content=label,FontFamily=w.FontFamily,FontSize=13,IsChecked=index==current};
   item.Checked+=delegate{change(index);Ready();};
   grid.Children.Add(item);
  }
  Row(title,grid);
 }
 void BuildSettings(){
  building=true;
  Controls.Children.Clear();
  Label("Heading").Text=input==null?L("文件压缩","Compress"):imageSource?(still?L("图片压缩","Image compression"):L("动图压缩","Animation compression")):hasVideo?L("视频压缩   ·   MP4","Video compression   ·   MP4"):L("音频压缩","Audio compression");
  if(input==null){
   foreach(var line in new[]{L("视频    ·    指定大小、压缩比例或画质","Video    ·    Target size, percentage or quality"),L("音频    ·    选择输出格式与比特率","Audio    ·    Format and bitrate"),L("图片    ·    调整质量和尺寸，支持 GIF 动图","Images    ·    Quality, dimensions and animated GIFs")})
    Controls.Children.Add(new TextBlock{Text=line,Foreground=Muted,Margin=new Thickness(0,9,0,9)});
  }else if(imageSource){
   if(still)SelectRow(L("输出格式","Format"),new[]{"WebP","JPG"},codec,i=>codec=i);
   SelectRow(still?L("图片质量","Quality"):L("调色板","Palette"),still?new[]{L("高质量","High"),L("均衡","Balanced"),L("小体积","Smaller")}:new[]{L("256 色","256 colors"),L("128 色","128 colors"),L("64 色","64 colors")},quality,i=>quality=i);
   SelectRow(L("尺寸","Dimensions"),new[]{L("原尺寸","Original"),"75%","50%","25%"},resolution,i=>resolution=i);
   dimensionHint=TextLine("");
   dimensionHint.Margin=new Thickness(0,3,0,3);
   Controls.Children.Add(dimensionHint);
  }else if(!hasVideo){
   SelectRow(L("输出格式","Format"),new[]{"MP3","M4A","Opus"},codec,i=>codec=i);
   SelectRow(L("比特率","Bitrate"),rates.Select(v=>v.ToString()).ToArray(),rate,i=>rate=i);
  }else{
   SelectRow(L("压缩方式","Mode"),new[]{L("按画质","Quality"),L("目标大小","Target size"),L("按比例","Percentage")},mode,i=>{mode=i;amount=null;BuildSettings();});
   if(mode==0){
    SelectRow(L("视频编码","Codec"),new[]{L("H.264   ·   兼容优先","H.264   ·   Compatible"),L("H.265   ·   体积优先","H.265   ·   Smaller")},codec,i=>codec=i);
    SelectRow(L("画质","Quality"),new[]{L("高画质","High"),L("均衡","Balanced"),L("小体积","Smaller")},quality,i=>quality=i);
   }else{
    string value=amount!=null?amount.Text:mode==2?"50":Math.Max(0.01,original/2000000.0).ToString("0.##",CultureInfo.InvariantCulture);
    amount=new TextBox{Text=value,MaxLength=12,Name="Amount"};
    amount.TextChanged+=delegate{Ready();};
    var field=new Border{Style=(Style)w.FindResource("field"),Margin=new Thickness(0,3,0,3)};
    var layout=new DockPanel();
    var unit=new TextBlock{Text=mode==2?"%":"MB",Foreground=Muted,VerticalAlignment=VerticalAlignment.Center};
    DockPanel.SetDock(unit,Dock.Right);layout.Children.Add(unit);layout.Children.Add(amount);field.Child=layout;
    Row(mode==2?L("保留比例","Keep"):L("目标大小","Target size"),field);
   }
   SelectRow(L("分辨率","Resolution"),new[]{L("原分辨率","Original"),"1080p","720p","480p"},resolution,i=>resolution=i);
   Controls.Children.Add(TextLine(L("按比例限制画面短边，较小的视频不会放大。","Limits the shorter side while keeping the aspect ratio. Smaller videos stay at their original size.")));
  }
  building=false;
 }
 static string MB(double bytes){return (bytes/1000000).ToString("0.##")+" MB";}
 void UpdateEstimate(){
  if(building)return;
  StopEstimate();
  Btn("Go").IsEnabled=false;
  if(input==null){
   Label("Estimate").Text=L("选择文件后，将根据内容显示可用的压缩选项。","Choose a file to see the available compression options.");
   Label("Ext").Text="";Status(L("请选择要压缩的文件","Choose a file to compress"));return;
  }
  ext=imageSource?(still?(codec==0?"webp":"jpg"):"gif"):hasVideo?"mp4":new[]{"mp3","m4a","opus"}[codec];
  Label("Ext").Text="."+ext;
  try{
   var plan=MakePlan();
   var media=selection.First(m=>m.valid);
   if(imageSource&&dimensionHint!=null){
    int percent=scalePercent[resolution];
    int width=Math.Max(1,media.width*percent/100);
    int height=Math.Max(1,media.height*percent/100);
    dimensionHint.Text=L("输出 ","Output ")+width+" × "+height+L(" 像素"," px");
   }
   string prefix=selection.Count>1?L("首个文件   ·   ","First file   ·   "):"";
   Label("Estimate").Text=prefix+plan.description;
   if(imageSource||(hasVideo&&mode==0)||(!hasVideo&&duration<=0))
    EstimateEncodedSize(media,plan,ext,prefix);
   Status(L("准备压缩","Ready to compress"));Btn("Go").IsEnabled=true;
  }catch(ArgumentException e){Label("Estimate").Text=e.Message;Status(L("请调整压缩设置","Adjust compression settings"));}
 }
 void StopEstimate(){
  if(estimateCancel==null)return;
  estimateCancel.Cancel();
  estimateCancel=null;
  Label("Estimate").Text=estimateFallback;
 }
 async void EstimateEncodedSize(Media media,Plan plan,string type,string prefix){
  var request=new CancellationTokenSource();
  estimateCancel=request;
  estimateFallback=prefix+plan.description;
  var label=Label("Estimate");
  string source=prefix+Size(media.bytes)+"   →   ";
  label.Text=source+L("正在估算压缩后大小…","Estimating output size…");
  bool sample=media.video&&!media.picture&&media.seconds>6;
  try{
   await Task.Delay(350,request.Token);
   long bytes=await Task.Run(()=>TrialSize(media,plan.options,type,sample,request.Token),request.Token);
   if(estimateCancel!=request)return;
   string detail=sample?L("视频抽样估算","Video sample"):type=="webp"?"WebP":type.ToUpperInvariant();
   if(media.single)detail+=type=="webp"?L(" · 支持透明背景"," · Supports transparency"):L(" · 不保留透明背景"," · Removes transparency");
   string saving=bytes>=media.bytes?L("预计增大 ","Estimated increase ")+((bytes/(double)media.bytes-1)*100).ToString("0.#")+"%":
    L("约节省 ","Save ~")+((1-bytes/(double)media.bytes)*100).ToString("0.#")+"%";
   label.Text=source+L("预计压缩后 ","Estimated output ")+Size(bytes)+"   ·   "+saving+"   ·   "+detail;
  }catch(OperationCanceledException){}
  catch(Exception){
   if(estimateCancel==request)label.Text=source+L("暂时无法估算，可直接压缩。","Estimate unavailable. You can still compress.");
  }finally{
   if(estimateCancel==request)estimateCancel=null;
   request.Dispose();
  }
 }
 long TrialSize(Media media,string options,string type,bool sample,CancellationToken token){
  // A separate process keeps preview cancellation independent from the export queue.
  double[] positions=sample?new[]{0.25,0.75}:new[]{0.0};
  const double seconds=2;
  long total=0;
  var clock=Stopwatch.StartNew();
  foreach(double position in positions){
   token.ThrowIfCancellationRequested();
   string path=Path.Combine(Path.GetTempPath(),"ffpilot-"+Guid.NewGuid().ToString("N")+"."+type);
   string seek=sample?" -ss "+Num((media.seconds-seconds)*position)+" -t "+Num(seconds):"";
   string args="-nostdin -v error -n"+seek+" -i "+Q(media.file)+" "+options+" -fs 134217728 "+Q(path);
   try{
    using(var process=Process.Start(new ProcessStartInfo(ToolPath("ffmpeg"),args){UseShellExecute=false,CreateNoWindow=true})){
     while(!process.WaitForExit(75)){
      if(!token.IsCancellationRequested&&clock.Elapsed.TotalSeconds<18)continue;
      try{process.Kill();}catch(InvalidOperationException){}
      process.WaitForExit();
      token.ThrowIfCancellationRequested();
      throw new TimeoutException();
     }
     if(process.ExitCode!=0)throw new IOException();
    }
    long size=new FileInfo(path).Length;
    if(size<=0||size>=134217728)throw new IOException();
    total+=size;
   }finally{
    try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  return sample?(long)(total*media.seconds/(positions.Length*seconds)):total;
 }
 Plan MakePlan(){return MakePlan(imageSource,still,hasVideo,hasAudio,original,duration,mode,quality,codec,resolution,rate);}
 Plan MakePlan(bool imageSource,bool still,bool hasVideo,bool hasAudio,long original,double duration,int mode,int quality,int codec,int resolution,int rate){
  var p=new Plan();
  if(imageSource){
   int percent=scalePercent[resolution];
   string scale=resolution==0?"":"scale=max(1\\,trunc(iw*"+percent+"/100)):max(1\\,trunc(ih*"+percent+"/100)):flags=lanczos";
   if(still){
    p.options="-map 0:V:0 -frames:v 1 -f image2 -update 1 "+(scale==""?"":"-vf "+scale+" ")+
     (codec==0?"-c:v libwebp -compression_level 5 -quality "+new[]{90,75,50}[quality]:"-c:v mjpeg -q:v "+new[]{2,6,12}[quality]);
    p.description=Size(original)+(codec==0?L("   →   WebP   ·   支持透明背景","   →   WebP   ·   Supports transparency"):L("   →   JPG   ·   不保留透明背景","   →   JPG   ·   Removes transparency"));
   }else{
    p.options="-filter_complex \"[0:V:0]"+(scale==""?"":scale+",")+"split[a][b];[a]palettegen=stats_mode=single:max_colors="+new[]{256,128,64}[quality]+"[p];[b][p]paletteuse=new=1\" -an -fps_mode passthrough -loop 0";
    p.description=Size(original)+L("   →   GIF   ·   保留动画，循环播放","   →   GIF   ·   Looping animation");
   }
   return p;
  }
  if(!hasVideo){
   int kb=rates[rate];
   p.options="-map 0:a:0 -c:a "+new[]{"libmp3lame","aac","libopus"}[codec]+" -b:a "+kb+"k -ac 2";
   double bytes=duration*kb*125;
   p.description=kb+" kbps   ·   "+Size(original)+(duration>0?L("   →   预计 ","   →   Est. ")+Size((long)bytes)+(bytes>=original?L("，建议降低比特率",". Try a lower bitrate."):""):"");
   return p;
  }
  int side=new[]{0,1080,720,480}[resolution];
  string filter="pad=ceil(iw/2)*2:ceil(ih/2)*2";
  if(side>0)filter="scale=w='if(gte(iw,ih),-2,min(iw,"+side+"))':h='if(gte(iw,ih),min(ih,"+side+"),-2)':flags=lanczos,"+filter;
  string v="-map 0:V:0 -vf \""+filter+"\" -pix_fmt yuv420p ";
  int audio=hasAudio?128:0;
  if(mode==0){
   v+=codec==0?"-c:v libx264 -preset fast -crf "+new[]{20,25,30}[quality]:"-c:v libx265 -tag:v hvc1 -preset fast -crf "+new[]{23,28,33}[quality];
   p.description=Size(original)+L("   →   MP4   ·   按画质编码，实际大小取决于画面内容","   →   MP4   ·   Final size depends on the video content.");
  }else{
   if(duration<=0)throw new ArgumentException(L("文件时长未知，请选择按画质压缩。","Unknown duration. Use quality mode instead."));
   double n;
   if(!double.TryParse(amount.Text.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)||!(n>0))
    throw new ArgumentException(L("请输入大于 0 的数字，例如 25 或 0.5。","Enter a positive number such as 25 or 0.5."));
   double bytes=mode==1?n*1000000:original*n/100;
   if(!(bytes<original))throw new ArgumentException(L("目标需小于原文件 ","Choose a size below ")+MB(original)+L("，保留比例应低于 100%。"," or a percentage below 100%."));
   // Reserve space for the MP4 container, especially for short clips.
   double total=(bytes-4096)*8/duration/1000*0.95;
   if(hasAudio)audio=total<300?48:total<650?80:128;
   if(total-audio<50)throw new ArgumentException(L("目标过小，请增加到约 ","Target too small. Try at least ")+Math.Ceiling(((audio+55)*duration*125/0.95+4096)/10000)/100+L(" MB 以上。"," MB."));
   int kb=(int)Math.Min(500000,total-audio);
   v+="-c:v libx264 -preset fast -b:v "+kb+"k";
   p.targetBytes=bytes;
   p.videoKbps=kb;
   p.first=v+" -an";
   p.description=MB(original)+L("   →   目标约 ","   →   Target ≈ ")+MB(bytes)+L("   ·   H.264 两遍编码   ·   视频 ","   ·   Two-pass H.264   ·   Video ")+kb+" kbps";
  }
  p.options=v+(hasAudio?" -map 0:a:0 -c:a aac -ac 2 -b:a "+audio+"k":" -an")+" -movflags +faststart";
  return p;
 }
 void Encode(Plan p,string tmp,string input,double duration){
  string args="-nostdin -hide_banner -loglevel error -n -progress pipe:1 -i "+Q(input)+" ";
  if(p.first==null){OnePass(args,p.options,tmp);return;}
  string log=Path.Combine(Path.GetTempPath(),"neat-"+Guid.NewGuid().ToString("N"));
  try{
   Run("ffmpeg",args+p.first+" -pass 1 -passlogfile "+Q(log)+" -f null -",false,1);
   string second=" -pass 2 -passlogfile "+Q(log)+" ";
   Run("ffmpeg",args+p.options+second+Q(tmp),false,2);
   // Reuse analysis if a short clip overshoots the requested size.
   long actual=new FileInfo(tmp).Length;
   if(actual>p.targetBytes && p.videoKbps>50 && !cancel){
    int lower=Math.Max(50,(int)(p.videoKbps*0.95-(actual-p.targetBytes)*8/duration/1000));
    string adjusted=p.options.Replace("-b:v "+p.videoKbps+"k","-b:v "+lower+"k");
    string retry=tmp+".retry.mp4";
    try{
     Run("ffmpeg",args+adjusted+second+Q(retry),false,3);
     long length=new FileInfo(retry).Length;
     if(length>0 && length<actual){File.Delete(tmp);File.Move(retry,tmp);}
    }finally{File.Delete(retry);}
   }
  }finally{
   foreach(string suffix in new[]{"-0.log","-0.log.mbtree","-0.log.temp","-0.log.mbtree.temp"})
    try{File.Delete(log+suffix);}catch(IOException){}
  }
 }
 double requestedBytes;
 void ShowResult(){
  StopEstimate();
  long bytes=new FileInfo(result).Length;
  string delta=bytes<original?L("节省 ","Saved ")+((original-bytes)*100.0/original).ToString("0.#")+"%":L("文件未变小，请降低质量或尺寸","No reduction. Try a lower quality or size.");
  Label("Estimate").Text=L("已保存   ·   ","Saved   ·   ")+Size(original)+"   →   "+Size(bytes)+"   ·   "+delta;
  Status(requestedBytes>0&&bytes>requestedBytes?L("已保存，超出目标 ","Saved. Over target by ")+Size((long)(bytes-requestedBytes)):bytes<original?delta:L("已保存，体积未减小","Saved without a size reduction"));
  if(hasVideo)Btn("Compare").Visibility=Visibility.Visible;
 }
 BitmapImage Frame(string file){
  string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
  try{
   string seek=!imageSource&&duration>2?"-ss "+(duration*0.35).ToString("0.###",CultureInfo.InvariantCulture)+" ":"";
   Run("ffmpeg","-nostdin -v error -n "+seek+"-i "+Q(file)+" -map 0:V:0 -frames:v 1 -vf \"scale='min(1600,iw)':-1\" -update 1 "+Q(tmp),true);
   var frame=new BitmapImage();
   using(var stream=File.OpenRead(tmp)){
    frame.BeginInit();frame.CacheOption=BitmapCacheOption.OnLoad;frame.StreamSource=stream;frame.EndInit();
   }
   frame.Freeze();return frame;
  }finally{File.Delete(tmp);}
 }
 async void CompareFrames(){
  Lock(true);Status(L("正在提取对比画面…","Preparing comparison…"));
  try{
   var frames=await Task.Run(()=>new[]{Frame(input),Frame(result)});
   if(cancel)return;
   var grid=new UniformGrid{Columns=2,Rows=1,Margin=new Thickness(12)};
   for(int i=0;i<2;i++){
    var panel=new DockPanel{Margin=new Thickness(6)};
    var caption=new TextBlock{Text=(i==0?L("原文件","Original"):L("压缩后","Compressed"))+"    "+Size(i==0?original:new FileInfo(result).Length),FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,10)};
    DockPanel.SetDock(caption,Dock.Top);panel.Children.Add(caption);
    panel.Children.Add(new Image{Source=frames[i],Stretch=Stretch.Uniform});grid.Children.Add(panel);
   }
   var preview=new Window{Owner=w,Title=L("FFmpegPilot   ·   画面对比","FFmpegPilot   ·   Compare"),Width=Math.Min(1200,SystemParameters.WorkArea.Width),Height=Math.Min(650,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=grid,Background=w.Background,Foreground=w.Foreground,FontFamily=w.FontFamily,FontSize=15};preview.SourceInitialized+=delegate{TitleBar(preview);};preview.ShowDialog();
  }catch(Exception ex){if(!cancel)MessageBox.Show(w,L("无法提取对比画面。","Could not extract preview frames. ")+ex.Message);}
  finally{Lock(false);if(!close&&File.Exists(result)){ShowResult();Btn("Reveal").Visibility=Visibility.Visible;}}
 }
}
