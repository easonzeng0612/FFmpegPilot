using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

partial class ConverterApp {
 enum Op {Clip,Join,Animate,Split,Sequence,Sound,Mute,Replace,Sync,Extract,Attach,Shift,Burn,Denoise}
 class Edit {
  public Op op;
  public Media[] files;
  public string extra,folder,name,type;
  public double start,end,speed=1,offset,fadeIn,fadeOut,fps;
  public int loops,track;
  public bool normalize;
 }
 double editSeconds;
 static string Num(double x){return x.ToString("0.######",CultureInfo.InvariantCulture);}
 const string ffBase="-nostdin -hide_banner -loglevel error -n -progress pipe:1 ";
 const string mp4Opts=" -pix_fmt yuv420p -c:v libx264 -preset fast -crf 20 -c:a aac -b:a 192k -movflags +faststart";
 string Tempo(double speed){
  var filters=new List<string>();
  while(speed>2){filters.Add("atempo=2");speed/=2;}
  while(speed<0.5){filters.Add("atempo=0.5");speed*=2;}
  filters.Add("atempo="+Num(speed));return string.Join(",",filters);
 }
 string Fit(Media m,bool transparent){
  int w=m.width,h=m.height;
  if(!transparent){w+=w%2;h+=h%2;}
  return "scale="+w+":"+h+":force_original_aspect_ratio=decrease:flags=lanczos,"+
   (transparent?"format=rgba,":"")+"pad="+w+":"+h+":(ow-iw)/2:(oh-ih)/2:color="+(transparent?"black@0":"black")+",setsar=1";
 }
 string JoinArgs(Edit e){
  var graph=new StringBuilder();var inputs=new StringBuilder();var pairs=new StringBuilder();
  bool sound=e.files.Any(m=>m.audio);
  for(int i=0;i<e.files.Length;i++){
   var m=e.files[i];inputs.Append(" -i "+Q(m.file));
   graph.Append("["+i+":V:0]setpts=PTS-STARTPTS,"+Fit(e.files[0],false)+",fps=30,format=yuv420p[v"+i+"];");
   pairs.Append("[v"+i+"]");
   if(sound){
    graph.Append((m.audio?"["+i+":a:0]aresample=48000,aformat=channel_layouts=stereo,apad":"anullsrc=r=48000:cl=stereo")+
     ",atrim=duration="+Num(m.seconds)+",asetpts=PTS-STARTPTS[a"+i+"];");
    pairs.Append("[a"+i+"]");
   }
  }
  graph.Append(pairs.ToString()+"concat=n="+e.files.Length+":v=1:a="+(sound?"1[v][a]":"0[v]"));
  return inputs+" -filter_complex "+Q(graph.ToString())+" -map [v] "+(sound?"-map [a]":"-an")+mp4Opts;
 }
 string MotionArgs(Edit e,string temp){
  var m=e.files[0];string src="-i "+Q(m.file);
  if(e.op==Op.Sequence){
   for(int i=0;i<e.files.Length;i++){
    if(cancel)throw new OperationCanceledException();
    Run("ffmpeg",ffBase+"-i "+Q(e.files[i].file)+" -map 0:V:0 -frames:v 1 -vf "+Q(Fit(m,true))+" -update 1 "+Q("still"+i.ToString("D6")+".png"),false,0,temp);
   }
   src="-framerate "+Num(e.fps)+" -i still%06d.png";
  }
  string filter="settb=AVTB,setpts=(PTS-STARTPTS)/"+Num(e.speed);
  if(e.fps>0&&e.op!=Op.Sequence)filter+=",fps="+Num(e.fps)+":round=up";
  if(e.type=="gif"){
   int loop=e.loops==0?0:e.loops==1?-1:e.loops-1;
   string graph="[0:V:0]"+filter+",split[a][b];[a]palettegen=stats_mode=single[p];[b][p]paletteuse=new=1";
   double hz=e.fps;
   if(hz==0&&e.speed!=1){
    var rate=Run("ffprobe","-v error -select_streams V:0 -show_entries stream=avg_frame_rate -of csv=p=0 -i "+Q(m.file),true).Trim().Split('/');
    double top,bottom;
    if(rate.Length==2&&double.TryParse(rate[0],out top)&&double.TryParse(rate[1],out bottom)&&bottom>0)hz=e.speed*top/bottom;
   }
   string final=hz>0?" -final_delay "+Math.Max(1,Math.Min(65535,Math.Round(100/hz))):"";
   return src+" -filter_complex "+Q(graph)+" -an -fps_mode passthrough -enc_time_base:v 1:100 -loop "+loop+final;
  }
  return src+" -map 0:V:0 -vf "+Q(filter+",format=rgba")+" -fps_mode passthrough -enc_time_base:v 1:10000 -c:v apng -plays "+e.loops+" -f apng";
 }
 static long Timestamp(string s){
  var time=s.Split(':',',');
  return ((long.Parse(time[0])*60+int.Parse(time[1]))*60+int.Parse(time[2]))*1000+int.Parse(time[3]);
 }
 static string SrtTime(long ms){
  return string.Format(CultureInfo.InvariantCulture,"{0:D2}:{1:D2}:{2:D2},{3:D3}",ms/3600000,ms/60000%60,ms/1000%60,ms%1000);
 }
 void ShiftText(string source,string temp,double offset){
  Run("ffmpeg",ffBase+"-i "+Q(source)+" -map 0:s:0 -c:s srt original.srt",false,0,temp);
  long change=(long)Math.Round(offset*1000);
  var data=File.ReadAllText(Path.Combine(temp,"original.srt")).Replace("\r","");
  var lines=new StringBuilder();int count=0;
  foreach(var block in Regex.Split(data.Trim(),@"\n{2,}")){
   var match=Regex.Match(block,@"^\d+\n(\d+:\d\d:\d\d,\d\d\d) --> (\d+:\d\d:\d\d,\d\d\d)[^\n]*\n");
   if(!match.Success)continue;
   long from=Math.Max(0,Timestamp(match.Groups[1].Value)+change),to=Timestamp(match.Groups[2].Value)+change;
   if(to<=from)continue;
   lines.AppendLine((++count).ToString()).AppendLine(SrtTime(from)+" --> "+SrtTime(to)).AppendLine(block.Substring(match.Length)).AppendLine();
  }
  if(count==0)throw new Exception(L("没有可显示的字幕，请检查偏移量或字幕格式。","No captions left. Check the offset and subtitle format."));
  File.WriteAllText(Path.Combine(temp,"shifted.srt"),lines.ToString(),new UTF8Encoding(false));
 }
 string EditArgs(Edit e,string temp){
  var m=e.files[0];string src="-i "+Q(m.file);
  string range="-ss "+Num(e.start)+" "+(e.end>0?"-t "+Num(e.end-e.start)+" ":"")+src;
  string vid=" -map 0:V:0 ";
  string audio=" -map 0:a:0? ";
  string padded="pad=ceil(iw/2)*2:ceil(ih/2)*2";
  string sub=e.extra;
  if(e.op==Op.Shift||((e.op==Op.Burn||e.op==Op.Attach)&&e.offset!=0)){
   ShiftText(e.op==Op.Shift?m.file:e.extra,temp,e.offset);
   sub="shifted.srt";
  }
  double len=(e.end>0?e.end:m.seconds)-e.start;
  switch(e.op){
   case Op.Clip:
    return range+vid+audio+"-vf "+Q("settb=AVTB,setpts=(PTS-STARTPTS)/"+Num(e.speed)+(e.speed==1?"":",fps=30")+","+padded)+
     (m.audio?" -af "+Q("asetpts=PTS-STARTPTS,"+Tempo(e.speed)):"")+" -fps_mode vfr"+mp4Opts;
   case Op.Join:return JoinArgs(e);
   case Op.Animate:case Op.Sequence:return MotionArgs(e,temp);
   case Op.Split:return src+vid+"-fps_mode passthrough -c:v png";
   case Op.Sound:case Op.Denoise:
    var af=new List<string>();
    if(e.op==Op.Denoise)af.Add("afftdn=nf=-25");
    if(e.normalize)af.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
    if(e.fadeIn>0)af.Add("afade=t=in:st=0:d="+Num(e.fadeIn));
    if(e.fadeOut>0)af.Add("afade=t=out:st="+Num(len-e.fadeOut)+":d="+Num(e.fadeOut));
    return (e.op==Op.Denoise?src:range)+" -map 0:a:0 "+(af.Count>0?"-af "+Q(string.Join(",",af)):"")+" -ar 48000 -ac 2 "+
     (e.type=="wav"?"-c:a pcm_s16le":e.type=="mp3"?"-c:a libmp3lame -q:a 2":"-c:a aac -b:a 192k");
   case Op.Mute:return src+vid+"-an -vf "+padded+mp4Opts;
   case Op.Replace:case Op.Sync:
    string delay=e.offset>=0?"adelay="+Num(Math.Round(e.offset*1000))+":all=1":"atrim=start="+Num(-e.offset)+",asetpts=PTS-STARTPTS";
    return src+(e.op==Op.Replace?" -i "+Q(e.extra):"")+vid+(e.op==Op.Replace?"-map 1:a:0":"-map 0:a:0")+
     " -af "+Q("asetpts=PTS-STARTPTS,"+delay+",apad")+" -shortest -vf "+padded+mp4Opts;
   case Op.Extract:return src+" -map 0:s:"+e.track+" -c:s srt";
   case Op.Attach:return src+" -i "+Q(sub)+vid+audio+"-map 1:s:0 -c:v copy -c:a copy -c:s srt -disposition:s:0 default";
   case Op.Shift:return "-i shifted.srt -map 0:s:0 -c:s srt";
   case Op.Burn:
    // Use a fixed relative filter path, even when the original name contains quotes or a drive letter.
    Run("ffmpeg",ffBase+"-i "+Q(sub)+" -map 0:s:0 -c:s ass -avoid_negative_ts disabled captions.ass",false,0,temp);
    return src+vid+audio+"-vf "+Q("subtitles=captions.ass,"+padded)+mp4Opts;
   default:throw new InvalidOperationException();
  }
 }
 string ExecuteEdit(Edit e){
  var m=e.files[0];engine="CPU";
  bool split=e.op==Op.Split;
  string temp=Path.Combine(e.folder,".neat-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(temp);
  try{
   editSeconds=e.op==Op.Join?e.files.Sum(f=>f.seconds):e.op==Op.Sequence?e.files.Length/e.fps:
     e.op==Op.Clip||e.op==Op.Sound?((e.end>0?e.end:m.seconds)-e.start)/e.speed:m.seconds/e.speed;
   string args=EditArgs(e,temp);
   string file=Path.Combine(temp,"output."+e.type);
   Run("ffmpeg",ffBase+args+" "+(split?"frame-%06d.png":Q(file)),false,0,temp);
   if(cancel)throw new OperationCanceledException();
   if(split?!Directory.EnumerateFiles(temp,"frame-*.png").Any():!File.Exists(file)||new FileInfo(file).Length==0)
    throw new Exception(L("没有生成有效内容，请检查时间范围或轨道。","No output. Check the time range or track."));
   for(int i=0;;i++){
    string dest=Path.Combine(e.folder,e.name+(i==0?"":" ("+i+")")+(split?"":"."+e.type));
    if(File.Exists(dest)||Directory.Exists(dest))continue;
    if(split)Directory.Move(temp,dest);else File.Move(file,dest);
    return dest;
   }
  }finally{
   editSeconds=0;
   if(Directory.Exists(temp)){
    foreach(string f in Directory.EnumerateFiles(temp))File.Delete(f);
    Directory.Delete(temp);
   }
  }
 }
}
