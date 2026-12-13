using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.Text.RegularExpressions;
using NAudio.Wave;

sealed class VoiceFx {
 readonly double[] history=new double[4096];
 int cursor=0,last=-1,fade=0;
 double phase=0,low=0,band=0;
 double Tap(double position){
  double delay=2+1920*position;
  int index=(int)delay;
  double fraction=delay-index;
  return history[(cursor-index)&4095]*(1-fraction)+history[(cursor-index-1)&4095]*fraction;
 }
 public void Select(int selected){
  if(selected==last)return;
  Array.Clear(history,0,history.Length);
  cursor=0;phase=0;low=0;band=0;last=selected;fade=0;
 }
 public int Apply(int sample){
  if(last<=0)return last==0?sample:0;
  double y=sample;
  if(last==1||last==2){
   history[cursor]=sample;
   double other=phase<0.5?phase+0.5:phase-0.5;
   double w=0.5-0.5*Math.Cos(6.283185307179586*phase);
   y=Tap(phase)*w+Tap(other)*(1-w);
   cursor=(cursor+1)&4095;
   phase+=(last==1?0.25:-0.25)/1920.0;
   if(phase>=1)phase-=1;
   if(phase<0)phase+=1;
  }else if(last==3){
   y=sample*(0.15+0.85*Math.Sin(6.283185307179586*phase));
   phase+=72.0/48000.0;
   if(phase>=1)phase-=1;
  }else if(last==4){
   low+=0.047*(sample-low);
   band+=0.31*(sample-low-band);
   y=11500*Math.Tanh(band/5300);
  }
  if(fade<240){fade++;y*=fade/240.0;}
  return (int)y;
 }
}

// Linked channels, 240-frame lookahead, -1.5 dBFS sample peak.
sealed class Guard {
 const int N=240;
 public const float Ceiling=0.84139514f;
 readonly float[] l=new float[N],r=new float[N];
 int pos;
 float prev=1,now=1;
 public float gain=1;
 public void Run(ref float x,ref float y){
  float peak=Math.Max(Math.Abs(x),Math.Abs(y));
  if(peak>Ceiling)now=Math.Min(now,Ceiling/peak);
  float target=Math.Min(now,prev);
  gain=target<gain?Math.Max(target,gain-1f/N):gain+(target-gain)*0.00012f;
  float a=l[pos],b=r[pos];l[pos]=x;r[pos]=y;
  x=a*gain;y=b*gain;
  if(++pos==N){pos=0;prev=now;now=1;}
 }
}
sealed class Leveler {
 sealed class Weight {
  double a,b,c,d;
  public double Power(double x){
   double y=1.53512485958697*x+a;
   a=-2.69169618940638*x+1.69065929318241*y+b;
   b=1.19839281085285*x-0.73248077421585*y;
   double z=y+c;
   c=-2*y+1.99004745483398*z+d;d=y-0.99007225036621*z;
   return z*z;
  }
 }
 readonly Weight left=new Weight(),right=new Weight();
 readonly double[] bins=new double[30];
 double sum,total;
 int count,pos,used;
 float target=1;
 public float gain=1;
 public float Run(float x,float y,bool stereo){
  sum+=left.Power(x)+(stereo?right.Power(y):0);
  if(++count==4800){
   total+=sum-bins[pos];bins[pos]=sum;pos=(pos+1)%30;used=Math.Min(30,used+1);
   double loud=-0.691+10*Math.Log10(Math.Max(1e-14,total/(4800*used)));
   if(used>=4&&loud>-50&&sum>0.048)
    target=(float)Math.Pow(10,Math.Max(-12,Math.Min(6,-18-loud))/20);
   sum=0;count=0;
  }
  gain+=(target-gain)*(target<gain?0.0002f:0.00003f);
  return gain;
 }
}
sealed class Speech {
 float low,power,gate=1;
 int hang;
 public float music=1;
 public int Process(int sample,bool pass,bool clean,bool duck,float threshold,float floor){
  float x=pass?sample/32768f:0;
  low+=0.01042f*(x-low);
  float high=x-low;
  power+=0.00416f*(high*high-power);
  if(!pass){power=low=0;hang=0;}
  else if(power>threshold*(hang>0?0.5f:1f))hang=9600;
  else if(hang>0)hang--;
  float g=clean&&hang==0?0.04f:1f;
  gate+=(g-gate)*(g>gate?0.013f:0.00035f);
  float target=duck&&hang>0?floor:1;
  music+=(target-music)*(target<music?0.001f:0.000075f);
  return clean?(int)(high*gate*32768):sample;
 }
}
sealed class Track {
 public string name,path;
 public Track(string n,string p){name=n;path=p;}
 public override string ToString(){return name;}
 public bool Matches(string query){return name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||path.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;}
 public static int Delete(List<Track> list,Track selected){
  int i=list.IndexOf(selected);if(i>=0)list.RemoveAt(i);return i;
 }
}
sealed class Shelf {
 public readonly List<Track> fav=new List<Track>(),queue=new List<Track>();
 public Track current;
 public Track Next(){
  int i=current==null?-1:queue.IndexOf(current);
  return i+1<queue.Count?queue[i+1]:null;
 }
 public void Save(string file){
  var rows=new List<string>();
  foreach(var items in new[]{fav,queue})foreach(var t in items)
   rows.Add((items==fav?"F":"Q")+"\t"+t.name.Replace('\t',' ')+"\t"+t.path);
  File.WriteAllLines(file+".tmp",rows);
  if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
 }
 public void Load(string file){
  if(!File.Exists(file))return;
  foreach(string row in File.ReadAllLines(file)){
   string[] p=row.Split('\t');
   if(p.Length==3&&(p[0]=="F"||p[0]=="Q")&&p[2].Length>0)
    (p[0]=="F"?fav:queue).Add(new Track(p[1],p[2]));
  }
 }
}
// Absolute PCM byte positions. Pages are allocated by the producer, never by the audio thread.
sealed class StreamWindow {
 readonly byte[][] pages;
 readonly int page;
 long first,cursor,end;
 readonly bool adaptive;
 bool ended,running;
 readonly int reserve;
 int refillMs,stable,events;
 public int Interruptions {get{lock(this)return events;}}
 public int Goal {get{lock(this)return running||ended?0:refillMs;}}
 public double Seconds {get{lock(this)return (end-cursor)/(double)page;}}
 public void Complete(){lock(this)ended=true;}
 public StreamWindow(int channels,int seconds,bool smooth=false,int reserveMs=0){
  reserve=refillMs=reserveMs;
  adaptive=smooth;
  page=48000*4*channels;pages=new byte[seconds][];
 }
 public long Available {get{lock(this)return end-cursor;}}
 public string Range(double origin){
  lock(this){
   if(end==first)return "버퍼 준비 중";
   int from=(int)Math.Ceiling(origin+first/(double)page);
   int to=(int)Math.Floor(origin+(end-1)/(double)page);
   return to<from?"버퍼 준비 중":String.Format("바로 이동  {0}:{1:00} – {2}:{3:00}",from/60,from%60,to/60,to%60);
  }
 }
 public bool SeekFrame(long n){
  lock(this){
   long p=n*(page/48000);
   if(p<first||p>=end)return false;
   cursor=p;running=false;stable=0;refillMs=reserve;return true;
  }
 }
 public bool Write(byte[] src,int length){
  lock(this){
   long cap=(long)page*pages.Length;
   if(length>cap-end+cursor)return false;
   for(int i=0;i<length;){
    int slot=(int)(end/page%pages.Length),off=(int)(end%page);
    if(pages[slot]==null)pages[slot]=new byte[page];
    int n=Math.Min(length-i,page-off);
    Buffer.BlockCopy(src,i,pages[slot],off,n);i+=n;end+=n;
   }
   first=Math.Max(0,end-cap);return true;
  }
 }
 public int Read(byte[] dst,int len){
  lock(this){
   long available=end-cursor;
   if(adaptive&&!ended){
    if(running&&available<len){
     events++;running=false;
     refillMs=reserve>0?Math.Min(6000,Math.Max(2000,refillMs*2)):(stable>=page*10||refillMs==0?100:Math.Min(1000,refillMs*3/2));
     stable=0;
    }
    int goal=Math.Max(len,(int)Math.Min((long)page*pages.Length,(long)page*refillMs/1000));
    if(!running&&available<goal){Array.Clear(dst,0,len);return 0;}
    running=true;stable=Math.Min(page*10,stable+len);
   }
   int size=(int)Math.Min(len,available);
   for(int i=0;i<size;){
    int slot=(int)(cursor/page%pages.Length),off=(int)(cursor%page);
    int n=Math.Min(size-i,page-off);
    Buffer.BlockCopy(pages[slot],off,dst,i,n);i+=n;cursor+=n;
   }
   if(size<len)Array.Clear(dst,size,len-size);return size;
  }
 }
}
sealed class EffectsBus {
 const int Slots=6;
 readonly float[][] voices=new float[Slots][];
 readonly int[] positions=new int[Slots];
 public volatile int volume=55;
 public void Start(int slot,float[] stereo){lock(this){voices[slot]=stereo;positions[slot]=0;}}
 public void Stop(){lock(this)Array.Clear(voices,0,Slots);}
 public int Render(float[] dst,int frames){
  Array.Clear(dst,0,frames*2);
  int active=0;float gain=volume*0.01f;
  lock(this){
   for(int i=0;i<Slots;i++){
    float[] v=voices[i];if(v==null)continue;
    int n=Math.Min(frames*2,v.Length-positions[i]);
    for(int j=0;j<n;j++)dst[j]+=v[positions[i]+j]*gain;
    positions[i]+=n;if(positions[i]==v.Length)voices[i]=null;
    active|=1<<i;
   }
  }
  return active;
 }
}
sealed class MicBus {
 readonly Speech speech=new Speech();
 readonly VoiceFx fx=new VoiceFx();
 int hold;
 public float MusicGain{get{return speech.music;}}
 public bool Begin(int mode,int volume,int effect,bool linked,bool gap,bool signal,int frames){
  if(!linked)hold=0;else if(signal)hold=72000;else if(!gap)hold=Math.Max(0,hold-frames);
  bool on=volume>0&&(mode==0||(mode==1&&hold==0&&!gap)||(mode==2&&!linked));
  fx.Select(on?effect:-1);return on;
 }
 public float Sample(int sample,bool pass,bool clean,bool duck,float threshold,float floor,int volume){
  int filtered=speech.Process(sample,pass,clean,duck,threshold,floor);
  return pass?fx.Apply(filtered)*(volume/3276800f):0;
 }
}
class Mixer : IWaveProvider {
 readonly MicBus microphone=new MicBus();
 public readonly EffectsBus effects=new EffectsBus();
 public volatile StreamWindow window;
 public volatile int activePads;
 public volatile bool starved;
 float[] fxBlock=new float[0];
 public long Buffered{get{var w=window;return w==null?music.BufferedBytes:w.Available;}}
 public bool SeekCache(double seconds){
  if(seconds<0)return false;
  lock(this){
   long n=(long)(48000*seconds);
   if(window==null||!window.SeekFrame(n))return false;
   Interlocked.Exchange(ref framesPlayed,n);track++;return true;
  }
 }
 public volatile bool paused;public long framesPlayed;
 public volatile bool duck,clean;
 public volatile float threshold=0.0000631f,floor=0.25119f,duckDb;
 readonly Guard output=new Guard(),back=new Guard();
 Leveler meter=new Leveler();
 public volatile int effect,mode,voice=100,volume=35,peak,level,monitorMode=1,track;
 public volatile bool linked,open,normalize=true;
 public volatile float adjustment,cut;
 public WaveFormat WaveFormat {get;private set;}
 public BufferedWaveProvider mic,music,local;
 byte[] a=new byte[0],b=new byte[0],headphones=new byte[0];
 int lastTrack;
 readonly int channels;
 public Mixer(bool stereo){
  channels=stereo?2:1;
  WaveFormat=new WaveFormat(48000,16,channels);
  mic=new BufferedWaveProvider(new WaveFormat(48000,16,1)){DiscardOnBufferOverflow=true};
  music=new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000,channels));
 }
 static int Put(byte[] buf,int i,float x){
  int q=(int)Math.Round(Math.Max(-Guard.Ceiling,Math.Min(Guard.Ceiling,x))*32768);
  buf[i]=(byte)q;buf[i+1]=(byte)(q>>8);return Math.Abs(q);
 }
 public int Read(byte[] dest,int offset,int count){
  if(a.Length<count){a=new byte[count];b=new byte[count*2];headphones=new byte[count];}
  mic.Read(a,0,count/channels);
  int t,size=0;bool connected;
  lock(this){
   connected=linked;
   t=track;
   if(paused)Array.Clear(b,0,count*2);
   else{
    if(window!=null)size=window.Read(b,count*2);
    else{size=Math.Min(music.BufferedBytes,count*2);music.Read(b,0,count*2);}
    Interlocked.Add(ref framesPlayed,size/music.WaveFormat.BlockAlign);
   }
  }
  if(t!=lastTrack){lastTrack=t;meter=new Leveler();}
  bool signal=false;
  for(int i=0;i<count*2;i+=4)if(Math.Abs(BitConverter.ToSingle(b,i))>0.0009765625f){signal=true;break;}
  int frames=count/(2*channels);
  starved=connected&&!paused&&size<count*2;
  int state=mode,v=voice,m=volume;
  bool pass=microphone.Begin(state,v,effect,connected,starved||connected&&paused,signal,frames);
  open=pass;
  if(fxBlock.Length<frames*2)fxBlock=new float[frames*2];
  activePads=effects.Render(fxBlock,frames);
  int max=0,raw=0,route=monitorMode;
  bool autoGain=normalize,stereo=channels==2;
  bool suppress=clean,ducking=duck;
  float trigger=threshold,reduction=floor;
  float factor=1;
  for(int j=0;j<frames;j++){
   int i=j*channels*2;
   int sample=BitConverter.ToInt16(a,j*2);
   raw=Math.Max(raw,Math.Abs(sample));
   float micSample=microphone.Sample(sample,pass,suppress,ducking,trigger,reduction,v);
   float l=BitConverter.ToSingle(b,2*i),r=stereo?BitConverter.ToSingle(b,2*i+4):l;
   if(float.IsNaN(l)||float.IsInfinity(l))l=0;
   if(float.IsNaN(r)||float.IsInfinity(r))r=0;
   if(autoGain&&connected&&!paused&&i*2<size)factor=meter.Run(l,r,stereo);
   float bg=factor*(m/100f)*microphone.MusicGain;
   float sl=fxBlock[2*j],sr=fxBlock[2*j+1];
   if(!stereo)sl=sr=(sl+sr)*0.5f;
   l=l*bg+sl;r=r*bg+sr;
   float x=l+micSample,y=r+micSample;
   output.Run(ref x,ref y);
   max=Math.Max(max,Put(dest,offset+i,x));
   if(stereo)max=Math.Max(max,Put(dest,offset+i+2,y));
   if(local!=null){
    back.Run(ref l,ref r);
    Put(headphones,i,route==2?x:route==1?l:0);
    if(stereo)Put(headphones,i+2,route==2?y:route==1?r:0);
   }
  }
  duckDb=(float)(-20*Math.Log10(microphone.MusicGain));
  peak=Math.Max(max,peak*4/5);level=Math.Max(raw,level*4/5);
  adjustment=(float)(20*Math.Log10(factor));cut=(float)(-20*Math.Log10(output.gain));
  if(local!=null){
   // Drop at most one stale block rather than clearing a whole queue.
   if(local.BufferedBytes>28800*channels)local.Read(a,0,count);
   local.AddSamples(headphones,0,count);
  }
  return count;
 }
}
sealed class Clips {
 readonly Dictionary<string,byte[]> data=new Dictionary<string,byte[]>();
 readonly Queue<string> order=new Queue<string>();
 public static string Key(string path,int channels){
  var f=new FileInfo(path);
  return path+"|"+channels+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks;
 }
 public byte[] Get(string key){lock(data){byte[] b;return data.TryGetValue(key,out b)?b:null;}}
 public void Put(string key,byte[] b){lock(data){
  if(b.Length==0||b.Length>1536000)return;
  if(!data.ContainsKey(key)){if(data.Count>=10)data.Remove(order.Dequeue());order.Enqueue(key);}
  data[key]=b;
 }}
}
static class AudioWorker {
 public static void Run(ThreadStart work){
  var thread=new Thread(work){IsBackground=true};thread.Start();
 }
}
sealed class Prepared {
 public readonly string VideoId,Meta;
 public readonly int Channels;
 public readonly Process Source,Decoder;
 public readonly Stopwatch age=Stopwatch.StartNew();
 public readonly byte[] prefix;
 public volatile int count;
 public volatile string error="";
 public volatile bool complete,live;
 public readonly System.Threading.Tasks.Task job;
 public Prepared(string video,int channels,string meta,Process y,Process f){
  VideoId=video;Channels=channels;Meta=meta;Source=y;Decoder=f;
  prefix=new byte[channels*4*3840];
  y.ErrorDataReceived+=delegate(object o,DataReceivedEventArgs e){
   if(e.Data!=null&&e.Data.StartsWith("ERROR"))error=e.Data;
  };
  y.BeginErrorReadLine();f.BeginErrorReadLine();
  AudioWorker.Run(delegate{
   try{y.StandardOutput.BaseStream.CopyTo(f.StandardInput.BaseStream);}
   catch(Exception){}finally{try{f.StandardInput.Close();}catch{}}
  });
  job=System.Threading.Tasks.Task.Factory.StartNew(delegate{
   try{
    int used=0;
    while(used<prefix.Length){
     int size=f.StandardOutput.BaseStream.Read(prefix,used,prefix.Length-used);
     if(size==0)break;
     used+=size;
    }
    try{if(File.Exists(Meta)&&File.ReadAllText(Meta).Trim().EndsWith(",True",StringComparison.OrdinalIgnoreCase))live=true;}catch(IOException){}catch(UnauthorizedAccessException){}
    count=used;
   }catch(Exception e){error=e.Message;}
   finally{complete=true;}
  },System.Threading.Tasks.TaskCreationOptions.LongRunning);
 }
 public bool Matches(string video,int channels){
  return !live&&video==VideoId&&channels==Channels&&age.ElapsedMilliseconds<45000&&error==""&&(!complete||count>0);
 }
 public void Cancel(){
  foreach(Process p in new[]{Source,Decoder})try{if(!p.HasExited)p.Kill();}catch{}
  job.ContinueWith(delegate(System.Threading.Tasks.Task done){
   try{Source.WaitForExit(1000);}catch{}
   try{File.Delete(Meta);}catch{}
   Source.Dispose();Decoder.Dispose();
  });
 }
}
class Board:Form {
 readonly string[] padPaths=new string[6];
 readonly float[][] samples=new float[6][];
 readonly Button[] pads=new Button[6];
 readonly int[] padVersion=new int[6];
 readonly TrackBar sfxVolume=new TrackBar();
 readonly string padFile=Path.Combine(Application.StartupPath,"pads.txt");
 readonly System.Threading.SemaphoreSlim decodeSlots=new System.Threading.SemaphoreSlim(2);
 bool closing;
 void StorePads(){
  try{File.WriteAllLines(padFile,padPaths);}catch{info.Text="효과음 경로 저장 실패";}
 }
 void ChoosePad(int i){
  using(var d=new OpenFileDialog{Filter="효과음 (최대 15초)|*.wav;*.mp3;*.flac;*.ogg;*.opus;*.m4a"}){
   if(d.ShowDialog()!=DialogResult.OK)return;
   padPaths[i]=d.FileName;StorePads();LoadPad(i,true);
  }
 }
 void LoadPad(int i,bool notify){
  string path=padPaths[i];int token=++padVersion[i];samples[i]=null;
  pads[i].Text=(i+1)+"  +";tips.SetToolTip(pads[i],"효과음 추가 · Ctrl + Shift + "+(i+1));
  if(String.IsNullOrEmpty(path))return;
  if(!ValidFile(path)){pads[i].Text=(i+1)+"  경로 오류";return;}
  pads[i].Text=(i+1)+"  준비 중";
  ThreadPool.QueueUserWorkItem(delegate{
   float[] clip=null;
   decodeSlots.Wait();
   try{
    if(closing||token!=padVersion[i])return;
    string src="-protocol_whitelist file -i \""+path+"\" -t 15";
    using(var p=Tool("ffmpeg.exe",DecodeArgs(src,2),false)){
     using(var timer=new System.Threading.Timer(delegate{Kill(p);},null,20000,Timeout.Infinite))
     using(var data=new MemoryStream()){
      p.BeginErrorReadLine();
      p.StandardOutput.BaseStream.CopyTo(data);
      if(p.WaitForExit(1000)&&p.ExitCode==0&&data.Length>=8&&data.Length<=5760000){
       clip=new float[(int)data.Length/8*2];Buffer.BlockCopy(data.GetBuffer(),0,clip,0,clip.Length*4);
       for(int j=0;j<clip.Length;j++)if(float.IsInfinity(clip[j])||float.IsNaN(clip[j]))clip[j]=0;
      }
      Kill(p);
     }
    }
   }catch{}finally{decodeSlots.Release();}
   try{BeginInvoke((Action)delegate{
    if(closing||token!=padVersion[i])return;
    samples[i]=clip;pads[i].Text=(i+1)+"  "+(clip==null?"다시 시도":Path.GetFileNameWithoutExtension(path));
    tips.SetToolTip(pads[i],path+"  ·  Ctrl + Shift + "+(i+1)+"  ·  우클릭으로 변경");
    if(notify||clip==null)info.Text=clip==null?"효과음 준비 실패 · FFmpeg와 파일을 확인하세요.":"효과음 준비 완료 · 다시 누르면 재생합니다. 최대 15초까지 재생돼요.";
   });}catch(InvalidOperationException){}
  });
 }
 void Trigger(int i,bool manual){
  if(samples[i]==null){
   if(manual){
    if(!ValidFile(padPaths[i]??""))ChoosePad(i);
    else if(!pads[i].Text.Contains("준비 중"))LoadPad(i,true);
   }
   return;
  }
  if(mix==null){preview=true;StartMix();if(mix==null){ShowMain();return;}}
  mix.effects.Start(i,samples[i]);
 }
 void InitPads(){
  try{var saved=File.ReadAllLines(padFile);Array.Copy(saved,padPaths,Math.Min(6,saved.Length));}catch{}
  Put(board,new Label(),"효과음 음량",20,328,123,39);
  sfxVolume.AutoSize=false;sfxVolume.TickStyle=TickStyle.None;sfxVolume.Maximum=100;sfxVolume.Value=55;
  Put(board,sfxVolume,"",145,335,338,28);sfxVolume.AccessibleName="효과음 음량";
  sfxVolume.ValueChanged+=delegate{if(mix!=null)mix.effects.volume=sfxVolume.Value;};
  ActionButton(board,"효과음 전체 정지",574,330,158,delegate{if(mix!=null)mix.effects.Stop();});
  for(int k=0;k<6;k++){
   int i=k;var b=ActionButton(board,"",20+241*(i%3),51+137*(i/3),230,delegate{Trigger(i,true);});b.Height=125;b.Font=new Font("Malgun Gothic",12,FontStyle.Bold);
   b.AutoEllipsis=true;b.UseMnemonic=false;pads[i]=b;
   var menu=new ContextMenuStrip();menu.Items.Add("파일 변경",null,delegate{ChoosePad(i);});
   menu.Items.Add("비우기",null,delegate{padPaths[i]="";StorePads();LoadPad(i,false);});
   b.ContextMenuStrip=menu;tips.SetToolTip(b,"효과음 추가 · Ctrl + Shift + "+(i+1));
  }
  Shown+=delegate{for(int i=0;i<6;i++)LoadPad(i,false);};
  tips.SetToolTip(keys,"Ctrl+Alt: F6 재생, F7 음악 정지, F8 다음, F9 음소거, 1~9 즐겨찾기 · Ctrl+Shift+1~6 효과음");
 }

 int retries;
 long lastAvailable=-1;
 readonly Stopwatch stall=new Stopwatch();
 void Recover(string reason){
  if(mix==null||currentPath==null||!Video(currentPath).Success||retries>=2){
   bool protect=mode.SelectedIndex==1||mode.SelectedIndex==2;
   if(protect)mute.Checked=true;
   StopSong();info.Text=reason+" · 재생 중단"+(protect?" · 마이크 음소거 유지 (직접 해제)":"");return;
  }
  int n=retries+1;
  double pos=duration>0?startAt+Interlocked.Read(ref mix.framesPlayed)/48000.0:0;
  string source=currentPath;
  link.Text=source;chosen=null;
  Play(shelf.current,pos,duration,mix.paused,true);
  retries=n;info.Text="유튜브 다시 연결 중 ("+n+"/2)";
 }

 readonly CheckBox preload=new CheckBox();
 Prepared warm;
 string pending="",attempted="";
 readonly Stopwatch debounce=new Stopwatch();
 static string Report(string meta){
  return meta==null?"":"--print-to-file before_dl:%(duration)s,%(is_live)s \""+meta+"\" --no-simulate ";
 }
 static string YtArgs(string video,string meta){
  return Report(meta)+"--ignore-config --no-playlist --quiet --no-progress -f bestaudio/best -o - https://www.youtube.com/watch?v="+video;
 }
 static string DecodeArgs(string src,int channels){
  return "-nostdin -hide_banner -nostats -loglevel info "+src+" -vn -ac "+channels+" -af aresample=48000:filter_size=64:phase_shift=10:cutoff=0.97 -ar 48000 -f f32le pipe:1";
 }
 static string TempName(){return Path.Combine(Path.GetTempPath(),"SoundLink-"+Guid.NewGuid().ToString("N")+".txt");}
 void DropWarm(){
  if(warm!=null){warm.Cancel();warm=null;}
  pending="";debounce.Reset();preload.Text="유튜브 미리 연결";
 }
 void Schedule(){
  string video=Video(link.Text.Trim()).Groups[1].Value;
  if(warm!=null&&warm.Matches(video,stereo.Checked?2:1)&&preload.Checked)return;
  DropWarm();
  if(!preload.Checked||video=="")return;
  pending=video;debounce.Restart();
 }
 void PrepareTick(bool instant=false){
  if(!preload.Checked)return;
  if(warm!=null){
   if(!warm.Matches(warm.VideoId,stereo.Checked?2:1)){
    bool live=warm.live,expired=warm.age.ElapsedMilliseconds>=45000;DropWarm();
    preload.Text=live?"라이브 · 일반 연결 사용":expired?"미리 연결 만료":"미리 연결 실패 · 재생으로 재시도";
   }else preload.Text=warm.complete?"미리 연결 · 재생 준비 완료":"미리 연결 중…";
   return;
  }
  if(mix!=null&&mix.linked&&mix.window!=null&&!mix.paused){
   double left=duration-startAt-Interlocked.Read(ref mix.framesPlayed)/48000.0;
   if(loading||mix.starved||(mix.window.Seconds<5&&(duration<=0||left>mix.window.Seconds+0.3)))return;
  }
  if(pending==""&&mix!=null&&mix.linked&&!mix.paused&&shelf.current!=null&&duration>0){
   Track next=shelf.Next();
   if(next!=null&&duration-startAt-Interlocked.Read(ref mix.framesPlayed)/48000.0<10){
    string v=Video(next.path).Groups[1].Value;
    if(v!=""&&attempted!=v){attempted=pending=v;debounce.Restart();}
   }
  }
  if(pending==""||(!instant&&debounce.ElapsedMilliseconds<100))return;
  string video=pending;pending="";
  string meta=TempName();Process y=null,f=null;
  try{
   int c=stereo.Checked?2:1;
   y=Tool("yt-dlp.exe",YtArgs(video,meta),false);
   f=Tool("ffmpeg.exe",DecodeArgs("-i pipe:0",c),true);
   warm=new Prepared(video,c,meta,y,f);
   preload.Text="미리 연결 중…";
  }catch{
   Kill(y);Kill(f);if(y!=null)y.Dispose();if(f!=null)f.Dispose();
   try{File.Delete(meta);}catch{}
   preload.Text="미리 연결 실패 · 도구 확인";
  }
 }

 readonly Clips clips=new Clips();
 readonly CheckBox extraBuffer=new CheckBox();
 readonly ComboBox latency=new ComboBox();
 readonly Label songState=new Label();
 readonly Stopwatch waiting=new Stopwatch();
 readonly Label emptyList=new Label();
 readonly ToolTip tips=new ToolTip();
 bool loading;
 readonly Panel shell=new Panel(),home=new Panel(),board=new Panel(),libraryView=new Panel(),micPage=new Panel(),settings=new Panel();
 readonly Label heading=new Label(),ioSummary=new Label(),sfxNum=new Label(),miniState=new Label(),miniText=new Label();
 readonly TextBox search=new TextBox();
 readonly Button[] nav=new Button[5];
 readonly string[] pages={"홈","사운드보드","라이브러리","마이크","설정"};
 Panel[] views;
 readonly CheckBox toTray=new CheckBox();
 readonly NotifyIcon tray=new NotifyIcon();
 Form mini;
 Button miniPause,miniMute,miniEnd;
 void Page(int n){
  for(int i=0;i<views.Length;i++){
   nav[i].BackColor=i==n?lav:ink;nav[i].ForeColor=i==n?ink:Color.Gainsboro;
   views[i].Visible=i==n;
  }
  heading.Text=pages[n];
  AutoScrollPosition=Point.Empty;
 }
 void LabelOn(Control owner,string text,int x,int y,int w,int h){
  var l=new Label();Put(owner,l,text,x,y,w,h);l.ForeColor=Color.FromArgb(199,199,220);
 }
 void CenterShell(){
  Point p=AutoScrollPosition;
  shell.Location=new Point(Math.Max(0,(ClientSize.Width-shell.Width)/2)+p.X,Math.Max(0,(ClientSize.Height-shell.Height)/2)+p.Y);
 }
 void FindDevices(){
  if(mix!=null){info.Text="테스트나 송출을 종료한 뒤 새로고침하세요.";return;}
  var boxes=new[]{input,ears,cable};var prior=new[]{input.Text,ears.Text,cable.Text};
  foreach(var box in boxes)box.Items.Clear();
  try{
  for(int i=0;i<WaveIn.DeviceCount;i++){
   string s=WaveIn.GetCapabilities(i).ProductName;input.Items.Add(s);
   if(input.SelectedIndex<0&&!IsCable(s))input.SelectedIndex=i;
  }
  ears.Items.Add("듣지 않기");ears.SelectedIndex=0;
  for(int i=0;i<WaveOut.DeviceCount;i++){
   string s=WaveOut.GetCapabilities(i).ProductName;cable.Items.Add(s);ears.Items.Add(s);
   if(s.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase))cable.SelectedIndex=i;
   if(!IsCable(s)&&ears.SelectedIndex==0&&Regex.IsMatch(s,"head|헤드|이어",RegexOptions.IgnoreCase))ears.SelectedIndex=i+1;
  }
   for(int i=0;i<3;i++)if(boxes[i].Items.Contains(prior[i]))boxes[i].SelectedItem=prior[i];
   driver.Text=IsCable(cable.Text)?"케이블 연결됨 · 도움말":"VB-CABLE 도움말";
   info.Text="장치 목록을 갱신했어요. 선택한 마이크와 헤드셋을 확인하세요.";
  }catch(Exception ex){info.Text="장치 확인 실패: "+ex.Message;}
 }
 void BuildShell(){
  AutoScroll=true;AutoScrollMinSize=new Size(960,658);
  ClientSize=new Size(968,664);MinimumSize=new Size(600,430);
  shell.Size=new Size(960,658);shell.BackColor=ink;Controls.Add(shell);
  views=new[]{home,board,libraryView,micPage,settings};
  for(int i=0;i<5;i++){
   int j=i;
   Panel v=views[i];v.SetBounds(188,72,752,407);v.Visible=false;v.BackColor=Color.FromArgb(28,29,46);shell.Controls.Add(v);
   nav[i]=ActionButton(shell,pages[i],14,85+53*i,155,delegate{Page(j);});
   nav[i].Height=43;nav[i].TextAlign=ContentAlignment.MiddleLeft;nav[i].Padding=new Padding(14,0,0,0);
  }
  var brand=new Label();Put(shell,brand,"SoundLink",20,12,160,44);brand.Font=new Font("Segoe UI",19,FontStyle.Bold);brand.ForeColor=lav;
  Put(shell,heading,"",188,10,213,48);heading.Font=new Font("Malgun Gothic",17,FontStyle.Bold);
  ActionButton(shell,"미니 플레이어",14,382,155,ShowMini);
  ActionButton(shell,"트레이로 숨기기",14,426,155,HideTray);
  Put(shell,status,"대기 중",396,15,230,39);status.ForeColor=mint;
  Put(shell,mute,"마이크 음소거",646,15,145,39);mute.ForeColor=Color.PeachPuff;
  ActionButton(shell,"장치 설정",806,17,134,delegate{Page(4);});
  Put(shell,songState,"",20,486,550,33);songState.AutoEllipsis=true;songState.ForeColor=mint;
  Put(shell,info,"",20,604,920,45);info.AutoEllipsis=true;info.ForeColor=Color.LightSteelBlue;
  ActionButton(shell,"다음 곡",306,551,94,NextSong).Height=42;
  Put(home,ioSummary,"",20,352,710,40);ioSummary.ForeColor=mint;ioSummary.AutoEllipsis=true;
  LabelOn(board,"빈 패드로 파일 추가  ·  우클릭으로 변경 또는 삭제  ·  Ctrl + Shift + 1~6",20,7,700,35);
  Put(board,sfxNum,"55%",494,328,84,39);sfxNum.ForeColor=lav;
  LabelOn(board,"전역 단축키는 설정에서 켤 수 있어요. 각 파일의 처음 15초까지 재생합니다.",20,368,720,30);
  LabelOn(libraryView,"검색",316,13,48,36);
  Put(libraryView,search,"",365,18,365,28);search.BackColor=card;search.ForeColor=Color.White;search.AccessibleName="곡 이름 또는 주소 검색";
  search.TextChanged+=delegate{RefreshList(0);};
  LabelOn(micPage,"마이크 모드",22,17,329,30);
  LabelOn(micPage,"음성 변조",390,17,317,30);
  LabelOn(micPage,"목소리 감지 기준",22,208,214,32);
  LabelOn(micPage,"감지 기준은 잡음 억제와 더킹에 함께 적용됩니다. 말끝이 잘리면 민감으로 바꿔 보세요.",22,258,705,47);
  ActionButton(micPage,"홈에서 음량 조절",22,331,205,delegate{Page(0);});
  LabelOn(settings,"출력 버퍼",22,184,122,32);
  LabelOn(settings,"장치와 출력 형식은 테스트 또는 송출을 종료한 뒤 변경하세요.",22,225,511,32);
  ActionButton(settings,"장치 새로고침",547,222,182,FindDevices);
  Put(settings,toTray,"최소화할 때 트레이로 숨기기",388,264,345,32);
  LabelOn(settings,"Ctrl + Alt    F6 선택 재생   /   F7 음악 정지   /   F8 다음 곡   /   F9 마이크 음소거\r\nCtrl + Alt + 1~9    즐겨찾기      ·      Ctrl + Shift + 1~6    효과음",22,309,710,77);
  Page(0);Resize+=delegate{CenterShell();};Shown+=delegate{CenterShell();};
  var menu=new ContextMenuStrip();
  menu.Items.Add("SoundLink 열기",null,delegate{ShowMain();});
  menu.Items.Add("미니 플레이어",null,delegate{ShowMini();});
  menu.Items.Add("마이크 음소거 전환",null,delegate{mute.Checked=!mute.Checked;});
  menu.Items.Add("음악 정지",null,delegate{StopSong();});
  menu.Items.Add("테스트 / 송출 종료",null,delegate{if(mix!=null)Shutdown();});
  menu.Items.Add("프로그램 종료",null,delegate{Close();});
  tray.Icon=SystemIcons.Application;tray.ContextMenuStrip=menu;tray.Text="SoundLink";tray.DoubleClick+=delegate{ShowMain();};
  Resize+=delegate{if(WindowState==FormWindowState.Minimized&&toTray.Checked&&!closing)HideTray();};
  FormClosed+=delegate{tray.Visible=false;tray.Dispose();menu.Dispose();if(mini!=null)mini.Dispose();};
 }
 void ShowMain(){
  if(mini!=null)mini.Hide();
  WindowState=FormWindowState.Normal;Show();Activate();tray.Visible=false;
 }
 void HideTray(){
  tray.Visible=true;if(mini!=null)mini.Hide();Hide();
 }
 void ShowMini(){
  if(mini==null){
   mini=new Form{Text="SoundLink · 미니",BackColor=ink,ForeColor=Color.White,Font=Font,TopMost=true,FormBorderStyle=FormBorderStyle.FixedToolWindow,ClientSize=new Size(426,154),StartPosition=FormStartPosition.CenterScreen};
   Put(mini,miniState,"",12,3,396,30);miniState.ForeColor=mint;
   Put(mini,miniText,"",12,34,396,31);miniText.AutoEllipsis=true;
   miniPause=ActionButton(mini,"일시정지",12,68,104,delegate{if(pause.Enabled)TogglePause();else PlaySource();});
   ActionButton(mini,"정지",123,68,77,StopMusic);
   ActionButton(mini,"다음",207,68,78,NextSong);
   ActionButton(mini,"메인 창",292,68,121,ShowMain);
   miniMute=ActionButton(mini,"음소거",12,111,145,delegate{mute.Checked=!mute.Checked;});
   miniEnd=ActionButton(mini,"송출 종료",165,111,123,delegate{Shutdown();});
   ActionButton(mini,"트레이",296,111,117,HideTray);
   mini.FormClosing+=delegate(object o,FormClosingEventArgs e){if(!closing&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;ShowMain();}};
  }
  tray.Visible=true;Hide();mini.Show();mini.Activate();SyncMini();
 }
 void PlaySource(){
   if(mix==null){
    if(!Video(link.Text.Trim()).Success&&(chosen==null||!ValidFile(chosen))){info.Text="유튜브 영상 링크를 넣거나 음악 파일을 선택하세요.";return;}
    preview=true;StartMix();if(mix==null){ShowMain();return;}
   }
   Play();
 }
 void StopMusic(){StopSong();}
 void SyncMini(){
  if(tray.Visible&&tray.Text!="SoundLink · "+status.Text)tray.Text="SoundLink · "+status.Text;
  if(mini==null||!mini.Visible)return;
  miniState.Text=status.Text+"     "+timerText.Text;
  miniText.Text=songState.Text==""?info.Text:songState.Text;
  miniPause.Text=pause.Enabled?pause.Text:"재생";miniPause.Enabled=pause.Enabled||link.Text.Trim()!="";
  miniMute.Text=mute.Checked?"음소거 해제":"마이크 음소거";
  miniEnd.Enabled=mix!=null;miniEnd.Text=preview?"테스트 종료":"송출 종료";
 }
 void FailedDevice(Mixer target){
  try{BeginInvoke((Action)delegate{if(target!=null&&mix==target){
   Shutdown();info.Text="장치 연결이 끊겼어요. 장치를 확인하고 안정 모드로 다시 시작하세요.";
  }});}catch(InvalidOperationException){}
 }

 TrackBar seek=new TrackBar();
 Label timerText=new Label();
 Button pause=new Button();
 bool drag;
 double duration,startAt;
 string currentPath;
 static string Stamp(double seconds){
  int n=(int)Math.Max(0,Math.Min(99999999,seconds));
  return n>=3600?String.Format("{0}:{1:00}:{2:00}",n/3600,n/60%60,n%60):String.Format("{0:00}:{1:00}",n/60,n%60);
 }
 double SeekTime(){return Math.Max(0,Math.Min(duration-0.1,duration*seek.Value/10000));}
 void DrawTime(){
  double pos=drag?SeekTime():startAt+(mix==null?0:Interlocked.Read(ref mix.framesPlayed)/48000.0);
  if(!drag)seek.Value=duration<=0?0:(int)Math.Min(10000,10000*pos/duration);
  timerText.Text=Stamp(pos)+" / "+(duration>0?Stamp(duration):"--:--");
 }
 void Jump(){
  if(!drag)return;
  drag=false;
  if(mix==null||!mix.linked||duration<=0||currentPath==null)return;
  string p=currentPath;
  if(!Video(p).Success&&!ValidFile(p)){info.Text="원본 파일을 찾을 수 없습니다.";return;}
  link.Text=p;chosen=ValidFile(p)?p:null;
  double to=SeekTime();
  if(mix.SeekCache(to-startAt)){stall.Reset();info.Text="메모리에서 이동 · 연결 유지";return;}
  Play(shelf.current,to,duration,mix.paused);
  if(mix!=null&&mix.window!=null)info.Text="저장 구간 밖 · 유튜브 재연결 중";
 }
 void TogglePause(){if(mix!=null&&mix.linked){mix.paused=!mix.paused;if(loading){if(mix.paused)waiting.Stop();else waiting.Start();}pause.Text=mix.paused?"계속 재생":"일시정지";}}
 void InitBar(){
  Put(shell,pause,"일시정지",113,551,101,42);pause.Enabled=false;
  pause.Click+=delegate{TogglePause();};
  seek.AutoSize=false;seek.Maximum=10000;seek.TickStyle=TickStyle.None;seek.LargeChange=500;seek.SmallChange=50;
  Put(shell,seek,"",13,519,932,30);seek.BackColor=ink;seek.AccessibleName="음악 재생 위치";seek.Enabled=false;
  Put(shell,timerText,"00:00 / --:--",690,486,250,33);timerText.ForeColor=lav;timerText.TextAlign=ContentAlignment.MiddleRight;
  seek.MouseEnter+=delegate{tips.SetToolTip(seek,mix!=null&&mix.window!=null?mix.window.Range(startAt)+" · 범위 밖은 재연결":"재생 위치 이동");};
  seek.Scroll+=delegate{drag=true;DrawTime();};
  seek.MouseUp+=delegate{Jump();};seek.KeyUp+=delegate{Jump();};seek.LostFocus+=delegate{Jump();};
  seek.MouseWheel+=delegate{BeginInvoke((Action)Jump);};
 }
 void GotLength(int id,double n){
  if(n>0&&n<99999999)Ui(id,delegate{duration=n;seek.Enabled=true;});
 }

 readonly Shelf shelf=new Shelf();
 readonly string library=Path.Combine(Application.StartupPath,"tracks.tsv");
 CheckBox duck=new CheckBox(),clean=new CheckBox(),keys=new CheckBox(),mute=new CheckBox();
 ComboBox depth=new ComboBox(),sensitivity=new ComboBox();
 ListBox tracks=new ListBox();
 TextBox alias=new TextBox();
 Button favorites,playlist;
 Label hotStatus=new Label();
 bool starred=true;
 List<Track> Items {get{return starred?shelf.fav:shelf.queue;}}
 Track Selected {get{return tracks.SelectedItem as Track;}}
 Button ActionButton(Control owner,string label,int x,int y,int w,Action act){
  var btn=new Button();Put(owner,btn,label,x,y,w,35);btn.Click+=delegate{act();};return btn;
 }
 void Persist(){
  try{shelf.Save(library);}catch(Exception e){info.Text="목록 저장 실패: "+e.Message;}
 }
 void RefreshList(int index){
  favorites.BackColor=starred?lav:card;playlist.BackColor=starred?card:lav;
  favorites.ForeColor=starred?ink:Color.White;playlist.ForeColor=starred?Color.White:ink;
  tracks.BeginUpdate();tracks.Items.Clear();
  string query=search.Text.Trim();
  foreach(var t in Items)if(t.Matches(query))tracks.Items.Add(t);
  tracks.AccessibleName=starred?"즐겨찾기":"재생목록";
  if(tracks.Items.Count>0)tracks.SelectedIndex=index>=0&&index<Items.Count?Math.Max(0,tracks.Items.IndexOf(Items[index])):0;
  tracks.EndUpdate();
  emptyList.Text=starred?"링크를 넣고 즐겨찾기에 추가하거나\r\n아래에서 파일을 추가하세요.":"여러 곡을 넣고 첫 곡을 더블클릭하면\r\n순서대로 재생해요.";
  if(query!="")emptyList.Text="검색 결과가 없어요.";
  emptyList.Visible=tracks.Items.Count==0;
  if(Selected==null)alias.Clear();
  alias.Enabled=Selected!=null;
 }
 void Add(bool fav,string path,string title){
  if(!ValidFile(path)&&!Video(path).Success){info.Text="유튜브 링크를 입력하거나 음악 파일을 골라 주세요.";return;}
  search.Clear();starred=fav;
  int i=fav?Items.FindIndex(t=>t.path==path):-1;
  if(i<0){i=Items.Count;Items.Add(new Track(title,path));}
  RefreshList(i);Persist();info.Text=(fav?"즐겨찾기":"재생목록")+"에 저장했어요 · "+title;
 }
 static bool ValidFile(string p){
  return Regex.IsMatch(p,@"^[a-zA-Z]:\\[^""\r\n\t]+\.(wav|flac|mp3|ogg|m4a|opus)$",RegexOptions.IgnoreCase)&&File.Exists(p);
 }
 void MoveTrack(int dir){
  if(search.Text.Trim()!=""){info.Text="검색어를 지우면 전체 목록에서 순서를 바꿀 수 있어요.";return;}
  int i=Items.IndexOf(Selected),j=i+dir;
  if(i<0||j<0||j>=Items.Count)return;
  var t=Items[i];Items.RemoveAt(i);Items.Insert(j,t);RefreshList(j);Persist();
 }
 void FromList(Track t){
  if(t==null){info.Text="재생할 곡을 선택하세요.";return;}
  if(!Video(t.path).Success&&!ValidFile(t.path)){info.Text="경로를 확인하세요: "+t.name;return;}
  link.Text=t.path;chosen=ValidFile(t.path)?t.path:null;
  if(mix==null){preview=true;StartMix();if(mix==null){ShowMain();return;}}
  Play(t);
  if(tracks.Items.Contains(t))tracks.SelectedItem=t;
 }
 void NextSong(){
  var t=shelf.Next();
  if(shelf.queue.Count==0){info.Text="재생목록이 비어 있어요.";return;}
  if(t==null){StopSong();info.Text="재생목록 끝";}else FromList(t);
 }
 void AddCurrent(bool fav){
  string p=link.Text.Trim();
  Add(fav,p,ValidFile(p)?Path.GetFileNameWithoutExtension(p):p);
 }
 void InitShelf(){
  Put(micPage,duck,"말할 때 음악 줄이기",22,106,330,35);
  Put(micPage,depth,"",390,108,339,32);depth.AccessibleName="더킹 강도";
  depth.Items.AddRange(new object[]{"약하게 -6 dB","보통 -12 dB","강하게 -18 dB"});depth.SelectedIndex=1;
  Put(micPage,clean,"마이크 잡음 억제",22,157,330,35);
  Put(micPage,sensitivity,"",390,209,339,32);sensitivity.AccessibleName="잡음 억제 및 더킹 감지 기준";
  sensitivity.Items.AddRange(new object[]{"민감 -50 dB","보통 -42 dB","둔감 -34 dB"});sensitivity.SelectedIndex=1;

  Put(settings,keys,"전역 단축키",22,264,160,32);
  foreach(var c in new[]{duck,clean,mute})c.CheckedChanged+=delegate{Configure();};
  depth.SelectedIndexChanged+=delegate{Configure();};sensitivity.SelectedIndexChanged+=delegate{Configure();};
  ActionButton(home,"★ 즐겨찾기 추가",20,101,164,delegate{AddCurrent(true);});
  ActionButton(home,"+ 재생목록 추가",194,101,164,delegate{AddCurrent(false);});
  favorites=ActionButton(libraryView,"즐겨찾기",20,13,133,delegate{starred=true;RefreshList(0);});
  playlist=ActionButton(libraryView,"재생목록",163,13,133,delegate{starred=false;RefreshList(shelf.queue.IndexOf(shelf.current));});
  Put(libraryView,tracks,"",20,62,712,224);tracks.IntegralHeight=false;tracks.Height=224;tracks.HorizontalScrollbar=true;
  Put(libraryView,emptyList,"",20,62,712,224);emptyList.BackColor=card;emptyList.ForeColor=lav;
  emptyList.TextAlign=ContentAlignment.MiddleCenter;emptyList.BringToFront();
  tracks.BackColor=card;tracks.ForeColor=Color.White;tracks.BorderStyle=BorderStyle.None;
  tracks.SelectedIndexChanged+=delegate{alias.Text=Selected==null?"":Selected.name;};
  tracks.DoubleClick+=delegate{FromList(Selected);};
  tracks.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;FromList(Selected);}};
  Put(libraryView,alias,"",20,302,418,30);alias.AccessibleName="선택한 곡 이름";alias.BackColor=card;alias.ForeColor=Color.White;
  ActionButton(libraryView,"이름 변경",450,299,130,delegate{if(Selected!=null&&alias.Text.Trim()!=""){Selected.name=alias.Text.Trim();RefreshList(Items.IndexOf(Selected));Persist();}});
  ActionButton(libraryView,"선택 재생",20,353,118,delegate{FromList(Selected);});
  ActionButton(libraryView,"다음 곡",149,353,99,NextSong);
  ActionButton(libraryView,"위로",591,299,64,delegate{MoveTrack(-1);});
  ActionButton(libraryView,"아래로",665,299,67,delegate{MoveTrack(1);});
  ActionButton(libraryView,"다른 목록에 추가",259,353,174,delegate{var t=Selected;if(t!=null)Add(!starred,t.path,t.name);});
  ActionButton(libraryView,"파일 추가",444,353,136,delegate{
   using(var d=new OpenFileDialog{Multiselect=true,Filter="음악 파일|*.wav;*.flac;*.mp3;*.ogg;*.m4a;*.opus"}){
    if(d.ShowDialog()==DialogResult.OK)foreach(string p in d.FileNames)Add(starred,p,Path.GetFileNameWithoutExtension(p));
   }
  });
  ActionButton(libraryView,"목록에서 삭제",591,353,141,delegate{
   var t=Selected;int i=Track.Delete(Items,t);if(i<0)return;
   if(t==shelf.current)shelf.current=null;
   RefreshList(i);Persist();
  });
  Put(home,extraBuffer,"유튜브 버퍼 늘리기 · 1.5초",440,11,290,33);
  tips.SetToolTip(extraBuffer,"다음 유튜브 재생부터 적용 · 기본 0.45초 분량, 체크 시 1.5초 분량을 미리 확보합니다.");
  Put(home,preload,"유튜브 미리 연결",394,101,338,35);
  tips.SetToolTip(preload,"재생 전에 입력한 영상이나 목록의 다음 곡을 요청합니다. 데이터를 사용하며 최대 45초 대기합니다.");
  preload.CheckedChanged+=delegate{Schedule();};
  stereo.CheckedChanged+=delegate{Schedule();};
  Put(settings,hotStatus,"",198,264,166,32);hotStatus.ForeColor=mint;
  InitPads();
  try{shelf.Load(library);}catch{info.Text="목록을 읽지 못했습니다.";}
  RefreshList(0);
  keys.CheckedChanged+=delegate{if(IsHandleCreated)Bind();};
  Shown+=delegate{Bind();};
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool UnregisterHotKey(IntPtr window,int id);
 readonly List<int> bound=new List<int>();
 void Unbind(){foreach(int id in bound)UnregisterHotKey(Handle,id);bound.Clear();}
 void Bind(){
  Unbind();
  if(!keys.Checked){hotStatus.Text="키 꺼짐";return;}
  var conflicts=new List<string>();
  for(int i=0;i<19;i++){
   Keys k=(Keys)(i<4?(int)Keys.F6+i:(int)Keys.D1+(i<13?i-4:i-13));
   if(RegisterHotKey(Handle,700+i,i<13?0x4003u:0x4006u,(uint)k))bound.Add(700+i);
   else conflicts.Add((i<13?"Ctrl+Alt+":"Ctrl+Shift+")+k);
  }
  hotStatus.Text=conflicts.Count==0?"키 사용 중":"일부 충돌";
  tips.SetToolTip(hotStatus,String.Join(", ",conflicts.ToArray()));
 }
 protected override void WndProc(ref Message msg){
  if(msg.Msg==0x312&&bound!=null&&bound.Contains(msg.WParam.ToInt32())){
   int i=msg.WParam.ToInt32()-700;
   if(i==0){if(Selected!=null)FromList(Selected);else PlaySource();}
   else if(i==1)StopSong();
   else if(i==2)NextSong();
   else if(i==3)mute.Checked=!mute.Checked;
   else if(i>=13)Trigger(i-13,false);
   else if(i>=4&&i-4<shelf.fav.Count)FromList(shelf.fav[i-4]);
   return;
  }
  base.WndProc(ref msg);
 }

 ComboBox effect=new ComboBox();
 ComboBox route=new ComboBox();
 ProgressBar signal=new ProgressBar(),result=new ProgressBar();
 Button test=new Button(),driver=new Button();
 bool preview;
 CheckBox norm=new CheckBox(),stereo=new CheckBox();
 Label db=new Label();
 string chosen;
 string prefs=Path.Combine(Application.StartupPath,"choices.txt");
 void Restore(){
  try{
   string[] saved=File.ReadAllLines(prefs);
   int i=0;
   foreach(ComboBox box in new[]{input,cable,ears,mode,route}){
    string value=saved[i++];if(box==route&&value=="음악만")value="음악 + 효과음";int n=box.Items.IndexOf(value);if(n>=0)box.SelectedIndex=n;
   }
   voice.Value=int.Parse(saved[i++]);music.Value=int.Parse(saved[i]);
   if(saved.Length>7&&effect.Items.Contains(saved[7]))effect.SelectedItem=saved[7];
   if(saved.Length>8)norm.Checked=saved[8]=="True";
   if(saved.Length>9)stereo.Checked=saved[9]=="True";
   if(saved.Length>19)extraBuffer.Checked=saved[19]=="True";
   if(saved.Length>18)toTray.Checked=saved[18]=="True";
   if(saved.Length>17)sfxVolume.Value=Math.Max(0,Math.Min(100,int.Parse(saved[17])));
   if(saved.Length>16&&latency.Items.Contains(saved[16]))latency.SelectedItem=saved[16];
   if(saved.Length>=16){
    duck.Checked=saved[10]=="True";clean.Checked=saved[11]=="True";keys.Checked=saved[12]=="True";
    depth.SelectedIndex=int.Parse(saved[13]);sensitivity.SelectedIndex=int.Parse(saved[14]);mute.Checked=saved[15]=="True";
   }
  }catch{}
 }
 void Save(){
  try{File.WriteAllLines(prefs,new[]{input.Text,cable.Text,ears.Text,mode.Text,route.Text,voice.Value.ToString(),music.Value.ToString(),effect.Text,norm.Checked.ToString(),stereo.Checked.ToString(),duck.Checked.ToString(),clean.Checked.ToString(),keys.Checked.ToString(),depth.SelectedIndex.ToString(),sensitivity.SelectedIndex.ToString(),mute.Checked.ToString(),latency.Text,sfxVolume.Value.ToString(),toTray.Checked.ToString(),extraBuffer.Checked.ToString()});}catch{}
 }

 ComboBox input=new ComboBox(), cable=new ComboBox(), ears=new ComboBox(), mode=new ComboBox();
 TextBox link=new TextBox();
 Button power=new Button(),play=new Button(),stop=new Button();
 Label info=new Label(),status=new Label();
 TrackBar voice=new TrackBar(),music=new TrackBar();
 Mixer mix;
 WaveInEvent record;
 WaveOutEvent send,listen;
 BufferedWaveProvider monitor;
 volatile int generation;
 Process yt,ff;
 [STAThread] static void Main(){Application.EnableVisualStyles();Application.Run(new Board());}
 readonly Color ink=Color.FromArgb(20,20,34),card=Color.FromArgb(34,34,52),lav=Color.FromArgb(192,178,255),mint=Color.FromArgb(117,236,210);
 Label micNum=new Label(),songNum=new Label();
 void Put(Control owner,Control c,string text,int x,int y,int w,int h){
  c.SetBounds(x,y,w,h);c.Text=text;c.TabIndex=owner.Controls.Count;
  if(c is Button){
   Button b=(Button)c;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
   b.BackColor=card;b.ForeColor=Color.White;b.Cursor=Cursors.Hand;
  }
  if(c is ComboBox){
   ComboBox cb=(ComboBox)c;cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.FlatStyle=FlatStyle.Flat;
   cb.BackColor=Color.FromArgb(49,48,72);cb.ForeColor=Color.White;cb.DropDownWidth=420;
  }
  if(c is Label){c.BackColor=Color.Transparent;((Label)c).TextAlign=ContentAlignment.MiddleLeft;}
  owner.Controls.Add(c);
 }
 void Caption(string title,Control c,int x,int y,int w){
  Label l=new Label();Put(settings,l,title,x,y,w,24);l.ForeColor=Color.FromArgb(200,198,222);
  Put(settings,c,"",x,y+30,w,32);c.AccessibleName=title;
 }
 public Board(){
  Text="SoundLink  0.9.7";Font=new Font("Malgun Gothic",10);DoubleBuffered=true;
  BackColor=ink;ForeColor=Color.White;AutoScaleMode=AutoScaleMode.None;
  StartPosition=FormStartPosition.CenterScreen;BuildShell();
  Put(settings,latency,"",148,187,201,31);latency.AccessibleName="오디오 버퍼 설정";
  latency.Items.AddRange(new object[]{"저지연 40 ms","균형 60 ms","안정 100 ms","여유 160 ms"});latency.SelectedIndex=2;
  tips.SetToolTip(latency,"출력 버퍼 목표값입니다. 끊길 때는 송출과 테스트를 종료한 뒤 안정 모드를 선택하세요.");
  Put(settings,driver,"VB-CABLE 도움말",547,181,182,37);
  driver.Click+=delegate{if(MessageBox.Show("게임 입력은 CABLE Output, Windows 기본 출력은 헤드셋으로 설정하세요. 드라이버가 없으면 앱을 닫고 SoundLink 설치 파일에서 VB-CABLE을 선택하세요. VB-Audio 후원 및 공식 사이트를 열까요?","VB-CABLE",MessageBoxButtons.YesNo)==DialogResult.Yes)Process.Start("https://vb-audio.com/Cable/");};
  Label ytTitle=new Label();Put(home,ytTitle,"YouTube 링크 또는 음악 파일",20,13,400,30);ytTitle.ForeColor=lav;
  Put(home,link,"",20,54,475,34);link.AccessibleName="유튜브 영상 주소";link.Font=new Font("Segoe UI",12);
  link.BackColor=Color.FromArgb(49,48,72);link.ForeColor=Color.White;link.BorderStyle=BorderStyle.FixedSingle;
  Button paste=new Button();Put(home,paste,"붙여넣기",505,49,110,39);paste.BackColor=ink;
  paste.Click+=delegate{try{link.Text=Clipboard.GetText().Trim();link.Focus();if(preload.Checked)PrepareTick(true);}catch{info.Text="Ctrl+V로 링크를 붙여넣어 주세요.";}};
  Button file=new Button();Put(home,file,"파일 열기",624,49,108,39);file.BackColor=ink;
  link.TextChanged+=delegate{chosen=null;Schedule();};
  file.Click+=delegate{using(var d=new OpenFileDialog{Filter="음악 파일|*.wav;*.flac;*.mp3;*.ogg;*.m4a;*.opus"}){
   if(d.ShowDialog()==DialogResult.OK){link.Text=d.FileName;chosen=d.FileName;play.PerformClick();}
  }};
  Put(shell,play,"재생",20,551,85,42);play.BackColor=lav;play.ForeColor=ink;
  Put(shell,stop,"정지",222,551,76,42);stop.BackColor=ink;
  link.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;play.PerformClick();}};
  Label micLabel=new Label(),songLabel=new Label();
  Put(home,micLabel,"마이크",20,160,140,30);Put(home,songLabel,"배경 음악",393,160,140,30);
  Put(home,micNum,"",265,160,90,30);Put(home,songNum,"",639,160,90,30);
  foreach(Label l in new[]{micNum,songNum}){l.ForeColor=lav;l.Font=new Font("Segoe UI",14,FontStyle.Bold);l.TextAlign=ContentAlignment.MiddleRight;}
  Put(home,voice,"",18,200,341,36);Put(home,music,"",392,200,341,36);voice.AccessibleName="마이크 음량";music.AccessibleName="음악 음량";
  foreach(TrackBar t in new[]{voice,music}){t.BackColor=home.BackColor;t.AutoSize=false;t.TickStyle=TickStyle.None;t.Maximum=t==voice?300:100;t.ValueChanged+=delegate{Configure();};}
  Label b=new Label();Put(home,b,"최종 출력",393,244,320,28);LabelOn(home,"마이크 입력",20,244,320,28);
  Put(micPage,effect,"",390,52,339,32);effect.AccessibleName="마이크 음성 변조";
  effect.Items.AddRange(new object[]{"원음","낮은 목소리","높은 목소리","로봇","무전기"});
  effect.SelectedIndex=0;effect.SelectedIndexChanged+=delegate{Configure();};
  Put(home,signal,"",20,278,336,10);Put(home,result,"",393,278,337,10);
  signal.AccessibleName="마이크 입력";result.AccessibleName=b.Text;
  Put(micPage,mode,"",22,52,344,32);mode.AccessibleName="마이크 모드";Caption("송출 중 헤드셋에서 듣기",route,390,94,339);
  mode.Items.AddRange(new object[]{"항상 말하기","음악 감지 시 끄기 · 무음 1.5초 후 복귀","곡이 끝날 때까지 끄기 · 정지 시 복귀","마이크 끄기"});
  mode.SelectedIndex=0;
  route.Items.AddRange(new object[]{"듣지 않기","음악 + 효과음","목소리 + 음악 (최종 믹스)"});route.SelectedIndex=1;
  Caption("내 마이크",input,22,15,343);Caption("헤드셋",ears,390,15,339);Caption("게임 송출 장치",cable,22,94,343);
  Put(home,norm,"음악 자동 음량 보정",20,308,220,31);norm.Checked=true;
  norm.CheckedChanged+=delegate{Configure();};
  Put(settings,stereo,"스테레오 출력",363,183,181,31);
  tips.SetToolTip(stereo,"테스트와 송출을 종료한 뒤 채널을 변경할 수 있어요.");
  Put(home,db,"리미터 대기 중",274,308,456,31);db.ForeColor=mint;
  InitBar();
  voice.Value=100;music.Value=35;mode.SelectedIndexChanged+=delegate{Configure();};route.SelectedIndexChanged+=delegate{Configure();};
  Put(shell,test,"헤드셋으로 테스트",512,551,203,42);Put(shell,power,"게임 송출 시작",723,551,217,42);
  power.BackColor=mint;power.ForeColor=ink;

  FindDevices();
  InitShelf();Restore();Configure();
  for(int i=0;i<cable.Items.Count;i++)if(cable.Items[i].ToString().StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase)){cable.SelectedIndex=i;break;}
  if(cable.Text.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase))driver.Text="케이블 연결됨 · 도움말";
  info.Text=cable.SelectedIndex<0?"가상 케이블이 없어도 테스트할 수 있어요. 헤드셋을 선택하고 테스트를 눌러 보세요.":"헤드셋을 쓰고 먼저 테스트하세요. SL 입력 장치는 CABLE Output입니다.";
  test.Click+=delegate{if(mix==null){preview=true;StartMix();}else Shutdown();};
  stop.Enabled=false;
  power.Click+=delegate{if(mix==null){preview=false;StartMix();}else Shutdown();};
  play.Click+=delegate{PlaySource();};
  stop.Click+=delegate{StopSong();};
  FormClosing+=delegate{closing=true;Unbind();Save();Shutdown();};
  var clock=new System.Windows.Forms.Timer{Interval=120};
  clock.Tick+=delegate{
   if(board.Visible)for(int k=0;k<6;k++)pads[k].BackColor=mix!=null&&(mix.activePads&(1<<k))!=0?Color.FromArgb(40,117,104):card;
   if(mix!=null&&mix.linked&&!loading&&!mix.paused&&mix.starved&&mix.window!=null){
    if(warm!=null&&stall.ElapsedMilliseconds>250)DropWarm();
    if(!stall.IsRunning)stall.Start();
    if(mix.window.Available!=lastAvailable){lastAvailable=mix.window.Available;stall.Restart();}
    if(stall.ElapsedMilliseconds>12000)Recover("버퍼링 시간 초과");
   }else stall.Reset();
   PrepareTick();
   DrawTime();
   if(loading&&waiting.ElapsedMilliseconds>45000&&mix!=null&&!mix.paused){
    Recover("45초 동안 오디오가 도착하지 않았어요");
   }
   string titleNow=shelf.current!=null?shelf.current.name:currentPath==null?"":Video(currentPath).Success?"YouTube":Path.GetFileName(currentPath);
   string display=mix==null||!mix.linked?"":(mix.paused?"일시정지":loading?"연결 중 "+(waiting.ElapsedMilliseconds/1000)+"초":stall.IsRunning?"버퍼링":"재생 중")+"  ·  "+titleNow;
   if(mix!=null&&mix.window!=null&&mix.linked&&!loading){
    var net=mix.window;
    display=(net.Goal>0?String.Format("준비 {0:0.0} / {1:0.0}초",net.Seconds,net.Goal/1000.0):String.Format("버퍼 {0:0.0}초",net.Seconds))+"  ·  부족 "+net.Interruptions+"회   |   "+display;
   }
   if(songState.Text!=display)songState.Text=display;
   status.ForeColor=mix==null?lav:preview?Color.PeachPuff:mint;
   db.Text=mix==null?"리미터 대기 중":String.Format("보정 {0:+0.0;-0.0;0.0}  ·  리미터 -{1:0.0}  ·  더킹 -{2:0.0} dB",mix.adjustment,mix.cut,mix.duckDb);
   if(home.Visible)signal.Value=mix==null?0:(int)(100*Math.Sqrt(mix.level/32768.0));
   if(home.Visible)result.Value=mix==null?0:(int)(100*Math.Sqrt(mix.peak/32768.0));
   status.Text=mix==null?"대기 중":(preview?"테스트 중":"케이블 송출 중")+"  /  "+(mix.open?effect.Text:"음소거");
   power.BackColor=mix!=null&&!preview?Color.LightSalmon:mint;
   SyncMini();
   sfxNum.Text=sfxVolume.Value+"%";
   ioSummary.Text="입력   "+(input.Text==""?"장치를 선택하세요":input.Text)+"    /    듣기   "+ears.Text;
  };clock.Start();
  FormClosed+=delegate{clock.Stop();clock.Dispose();tips.Dispose();};

  tips.SetToolTip(tracks,"더블클릭으로 재생 · 재생목록은 선택한 곡부터 이어집니다.");
  tips.SetToolTip(clean,"약한 배경 소리를 줄입니다. 말소리도 잘리면 민감으로 바꾸세요.");
  tips.SetToolTip(duck,"마이크가 열려 있을 때 말소리를 감지해 음악만 줄입니다.");
 }
 bool IsCable(string s){return s.ToLowerInvariant().Contains("cable");}
 void Configure(){
  micNum.Text=voice.Value+"%";songNum.Text=music.Value+"%";
  if(mix!=null){mix.effects.volume=sfxVolume.Value;mix.normalize=norm.Checked;mix.effect=effect.SelectedIndex;mix.monitorMode=preview?2:route.SelectedIndex;mix.mode=mute.Checked?3:mode.SelectedIndex;
   mix.duck=duck.Checked;mix.clean=clean.Checked;
   mix.threshold=(float)Math.Pow(10,(-50+8*sensitivity.SelectedIndex)/10.0);
   mix.floor=(float)Math.Pow(10,-6*(depth.SelectedIndex+1)/20.0);mix.voice=voice.Value;mix.volume=music.Value;}}
 WaveOutEvent Output(int n,IWaveProvider p){
  Mixer owner=mix;
  var o=new WaveOutEvent{DeviceNumber=n,DesiredLatency=new[]{40,60,100,160}[latency.SelectedIndex],NumberOfBuffers=latency.SelectedIndex==1?3:4};
  o.PlaybackStopped+=delegate{FailedDevice(owner);};
  try{o.Init(p);o.Play();return o;}catch{o.Dispose();throw;}
 }
 void StartMix(){
  if(!preview&&!cable.Text.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase)){Page(4);info.Text="VB-CABLE 설치 후 재부팅하고 앱을 다시 열어 주세요.";return;}
  if(input.SelectedIndex<0||IsCable(input.Text)||(!preview&&!cable.Text.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase))||IsCable(ears.Text)||(preview&&ears.SelectedIndex<1)){
   Page(4);info.Text="실제 마이크와 헤드셋을 선택하세요. 게임 송출에는 CABLE Input이 필요합니다.";return;
  }
  try{
   mix=new Mixer(stereo.Checked);Configure();Mixer target=mix;
   record=new WaveInEvent{DeviceNumber=input.SelectedIndex,WaveFormat=mix.mic.WaveFormat,BufferMilliseconds=latency.SelectedIndex>=2?20:10};
   record.RecordingStopped+=delegate{FailedDevice(target);};
   byte[] skip=new byte[4096];
   record.DataAvailable+=delegate(object s,WaveInEventArgs e){if(target.mic.BufferedBytes>19200)target.mic.Read(skip,0,Math.Min(skip.Length,e.BytesRecorded));
    target.mic.AddSamples(e.Buffer,0,e.BytesRecorded);};
   if(!preview&&ears.SelectedIndex>0){
    monitor=new BufferedWaveProvider(mix.WaveFormat){DiscardOnBufferOverflow=true};
    mix.local=monitor;
    byte[] preroll=new byte[mix.WaveFormat.AverageBytesPerSecond/20];
    monitor.AddSamples(preroll,0,preroll.Length);
   }
   if(preview)listen=Output(ears.SelectedIndex-1,mix);
   else{
    send=Output(cable.SelectedIndex,mix);
    if(monitor!=null)listen=Output(ears.SelectedIndex-1,monitor);
   }
   record.StartRecording();
   stereo.Text=stereo.Checked?"스테레오 · 사용 중":"모노 · 사용 중";
   latency.Enabled=stereo.Enabled=input.Enabled=ears.Enabled=cable.Enabled=false;play.Enabled=true;
   power.Enabled=!preview;test.Enabled=preview;route.Enabled=!preview&&ears.SelectedIndex>0;
   if(preview)test.Text="테스트 종료";else power.Text="송출 종료";
   info.Text=preview?"헤드셋에서만 최종 믹스를 듣고 있어요. 말하거나 링크를 넣어 보세요. 끝나면 테스트 종료를 누르세요.":"SL 입력 장치: CABLE Output. 링크를 넣고 재생해 줘.";
  }catch(Exception e){Shutdown();info.Text=e.Message;}
 }
 void Kill(Process p){if(p!=null)try{if(!p.HasExited)p.Kill();}catch{}}
 void StopSong(bool replace=false){
  DropWarm();attempted="";
  loading=false;waiting.Reset();drag=false;pause.Enabled=seek.Enabled=false;pause.Text="일시정지";duration=startAt=0;currentPath=null;
  shelf.current=null;generation++;Kill(yt);Kill(ff);yt=ff=null;
  stall.Reset();
  if(mix!=null){lock(mix){mix.window=null;mix.music.ClearBuffer();mix.paused=false;Interlocked.Exchange(ref mix.framesPlayed,0);mix.track++;mix.linked=replace;}}

  stop.Enabled=false;info.Text="음악 정지";
 }
 void Shutdown(){
  StopSong();
  mix=null;
  if(record!=null){try{record.Dispose();}catch{}record=null;}
  if(send!=null){try{send.Dispose();}catch{}send=null;}
  if(listen!=null){try{listen.Dispose();}catch{}listen=null;}
  monitor=null;mix=null;power.Text="게임 송출 시작";test.Text="헤드셋으로 테스트";power.Enabled=test.Enabled=route.Enabled=true;play.Enabled=true;
  latency.Enabled=true;stereo.Text="스테레오 출력";stereo.Enabled=cable.Enabled=input.Enabled=ears.Enabled=true;info.Text="송출 종료";Configure();
 }
 Process Tool(string name,string args,bool inputPipe){
  var p=new Process();
  string full=null;
  foreach(string dir in Environment.GetEnvironmentVariable("PATH").Split(';')){
   try{string location=Path.Combine(dir.Trim().Trim('"'),name);if(Path.IsPathRooted(location)&&File.Exists(location)){full=location;break;}}catch{}
  }
  if(full==null){p.Dispose();throw new FileNotFoundException(name);}
  p.StartInfo=new ProcessStartInfo(full,args){CreateNoWindow=true,UseShellExecute=false,
   RedirectStandardOutput=true,RedirectStandardInput=inputPipe,RedirectStandardError=true};
  try{p.Start();return p;}catch{p.Dispose();throw;}
 }
 static Match Video(string path){return Regex.Match(path,@"^https://(?:(?:(?:www|music|m)\.)?youtube\.com/(?:watch\?(?:[^#\s]*&)?v=|shorts/|live/|embed/)|youtu\.be/)([A-Za-z0-9_-]{11})(?:[?&#/].*)?$",RegexOptions.IgnoreCase);
 }
 void Play(Track selected=null,double at=0,double known=0,bool paused=false,bool reconnect=false){
  Match match=Video(link.Text.Trim());
  bool disk=chosen!=null&&ValidFile(chosen);
  if(!disk&&!match.Success){info.Text="유튜브 영상 주소를 확인해 줘.";return;}
  if(mix.linked&&mode.SelectedIndex==2)mix.mode=3;
  Prepared ready=null;
  if(!disk&&at==0&&warm!=null&&warm.Matches(match.Groups[1].Value,mix.WaveFormat.Channels)){ready=warm;warm=null;}
  if(!reconnect)retries=0;
  StopSong(true);shelf.current=shelf.queue.Contains(selected)?selected:null;
  if(!disk)mix.window=new StreamWindow(mix.WaveFormat.Channels,90,true,extraBuffer.Checked?1500:450);
  mix.linked=true;mix.paused=paused;pause.Text=paused?"계속 재생":"일시정지";Configure();int id=generation;
  loading=true;waiting.Restart();if(paused)waiting.Stop();
  currentPath=link.Text.Trim();startAt=at;duration=known;seek.Enabled=known>0;pause.Enabled=true;
  string meta=null;
  try{
   string key=disk&&at==0?Clips.Key(chosen,mix.WaveFormat.Channels):null;
   byte[] cached=key==null?null:clips.Get(key);
   if(cached!=null){
    Mixer owner=mix;
    lock(owner){owner.music.AddSamples(cached,0,cached.Length);}
    duration=cached.Length/(double)owner.music.WaveFormat.AverageBytesPerSecond;
    loading=false;seek.Enabled=stop.Enabled=true;info.Text="메모리에서 재생 중";
    ThreadPool.QueueUserWorkItem(delegate{
     while(id==generation&&owner.music.BufferedBytes>0)Thread.Sleep(10);
     Ui(id,delegate{Finish(true,"");});
    });
    return;
   }
   if(ready!=null){yt=ready.Source;ff=ready.Decoder;meta=ready.Meta;}
   else{
   if(!disk&&known<=0)meta=TempName();
   if(!disk)yt=Tool("yt-dlp.exe",YtArgs(match.Groups[1].Value,meta),false);
   string src=disk?"-protocol_whitelist file -i \""+chosen+"\"":"-i pipe:0";
   string offset=at<=0?"":" -ss "+at.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+" ";
   src=disk?offset+src:src+offset;
   ff=Tool("ffmpeg.exe",DecodeArgs(src,mix.WaveFormat.Channels),!disk);
   }
   Process y=yt,f=ff;Mixer target=mix;StreamWindow mon=mix.window;
   stop.Enabled=true;info.Text="오디오 불러오는 중…";
   AudioWorker.Run(delegate{Pump(id,y,f,target,mon,meta,key,ready);});
  }catch(Exception e){var y0=yt;var f0=ff;if(mode.SelectedIndex==1||mode.SelectedIndex==2)mute.Checked=true;StopSong();if(y0!=null)y0.Dispose();if(f0!=null)f0.Dispose();if(meta!=null)try{File.Delete(meta);}catch{}info.Text="설치 프로그램에서 재생 도구를 확인해 주세요. "+e.Message;}
 }
 void Ui(int id,Action a){try{BeginInvoke((Action)delegate{if(generation==id)a();});}catch(InvalidOperationException){}}
 void Pump(int id,Process y,Process f,Mixer target,StreamWindow mon,string meta,string key,Prepared ready){
  MemoryStream buffer=key==null?null:new MemoryStream();
  string error="";bool played=false;
  try{
   if(y==null)f.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs args){
    if(args.Data==null)return;
    Match d=Regex.Match(args.Data,@"^\s*Duration: (\d+):(\d+):([\d.]+)");
    double h,m,v;
    if(d.Success&&double.TryParse(d.Groups[1].Value,out h)&&double.TryParse(d.Groups[2].Value,out m)&&double.TryParse(d.Groups[3].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v))GotLength(id,h*3600+m*60+v);
   };
   if(ready==null)f.BeginErrorReadLine();if(y!=null&&ready==null){
   y.ErrorDataReceived+=delegate(object o,DataReceivedEventArgs e){if(e.Data!=null&&e.Data.StartsWith("ERROR"))error=e.Data;};
   y.BeginErrorReadLine();
   AudioWorker.Run(delegate{
    try{y.StandardOutput.BaseStream.CopyTo(f.StandardInput.BaseStream);}
    catch(Exception){}finally{try{f.StandardInput.Close();}catch{}}
   });
   }
   int frame=target.music.WaveFormat.BlockAlign;var data=new byte[1920*frame];int remain=0;
   bool first=ready!=null;
   if(first){ready.job.Wait();if(id!=generation)return;data=ready.prefix;}
   while(id==generation){
    int n=first?ready.count:f.StandardOutput.BaseStream.Read(data,remain,data.Length-remain);
    first=false;
    if(n==0)break;
    n+=remain;remain=n%frame;n-=remain;if(n==0)continue;
    if(buffer!=null){
     if(buffer.Length+n>192000*frame){buffer.Dispose();buffer=null;}
     else buffer.Write(data,0,n);
    }
    while(id==generation&&(mon==null?target.music.BufferedBytes>9600*frame:mon.Available>720000*frame))Thread.Sleep(10);
    if(id!=generation)return;
    lock(target){
     if(id!=generation)return;
     if(mon==null)target.music.AddSamples(data,0,n);
     else if(!mon.Write(data,n))throw new IOException("스트림 버퍼 한도");
     
    }
    if(remain>0)Buffer.BlockCopy(data,n,data,0,remain);
    long arrival=played?0:waiting.ElapsedMilliseconds;
    if(!played&&meta!=null)try{
     string[] parts=File.ReadAllText(meta).Trim().Split(',');
     double seconds;
     if(parts.Length==2&&parts[1].Equals("False",StringComparison.OrdinalIgnoreCase)&&double.TryParse(parts[0],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out seconds))GotLength(id,seconds);
    }catch(IOException){}catch(UnauthorizedAccessException){}
    if(!played){played=true;Ui(id,delegate{loading=false;waiting.Stop();info.Text=(ready==null?"일반 연결":"미리 연결")+" · 첫 오디오까지 "+arrival+" ms";});}
   }
   if(mon!=null)mon.Complete();
   if(id==generation){
    if(ready!=null&&ready.error!="")error=ready.error;
    if(y!=null&&(!y.WaitForExit(5000)||y.ExitCode!=0)&&error=="")error="유튜브 연결 종료";
    if(!f.WaitForExit(5000)||f.ExitCode!=0){if(error=="")error="오디오 변환 실패";}
    if(buffer!=null&&error==""&&played&&id==generation)clips.Put(key,buffer.ToArray());
   }
   while(id==generation&&target.Buffered>0)Thread.Sleep(10);
  }catch(Exception e){error=e.Message;}
  finally{
   Kill(y);Kill(f);if(meta!=null)try{File.Delete(meta);}catch{}
   if(buffer!=null)buffer.Dispose();
   Ui(id,delegate{Finish(played,error);});
   if(y!=null)y.Dispose();f.Dispose();
  }
 }
 void Finish(bool played,string error){
    if(mix!=null&&currentPath!=null&&Video(currentPath).Success){
     double position=startAt+Interlocked.Read(ref mix.framesPlayed)/48000.0;
     if(!played||error!=""||duration>0&&position+2<duration){Recover("유튜브 재생 오류");return;}
    }
    if(played&&error==""&&shelf.current!=null&&shelf.Next()!=null){
     Track next=shelf.Next();
     if(Video(next.path).Success||ValidFile(next.path)){FromList(next);return;}
     StopSong();info.Text="파일을 찾을 수 없어 목록 정지: "+next.name;return;
    }
    StopSong();info.Text=error!=""?error:(played?"재생 완료":"재생 실패. 파일 또는 유튜브 주소를 확인하세요.");
 }
}
