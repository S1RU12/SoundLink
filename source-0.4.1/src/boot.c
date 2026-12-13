typedef unsigned short W;
typedef unsigned U;
typedef void* H;
extern U GetEnvironmentVariableW(W*,W*,U),CreateDirectoryW(W*,H),SetCurrentDirectoryW(W*),WriteFile(H,H,U,U*,H),CloseHandle(H),GetExitCodeProcess(H,U*),WaitForSingleObject(H,U);
extern H CreateFileW(W*,U,U,H,U,U,H);
extern int CreateProcessW(W*,W*,H,H,int,U,H,W*,H,H),MessageBoxW(H,W*,W*,U);
extern U GetLastError(void),GetFileAttributesW(W*);
extern void ExitProcess(U);
static W dir[4096],compiler[4096],cmd[8192];
static H si[13],pi[3];
static unsigned char src[]={
#include "payload.h"
};
W* add(W*p,const W*s){while(*s)*p++=*s++;*p=0;return p;}
static W detail[8192];
void fail(W *stage,U code){
 W *p=add(add(detail,stage),L"\n오류 코드: 0x");
 for(int i=28;i>=0;i-=4){U n=(code>>i)&15;*p++=n<10?48+n:55+n;}
 *p=0;
 MessageBoxW(0,detail,L"SoundLink 0.4.1",16);
 ExitProcess(1);
}
void start(){
 U n=GetEnvironmentVariableW(L"LOCALAPPDATA",dir,4000);
 if(!n||n>=4000)fail(L"설치 경로 확인 실패",GetLastError());
 add(dir+n,L"\\SoundLink-0.4");
 if(MessageBoxW(0,L"Windows .NET으로 SoundLink 설치를 준비할까요?",L"SoundLink",36)!=6)ExitProcess(0);
 CreateDirectoryW(dir,0);
 if(!SetCurrentDirectoryW(dir))fail(L"설치 폴더 접근 실패",GetLastError());
 H f=CreateFileW(L"Setup.cs",0x40000000,0,0,2,128,0);
 if(f==(H)-1)fail(L"설치 소스 열기 실패",GetLastError());
 U count=0;
 if(!WriteFile(f,src,sizeof(src),&count,0)||count!=sizeof(src))fail(L"설치 소스 저장 실패",GetLastError());
 CloseHandle(f);
 n=GetEnvironmentVariableW(L"SystemRoot",compiler,4000);
 if(!n||n>=4000)fail(L"Windows 경로 확인 실패",GetLastError());
 add(compiler+n,L"\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe");
 if(GetFileAttributesW(compiler)==~0u)add(compiler+n,L"\\Microsoft.NET\\Framework\\v4.0.30319\\csc.exe");
 add(add(add(cmd,L"\""),compiler),L"\" /nologo /target:winexe /codepage:65001 /out:SetupUI.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Setup.cs");
 si[0]=(H)104;
 if(!CreateProcessW(compiler,cmd,0,0,0,0x08000000,0,dir,si,pi))fail(L".NET 컴파일러 실행 실패",GetLastError());
 WaitForSingleObject(pi[0],~0u);
 if(!GetExitCodeProcess(pi[0],&count))fail(L"컴파일 결과 확인 실패",GetLastError());
 if(count)fail(L"설치 화면 컴파일 실패 · 기존 설치 창이 열려 있다면 닫아 주세요.",count);
 add(add(cmd,dir),L"\\SetupUI.exe");
 if(!CreateProcessW(cmd,0,0,0,0,0,0,dir,si,pi))fail(L"설치 화면 실행 실패",GetLastError());
 ExitProcess(0);
}
