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

class ConverterApp {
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
 if(args.Length>0)ui.w.ContentRendered+=delegate{if(ui.input==null && File.Exists(args[0]))ui.Load(Path.GetFullPath(args[0]));};
 app.Run(ui.w);
 }
 internal ConverterApp(){
 using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))w=(Window)XamlReader.Load(s);
 w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height);w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width);
 output=Get<TextBox>("Output");folder=Get<TextBox>("Folder");bar=Get<ProgressBar>("Bar");
 for(int i=0;i<3;i++){
 var line=new DockPanel();
 line.Children.Add(new TextBlock{Text=new[]{"视频","音频","图片"}[i],Width=78,VerticalAlignment=VerticalAlignment.Center});
 var grid=new UniformGrid{Rows=1,Columns=types[i].Length,Margin=new Thickness(0,0,-7,0)};
 foreach(string name in types[i]){
 var b=new RadioButton{Content=name,GroupName="format",Tag=i};
 b.Checked+=delegate{ext=name.ToLowerInvariant();Label("Ext").Text="."+ext; Ready();};
 choices.Add(b);grid.Children.Add(b);
 }
 line.Children.Add(grid);Get<StackPanel>("Formats").Children.Add(line);
 }
 choices[0].IsChecked=true;
 Btn("Go").IsEnabled=false;
 Btn("Pick").Click+=delegate{
 var d=new OpenFileDialog{Title="选择源文件",Filter="媒体文件|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.flv;*.ts;*.wmv;*.mpg;*.mpeg;*.m2ts;*.mp3;*.m4a;*.wav;*.aac;*.flac;*.ogg;*.opus;*.wma;*.aiff;*.png;*.apng;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff;*.avif|所有文件|*.*"};
 if(d.ShowDialog(w)==true)Load(d.FileName);
 };
 w.DragOver+=delegate(object s,DragEventArgs e){e.Effects=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
 w.Drop+=delegate(object s,DragEventArgs e){
 if(busy)return;
 var a=e.Data.GetData(DataFormats.FileDrop) as string[];
 if(a!=null && a.Length==1 && File.Exists(a[0]))Load(a[0]);else MessageBox.Show(w,"请一次拖入一个文件。");
 };
 Btn("Browse").Click+=delegate{
 try{string selected=FolderPicker.Choose(w,dir);if(selected!=null)SetDir(selected,true);}catch(Exception ex){Error(ex);}
 };
 Btn("Reset").Click+=delegate{SetDir(input==null?null:Path.GetDirectoryName(input),false);};
 Btn("Go").Click+=delegate{if(busy)Stop();else ConvertFile();};
 Btn("Reveal").Click+=delegate{if(result!=null)Process.Start("explorer.exe","/select,\""+result+"\"");};
 output.TextChanged+=delegate{Ready();};
 w.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
 if(busy){e.Cancel=true;if(MessageBox.Show(w,"要停止当前任务并退出吗？","Neat Convertor",MessageBoxButton.YesNo)==MessageBoxResult.Yes){close=true;Stop();}}
 };
 }
 void SetDir(string value,bool chosen){custom=chosen;dir=value;folder.Text=dir??"原文件所在文件夹";folder.ToolTip=folder.Text;folder.CaretIndex=folder.Text.Length;Ready();}
 void Status(string msg){Label("Status").Text=msg;Label("Status").ToolTip=msg;}
 void Ready(){
 Btn("Reveal").Visibility=Visibility.Collapsed;
 if(input==null||busy)return;
 if(ext=="gif")Status(still?"将导出单帧 GIF":imageSource?"将导出 GIF 动图":"将导出 GIF 动图（15 帧/秒，宽度最多 800 像素）");
 else Status(types[2].Contains(ext.ToUpperInvariant()) && !still?"将导出第一帧画面":"准备转换");
 }
 void Lock(bool on){
 busy=on;Get<StackPanel>("Form").IsEnabled=!on;Btn("Go").Content=on?"取消":"转换";Btn("Go").IsEnabled=on||input!=null;
 bar.Visibility=on?Visibility.Visible:Visibility.Collapsed;bar.IsIndeterminate=true;bar.Value=0;
 if(on){cancel=false;Btn("Reveal").Visibility=Visibility.Collapsed;}else if(close)w.Close();
 }
 void Stop(){cancel=true;Status("正在取消…");try{var p=active;if(p!=null)p.Kill();}catch{}}
 static string Q(string v){return "\""+v+"\"";}
 string Run(string exe,string args,bool probe){
 var info=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg","bin",exe+".exe"),args){
 UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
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
 if(duration>0 && line.StartsWith("out_time_us=")&&long.TryParse(line.Substring(12),out us)){
 double pct=Math.Max(0,Math.Min(99,us/10000.0/duration));
 w.Dispatcher.BeginInvoke(new Action(delegate{if(busy&&!cancel){bar.IsIndeterminate=false;bar.Value=pct;Status("正在转换  "+(int)pct+"%");}}));
 }
 }
 }
 p.WaitForExit();
 if(cancel)throw new OperationCanceledException();
 if(p.ExitCode!=0)throw new Exception((probe?"无法读取此文件，请检查文件格式或内容。":"转换失败，请检查保存位置、磁盘空间或更换格式。")+"\n\n"+new string(err.Result.Take(600).ToArray()));
 return data;
 }finally{active=null;}
 }
 }
 internal async void Load(string file){
 if(busy)return;
 Lock(true);Status("正在读取文件…");bool loaded=false;
 try{
 var xml=XDocument.Parse(await Task.Run(()=>Run("ffprobe","-v error -read_intervals %+#3 -count_packets -show_entries stream=codec_type,codec_name,width,height,nb_frames,nb_read_packets:stream_disposition=attached_pic:format=duration,format_name -of xml -i "+Q(file),true)));
 var streams=xml.Descendants("stream");
 bool audio=streams.Any(s=>(string)s.Attribute("codec_type")=="audio");
 var video=streams.FirstOrDefault(s=>(string)s.Attribute("codec_type")=="video" && !s.Descendants("disposition").Any(d=>(string)d.Attribute("attached_pic")=="1"));
 if(video==null&&!audio)throw new Exception("找不到可转换的画面或音轨。");
 var format=(string)xml.Descendants("format").First().Attribute("format_name")??"";
 string codec=video==null?"":(string)video.Attribute("codec_name");
 if(codec=="webp" && (int?)video.Attribute("width")==0)
 throw new Exception("当前 FFmpeg 无法解码这张 WebP 图片。此版本不支持动态 WebP。");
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
 if(cancel){Status("已取消");return;}
 input=file;duration=sec;imageSource=picture;still=picture&&!multiple;
 if(picture&&multiple)meta+="   ·   动图";
 output.Text=Path.GetFileNameWithoutExtension(file);
 if(!custom)SetDir(fi.DirectoryName,false);
 Get<StackPanel>("Empty").Visibility=Visibility.Collapsed;Get<DockPanel>("Loaded").Visibility=Visibility.Visible;
 Label("Source").Text=fi.Name;Label("Source").ToolTip=file;Label("Meta").Text=meta;
 Label("Badge").Text=new string(fi.Extension.TrimStart('.').ToUpperInvariant().Take(6).ToArray());

 foreach(var b in choices)b.IsEnabled=(int)b.Tag==1?audio:video!=null&&((int)b.Tag==2||!still);
 int group=video==null?1:still?2:0;
 var target=picture&&multiple&&codec!="gif"?choices.First(b=>(string)b.Content=="GIF"):
 choices.First(b=>(int)b.Tag==group&&"."+b.Content.ToString().ToLowerInvariant()!=fi.Extension.ToLowerInvariant());
 target.IsChecked=true;
 loaded=true;
 }catch(Exception ex){Error(ex);}finally{Lock(false);if(loaded)Ready();}
 }
 static string Size(long bytes){return bytes>=1048576?(bytes/1048576.0).ToString("0.##")+" MB":(bytes/1024.0).ToString("0.##")+" KB";}
 void Error(Exception ex){Status(cancel?"已取消":"任务失败");if(!cancel)MessageBox.Show(w,ex.Message,"Neat Convertor",MessageBoxButton.OK,MessageBoxImage.Warning);}
 string Options(string type){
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
 internal string Export(string file,string path,string name,string type){
 if(name.Length==0||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")||Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",RegexOptions.IgnoreCase))throw new Exception("请填写有效的文件名。");
 string tmp=Path.Combine(path,".qz-"+Guid.NewGuid().ToString("N")+"."+type);
 try{
 Run("ffmpeg","-nostdin -hide_banner -loglevel error -n -progress pipe:1 -i "+Q(file)+" "+Options(type)+" "+Q(tmp),false);
 if(!File.Exists(tmp)||new FileInfo(tmp).Length==0)throw new Exception("没有生成有效文件，请尝试其他格式。");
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
 Lock(true);Status("正在转换…");
 try{
 result=await Task.Run(()=>Export(input,dir,name,ext));
 Status("已保存  "+Path.GetFileName(result));Label("Status").ToolTip=result;
 Btn("Reveal").Visibility=Visibility.Visible;
 }catch(Exception ex){Error(ex);}finally{Lock(false);}
 }
}


