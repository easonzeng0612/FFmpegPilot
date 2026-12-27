using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class ConverterApp {
 internal class Media {
  public int width,height; public string[] subs;
  public string file,meta,codec,error;
  public bool video,audio,picture,single;
  public double seconds;
  public long bytes;
  public bool valid {get{return error==null;}}
  public int kind {get{return picture?(single?2:3):video?0:1;}}
 }
 enum State {Waiting,Working,Done,Failed,Canceled}
 class Job {
  public Media media;
  public Plan plan;
  public Edit edit;
  public string name,folder,type,path,error,device;
  public State state;
  public TextBlock status;
  public Border card;
  public long size;
 }
 List<Media> selection=new List<Media>();
 List<Job> jobs=new List<Job>();
 Job runningJob;
 bool inQueue,pauseAfter,preferGpu=true;
 string engine="CPU";
 readonly HashSet<string> unavailable=new HashSet<string>();
 void InitQueue(){
  Get<RadioButton>(preferGpu?"AutoGpu":"Cpu").IsChecked=true;
  Get<RadioButton>("AutoGpu").Checked+=delegate{preferGpu=true;ChangePreferences(dark,english);};
  Get<RadioButton>("Cpu").Checked+=delegate{preferGpu=false;ChangePreferences(dark,english);};
  Btn("FolderPick").Click+=delegate{
   try{var path=FolderPicker.Choose(w,dir,L("选择源文件夹","Select source folder"));if(path!=null)LoadFiles(new[]{path});}
   catch(Exception e){Error(e);}
  };
  Btn("Enqueue").Click+=delegate{if(!busy)AddJobs(false);};
  Btn("QueueTab").Click+=delegate{ShowQueue();};
  Btn("ClearDone").Click+=delegate{jobs.RemoveAll(j=>j.state==State.Done);RenderJobs();};
  Btn("RunQueue").Click+=delegate{
   if(busy){pauseAfter=!pauseAfter;Summary();}else RunJobs();
  };
  Btn("StopQueue").Click+=delegate{Stop();};
 }
 void QueueLanguage(){
  w.Resources["QueueTitle"]=L("任务队列","Queue");
  w.Resources["AddQueue"]=L("加入队列","Add to queue");
  w.Resources["FolderPickText"]=L("＋  选择文件夹","+  Add folder");
  w.Resources["ClearDone"]=L("清除已完成","Clear completed");
  w.Resources["Stop"]=L("停止","Stop");
  w.Resources["Start"]=L("开始队列","Start queue");
  w.Resources["HardwareTitle"]=L("视频编码加速","Video acceleration");
  w.Resources["AutoGpuText"]=L("自动 · 优先 GPU","Auto · Prefer GPU");
  w.Resources["CpuText"]=L("仅 CPU","CPU only");
  w.Resources["HardwareHint"]=L("自动尝试 NVIDIA、Intel、AMD 硬件编码，失败后使用 CPU。适用于 MP4、MOV、MKV 转换和按画质压缩。指定大小或比例使用 CPU 两遍编码。","Tries NVIDIA, Intel and AMD before CPU for MP4, MOV, MKV and quality compression. Size and percentage modes use two-pass CPU encoding.");
 }
 void ShowQueue(){
  ShowPreferences(false);
  inQueue=true;w.AllowDrop=false;
  Get<DockPanel>("Workspace").Visibility=Visibility.Collapsed;
  Get<DockPanel>("QueueView").Visibility=Visibility.Visible;
  HighlightTab();RenderJobs();
 }
 void UpdateBatch(){
  output.IsReadOnly=selection.Count>1;
  if(!output.IsReadOnly){Label("Ext").Visibility=Visibility.Visible;return;}
  Label("Badge").Text=selection.Count.ToString();
  Label("Source").Text=selection.Count+L(" 个文件"," files")+"   ·   "+Size(selection.Sum(m=>m.bytes));
  Label("Source").ToolTip=string.Join("\n",selection.Take(20).Select(m=>m.file));
  bool mixed=compress&&selection.Where(m=>m.valid).Select(m=>m.kind).Distinct().Count()>1;
  Label("Meta").Text=mixed?
   L("混合类型 · 其他类型使用默认压缩参数","Mixed files · defaults for other media types"):
   L("批量处理   ·   首个文件：","Batch   ·   First file: ")+Path.GetFileName(input);
  Label("Ext").Visibility=mixed?Visibility.Collapsed:Visibility.Visible;
  output.Text=L("沿用各自的文件名","Use original names")+(compress?L(" + _压缩"," + _compressed"):"");
  if(!custom)folder.Text=L("各自的原文件夹","Each source folder");
 }
 async void LoadFiles(string[] paths){
  if(busy)return;
  Lock(true);Status(L("正在扫描文件…","Scanning files…"));bool loaded=false;
  try{
   var files=await Task.Run(()=>paths.SelectMany(f=>Directory.Exists(f)?
    Directory.EnumerateFiles(f).Where(x=>Regex.IsMatch(x,@"\.(mp4|mkv|mov|avi|webm|m4v|flv|ts|wmv|mpg|mpeg|m2ts|mp3|m4a|wav|aac|flac|ogg|opus|wma|aiff|png|apng|jpg|jpeg|gif|bmp|webp|tiff?|avif|mxf|mka|mts|3gp|heic|jxl|caf|alac|vob|mp2)$",RegexOptions.IgnoreCase)).OrderBy(x=>x).AsEnumerable():new[]{f})
    .TakeWhile(x=>!cancel).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
   if(files.Length==0)throw new Exception(L("文件夹中未找到媒体文件。","No media files found in the folder."));
   var batch=new List<Media>();
   foreach(var file in files){
    if(cancel)throw new OperationCanceledException();
    Status(L("读取文件  ","Reading  ")+(batch.Count+1)+" / "+files.Length);
    try{batch.Add(await Task.Run(()=>Probe(file)));}
    catch(Exception e){if(cancel)throw;batch.Add(new Media{file=file,error=e.Message});}
   }
   if(cancel)throw new OperationCanceledException();
   var first=batch.FirstOrDefault(m=>m.valid);
   if(first==null)throw new Exception(batch[0].error);
   selection=batch;BindMedia(first);loaded=true;
  }catch(Exception e){Error(e);}
  finally{Lock(false);if(loaded)Ready();}
 }
 Job Prepare(Media m){
  var j=new Job{media=m,folder=custom?dir:Path.GetDirectoryName(m.file),type=ext,
   name=selection.Count==1?output.Text.Trim():Path.GetFileNameWithoutExtension(m.file)+(compress?L("_压缩","_compressed"):"")};
  try{
   if(!m.valid)throw new Exception(m.error);
   if(compress){
    bool same=m.kind==selection.First(x=>x.valid).kind;
    if(!same)j.type=new[]{"mp4","mp3","webp","gif"}[m.kind];
    j.plan=MakePlan(m.picture,m.single,m.video,m.audio,m.bytes,m.seconds,same?mode:0,same?quality:1,same?codec:0,same?resolution:0,same?rate:2);
   }else{
    bool sound=types[1].Contains(ext.ToUpperInvariant());
    if(sound?!m.audio:!m.video||(m.single&&types[0].Contains(ext.ToUpperInvariant())))
     throw new Exception(L("源文件与所选格式不兼容。","This source does not support the selected output."));
   }
  }catch(Exception e){j.error=e.Message;j.state=State.Failed;}
  return j;
 }
 void AddJobs(bool start){
  if(selection.Count==0||busy)return;
  var added=selection.Select(Prepare).ToList();jobs.AddRange(added);
  ShowQueue();
  if(start)RunJobs(added);
 }
 void Summary(){
  int done=jobs.Count(j=>j.state==State.Done),failed=jobs.Count(j=>j.state==State.Failed);
  int waiting=jobs.Count(j=>j.state==State.Waiting);
  int canceled=jobs.Count(j=>j.state==State.Canceled);
  Label("Summary").Text=L("完成 ","Done ")+done+" / "+jobs.Count+(waiting==0?"":"    "+L("等待 ","Waiting ")+waiting)+(canceled==0?"":"    "+L("取消 ","Canceled ")+canceled)+(failed==0?"":"    "+L("失败 ","Failed ")+failed);
  Btn("ClearDone").IsEnabled=!busy&&done>0;
  Btn("StopQueue").Visibility=busy?Visibility.Visible:Visibility.Collapsed;
  Btn("RunQueue").Content=busy?(pauseAfter?L("继续排队","Keep going"):L("完成此项后暂停","Pause after this")):L("开始队列","Start queue");
  Btn("RunQueue").IsEnabled=busy||waiting>0;
  Get<ProgressBar>("TotalProgress").Value=jobs.Count==0?0:100.0*(jobs.Count-waiting-(runningJob==null?0:1))/jobs.Count;
 }
 void Progress(Job j,double percent){
  j.status.Text=engine+"   ·   "+(int)percent+"%";
  Get<ProgressBar>("TotalProgress").Value=(100.0*jobs.Count(x=>x.state!=State.Waiting&&x.state!=State.Working)+percent)/jobs.Count;
 }
 void RenderJobs(){
  var list=Get<StackPanel>("JobList");list.Children.Clear();
  Label("QueueHint").Text=jobs.Count==0?L("暂无任务。在转换或压缩页选择文件，再点击「加入队列」。","No tasks yet. Choose files in Convert or Compress and click Add to queue."):
   L("按添加顺序处理。停止会取消当前项，保留等待中的任务。","Tasks run in order. Stop cancels the active task and keeps pending tasks.");
  foreach(var j in jobs){
   j.card=new Border{Background=(Brush)w.Resources["Card"],CornerRadius=new CornerRadius(11),Padding=new Thickness(14),Margin=new Thickness(0,0,4,9)};
   list.Children.Add(j.card);
   RenderJob(j);
  }
  Summary();
 }
 void RenderJob(Job j){
   var panel=new DockPanel();
   j.card.Child=panel;
   var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   DockPanel.SetDock(controls,Dock.Right);panel.Children.Add(controls);
   var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
   panel.Children.Add(text);
   text.Children.Add(new TextBlock{Text=Path.GetFileName(j.media.file)+"   →   "+j.type.ToUpperInvariant(),FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=j.media.file});
   text.Children.Add(new TextBlock{Text=j.path??j.folder.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar+j.name+"."+j.type,Foreground=Muted,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,4,0,0),ToolTip=j.path??j.folder});
   j.status=new TextBlock{Text=StateLabel(j),Foreground=(Brush)w.Resources["Link"],Margin=new Thickness(0,4,0,0),FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=j.error};
   text.Children.Add(j.status);
   if(j.state==State.Done)ActionButton(controls,L("打开位置","Show file"),delegate{Process.Start("explorer.exe","/select,"+Q(j.path));});
   if(j.state==State.Failed)ActionButton(controls,L("详情","Details"),delegate{MessageBox.Show(w,j.error,"Neat Convertor");});
   if(j.state==State.Canceled||j.state==State.Failed&&j.media.valid&&(j.plan!=null||j.device!=null))
    ActionButton(controls,L("重试","Retry"),delegate{j.state=State.Waiting;j.error=null;RenderJobs();});
   if(j.state!=State.Working)ActionButton(controls,L("移除","Remove"),delegate{jobs.Remove(j);RenderJobs();});
 }
 void ActionButton(StackPanel panel,string label,Action action){
  var b=new Button{Content=label,Padding=new Thickness(9,7,9,7),FontSize=12,Margin=new Thickness(5,0,0,0)};
  b.Click+=delegate{action();};panel.Children.Add(b);
 }
 string StateLabel(Job j){
  switch(j.state){
   case State.Done:return L("已完成","Done")+"   ·   "+j.device+"   ·   "+Size(j.size)+(j.plan==null?"":j.plan.targetBytes>0&&j.size>j.plan.targetBytes?L("   ·   超出目标","   ·   Over target"):j.size>=j.media.bytes?L("   ·   体积未减小","   ·   No reduction"):"   ·   "+L("节省 ","Saved ")+((1-j.size/(double)j.media.bytes)*100).ToString("0.#")+"%");
   case State.Canceled:return L("已取消","Canceled");
   case State.Failed:return L("失败   ·   ","Failed   ·   ")+j.error.Split('\n')[0];
   case State.Working:return L("处理中…","Processing…");
   default:if(j.edit!=null)return L("等待处理","Waiting")+"   ·   "+OpTitle(j.edit.op);return (j.plan==null?L("等待转换","Waiting · Convert"):L("等待压缩","Waiting · Compress"))+(j.plan==null?"":"  ·  "+j.plan.description);
  }
 }
 async void RunJobs(List<Job> subset=null){
  if(busy)return;
  var pending=(subset??jobs).Where(j=>j.state==State.Waiting).ToList();
  if(pending.Count==0)return;
  Lock(true);pauseAfter=false;
  try{
   foreach(var j in pending){
    if(cancel||pauseAfter)break;
    if(!jobs.Contains(j))continue;
    runningJob=j;j.state=State.Working;engine="CPU";RenderJob(j);Summary();
    j.status.BringIntoView();
    try{
     j.path=await Task.Run(()=>j.edit!=null?ExecuteEdit(j.edit):Export(j.media.file,j.folder,j.name,j.type,j.plan,j.media));
     j.size=Directory.Exists(j.path)?Directory.EnumerateFiles(j.path).Sum(f=>new FileInfo(f).Length):new FileInfo(j.path).Length;j.state=State.Done;
    }catch(Exception e){j.error=e.Message;j.state=cancel?State.Canceled:State.Failed;}
    j.device=engine;runningJob=null;RenderJob(j);
   }
  }finally{runningJob=null;Lock(false);Summary();if(!close)Ready();}
 }

 // Keep two-pass jobs on CPU. Only replace known quality-based video options.
 void OnePass(string args,string options,string tmp){
  string tail=" "+Q(tmp);
  var match=Regex.Match(options,@"-c:v libx26([45]) (-tag:v hvc1 )?-preset (?:veryfast|fast) -crf (\d+)");
  if(preferGpu&&match.Success){
   string codecId=match.Groups[1].Value=="4"?"h264":"hevc";
   string q=match.Groups[3].Value;
   foreach(var vendor in new[]{"nvenc","qsv","amf"}){
    string encoder=codecId+"_"+vendor;
    if(unavailable.Contains(encoder))continue;
    if(cancel)throw new OperationCanceledException();
    string settings=vendor=="nvenc"?"-preset p5 -rc vbr -cq "+q+" -b:v 0":
     vendor=="qsv"?"-preset medium -global_quality "+q:"-rc cqp -qp_i "+q+" -qp_p "+q;
    engine=vendor=="nvenc"?"NVIDIA NVENC":vendor=="qsv"?"Intel QSV":"AMD AMF";
    string hw=options.Replace(match.Value,"-c:v "+encoder+" "+match.Groups[2].Value+settings);
    try{
     Run("ffmpeg",args+hw+tail,false);
     if(File.Exists(tmp)&&new FileInfo(tmp).Length>0)return;
    }catch(Exception e){
     if(cancel)throw;
     if(Regex.IsMatch(e.Message,@"(?i)(cannot load|no nvenc capable|failed to open|no device|unsupported device|driver does not support|unknown encoder)"))unavailable.Add(encoder);
    }
    File.Delete(tmp);
   }
   engine=L("CPU 回退","CPU fallback");
  }
  Run("ffmpeg",args+options+tail,false);
 }
}
