using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.Text.RegularExpressions;
using NAudio.Wave;

class Mixer : IWaveProvider {
 public WaveFormat WaveFormat {get;private set;}
 public BufferedWaveProvider mic, music;
 public volatile int mode, voice=100, volume=35;
 public volatile bool linked, open;
 public volatile int peak, level, monitorMode=1;
 public BufferedWaveProvider local;
 byte[] headphones=new byte[0];
 int hold;
 byte[] a=new byte[0],b=new byte[0];
 public Mixer(){
  WaveFormat=new WaveFormat(48000,16,1);
  mic=new BufferedWaveProvider(WaveFormat){DiscardOnBufferOverflow=true};
  music=new BufferedWaveProvider(WaveFormat);
 }
 public int Read(byte[] dest,int offset,int count){
  if(a.Length<count){a=new byte[count];b=new byte[count];}
  mic.Read(a,0,count); music.Read(b,0,count);
  bool signal=false;
  for(int i=0;i<count;i+=2)if(Math.Abs((int)BitConverter.ToInt16(b,i))>32){signal=true;break;}
  hold=!linked?0:signal?144000:Math.Max(0,hold-count);
  int state=mode, v=voice, m=volume;
  bool pass=v>0&&(state==0||(state==1&&hold==0)||(state==2&&!linked));
  open=pass;
  if(headphones.Length<count)headphones=new byte[count];
  int max=0,raw=0,route=monitorMode;
  for(int i=0;i<count;i+=2){
   int x=((pass?BitConverter.ToInt16(a,i)*v:0)+BitConverter.ToInt16(b,i)*m)/100;
   x=Math.Max(-32768,Math.Min(32767,x));
   raw=Math.Max(raw,Math.Abs((int)BitConverter.ToInt16(a,i)));
   max=Math.Max(max,Math.Abs(x));
   int z=route==2?x:route==1?BitConverter.ToInt16(b,i)*m/100:0;
   headphones[i]=(byte)z;headphones[i+1]=(byte)(z>>8);
   dest[offset+i]=(byte)x;dest[offset+i+1]=(byte)(x>>8);
  }
  peak=Math.Max(max,peak*4/5);level=Math.Max(raw,level*4/5);
  if(local!=null)local.AddSamples(headphones,0,count);
  return count;
 }
}
class Board:Form {
 ComboBox route=new ComboBox();
 ProgressBar signal=new ProgressBar(),result=new ProgressBar();
 Button test=new Button(),driver=new Button();
 bool preview;
 Label values=new Label();
 string prefs=Path.Combine(Application.StartupPath,"choices.txt");
 void Restore(){
  try{
   string[] saved=File.ReadAllLines(prefs);
   int i=0;
   foreach(ComboBox box in new[]{input,cable,ears,mode,route}){
    int n=box.Items.IndexOf(saved[i++]);if(n>=0)box.SelectedIndex=n;
   }
   voice.Value=int.Parse(saved[i++]);music.Value=int.Parse(saved[i]);
  }catch{}
 }
 void Save(){
  try{File.WriteAllLines(prefs,new[]{input.Text,cable.Text,ears.Text,mode.Text,route.Text,voice.Value.ToString(),music.Value.ToString()});}catch{}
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
 void Place(Control c,string text,int x,int y,int w,int h){
  c.SetBounds(x,y,w,h);c.Text=text;c.TabIndex=Controls.Count;
  if(c is Button){
   Button b=(Button)c;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
   b.BackColor=card;b.ForeColor=Color.White;b.Cursor=Cursors.Hand;
  }
  if(c is ComboBox){
   ComboBox cb=(ComboBox)c;cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.FlatStyle=FlatStyle.Flat;
   cb.BackColor=Color.FromArgb(49,48,72);cb.ForeColor=Color.White;cb.DropDownWidth=420;
  }
  if(c is Label){c.BackColor=Color.Transparent;((Label)c).TextAlign=ContentAlignment.MiddleLeft;}
  Controls.Add(c);
 }
 void Caption(string title,Control c,int x,int y,int w){
  Label l=new Label();Place(l,title,x,y,w,24);l.ForeColor=Color.FromArgb(200,198,222);
  Place(c,"",x,y+30,w,32);c.AccessibleName=title;
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);
  e.Graphics.TranslateTransform(AutoScrollPosition.X,AutoScrollPosition.Y);
  using(SolidBrush b=new SolidBrush(card)){
   e.Graphics.FillRectangle(b,22,78,756,104);
   e.Graphics.FillRectangle(b,22,198,370,178);
   e.Graphics.FillRectangle(b,408,198,370,178);
  }
  using(SolidBrush b=new SolidBrush(lav)){
   int[] bars={11,22,36,16,26};
   for(int i=0;i<bars.Length;i++)e.Graphics.FillRectangle(b,26+i*7,40-bars[i]/2,4,bars[i]);
  }
 }
 public Board(){
  Text="SoundLink  0.4.1";Font=new Font("Malgun Gothic",10);DoubleBuffered=true;
  BackColor=ink;ForeColor=Color.White;AutoScaleMode=AutoScaleMode.None;
  StartPosition=FormStartPosition.CenterScreen;AutoScroll=true;AutoScrollMinSize=new Size(800,662);
  ClientSize=new Size(800,666);MinimumSize=new Size(450,420);
  Label title=new Label();Place(title,"SoundLink",72,12,190,50);title.Font=new Font("Segoe UI",21,FontStyle.Bold);
  Place(status,"대기 중",272,20,337,36);status.ForeColor=mint;
  Place(driver,"VB-CABLE 도움말",614,19,164,38);
  driver.Click+=delegate{if(MessageBox.Show("게임 입력은 CABLE Output, Windows 기본 출력은 헤드셋으로 설정하세요. 드라이버가 없으면 앱을 닫고 SoundLink 설치 파일에서 VB-CABLE을 선택하세요. VB-Audio 후원 및 공식 사이트를 열까요?","VB-CABLE",MessageBoxButtons.YesNo)==DialogResult.Yes)Process.Start("https://vb-audio.com/Cable/");};
  Label ytTitle=new Label();Place(ytTitle,"YouTube 링크",40,86,280,26);ytTitle.ForeColor=lav;
  Place(link,"",40,126,427,34);link.AccessibleName="유튜브 영상 주소";link.Font=new Font("Segoe UI",12);
  link.BackColor=Color.FromArgb(49,48,72);link.ForeColor=Color.White;link.BorderStyle=BorderStyle.FixedSingle;
  Button paste=new Button();Place(paste,"붙여넣기",477,121,98,39);paste.BackColor=ink;
  paste.Click+=delegate{try{link.Text=Clipboard.GetText().Trim();link.Focus();}catch{info.Text="Ctrl+V로 링크를 붙여넣어 주세요.";}};
  Place(play,"재생",587,121,83,39);play.BackColor=lav;play.ForeColor=ink;
  Place(stop,"정지",680,121,80,39);stop.BackColor=ink;
  link.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;play.PerformClick();}};
  Label micLabel=new Label(),songLabel=new Label();
  Place(micLabel,"목소리",40,212,140,30);Place(songLabel,"음악",426,212,140,30);
  Place(micNum,"",282,212,90,30);Place(songNum,"",668,212,90,30);
  foreach(Label l in new[]{micNum,songNum}){l.ForeColor=lav;l.Font=new Font("Segoe UI",14,FontStyle.Bold);l.TextAlign=ContentAlignment.MiddleRight;}
  Place(voice,"",36,250,340,36);Place(music,"",422,250,340,36);voice.AccessibleName="마이크 음량";music.AccessibleName="음악 음량";
  foreach(TrackBar t in new[]{voice,music}){t.BackColor=card;t.TickStyle=TickStyle.None;t.Maximum=t==voice?300:100;t.ValueChanged+=delegate{Configure();};}
  Label a=new Label(),b=new Label();Place(a,"마이크 입력",42,301,300,24);Place(b,"최종 믹스  ·  목소리 + 음악",428,301,320,24);
  Place(signal,"",42,338,328,12);Place(result,"",428,338,328,12);
  signal.AccessibleName=a.Text;result.AccessibleName=b.Text;
  Caption("마이크 모드",mode,22,389,370);Caption("송출 중 헤드셋에서 듣기",route,408,389,370);
  mode.Items.AddRange(new object[]{"항상 말하기","음악 감지 시 끄기 · 무음 1.5초 후 복귀","곡이 끝날 때까지 끄기 · 정지 시 복귀","마이크 끄기"});
  mode.SelectedIndex=0;
  route.Items.AddRange(new object[]{"듣지 않기","음악만","목소리 + 음악 (최종 믹스)"});route.SelectedIndex=1;
  Caption("내 마이크",input,22,459,239);Caption("헤드셋",ears,278,459,239);Caption("게임 송출 장치",cable,534,459,244);
  Place(values,"",22,522,756,24);values.ForeColor=Color.PeachPuff;
  voice.Value=100;music.Value=35;mode.SelectedIndexChanged+=delegate{Configure();};route.SelectedIndexChanged+=delegate{Configure();};
  Place(test,"헤드셋으로 테스트",22,555,370,48);Place(power,"게임 송출 시작",408,555,370,48);
  power.BackColor=mint;power.ForeColor=ink;
  Place(info,"",22,608,756,52);info.ForeColor=Color.FromArgb(219,216,240);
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
  Restore();Configure();
  for(int i=0;i<cable.Items.Count;i++)if(cable.Items[i].ToString().StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase)){cable.SelectedIndex=i;break;}
  if(cable.Text.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase))driver.Text="케이블 연결됨 · 도움말";
  info.Text=cable.SelectedIndex<0?"가상 케이블이 없어도 테스트할 수 있어요. 헤드셋을 선택하고 테스트를 눌러 보세요.":"헤드셋을 쓰고 먼저 테스트하세요. SL 입력 장치는 CABLE Output입니다.";
  test.Click+=delegate{if(mix==null){preview=true;StartMix();}else Shutdown();};
  stop.Enabled=false;
  power.Click+=delegate{if(mix==null){preview=false;StartMix();}else Shutdown();};
  play.Click+=delegate{
   if(mix==null){
    if(link.Text.Trim()==""){info.Text="먼저 유튜브 영상 링크를 붙여넣으세요.";return;}
    preview=true;StartMix();if(mix==null)return;
   }
   Play();
  };stop.Click+=delegate{StopSong();};
  FormClosing+=delegate{Save();Shutdown();};
  var clock=new System.Windows.Forms.Timer{Interval=120};
  clock.Tick+=delegate{
   signal.Value=mix==null?0:(int)(100*Math.Sqrt(mix.level/32768.0));
   result.Value=mix==null?0:(int)(100*Math.Sqrt(mix.peak/32768.0));
   status.Text=mix==null?"대기 중":(preview?"테스트 중 · 게임 송출 없음":"케이블 송출 중")+"  /  "+(mix.open?"마이크 켜짐":"음소거");
  };clock.Start();
 }
 bool IsCable(string s){return s.ToLowerInvariant().Contains("cable");}
 void Configure(){
  micNum.Text=voice.Value+"%";songNum.Text=music.Value+"%";
  values.Text=voice.Value>100?"목소리 증폭 중 · 소리가 깨지면 음량을 낮추세요.":"대기 중 재생을 누르면 헤드셋으로만 테스트합니다.";
  if(mix!=null)values.Text=preview?"테스트 중 · 게임에는 소리가 전달되지 않습니다.":"게임 마이크를 CABLE Output으로 설정하세요.";
  if(mix!=null){mix.monitorMode=preview?2:route.SelectedIndex;mix.mode=mode.SelectedIndex;mix.voice=voice.Value;mix.volume=music.Value;}}
 WaveOutEvent Output(int n,IWaveProvider p){
  var o=new WaveOutEvent{DeviceNumber=n,DesiredLatency=100,NumberOfBuffers=4};
  try{o.Init(p);o.Play();return o;}catch{o.Dispose();throw;}
 }
 void StartMix(){
  if(!preview&&!cable.Text.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase)){info.Text="VB-CABLE 설치 후 재부팅하고 앱을 다시 열어 주세요.";return;}
  if(input.SelectedIndex<0||IsCable(input.Text)||(!preview&&!cable.Text.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase))||IsCable(ears.Text)||(preview&&ears.SelectedIndex<1)){
   info.Text="실제 마이크와 헤드셋을 선택하세요. 게임 송출에는 CABLE Input이 필요합니다.";return;
  }
  try{
   mix=new Mixer();Configure();Mixer target=mix;
   record=new WaveInEvent{DeviceNumber=input.SelectedIndex,WaveFormat=mix.WaveFormat,BufferMilliseconds=20};
   record.DataAvailable+=delegate(object s,WaveInEventArgs e){target.mic.AddSamples(e.Buffer,0,e.BytesRecorded);};
   if(!preview)send=Output(cable.SelectedIndex,mix);
   if(preview){listen=Output(ears.SelectedIndex-1,mix);}else if(ears.SelectedIndex>0){
    monitor=new BufferedWaveProvider(mix.WaveFormat){DiscardOnBufferOverflow=true};
    mix.local=monitor;listen=Output(ears.SelectedIndex-1,monitor);
   }
   record.StartRecording();
   input.Enabled=ears.Enabled=cable.Enabled=false;play.Enabled=true;
   power.Enabled=!preview;test.Enabled=preview;route.Enabled=!preview&&ears.SelectedIndex>0;
   if(preview)test.Text="테스트 종료";else power.Text="송출 종료";
   info.Text=preview?"헤드셋에서만 최종 믹스를 듣고 있어요. 말하거나 링크를 넣어 보세요. 끝나면 테스트 종료를 누르세요.":"SL 입력 장치: CABLE Output. 링크를 넣고 재생해 줘.";
  }catch(Exception e){Shutdown();info.Text=e.Message;}
 }
 void Kill(Process p){if(p!=null)try{if(!p.HasExited)p.Kill();}catch{}}
 void StopSong(){
  generation++;Kill(yt);Kill(ff);yt=ff=null;
  if(mix!=null){lock(mix){mix.music.ClearBuffer();mix.linked=false;}}
  if(monitor!=null)monitor.ClearBuffer();
  stop.Enabled=false;info.Text="음악 정지";
 }
 void Shutdown(){
  StopSong();
  if(record!=null){record.Dispose();record=null;}
  if(send!=null){send.Dispose();send=null;}
  if(listen!=null){listen.Dispose();listen=null;}
  monitor=null;mix=null;power.Text="게임 송출 시작";test.Text="헤드셋으로 테스트";power.Enabled=test.Enabled=route.Enabled=true;play.Enabled=true;
  cable.Enabled=input.Enabled=ears.Enabled=true;info.Text="송출 종료";Configure();
 }
 Process Tool(string name,string args,bool inputPipe){
  var p=new Process();
  string full=null;
  foreach(string dir in Environment.GetEnvironmentVariable("PATH").Split(';')){
   try{string location=Path.Combine(dir.Trim().Trim('"'),name);if(Path.IsPathRooted(location)&&File.Exists(location)){full=location;break;}}catch{}
  }
  if(full==null)throw new FileNotFoundException(name);
  p.StartInfo=new ProcessStartInfo(full,args){CreateNoWindow=true,UseShellExecute=false,
   RedirectStandardOutput=true,RedirectStandardInput=inputPipe,RedirectStandardError=true};
  p.Start();return p;
 }
 void Play(){
  Match match=Regex.Match(link.Text.Trim(),@"^https://(?:(?:(?:www|music|m)\.)?youtube\.com/(?:watch\?(?:[^#\s]*&)?v=|shorts/|live/|embed/)|youtu\.be/)([A-Za-z0-9_-]{11})(?:[?&#/].*)?$",RegexOptions.IgnoreCase);
  if(!match.Success){info.Text="유튜브 영상 주소를 확인해 줘.";return;}
  if(mix.linked&&mode.SelectedIndex==2)mix.mode=3;
  StopSong();mix.linked=true;Configure();int id=generation;
  try{
   yt=Tool("yt-dlp.exe","--ignore-config --no-playlist --quiet --no-progress -f bestaudio/best -o - https://www.youtube.com/watch?v="+match.Groups[1].Value,false);
   ff=Tool("ffmpeg.exe","-hide_banner -loglevel error -i pipe:0 -vn -ac 1 -ar 48000 -f s16le pipe:1",true);
   Process y=yt,f=ff;Mixer target=mix;BufferedWaveProvider mon=monitor;
   stop.Enabled=true;info.Text="오디오 불러오는 중…";
   ThreadPool.QueueUserWorkItem(delegate{Pump(id,y,f,target,mon);});
  }catch(Exception e){StopSong();info.Text="설치 프로그램에서 재생 도구를 확인해 주세요. "+e.Message;}
 }
 void Ui(int id,Action a){try{BeginInvoke((Action)delegate{if(generation==id)a();});}catch(InvalidOperationException){}}
 void Pump(int id,Process y,Process f,Mixer target,BufferedWaveProvider mon){
  string error="";bool played=false;
  try{
   y.ErrorDataReceived+=delegate(object o,DataReceivedEventArgs e){if(e.Data!=null&&e.Data.StartsWith("ERROR"))error=e.Data;};
   y.BeginErrorReadLine();f.BeginErrorReadLine();
   ThreadPool.QueueUserWorkItem(delegate{
    try{y.StandardOutput.BaseStream.CopyTo(f.StandardInput.BaseStream);}
    catch(Exception){}finally{try{f.StandardInput.Close();}catch{}}
   });
   var data=new byte[3840];int remain=0;
   while(id==generation){
    int n=f.StandardOutput.BaseStream.Read(data,remain,data.Length-remain);
    if(n==0)break;
    n+=remain;remain=n%2;n-=remain;
    while(id==generation&&target.music.BufferedBytes>19200)Thread.Sleep(10);
    if(id!=generation)return;
    lock(target){
     if(id!=generation)return;
     target.music.AddSamples(data,0,n);
     
    }
    if(remain>0)data[0]=data[n];
    if(!played){played=true;Ui(id,delegate{info.Text="재생 중";});}
   }
   while(id==generation&&target.music.BufferedBytes>0)Thread.Sleep(15);
   if(id==generation){f.WaitForExit();if(f.ExitCode!=0&&error=="")error="오디오 변환 실패";}
  }catch(Exception e){error=e.Message;}
  finally{
   Kill(y);Kill(f);
   Ui(id,delegate{StopSong();info.Text=error!=""?error:(played?"재생 완료":"재생 실패. yt-dlp 업데이트 및 영상 제한을 확인해 줘.");});
   y.Dispose();f.Dispose();
  }
 }
}
