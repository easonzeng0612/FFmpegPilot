using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Reflection;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using System.Linq;
using System.Xml.Linq;

[assembly: AssemblyTitle("Omni Neat")]
[assembly: AssemblyProduct("Omni Neat")]
[assembly: AssemblyVersion("1.5.1.0")]
partial class ConverterApp {
 internal Window w;
 T Get<T>(string id) {return (T)w.FindName(id);}
 Button Btn(string id){return Get<Button>(id);}
 TextBlock Label(string id){return Get<TextBlock>(id);}
 TextBox output,folder;
 ProgressBar bar;
 string input,dir,ext,result;
 double duration;
 bool busy,close,custom,still,imageSource;
 volatile bool cancel;
 volatile Process active;
 List<RadioButton> choices=new List<RadioButton>();
 string[][] types={new[]{"MP4","MOV","MKV","AVI","WEBM"},new[]{"MP3","WAV","FLAC","M4A","AAC","OPUS"},new[]{"PNG","JPG","WEBP","BMP","TIFF","GIF"}};
 [STAThread] static void Main(string[] args){
 var app=new Application();
 var ui=new ConverterApp();
 ui.OpenStartup(args);
 app.Run(ui.w);
 }
 internal ConverterApp(string settingsPath=null){
 if(settingsPath!=null)prefFile=settingsPath;
 using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))w=(Window)XamlReader.Load(s);
 var appDir=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
 if(File.Exists(Path.Combine(appDir,"fonts","SourceHanSansCN-Normal.otf")))
  w.FontFamily=new FontFamily(new Uri(appDir+Path.DirectorySeparatorChar),"./fonts/#Source Han Sans CN, Microsoft YaHei UI");
 w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height);w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width);
 output=Get<TextBox>("Output");folder=Get<TextBox>("Folder");bar=Get<ProgressBar>("Bar");
 InitPreferences();
 for(int i=0;i<3;i++){
 var line=new DockPanel();
 line.Children.Add(new TextBlock{Text=new[]{L("视频","Video"),L("音频","Audio"),L("图片","Image")}[i],Width=78,VerticalAlignment=VerticalAlignment.Center});
 var grid=new UniformGrid{Rows=1,Columns=types[i].Length,Margin=new Thickness(0,0,-7,0)};
 foreach(string name in types[i]){
 var b=new RadioButton{Content=name,GroupName="format",Tag=i};
 b.Checked+=delegate{ext=name.ToLowerInvariant();Label("Ext").Text="."+ext; Ready();};
 choices.Add(b);grid.Children.Add(b);
 }
 line.Children.Add(grid);Get<StackPanel>("Formats").Children.Add(line);
 }
 choices[0].IsChecked=true;
 SetupCompression();
 RefreshLanguage();
 Btn("Go").IsEnabled=false;
 Btn("Pick").Click+=delegate{
 var d=new OpenFileDialog{Multiselect=true,Title=L("选择源文件","Select source file"),Filter=L("媒体文件","Media files")+"|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.flv;*.ts;*.wmv;*.mpg;*.mpeg;*.m2ts;*.mp3;*.m4a;*.wav;*.aac;*.flac;*.ogg;*.opus;*.wma;*.aiff;*.png;*.apng;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff;*.avif|"+L("所有文件","All files")+"|*.*"};
 if(d.ShowDialog(w)==true)LoadFiles(d.FileNames);
 };
 w.DragOver+=delegate(object s,DragEventArgs e){e.Effects=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
 w.Drop+=delegate(object s,DragEventArgs e){
 if(busy)return;
 var a=e.Data.GetData(DataFormats.FileDrop) as string[];
 if(a!=null){if(tool>=0)LoadEdit(a,false);else LoadFiles(a);}
 };
 Btn("Browse").Click+=delegate{
 try{string selected=FolderPicker.Choose(w,dir,L("选择保存文件夹","Choose output folder"));if(selected!=null)SetDir(selected,true);}catch(Exception ex){Error(ex);}
 };
 Btn("Reset").Click+=delegate{SetDir(input==null?null:Path.GetDirectoryName(input),false);};
 Btn("Go").Click+=delegate{if(busy)Stop();else if(selection.Count>1)AddJobs(true);else ConvertFile();};
 Btn("Reveal").Click+=delegate{if(result!=null)Process.Start("explorer.exe","/select,\""+result+"\"");};
 output.TextChanged+=delegate{Ready();};
 w.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
 if(!busy&&!close&&jobs.Any(j=>j.state==State.Waiting)){
  e.Cancel=MessageBox.Show(w,L("退出后会清空等待中的任务。仍然退出吗？","Pending tasks will be cleared. Exit anyway?"),"Omni Neat",MessageBoxButton.YesNo)!=MessageBoxResult.Yes;return;
 }
 if(busy){e.Cancel=true;if(MessageBox.Show(w,L("要停止处理、清空等待中的任务并退出吗？","Stop processing, clear pending tasks and exit?"),"Omni Neat",MessageBoxButton.YesNo)==MessageBoxResult.Yes){close=true;Stop();}}
 };
 }
 void SetDir(string value,bool chosen){custom=chosen;dir=value;folder.Text=selection.Count>1&&!custom?L("各自的原文件夹","Each source folder"):dir??L("原文件所在文件夹","Source folder");folder.ToolTip=folder.Text;folder.CaretIndex=folder.Text.Length;Ready();}
 void Status(string msg){Label("Status").Text=msg;Label("Status").ToolTip=msg;}
 void Ready(){
 Btn("Reveal").Visibility=Visibility.Collapsed;
 Btn("Compare").Visibility=Visibility.Collapsed;
 if(busy)return;
 Btn("Enqueue").Visibility=Visibility.Visible;
 if(compress){UpdateEstimate();if(selection.Count>1)Label("Estimate").Text=L("首个文件   ·   ","First file   ·   ")+Label("Estimate").Text;return;}
 if(input==null)return;
 if(ext=="gif")Status(still?L("将导出单帧 GIF","Export a single-frame GIF"):imageSource?L("将导出 GIF 动图","Export an animated GIF"):L("将导出 GIF 动图（15 帧/秒，宽度最多 800 像素）","Animated GIF · 15 fps, up to 800 px wide"));
 else Status(types[2].Contains(ext.ToUpperInvariant()) && !still?L("将导出第一帧画面","Export the first frame"):L("准备转换","Ready to convert"));
 }
 void Lock(bool on){
 busy=on;Btn("Enqueue").Visibility=on?Visibility.Collapsed:Visibility.Visible;Btn("SettingsTab").IsEnabled=!on;Get<StackPanel>("Nav").IsEnabled=!on;Get<StackPanel>("Form").IsEnabled=!on;Btn("Go").Content=on?L("取消","Cancel"):compress?L("压缩","Compress"):L("转换","Convert");Btn("Go").IsEnabled=on||input!=null;
 bar.Visibility=on?Visibility.Visible:Visibility.Collapsed;bar.IsIndeterminate=true;bar.Value=0;
 if(on){Btn("Compare").Visibility=Visibility.Collapsed;cancel=false;Btn("Reveal").Visibility=Visibility.Collapsed;}else if(close)w.Close();else if(Btn("Reveal").Visibility==Visibility.Visible)Btn("Enqueue").Visibility=Visibility.Collapsed;
 }
 void Stop(){cancel=true;Status(L("正在取消…","Canceling…"));try{var p=active;if(p!=null)p.Kill();}catch{}}
 static string Q(string v){return "\""+v+"\"";}
 string Run(string exe,string args,bool probe,int pass=0,string work=null){
 var info=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg","bin",exe+".exe"),args){
 UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
 if(work!=null)info.WorkingDirectory=work;
 using(var p=new Process{StartInfo=info}){
 if(cancel)throw new OperationCanceledException();
 p.Start();active=p;
 try{
 if(cancel)p.Kill();
 var err=p.StandardError.ReadToEndAsync();
 string data="";
 if(probe)data=p.StandardOutput.ReadToEnd();
 else {
 string line;
 while((line=p.StandardOutput.ReadLine())!=null){
 long us;
 double seconds=editSeconds>0?editSeconds:runningJob==null?duration:runningJob.media.seconds;
 if(seconds>0 && line.StartsWith("out_time_us=")&&long.TryParse(line.Substring(12),out us)){
 double pct=Math.Max(0,Math.Min(99,us/10000.0/seconds));
 if(pass==1||pass==2)pct=(pct+100*(pass-1))/2;
 var current=runningJob;
 w.Dispatcher.BeginInvoke(new Action(delegate{if(busy&&!cancel&&current==runningJob){if(tool>=0){ToolPercent(pct);return;}if(current!=null)Progress(current,pct);bar.IsIndeterminate=false;bar.Value=pct;Status((pass==3?L("微调大小   ","Fine-tuning size   "):pass==1?L("分析中  1/2   ","Analyzing  1/2   "):pass==2?L("压缩中  2/2   ","Compressing  2/2   "):compress?L("正在压缩  ","Compressing  "):L("正在转换  ","Converting  "))+(int)pct+"%");}}));
 }
 }
 }
 p.WaitForExit();
 if(cancel)throw new OperationCanceledException();
 if(p.ExitCode!=0)throw new Exception((probe?L("无法读取此文件，请检查文件格式或内容。","Unable to read the file. Check its format and contents."):L("处理失败，请检查保存位置、磁盘空间或更换格式。","Processing failed. Check storage space and the output folder, or try another format."))+"\n\n"+new string(err.Result.Take(600).ToArray()));
 return data;
 }finally{active=null;}
 }
 }
 Media Probe(string file){
 var xml=XDocument.Parse(Run("ffprobe","-v error -read_intervals %+#3 -count_packets -show_entries stream=codec_type,codec_name,width,height,nb_frames,nb_read_packets:stream_disposition=attached_pic:format=duration,format_name -of xml -i "+Q(file),true));
 var streams=xml.Descendants("stream");
 bool audio=streams.Any(s=>(string)s.Attribute("codec_type")=="audio");
 var video=streams.FirstOrDefault(s=>(string)s.Attribute("codec_type")=="video" && !s.Descendants("disposition").Any(d=>(string)d.Attribute("attached_pic")=="1"));
 if(video==null&&!audio)throw new Exception(L("找不到可转换的画面或音轨。","No usable video or audio stream was found."));
 var format=(string)xml.Descendants("format").First().Attribute("format_name")??"";
 string codec=video==null?"":(string)video.Attribute("codec_name");
 if(codec=="webp" && (int?)video.Attribute("width")==0)
 throw new Exception(L("当前 FFmpeg 无法解码这张 WebP 图片。此版本不支持动态 WebP。","This FFmpeg build cannot decode this WebP image. Animated WebP is unsupported."));
 // A missing duration is common for animated images and raw video.
 bool picture=video!=null&&!audio&&(format.EndsWith("_pipe")||format=="image2"||codec=="apng"||codec=="gif"||format=="apng"||format=="gif"||Path.GetExtension(file).Equals(".avif",StringComparison.OrdinalIgnoreCase));
 long packets,frames;
 bool multiple=video!=null&&((long.TryParse((string)video.Attribute("nb_read_packets"),out packets)&&packets>1)||(long.TryParse((string)video.Attribute("nb_frames"),out frames)&&frames>1));
 var fi=new FileInfo(file);
 string meta=Size(fi.Length);
 double sec;
 double.TryParse((string)xml.Descendants("format").First().Attribute("duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out sec);
 if(video!=null)meta+="   ·   "+video.Attribute("width").Value+" × "+video.Attribute("height").Value;
 if(sec>0)meta+="   ·   "+TimeSpan.FromSeconds(sec).ToString(@"hh\:mm\:ss");

 return new Media{width=video==null?0:(int)video.Attribute("width"),height=video==null?0:(int)video.Attribute("height"),subs=streams.Where(s=>(string)s.Attribute("codec_type")=="subtitle").Select(s=>(string)s.Attribute("codec_name")).ToArray(),file=file,video=video!=null,audio=audio,picture=picture,single=picture&&!multiple,seconds=sec,bytes=fi.Length,meta=meta,codec=codec};
 }
 void BindMedia(Media m){
 var file=m.file;var fi=new FileInfo(file);var audio=m.audio;var video=m.video;var picture=m.picture;var multiple=!m.single;var sec=m.seconds;var meta=m.meta;var codec=m.codec;
 input=file;duration=sec;imageSource=picture;still=picture&&!multiple;
 sourceInfo=meta;
 if(picture&&multiple)meta+=L("   ·   动图","   ·   Animated");
 output.Text=Path.GetFileNameWithoutExtension(file);
 SetDir(custom?dir:fi.DirectoryName,custom);
 Get<StackPanel>("Empty").Visibility=Visibility.Collapsed;Get<DockPanel>("Loaded").Visibility=Visibility.Visible;
 Label("Source").Text=fi.Name;Label("Source").ToolTip=file;Label("Meta").Text=meta;
 Label("Badge").Text=new string(fi.Extension.TrimStart('.').ToUpperInvariant().Take(6).ToArray());

 foreach(var b in choices)b.IsEnabled=selection.Any(item=>item.valid&&((int)b.Tag==1?item.audio:item.video&&((int)b.Tag==2||!item.single)));
 int group=!video?1:still?2:0;
 var target=picture&&multiple&&codec!="gif"?choices.First(b=>(string)b.Content=="GIF"):
 choices.First(b=>(int)b.Tag==group&&"."+b.Content.ToString().ToLowerInvariant()!=fi.Extension.ToLowerInvariant());
 target.IsChecked=true;
 hasVideo=video;hasAudio=audio;original=fi.Length;
 SwitchMode(compress,true);

 }
 static string Size(long bytes){return bytes>=1000000?(bytes/1000000.0).ToString("0.##")+" MB":(bytes/1000.0).ToString("0.##")+" KB";}
 void Error(Exception ex){Status(cancel?L("已取消","Canceled"):L("任务失败","Task failed"));if(!cancel)MessageBox.Show(w,ex.Message,"Omni Neat",MessageBoxButton.OK,MessageBoxImage.Warning);}
 string Options(string type,bool imageSource){
 string video="-map 0:V:0 -map 0:a:0? -vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -pix_fmt yuv420p ";
 if(imageSource)video+="-fps_mode vfr ";
 string audio="-map 0:a:0 ";
 switch(type){
 case "mp4":case "mov":case "mkv":return video+"-c:v libx264 -preset veryfast -crf 19 -c:a aac -b:a 192k"+(type=="mkv"?"":" -movflags +faststart");
 case "avi":return video+"-c:v mpeg4 -q:v 3 -c:a libmp3lame -ac 2 -b:a 192k";
 case "webm":return video+"-c:v libvpx-vp9 -row-mt 1 -cpu-used 4 -crf 30 -b:v 0 -c:a libopus -b:a 128k";
 case "gif":
 string resize=imageSource?"":"fps=15,scale='min(800,iw)':-1:flags=lanczos,";
 return "-filter_complex \"[0:V:0]"+resize+"split[a][b];[a]palettegen=stats_mode=single[p];[b][p]paletteuse=new=1\" -an -fps_mode passthrough -loop 0";
 case "mp3":return audio+"-c:a libmp3lame -ac 2 -q:a 2";
 case "flac":return audio+"-c:a flac";
 case "wav":return audio+"-c:a pcm_s16le";
 case "m4a":case "aac":return audio+"-c:a aac -b:a 192k";
 case "opus":return audio+"-c:a libopus -b:a 160k";
 default:return "-map 0:V:0 -frames:v 1 -f image2 -update 1 "+(type=="jpg"?"-q:v 2":type=="webp"?"-c:v libwebp -quality 92":"");
 }
 }
 internal string Export(string file,string path,string name,string type,Plan plan=null,Media media=null){
 if(name.Length==0||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")||Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",RegexOptions.IgnoreCase))throw new Exception(L("请填写有效的文件名。","Enter a valid file name."));
 string tmp=Path.Combine(path,".qz-"+Guid.NewGuid().ToString("N")+"."+type);
 try{
 engine="CPU";
 if(plan!=null)Encode(plan,tmp,file,media==null?duration:media.seconds);
 else OnePass("-nostdin -hide_banner -loglevel error -n -progress pipe:1 -i "+Q(file)+" ",Options(type,media==null?imageSource:media.picture),tmp);
 if(!File.Exists(tmp)||new FileInfo(tmp).Length==0)throw new Exception(L("没有生成有效文件，请尝试其他格式。","No valid output was created. Try another format."));
 for(int i=0;;i++){
 if(cancel)throw new OperationCanceledException();
 string dest=Path.Combine(path,name+(i==0?"":" ("+i+")")+"."+type);
 if(File.Exists(dest)||Directory.Exists(dest))continue;
 File.Move(tmp,dest);return dest;
 }
 }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 async void ConvertFile(){
 string name=output.Text.Trim();
 Plan plan=null;
 if(compress){try{plan=MakePlan();}catch(Exception ex){Status(ex.Message);return;}}
 Lock(true);Status(compress?L("正在压缩…","Compressing…"):L("正在转换…","Converting…"));
 try{
 result=await Task.Run(()=>Export(input,dir,name,ext,plan));
 if(compress){requestedBytes=plan.targetBytes;ShowResult();}else Status(L("已保存  ","Saved  ")+Path.GetFileName(result));Label("Status").ToolTip=result;
 Btn("Reveal").Visibility=Visibility.Visible;Btn("Enqueue").Visibility=Visibility.Collapsed;
 if(engine!="CPU")Status(Label("Status").Text+"   ·   "+engine);
 }catch(Exception ex){Error(ex);}finally{Lock(false);}
 }
}


