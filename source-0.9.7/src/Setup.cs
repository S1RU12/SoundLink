using System;
using System.Windows.Forms;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Runtime.InteropServices;
class Setup:Form {

 Button go=new Button(),start=new Button();
 CheckBox tools=new CheckBox(),shortcut=new CheckBox();
 Label msg=new Label();
 static readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SoundLink-0.9");
 string app=Path.Combine(folder,"SoundLink.exe");
 [STAThread] static void Main(){Application.EnableVisualStyles();Application.Run(new Setup());}
 void Item(Control c,string t,int y,int h){c.SetBounds(24,y,480,h);c.Text=t;Controls.Add(c);}
 CheckBox vb=new CheckBox(),migrate=new CheckBox();
 static readonly string previous=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SoundLink-0.8");
 readonly string[] settings={"choices.txt","tracks.tsv"};
 bool CanImport(){
  foreach(string file in settings)
   if(File.Exists(Path.Combine(previous,file))&&!File.Exists(Path.Combine(folder,file)))return true;
  return false;
 }
 readonly ProgressBar progress=new ProgressBar();

 [DllImport("winmm.dll",ExactSpelling=true)]static extern uint waveOutGetNumDevs();
 [DllImport("winmm.dll",ExactSpelling=true)]static extern uint waveInGetNumDevs();
 [DllImport("winmm.dll",ExactSpelling=true)]static extern uint waveOutGetDevCapsW(UIntPtr id,IntPtr caps,uint len);
 [DllImport("winmm.dll",ExactSpelling=true)]static extern uint waveInGetDevCapsW(UIntPtr id,IntPtr caps,uint len);
 static bool Cable(bool output){
  IntPtr p=Marshal.AllocHGlobal(84);
  try{
   for(uint i=0;i<(output?waveOutGetNumDevs():waveInGetNumDevs());i++){
    uint ok=output?waveOutGetDevCapsW((UIntPtr)i,p,84):waveInGetDevCapsW((UIntPtr)i,p,80);
    if(ok==0){
     string name=Marshal.PtrToStringUni(IntPtr.Add(p,8),32).TrimEnd('\0');
     if(name.StartsWith(output?"CABLE Input":"CABLE Output",StringComparison.OrdinalIgnoreCase))return true;
    }
   }
   return false;
  }finally{Marshal.FreeHGlobal(p);}
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct FileInfoW {public uint size;[MarshalAs(UnmanagedType.LPWStr)]public string path;public IntPtr file,subject;}
 [StructLayout(LayoutKind.Sequential)]
 struct Trust {public uint size;public IntPtr policy,sip;public uint ui,rev,choice;public IntPtr info;public uint action;public IntPtr state,url;public uint flags,context;public IntPtr signature;}
 [DllImport("wintrust.dll",ExactSpelling=true)]static extern int WinVerifyTrust(IntPtr hwnd,ref Guid policy,ref Trust data);
 static bool Signed(string path){
  FileInfoW f=new FileInfoW{size=(uint)Marshal.SizeOf(typeof(FileInfoW)),path=path};
  IntPtr ptr=Marshal.AllocHGlobal((int)f.size);
  Marshal.StructureToPtr(f,ptr,false);
  try{
   Guid id=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
   Trust t=new Trust{size=(uint)Marshal.SizeOf(typeof(Trust)),ui=2,choice=1,info=ptr};
   if(WinVerifyTrust(new IntPtr(-1),ref id,ref t)!=0)return false;
   var cert=System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path);
   return System.Text.RegularExpressions.Regex.IsMatch(cert.Subject,@"VB[ -]?Audio|Vincent Burel|Burel Vincent",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  }finally{Marshal.DestroyStructure(ptr,typeof(FileInfoW));Marshal.FreeHGlobal(ptr);}
 }
 string Driver(){
  bool a=Cable(true),b=Cable(false);
  if(a&&b)return "VB-CABLE 연결 확인 완료.";
  if(a||b)return "케이블 한쪽이 비활성 상태입니다. 재부팅 후 장치를 확인하세요.";
  string path=Path.Combine(Path.GetTempPath(),"SoundLink-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(path);
  try{
   Say("VB-Audio에서 VB-CABLE을 내려받는 중…");
   string zip=Path.Combine(path,"vb.zip");
   using(WebClient w=new WebClient())w.DownloadFile("https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip",zip);
   ZipFile.ExtractToDirectory(zip,path);
   string[] files=Directory.GetFiles(path,"VBCABLE_Setup_x64.exe",SearchOption.AllDirectories);
   if(files.Length!=1||!Signed(files[0]))return "공식 설치 파일 또는 서명을 확인하지 못해 중단했습니다. 공식 사이트를 이용하세요.";
   Say("Windows 승인 창과 VB-CABLE 설치 창을 확인하세요. Install Driver가 보이면 선택하세요.");
   using(Process p=Process.Start(new ProcessStartInfo(files[0]){WorkingDirectory=Path.GetDirectoryName(files[0]),UseShellExecute=true,Verb="runas"})){
    p.WaitForExit();
   }
   return Cable(true)&&Cable(false)?"VB-CABLE 감지됨. 재부팅 후 사용하세요.":"드라이버 설치 미확인. 재부팅 후 다시 확인하세요.";
  }catch(Exception e){return "VB-CABLE 설치 미완료: "+e.Message;}
  finally{try{Directory.Delete(path,true);}catch{}}
 }
 Setup(){
  Font=new Font("Malgun Gothic",10);ClientSize=new Size(530,596);StartPosition=FormStartPosition.CenterScreen;Text="SoundLink 설치  ·  0.9.7";
  BackColor=Color.FromArgb(18,18,30);ForeColor=Color.White;AutoScroll=true;
  Label title=new Label();Item(title,"SoundLink",20,48);title.Font=new Font("Segoe UI",22,FontStyle.Bold);title.ForeColor=Color.FromArgb(191,177,255);
  RefreshPath();var need=new System.Collections.Generic.List<string>();
  foreach(string n in new[]{"ffmpeg","yt-dlp","deno"})if(!Has(n))need.Add(n);
  Item(new Label(),need.Count==0?"음악 재생 도구를 모두 찾았어요.":"찾지 못한 재생 도구: "+String.Join(", ",need.ToArray())+"\r\n로컬 파일은 FFmpeg만 필요해요.",78,55);
  Item(tools,"유튜브 재생 도구 설치  ·  yt-dlp, FFmpeg, Deno",137,30);tools.Enabled=tools.Checked=need.Count>0;
  bool detected=Cable(true)&&Cable(false);
  Item(vb,detected?"VB-CABLE 연결됨 · 재설치하지 않음":"VB-CABLE 드라이버 설치  ·  관리자 승인 및 재부팅 필요",175,32);
  vb.Enabled=!detected;vb.Checked=!detected;
  LinkLabel site=new LinkLabel();Item(site,"VB-Audio의 무료 후원형 소프트웨어  ·  www.vb-cable.com  /  후원하기",214,38);
  site.LinkColor=Color.LightSkyBlue;site.LinkClicked+=delegate{Process.Start("https://vb-audio.com/Cable/");};
  Item(shortcut,"바탕 화면 바로 가기 만들기",255,30);shortcut.Checked=true;
  Item(migrate,"0.8 설정과 목록 가져오기 · 기존 0.9 파일은 유지",291,32);
  migrate.Enabled=migrate.Checked=CanImport();
  Item(progress,"",329,7);
  Item(go,"선택 항목 설치",351,46);Item(start,"SoundLink 열기",351,46);start.Visible=false;
  foreach(Button b in new[]{go,start}){b.FlatStyle=FlatStyle.Flat;b.BackColor=Color.FromArgb(191,177,255);b.ForeColor=Color.Black;}
  Item(msg,"게임에는 VB-CABLE이 필요합니다. 헤드셋 테스트만 하려면 드라이버 없이 설치할 수 있어요.",407,177);
  go.Click+=delegate{
   if(tools.Checked&&MessageBox.Show("없는 재생 도구를 WinGet으로 설치합니다. 각 패키지와 원본의 사용 조건에 동의하며 설치할까요? Windows 승인 창이 나타날 수 있습니다.","재생 도구 설치",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   bool add=tools.Checked,icon=shortcut.Checked,driver=vb.Checked,transfer=migrate.Checked;vb.Enabled=migrate.Enabled=false;
   progress.Style=ProgressBarStyle.Marquee;
   go.Enabled=tools.Enabled=shortcut.Enabled=false;
   ThreadPool.QueueUserWorkItem(delegate{Install(add,icon,driver,transfer);});
  };
  start.Click+=delegate{try{Process.Start(app);Close();}catch(Exception e){msg.Text=e.Message;}};
  FormClosing+=delegate(object s,FormClosingEventArgs e){if(!go.Enabled&&!start.Visible)e.Cancel=true;};
 }
 void Say(string t){Invoke((Action)delegate{msg.Text=t;});}
 int Run(string file,string args){
  var si=new ProcessStartInfo(file,args){CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=folder,RedirectStandardOutput=true};
  using(Process p=Process.Start(si)){
   var read=p.StandardOutput.ReadToEndAsync();
   if(!p.WaitForExit(300000)){
    try{p.Kill();}catch{}
    return -1;
   }
   string log=read.Wait(3000)?read.Result:"WinGet log unavailable";
   if(p.ExitCode!=0)File.WriteAllText("install-log.txt",log);
   return p.ExitCode;
  }
 }
 void RefreshPath(){
  string paths=Environment.GetEnvironmentVariable("Path",EnvironmentVariableTarget.Machine)+";"+Environment.GetEnvironmentVariable("Path",EnvironmentVariableTarget.User);
  Environment.SetEnvironmentVariable("PATH",Environment.ExpandEnvironmentVariables(paths));
 }
 bool Has(string name){
  foreach(string dir in Environment.GetEnvironmentVariable("PATH").Split(';')){
   try{if(File.Exists(Path.Combine(dir.Trim().Trim('"'),name+".exe")))return true;}catch{}
  }return false;
 }
 void Install(bool add,bool icon,bool driver,bool transfer){
  try{
   Directory.CreateDirectory(folder);Environment.CurrentDirectory=folder;
   Say("오디오 구성 요소 준비 중…");
   ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
   foreach(string name in new[]{"SoundLink.exe","NAudio.dll","NAudio-license.txt"}){
    string origin=Path.Combine(Application.StartupPath,name);
    if(!File.Exists(origin))throw new Exception("압축을 모두 풀어 주세요. 누락: "+name);
    if(!String.Equals(origin,Path.Combine(folder,name),StringComparison.OrdinalIgnoreCase))
     File.Copy(origin,Path.Combine(folder,name),true);
   }
   string note="";
   if(transfer)try{
    int total=0;
    foreach(string file in settings){
     string src=Path.Combine(previous,file),dst=Path.Combine(folder,file);
     if(File.Exists(src)&&!File.Exists(dst)){File.Copy(src,dst,false);total++;}
    }
    if(total>0)note+="0.8 파일 "+total+"개 가져옴. ";
   }catch{note+="설정 복사 미완료. ";}
   if(icon)try{
    Type t=Type.GetTypeFromProgID("WScript.Shell");
    dynamic shell=Activator.CreateInstance(t);
    dynamic sc=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"SoundLink.lnk"));
    sc.TargetPath=app;sc.WorkingDirectory=folder;sc.Save();
   }catch{note+="바로 가기 생성 실패. ";}
   string[] names={"yt-dlp","ffmpeg","deno"},ids={"yt-dlp.yt-dlp","Gyan.FFmpeg","DenoLand.Deno"};
   RefreshPath();
   for(int i=0;i<3;i++){
    if(Has(names[i]))continue;
    if(add)try{
     Say(names[i]+" 설치 중… 잠시 기다려 주세요.");
     Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps\winget.exe"),"install --source winget --exact --id "+ids[i]+" --silent --disable-interactivity --accept-package-agreements --accept-source-agreements");
     RefreshPath();
    }catch{}
    if(!Has(names[i]))note+=names[i]+" 미확인. ";
   }
   string cableStatus=driver?Driver():"";
   if(!Has("ffmpeg"))note+="파일 재생 전 FFmpeg를 설치하세요. ";
   if(add&&!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps\winget.exe")))note+="Windows 앱 설치 관리자를 확인하세요. ";
   Say("SoundLink 설치 완료. "+note+"\r\n"+cableStatus+"\r\n"+folder);
   Invoke((Action)delegate{progress.Style=ProgressBarStyle.Blocks;progress.Value=100;go.Visible=false;start.Visible=true;});
  }catch(Exception e){Say("설치 실패: "+e.Message);Invoke((Action)delegate{progress.Style=ProgressBarStyle.Blocks;progress.Value=0;migrate.Enabled=CanImport();go.Enabled=tools.Enabled=shortcut.Enabled=true;vb.Enabled=!(Cable(true)&&Cable(false));});}
 }
}
