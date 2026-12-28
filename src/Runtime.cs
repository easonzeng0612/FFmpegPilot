using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class ConverterApp {
 const string PackageName="ffmpeg-9.1-essentials_build";
 const string PackageUrl="https://github.com/GyanD/codexffmpeg/releases/download/9.1/"+PackageName+".zip";
 const string PackageHash="B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD";
 static readonly string[] RuntimeTools={"ffmpeg","ffprobe","ffplay"};
 static readonly string AppRoot=AppDomain.CurrentDomain.BaseDirectory;
 string runtimeRoot=Path.Combine(AppRoot,"ffmpeg");

 string ToolPath(string name){
  return Path.Combine(runtimeRoot,"bin",name+".exe");
 }
 bool RuntimePresent(){
  return RuntimeTools.All(name=>File.Exists(ToolPath(name)));
 }
 void InstallArchive(string zip,string stage){
  using(var hash=SHA256.Create())
  using(var file=File.OpenRead(zip)){
   string actual=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
   if(actual!=PackageHash)throw new InvalidDataException(L("文件校验失败，请重新下载。","Checksum mismatch. Please download again."));
   file.Position=0;
   using(var archive=new ZipArchive(file,ZipArchiveMode.Read)){
    Directory.CreateDirectory(Path.Combine(stage,"bin"));
    foreach(string relative in RuntimeTools.Select(tool=>"bin/"+tool+".exe").Concat(new[]{"LICENSE"})){
     var entry=archive.GetEntry(PackageName+"/"+relative);
     if(entry==null)throw new InvalidDataException(relative);
     entry.ExtractToFile(Path.Combine(stage,relative));
    }
   }
  }
  if(!RuntimePresent())Directory.Move(stage,runtimeRoot);
 }
 async Task FetchRuntime(WebClient client,Action verify){
  string work=Path.Combine(AppRoot,".setup-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(work);
  try{
   string zip=Path.Combine(work,"download.zip");
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   await client.DownloadFileTaskAsync(new Uri(PackageUrl),zip);
   verify();
   await Task.Run(()=>InstallArchive(zip,Path.Combine(work,"runtime")));
  }finally{
   try{Directory.Delete(work,true);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
 bool EnsureRuntime(){
  if(RuntimePresent())return true;
  string alternate=Path.Combine(AppRoot,PackageName);
  if(Directory.Exists(runtimeRoot)||Directory.Exists(alternate))runtimeRoot=alternate;
  if(RuntimePresent())return true;

  var panel=new StackPanel{Margin=new Thickness(26)};
  var dialog=new Window{Title="FFmpegPilot",Content=panel,Width=480,SizeToContent=SizeToContent.Height,
   WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,
   Background=w.Background,Foreground=w.Foreground,FontFamily=w.FontFamily,FontSize=14};
  dialog.Resources=w.Resources;
  dialog.SourceInitialized+=delegate{TitleBar(dialog);};
  panel.Children.Add(new TextBlock{Text=L("安装 FFmpeg","Install FFmpeg"),FontWeight=FontWeights.Bold,FontSize=21});
  var note=TextLine(L("需要 FFmpeg 才能处理媒体。点击下载后，将从 Gyan 的 GitHub 发布页获取 Windows 64 位版本，校验并解压到软件目录。之后可离线使用。",
   "Media processing requires FFmpeg. Download the Windows x64 build from Gyan on GitHub, verify it and install it beside this app for offline use."));
  note.Margin=new Thickness(0,12,0,12);
  panel.Children.Add(note);
  panel.Children.Add(TextLine("FFmpeg 9.1 Essentials   ·   114 MiB   ·   GPL v3+"));
  var progress=new ProgressBar{Height=6,Margin=new Thickness(0,14,0,0),Visibility=Visibility.Collapsed};
  panel.Children.Add(progress);
  var status=TextLine("");
  status.Margin=new Thickness(0,8,0,8);
  panel.Children.Add(status);
  var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var exit=new Button{Content=L("退出","Exit")};
  var install=new Button{Content=L("下载并安装","Download and install"),Background=Brushes.SlateBlue,Foreground=Brushes.White,Margin=new Thickness(10,0,0,0),IsDefault=true};
  row.Children.Add(exit);row.Children.Add(install);panel.Children.Add(row);
  WebClient downloading=null;
  bool running=false;
  dialog.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
   if(running){e.Cancel=true;if(downloading!=null)downloading.CancelAsync();}
  };
  exit.Click+=delegate{dialog.Close();};
  install.Click+=async delegate{
   if(RuntimePresent()){dialog.DialogResult=true;return;}
   if(Directory.Exists(runtimeRoot)){
    status.Text=L("目录中已有不完整的文件。请先移走该目录后重试。","Move the incomplete folder aside and retry.")+" "+runtimeRoot;
    return;
   }
   running=true;
   install.IsEnabled=false;
   exit.Content=L("取消","Cancel");
   progress.Visibility=Visibility.Visible;
   progress.Value=0;
   status.Text=L("正在连接 GitHub…","Connecting to GitHub…");
   try{
    using(var client=new WebClient()){
     downloading=client;
     client.Headers[HttpRequestHeader.UserAgent]="FFmpegPilot";
     client.DownloadProgressChanged+=delegate(object sender,DownloadProgressChangedEventArgs e){
      progress.Value=e.ProgressPercentage;
      status.Text=L("正在下载  ","Downloading  ")+e.ProgressPercentage+"%";
     };
     await FetchRuntime(client,delegate{
      downloading=null;
      exit.IsEnabled=false;
      status.Text=L("正在校验并解压…","Verifying and extracting…");
     });
    }
   }catch(OperationCanceledException){status.Text=L("已取消下载","Download canceled");}
   catch(Exception ex){status.Text=L("安装失败。","Installation failed. ")+ex.Message;}
   finally{
    downloading=null;running=false;exit.IsEnabled=true;install.IsEnabled=true;
    exit.Content=L("退出","Exit");install.Content=L("重试","Retry");progress.Visibility=Visibility.Collapsed;
   }
   if(RuntimePresent())dialog.DialogResult=true;
  };
  return dialog.ShowDialog()==true;
 }
}
