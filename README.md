# Neat Convertor

Neat Convertor 是一个使用 C# 和 WPF 编写的 Windows 媒体格式转换工具。选择或拖入文件，点击目标格式，按需修改文件名和保存位置，然后点击「转换」。默认保存到原文件夹，重名时自动编号。

## 支持的输出

| 类型 | 格式 |
| --- | --- |
| 视频 | MP4、MOV、MKV、AVI、WebM |
| 音频 | MP3、WAV、FLAC、M4A、AAC、Opus |
| 图片 | PNG、JPG、WebP、BMP、TIFF、GIF |

- 可以从带音轨的视频提取音频。导出静态图片时取第一帧。
- 多帧 APNG（包括扩展名为 .png 的动图）默认选中 GIF，按原尺寸输出。GIF 的颜色、透明度和帧间隔精度受格式限制。
- 普通视频转 GIF 时使用 15 帧/秒，宽度最多 800 像素。静态图片转 GIF 只生成一帧。
- 支持取消任务，完成后可打开输出文件夹。一次处理一个文件。

## 在 Windows 上运行

1. 下载或克隆本项目。使用安装了 .NET Framework 4.8 的 64 位 Windows，在项目根目录打开 PowerShell，运行下面的构建命令。
2. 从 [FFmpeg 下载页](https://ffmpeg.org/download.html) 选择 Windows 构建，解压到项目根目录的 ffmpeg 文件夹，确保存在 ffmpeg/bin/ffmpeg.exe 和 ffmpeg/bin/ffprobe.exe。如果是共享库版本，请保留配套 DLL。
3. 双击根目录生成的「Neat Convertor.exe」。日常使用无需打开终端。

```powershell
.\src\build.ps1
```

构建脚本使用系统自带的 .NET Framework C# 编译器。仓库不包含 FFmpeg 或已编译程序。转换功能取决于所用 FFmpeg 构建的编解码器，建议包含 libx264、libvpx-vp9、libmp3lame、libopus 和 libwebp。本地测试的 FFmpeg 构建不支持解码动态 WebP。
