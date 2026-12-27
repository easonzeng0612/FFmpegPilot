using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Win32;

partial class ConverterApp {
 readonly string[] toolNames={"Video","Motion","Audio","Subs"};
 readonly Op[][] groups={new[]{Op.Clip,Op.Join},new[]{Op.Animate,Op.Split,Op.Sequence},new[]{Op.Sound,Op.Denoise,Op.Mute,Op.Replace,Op.Sync},new[]{Op.Extract,Op.Attach,Op.Shift,Op.Burn}};
 int tool=-1;
 int[] selectedMode=new int[4];
 Op operation {get{return groups[tool][selectedMode[tool]];}}
 class Draft {
  public List<Media> files=new List<Media>();
  public string extra,folder,name="";
  public int format,track;
  public bool normalize;
  public Dictionary<string,string> values=new Dictionary<string,string>();
 }
 Draft[] drafts=Enum.GetValues(typeof(Op)).Cast<Op>().Select(o=>new Draft()).ToArray();
 Draft draft {get{return drafts[(int)operation];}}
 Media firstFile {get{return draft.files.FirstOrDefault();}}
 StackPanel fields {get{return Get<StackPanel>("ToolFields");}}
 string editResult;
 bool painting,audioExpanded,denoiseFollowsTrim=true;
 string OpTitle(Op op){
  string[] zh={"截取与变速","合并视频","动图转换","拆分 PNG","图片合成","音频裁剪","视频静音","替换音轨","音画同步","提取字幕","添加字幕","调整时间","烧录字幕","音频降噪"};
  string[] en={"Trim & speed","Merge video","Convert","Split PNGs","From images","Trim","Mute","Replace","Sync","Extract","Embed","Shift","Burn in","Denoise"};
  return (english?en:zh)[(int)op];
 }
 void ToolLanguage(){
  string[] names=english?new[]{"Video","Animation","Audio","Subtitles"}:new[]{"视频剪辑","动图工具","音频处理","字幕处理"};
  for(int i=0;i<4;i++)w.Resources[toolNames[i]+"Title"]=names[i];
 }
 void InitTools(){
  w.Closed+=delegate{StopListening();};
  for(int i=0;i<4;i++){int n=i;Btn(toolNames[i]+"Tab").Click+=delegate{OpenTool(n);};}
  Btn("ToolPick").Click+=delegate{PickEdit(false);};
  Btn("ToolGo").Click+=delegate{if(busy)Stop();else StartEdit(false);};
  Btn("ToolAdd").Click+=delegate{StartEdit(true);};
  Btn("ToolReveal").Click+=delegate{if(editResult!=null)Process.Start("explorer.exe","/select,"+Q(editResult));};
  Btn("ToolBrowse").Click+=delegate{
   try{
    string selected=FolderPicker.Choose(w,draft.folder??(firstFile==null?null:Path.GetDirectoryName(firstFile.file)),L("选择保存文件夹","Choose output folder"));
    if(selected!=null){draft.folder=selected;PaintTool();}
   }catch(Exception ex){Error(ex);}
  };
  Btn("ToolReset").Click+=delegate{draft.folder=null;PaintTool();};
  Get<TextBox>("ToolName").TextChanged+=delegate{if(!painting&&tool>=0){draft.name=Get<TextBox>("ToolName").Text;EditReady();}};
 }
 void OpenTool(int n){
  if(busy)return;
  ShowPreferences(false);tool=n;
  Get<DockPanel>("Workspace").Visibility=Visibility.Collapsed;
  Get<DockPanel>("Tools").Visibility=Visibility.Visible;
  HighlightTab();PaintTool();Get<ScrollViewer>("ToolScroll").ScrollToTop();
 }
 bool multiEdit {get{return operation==Op.Join||operation==Op.Sequence;}}
 bool needExtra {get{return operation==Op.Replace||operation==Op.Attach||operation==Op.Burn;}}
 string editType {
  get{
   switch(operation){
    case Op.Animate:case Op.Sequence:return draft.format==0?"gif":"apng";
    case Op.Sound:case Op.Denoise:return new[]{"mp3","wav","m4a"}[draft.format];
    case Op.Extract:case Op.Shift:return "srt";
    case Op.Attach:return "mkv";
    case Op.Split:return "png";
    default:return "mp4";
   }
  }
 }
 const string subMask="*.srt;*.ass;*.ssa;*.vtt";
 void PickEdit(bool append){
  bool sub=operation==Op.Shift;
  var d=new OpenFileDialog{Multiselect=multiEdit,Title=OpTitle(operation),Filter=sub?"Subtitles|"+subMask:L("媒体文件","Media files")+"|*.*"};
  if(d.ShowDialog(w)==true)LoadEdit(d.FileNames,append);
 }
 void ChooseExtra(){
  var d=new OpenFileDialog{Title=OpTitle(operation),Filter=operation==Op.Replace?L("音频文件","Audio files")+"|*.*":"Subtitles|"+subMask};
  if(d.ShowDialog(w)==true){draft.extra=d.FileName;PaintTool();}
 }
 void ToolMessage(string msg){Label("ToolStatus").Text=msg;Label("ToolStatus").ToolTip=msg;}
 void EditReady(){
  if(painting||tool<0||busy)return;
  Btn("ToolReveal").Visibility=Visibility.Collapsed;
  Btn("ToolAdd").Visibility=Visibility.Visible;
  bool ready=firstFile!=null&&(!multiEdit||draft.files.Count>=2)&&(!needExtra||draft.extra!=null);
  Btn("ToolAdd").IsEnabled=Btn("ToolGo").IsEnabled=ready;
  ToolMessage(ready?L("准备导出","Ready to export"):multiEdit?L("请至少添加两个文件","Add at least two files"):firstFile!=null?L("请选择第二个文件","Choose a second file"):L("请选择源文件","Choose a file"));
 }
 void ToolLock(bool on){
  Lock(on);Get<StackPanel>("ToolForm").IsEnabled=!on;
  Btn("ToolAdd").Visibility=on?Visibility.Collapsed:Visibility.Visible;
  Btn("ToolGo").IsEnabled=true;Btn("ToolGo").Content=on?L("取消","Cancel"):L("导出","Export");
  Btn("ToolReveal").Visibility=Visibility.Collapsed;
  var b=Get<ProgressBar>("ToolProgress");b.IsIndeterminate=true;b.Value=0;b.Visibility=on?Visibility.Visible:Visibility.Collapsed;
 }
 void ToolPercent(double p){
  var b=Get<ProgressBar>("ToolProgress");b.IsIndeterminate=false;b.Value=p;
  ToolMessage(L("正在导出   ","Exporting   ")+(int)p+"%");
 }
 async void LoadEdit(string[] files,bool append){
  if(busy||files.Length==0)return;
  if(!multiEdit&&files.Length>1){ToolMessage(L("本工具一次选择一个源文件","Choose a single source file"));return;}
  StopListening();ToolLock(true);string error=null;
  try{
   var batch=new List<Media>();
   foreach(string path in files){
    if(cancel)throw new OperationCanceledException();
    ToolMessage(L("读取文件  ","Reading  ")+(batch.Count+1)+" / "+files.Length);
    if(!File.Exists(path))throw new Exception(L("请拖入文件，不支持文件夹。","Drop files, not folders."));
    Media m=await Task.Run(()=>operation==Op.Shift?new Media{file=path,meta=Size(new FileInfo(path).Length)}:Probe(path));
    bool ok=operation==Op.Shift?subMask.Split(';').Any(x=>path.EndsWith(x.Substring(1),StringComparison.OrdinalIgnoreCase)):
     (operation==Op.Sound||operation==Op.Denoise)?m.audio:operation==Op.Sequence?m.single:operation==Op.Extract?m.subs.Length>0:
     operation==Op.Animate||operation==Op.Split?m.video&&!m.single:m.video&&!m.picture&&(operation!=Op.Sync||m.audio);
    if(!ok)throw new Exception(Path.GetFileName(path)+L(" 不符合此工具的输入要求。"," is not a compatible input."));
    batch.Add(m);
   }
   if(operation==Op.Sound){
    ToolMessage(L("正在生成音频波形…","Building waveform…"));
    var wave=await Task.Run(()=>ReadWave(batch[0].file));
    if(cancel)throw new OperationCanceledException();
    selectionWave=wave;
   }
   if(cancel)throw new OperationCanceledException();
   if(!append){
    draft.files.Clear();draft.name="";draft.track=0;
    draft.values.Remove("start");draft.values.Remove("end");
    if(operation==Op.Animate)draft.format=batch[0].codec=="gif"?1:0;
   }
   draft.files.AddRange(batch);
   if(operation==Op.Denoise)denoiseFollowsTrim=false;
  }catch(Exception ex){error=cancel?L("已取消","Canceled"):ex.Message;}
  finally{ToolLock(false);if(!close){PaintTool();if(error!=null)ToolMessage(error);}}
 }
 Button Small(string title,Action act){
  var b=new Button{Content=title,Margin=new Thickness(4,0,0,0),Padding=new Thickness(10,7,10,7),FontSize=13};
  b.Click+=delegate{act();};return b;
 }
 TextBlock TextLine(string msg){return new TextBlock{Text=msg,Foreground=Muted,FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};}
 void Field(string title,UIElement control,StackPanel target=null){
  var line=new DockPanel{Margin=new Thickness(0,4,0,4)};
  var t=TextLine(title);t.Width=105;line.Children.Add(t);line.Children.Add(control);(target??fields).Children.Add(line);
 }
 void NumberField(string key,string title,string initial,string unit,StackPanel target=null){
  if(!draft.values.ContainsKey(key))draft.values[key]=initial;
  var box=new TextBox{Text=draft.values[key],MaxLength=18};
  box.TextChanged+=delegate{draft.values[key]=box.Text;EditReady();};
  var row=new DockPanel();var hint=TextLine(unit);DockPanel.SetDock(hint,Dock.Right);row.Children.Add(hint);row.Children.Add(box);
  Field(title,new Border{Style=(Style)w.FindResource("field"),Child=row},target);
 }
 void OptionsRow(string title,string[] captions,int activeIndex,Action<int> change,StackPanel target=null){
  var row=new UniformGrid{Rows=1,Columns=captions.Length,Margin=new Thickness(0,0,-7,0)};
  for(int i=0;i<captions.Length;i++){
   int n=i;var item=new RadioButton{Content=captions[i],IsChecked=n==activeIndex,FontFamily=w.FontFamily,FontSize=13};
   item.Checked+=delegate{change(n);EditReady();};row.Children.Add(item);
  }
  Field(title,row,target);
 }
 void Reorder(int index,int by){
  var file=draft.files[index];draft.files.RemoveAt(index);
  if(by!=0)draft.files.Insert(index+by,file);
  PaintTool();
 }
 void OrderList(){
  var rows=new StackPanel();
  for(int i=0;i<draft.files.Count;i++){
   int n=i;
   var line=new DockPanel{Margin=new Thickness(0,2,0,2)};
   var actions=new StackPanel{Orientation=Orientation.Horizontal};
   DockPanel.SetDock(actions,Dock.Right);line.Children.Add(actions);
   if(n>0)actions.Children.Add(Small("↑",()=>Reorder(n,-1)));
   if(n<draft.files.Count-1)actions.Children.Add(Small("↓",()=>Reorder(n,1)));
   actions.Children.Add(Small("×",()=>Reorder(n,0)));
   line.Children.Add(new TextBlock{Text=(n+1)+".   "+Path.GetFileName(draft.files[n].file),ToolTip=draft.files[n].file,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center});
   rows.Children.Add(line);
  }
  fields.Children.Add(new ScrollViewer{Content=rows,MaxHeight=152,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var add=Small(L("＋ 继续添加","＋ Add more"),()=>PickEdit(true));add.Margin=new Thickness(0,6,0,6);fields.Children.Add(add);
 }
 void PaintTool(){
  StopListening();
  painting=true;
  var op=operation;
  Label("ToolTitle").Text=(string)w.Resources[toolNames[tool]+"Title"];
  var modes=Get<UniformGrid>("Modes");modes.Children.Clear();modes.Columns=groups[tool].Length;
  for(int i=0;i<groups[tool].Length;i++){
   int index=i;
   var radio=new RadioButton{Content=OpTitle(groups[tool][i]),FontFamily=w.FontFamily,IsChecked=i==selectedMode[tool]};
   radio.Checked+=delegate{
    var prior=firstFile;
    bool fromTrim=operation==Op.Sound;
    selectedMode[tool]=index;
    if(fromTrim&&prior!=null&&operation==Op.Denoise&&denoiseFollowsTrim&&firstFile!=prior){
     draft.files.Clear();draft.files.Add(prior);draft.name="";
    }
    PaintTool();Get<ScrollViewer>("ToolScroll").ScrollToTop();
   };modes.Children.Add(radio);
  }
  var m=firstFile;
  Label("ToolSource").Text=m==null?L("选择文件或拖放到这里","Choose files or drop here"):multiEdit?draft.files.Count+L(" 个文件"," files"):Path.GetFileName(m.file);
  Label("ToolSource").ToolTip=m==null?null:m.file;
  Label("ToolMeta").Text=m==null?InputHint():multiEdit?L("按下方顺序导出 · 点击重新选择","Export in list order · Click to replace"):m.meta+L("   ·   更换文件","   ·   Change file");
  fields.Children.Clear();
  if(multiEdit)OrderList();
  if(needExtra){
   var b=Small(draft.extra==null?L("选择文件…","Choose file…"):Path.GetFileName(draft.extra),ChooseExtra);
   b.ToolTip=draft.extra;Field(op==Op.Replace?L("新音轨","New audio"):L("字幕文件","Subtitles"),b);
  }
  var sec=L("秒","sec");
  if(op==Op.Clip){
   NumberField("start",L("起点","Start"),"0",sec);
   NumberField("end",L("终点","End"),"",L("秒 · 留空到结尾","sec · blank for end"));
   var play=Small(L("▶  预览所选原片段","▶  Preview source range"),PreviewRange);play.IsEnabled=m!=null;Field("",play);
  }
  if(op==Op.Clip||op==Op.Animate){
   NumberField("speed",L("播放速度","Speed"),"1","0.25 – 4 ×");
   if(op==Op.Clip){
    var presets=new UniformGrid{Rows=1,Columns=3};
    foreach(string value in new[]{"0.5","1","2"})presets.Children.Add(Small(value+"×",delegate{draft.values["speed"]=value;PaintTool();}));
    Field(L("快捷倍速","Presets"),presets);
   }
  }
  if(op==Op.Animate||op==Op.Sequence){
   NumberField("fps",L("帧率","Frame rate"),op==Op.Sequence?"10":"0",op==Op.Sequence?"1 – 60 fps":L("0 保留原始时间间隔","0 = source timing"));
   NumberField("loop",L("播放次数","Plays"),"0",L("0 无限循环","0 = infinite"));
  }
  if(op==Op.Sound){
   if(m!=null)BuildTimeline();
   else{
    var empty=Small(L("选择音频后，可在波形上拖选并试听片段","Choose audio to select and preview a waveform range"),()=>PickEdit(false));
    empty.Height=82;empty.Margin=new Thickness(0,0,0,8);empty.Foreground=Muted;fields.Children.Add(empty);
   }
   var controls=new StackPanel();
   OptionsRow(L("响度统一","Normalize"),new[]{L("关","Off"),"-16 LUFS"},draft.normalize?1:0,i=>draft.normalize=i==1,controls);
   NumberField("fadeIn",L("淡入","Fade in"),"0",sec,controls);NumberField("fadeOut",L("淡出","Fade out"),"0",sec,controls);
   controls.Children.Add(TextLine(Hint()));
   var more=new Expander{Header=L("响度统一与淡入淡出","Normalization and fades"),Content=controls,IsExpanded=audioExpanded,Foreground=Muted,FontSize=13,Margin=new Thickness(0,2,0,5)};
   more.Expanded+=delegate{audioExpanded=true;};more.Collapsed+=delegate{audioExpanded=false;};fields.Children.Add(more);
  }
  if(op==Op.Attach||op==Op.Burn||op==Op.Shift||op==Op.Replace||op==Op.Sync)
   NumberField("offset",L("时间偏移","Offset"),"0",L("秒 · 正数延后，负数提前","sec · + later, − earlier"));
  if(op==Op.Extract&&m!=null){
   var tracks=new StackPanel();
   for(int i=0;i<m.subs.Length;i++){
    int n=i;var option=new RadioButton{Content=(i+1)+"   ·   "+m.subs[i],IsChecked=draft.track==i};
    option.Checked+=delegate{draft.track=n;EditReady();};tracks.Children.Add(option);
   }
   Field(L("字幕轨道","Subtitle track"),tracks);
  }
  if(op==Op.Sound||op==Op.Denoise||op==Op.Animate||op==Op.Sequence)
   OptionsRow(L("输出格式","Format"),(op==Op.Sound||op==Op.Denoise)?new[]{"MP3","WAV","M4A"}:new[]{"GIF","APNG"},draft.format,i=>{draft.format=i;Label("ToolExt").Text="."+editType;});
  if(op!=Op.Sound)fields.Children.Add(new Border{Background=(Brush)w.Resources["Note"],CornerRadius=new CornerRadius(7),Padding=new Thickness(11),Margin=new Thickness(0,7,0,0),Child=TextLine(Hint())});
  if(m!=null&&draft.name=="")draft.name=Path.GetFileNameWithoutExtension(m.file)+"_"+op.ToString().ToLowerInvariant();
  Get<TextBox>("ToolName").Text=draft.name;
  Label("ToolExt").Text=op==Op.Split?L("文件夹","Folder"):"."+editType;
  var path=Get<TextBox>("ToolDir");
  path.Text=draft.folder??(m==null?L("原文件所在文件夹","Source folder"):Path.GetDirectoryName(m.file));path.ToolTip=path.Text;
  Btn("ToolGo").Content=L("导出","Export");painting=false;EditReady();
 }

 string InputHint(){
  switch(operation){
   case Op.Shift:return "SRT  /  ASS  /  SSA  /  WebVTT";
   case Op.Sequence:return L("多选静态图片，可调整顺序","Select multiple still images, then reorder");
   case Op.Sound:case Op.Denoise:return L("音频或带音轨的视频","Audio or video with sound");
   case Op.Extract:return L("含独立文本字幕的视频","Video with a text subtitle track");
   case Op.Animate:case Op.Split:return L("GIF、APNG 或视频","GIF, APNG or video");
   case Op.Join:return L("多选视频，可调整顺序","Select multiple videos, then reorder");
   default:return L("视频文件","Video file");
  }
 }
 string Hint(){
  switch(operation){
   case Op.Clip:return L("时间支持秒数或 时:分:秒。变速时同步调整音频，预览播放原速片段。","Use seconds or hh:mm:ss. Export adjusts audio speed. Preview plays at source speed.");
   case Op.Join:return L("按第一段的画幅等比适配，统一为 30 fps。无声片段自动补静音。","Fits the first clip at 30 fps. Silent clips receive silent audio.");
   case Op.Animate:return L("长视频生成的动图可能很大。GIF 最多支持 256 色，APNG 可保留半透明。","Long videos may produce large files. GIF uses up to 256 colors. APNG supports partial transparency.");
   case Op.Sequence:return L("每张图对应一帧，按首图尺寸等比适配。","One frame per image, fitted to the first image.");
   case Op.Split:return L("每帧保存为一张 PNG，放入独立文件夹。长视频会占用大量空间。","Each frame becomes a PNG in a new folder. Long clips require considerable space.");
   case Op.Denoise:return L("自动降低整条音轨的背景噪声，保留完整时长。视频仅导出第一条音轨。","Reduce background noise across the full first audio track. Output is audio only.");
   case Op.Sound:return L("第一条音轨 · 48 kHz 双声道。淡入淡出时长设为 0 可关闭。","First audio track · 48 kHz stereo. Set fades to 0 to turn them off.");
   case Op.Mute:return L("只导出画面，移除所有音轨。","Export video without audio.");
   case Op.Replace:return L("新音轨按视频时长裁切，不足部分补静音。","New audio is trimmed or padded to the video duration.");
   case Op.Sync:return L("移动第一条音轨，视频长度保持不变。","Shift the first audio track while keeping video duration.");
   case Op.Extract:return L("导出 SRT 文本。画面上已有的文字和图片字幕无法提取。","Export SRT text. Image subtitles and burned-in captions cannot be extracted.");
   case Op.Attach:return L("生成 MKV，保留主视频和首条音轨，添加可关闭的文本字幕。","Create MKV with the main video, first audio track and switchable subtitles.");
   case Op.Shift:return L("调整外部字幕的显示时间并另存为 SRT。","Shift external subtitle timing and save as SRT.");
   default:return L("将字幕永久叠加到导出画面中，建议使用 UTF-8 字幕。","Render captions permanently into the video. Use UTF-8 subtitles.");
  }
 }
 double Value(string key,double min,double max,bool integer=false){
  string s=draft.values[key].Trim();
  if(key=="end"&&s=="")return 0;
  double n;
  if((key=="start"||key=="end")&&s.Contains(":")){
   var parts=s.Split(':');n=0;
   if(parts.Length>3)throw new Exception(L("时间格式错误","Invalid timestamp"));
   for(int i=0;i<parts.Length;i++){
    double x;
    if(!double.TryParse(parts[i],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out x)||i>0&&x>=60)throw new Exception(L("时间格式错误","Invalid timestamp"));
    n=n*60+x;
   }
  }else if(!double.TryParse(s,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n))n=double.NaN;
  if(!(n>=min&&n<=max)||integer&&n!=Math.Truncate(n)||key=="end"&&n==0)
   throw new Exception(L("请检查数值范围","Check the value")+" ("+key+"  "+Num(min)+" – "+Num(max)+")");
  return n;
 }
 Edit Capture(){
  var m=firstFile;var op=operation;
  if(m==null||multiEdit&&draft.files.Count<2||needExtra&&!File.Exists(draft.extra))throw new Exception(L("请补全输入文件。","Missing input files."));
  var e=new Edit{files=draft.files.ToArray(),op=op,extra=draft.extra,folder=draft.folder??Path.GetDirectoryName(m.file),name=draft.name.Trim(),type=editType,track=draft.track,normalize=draft.normalize};
  if(e.name.Length==0||e.name.EndsWith(".")||e.name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||System.Text.RegularExpressions.Regex.IsMatch(e.name,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new Exception(L("请填写有效的文件名。","Enter a valid file name."));
  if(op==Op.Sound){
   e.start=selectionWave.left;e.end=selectionWave.right;
  }
  if(op==Op.Clip){
   e.start=Value("start",0,999999);e.end=Value("end",0,999999);
   if(e.end>0&&e.end<=e.start||m.seconds>0&&(e.start>=m.seconds||e.end>m.seconds+0.05))throw new Exception(L("请检查起点和终点，确保在文件时长内。","Check start and end against the file duration."));
  }
  if(op==Op.Clip||op==Op.Animate)e.speed=Value("speed",0.25,4);
  if(op==Op.Animate||op==Op.Sequence){
   e.fps=Value("fps",op==Op.Sequence?1:0,60,true);e.loops=(int)Value("loop",0,65535,true);
  }
  if(op==Op.Sound){
   e.fadeIn=Value("fadeIn",0,999999);e.fadeOut=Value("fadeOut",0,999999);
   if(e.fadeIn+e.fadeOut>0&&e.fadeIn+e.fadeOut>(e.end>0?e.end:m.seconds)-e.start+0.000001)throw new Exception(L("淡入和淡出总时长超过选区。","Fades exceed the selected duration."));
  }
  if(op==Op.Join&&e.files.Any(x=>x.seconds<=0))throw new Exception(L("无法确认片段时长。","Unknown clip duration."));
  if(draft.values.ContainsKey("offset"))e.offset=Value("offset",-86400,86400);
  return e;
 }
 void PreviewRange(){
  try{
   var e=Capture();
   string args="-autoexit -ss "+Num(e.start)+(e.end>0?" -t "+Num(e.end-e.start):"")+" -x 800 -i "+Q(firstFile.file);
   Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg","bin","ffplay.exe"),args){UseShellExecute=false,CreateNoWindow=true});
  }catch(Exception ex){ToolMessage(ex.Message);}
 }
 async void StartEdit(bool enqueue){
  StopListening();
  try{
   var e=Capture();
   if(enqueue){
    jobs.Add(new Job{edit=e,media=e.files[0],type=e.type,folder=e.folder,name=e.name});
    ShowQueue();return;
   }
   ToolLock(true);ToolMessage(L("正在导出…","Exporting…"));
   try{editResult=await Task.Run(()=>ExecuteEdit(e));}finally{ToolLock(false);}
   ToolMessage(L("已保存   ","Saved   ")+Path.GetFileName(editResult));Label("ToolStatus").ToolTip=editResult;
   Btn("ToolReveal").Visibility=Visibility.Visible;Btn("ToolAdd").Visibility=Visibility.Collapsed;
  }catch(Exception ex){
   ToolMessage(cancel&&ex is OperationCanceledException?L("已取消","Canceled"):ex.Message);
   if(!cancel&&ex.Message.Length>65)MessageBox.Show(w,ex.Message,"Neat Convertor");
  }
 }
}
