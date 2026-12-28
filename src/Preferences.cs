using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;

partial class ConverterApp {
 bool dark,english,inSettings;
 string sourceInfo;
 string startup="Format";
 readonly string prefFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Neat Convertor","preferences.txt");
 string L(string zh,string en){return english?en:zh;}

 void InitPreferences(){
  try{
   if(File.Exists(prefFile)){
    var lines=File.ReadAllLines(prefFile);
    preferGpu=Array.IndexOf(lines,"encoder=cpu")<0;
    dark=Array.IndexOf(lines,"theme=dark")>=0;
    english=Array.IndexOf(lines,"language=en")>=0;
    foreach(string line in lines)if(line.StartsWith("startup=",StringComparison.Ordinal))startup=line.Substring(8);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  InitQueue();InitTools();
  ApplyTheme();
  w.SourceInitialized+=delegate{TitleBar(w);};
  Get<RadioButton>(dark?"DarkOption":"LightOption").IsChecked=true;
  Get<RadioButton>(english?"EnglishOption":"ChineseOption").IsChecked=true;
  Get<RadioButton>("LightOption").Checked+=delegate{ChangePreferences(false,english);};
  Get<RadioButton>("DarkOption").Checked+=delegate{ChangePreferences(true,english);};
  Get<RadioButton>("ChineseOption").Checked+=delegate{ChangePreferences(dark,false);};
  Get<RadioButton>("EnglishOption").Checked+=delegate{ChangePreferences(dark,true);};
  Btn("SettingsTab").Click+=delegate{ShowPreferences(true);};
 }
 void ChangePreferences(bool night,bool en){
  bool autoName=Btn("Reveal").Visibility!=Visibility.Visible&&compress&&input!=null&&output.Text==Path.GetFileNameWithoutExtension(input)+L("_压缩","_compressed");
  dark=night;english=en;
  if(autoName)output.Text=Path.GetFileNameWithoutExtension(input)+L("_压缩","_compressed");
  ApplyTheme();RefreshLanguage();
  SavePreferences();
 }
 void SavePreferences(){
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(prefFile));
   File.WriteAllLines(prefFile,new[]{dark?"theme=dark":"theme=light",english?"language=en":"language=zh",preferGpu?"encoder=auto":"encoder=cpu","startup="+startup});
   Label("SaveNotice").SetResourceReference(TextBlock.TextProperty,"UiChangesaresavedautomaticallyonthisdevice");
  }catch(Exception e){
   Label("SaveNotice").Text=L("本次更改已生效，但无法保存。","Applied for this session only. Unable to save. ")+e.Message;
  }
 }
 void StartupChanged(object sender,SelectionChangedEventArgs e){
  var item=((ComboBox)sender).SelectedItem as ComboBoxItem;
  if(item==null)return;
  startup=(string)item.Tag;
  SavePreferences();
 }
 void RefreshStartup(){
  w.Resources["StartupTitle"]=L("启动时打开","Open on startup");
  var box=Get<ComboBox>("StartupPage");
  box.SelectionChanged-=StartupChanged;
  box.Items.Clear();
  foreach(Button tab in Get<StackPanel>("Nav").Children){
   string name=tab.Name.Substring(0,tab.Name.Length-3);
   box.Items.Add(new ComboBoxItem{Tag=name,Content=tab.ToolTip});
  }
  box.SelectedValue=startup;
  if(box.SelectedIndex<0){startup="Format";box.SelectedIndex=0;}
  box.SelectionChanged+=StartupChanged;
 }
 void OpenStartup(string[] args){
  if(args.Length>0){
   if(args[0]=="--settings")ShowPreferences(true);
   else if(args[0]=="--audio")OpenTool(2);
   else w.ContentRendered+=delegate{if(input==null)LoadFiles(args);};
   return;
  }
  if(startup=="Compress"){Navigate(true);return;}
  if(startup=="Queue"){ShowQueue();return;}
  int index=Array.IndexOf(toolNames,startup);
  if(index>=0)OpenTool(index);
 }
 void Navigate(bool toCompress){
  ShowPreferences(false);
  if(compress!=toCompress)SwitchMode(toCompress,false);
 }
 void ShowPreferences(bool show){
  StopListening();
  tool=-1;Get<DockPanel>("Tools").Visibility=Visibility.Collapsed;
  inQueue=false;Get<DockPanel>("QueueView").Visibility=Visibility.Collapsed;
  inSettings=show;w.AllowDrop=!show;
  Get<ScrollViewer>("Preferences").Visibility=show?Visibility.Visible:Visibility.Collapsed;
  Get<DockPanel>("Workspace").Visibility=show?Visibility.Collapsed:Visibility.Visible;
  HighlightTab();
 }
 void HighlightTab(){
  string activeId=tool>=0?toolNames[tool]+"Tab":inQueue?"QueueTab":inSettings?"SettingsTab":compress?"CompressTab":"FormatTab";
  foreach(var id in new[]{"FormatTab","CompressTab","SettingsTab","QueueTab","VideoTab","MotionTab","AudioTab","SubsTab"}){
   bool selected=activeId==id;
   Btn(id).Background=selected?(Brush)w.Resources["Active"]:Brushes.Transparent;
   Btn(id).Foreground=selected?(Brush)w.Resources["Link"]:Muted;
   Btn(id).FontWeight=selected?FontWeights.Bold:FontWeights.Normal;
  }
 }
 [DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 void TitleBar(Window window){
  var hwnd=new WindowInteropHelper(window).Handle;
  if(hwnd==IntPtr.Zero)return;
  int on=dark?1:0;
  if(DwmSetWindowAttribute(hwnd,20,ref on,4)!=0)DwmSetWindowAttribute(hwnd,19,ref on,4);
 }
 void ColorKey(string key,string light,string night){
  var brush=(SolidColorBrush)new BrushConverter().ConvertFromString("#"+(dark?night:light));
  brush.Freeze();w.Resources[key]=brush;
 }
 void ApplyTheme(){
  ColorKey("CanvasBg","F6F7FB","151720");
  ColorKey("Card","FFFFFF","212430");
  ColorKey("Ink","20243B","F0F1FA");
  ColorKey("Soft","EFF1F7","333747");
  ColorKey("Subtle","626981","B8BDD2");
  ColorKey("Line","DFE3EE","41475C");
  ColorKey("Hover","E4E3FF","41416B");
  ColorKey("Active","EEEDFF","343356");
  ColorKey("Outline","726BDF","9690FF");
  ColorKey("Link","5148D7","BAB5FF");
  ColorKey("Note","F1F2FC","2A2D41");
  ColorKey("NoteInk","484E80","D1D3F5");
  TitleBar(w);
 }
 void RefreshLanguage(){
  w.Resources["TrademarkNotice"]=L(
   "FFmpeg 是 Fabrice Bellard 的商标。FFmpegPilot 是独立第三方项目，与 FFmpeg 项目无隶属关系，未经其背书。",
   "FFmpeg is a trademark of Fabrice Bellard. FFmpegPilot is an independent project and is not affiliated with or endorsed by the FFmpeg project.");
  w.Resources["PickFile"]=L("选择文件","Choose file");
  w.Resources["DropHint"]=L(" 或拖放文件到这里"," or drop a file here");
  w.Resources["UiConvert"]=L("格式转换","Convert");
  w.Resources["UiCompress"]=L("文件压缩","Compress");
  w.Resources["UiSettings"]=L("设置","Settings");
  w.Resources["UiAppearance"]=L("外观","Appearance");
  w.Resources["UiLight"]=L("白天模式","Light");
  w.Resources["UiDark"]=L("黑夜模式","Dark");
  w.Resources["UiLanguage"]=L("界面语言","Language");
  w.Resources["UiCollapsesidebar"]=L("收起侧栏","Collapse sidebar");
  w.Resources["UiTogglesidebar"]=L("切换侧栏","Toggle sidebar");
  w.Resources["UiChangesaresavedautomaticallyonthisdevice"]=L("更改会自动保存到这台电脑。","Changes are saved automatically on this device.");
  w.Resources["UiConvertAction"]=L("转换","Convert");
  w.Resources["UiOpenfolder"]=L("打开文件夹","Open folder");
  w.Resources["UiCompare"]=L("画面对比","Compare");
  w.Resources["UiChooseafiletoconvert"]=L("请选择要转换的文件","Choose a file to convert");
  w.Resources["UiVideoaudioandimages"]=L("支持多选文件或拖入文件夹","Select multiple files or drop a folder");
  w.Resources["UiChangefile"]=L("更换文件","Change file");
  w.Resources["UiOutputformat"]=L("目标格式","Output format");
  w.Resources["UiFilename"]=L("文件名","File name");
  w.Resources["UiSaveto"]=L("保存位置","Save to");
  w.Resources["UiBrowse"]=L("浏览…","Browse…");
  w.Resources["UiSourcefolder"]=L("原文件所在文件夹","Source folder");
  w.Resources["UiExistingfilesareneveroverwritten"]=L("同名文件自动编号，保留原文件","Existing files are never overwritten.");
  w.Resources["UiUsesourcefolder"]=L("使用原文件夹","Use source folder");

  ToolLanguage();QueueLanguage();RefreshStartup();UpdateRail();HighlightTab();
  string[] categories={L("视频","Video"),L("音频","Audio"),L("图片","Image")};
  for(int i=0;i<3;i++){
   var line=(DockPanel)Get<StackPanel>("Formats").Children[i];
   ((TextBlock)line.Children[0]).Text=categories[i];
  }
  Label("PageTitle").Text=compress?L("文件压缩","Compress"):L("格式转换","Convert");
  Btn("Go").Content=compress?L("压缩","Compress"):L("转换","Convert");
  if(dir==null){folder.Text=L("原文件所在文件夹","Source folder");folder.ToolTip=folder.Text;}
  if(input!=null)Label("Meta").Text=sourceInfo+(imageSource&&!still?L("   ·   动图","   ·   Animated"):"");
  UpdateBatch();
  bool done=Btn("Reveal").Visibility==Visibility.Visible&&File.Exists(result);
  if(compress)BuildSettings();
  if(done){
   if(compress)ShowResult();else Status(L("已保存  ","Saved  ")+Path.GetFileName(result));
   Label("Status").ToolTip=result;
  }else if(!compress&&input==null)Status(L("请选择要转换的文件","Choose a file to convert"));
  else Ready();
 }
}
