$fx="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
Set-Location "$PSScriptRoot\.."
& "$fx\csc.exe" /nologo /target:winexe "/out:FFmpegPilot.exe" /resource:src\Main.xaml,Main.xaml "/lib:$fx\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Xml.Linq.dll /win32icon:src\logo.ico src\App.cs src\FolderPicker.cs src\Compression.cs src\Preferences.cs src\Queue.cs src\Tools.cs src\Editing.cs src\Timeline.cs src\Runtime.cs /r:System.IO.Compression.dll,System.IO.Compression.FileSystem.dll
