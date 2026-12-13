# SoundLink 0.4.1 Beta · Source disclosure / 소스 공개

This directory documents the Windows x64 **0.4.1** installer, not 0.5 or later.
No voice clips, training data, private keys or compiled binaries are distributed here.
This is a source disclosure for review, not a security audit or a grant of an open-source license.

## What runs / 실행 순서

1. [src/boot.c](src/boot.c) prompts, writes Setup.cs to %LOCALAPPDATA%/SoundLink-0.4, invokes the Windows .NET Framework compiler and opens SetupUI.exe. The directory name intentionally remains 0.4.
2. [src/Setup.in](src/Setup.in) contains the installer. [src/make.py](src/make.py) substitutes the app source at SOURCE_HERE and embeds the resulting text in the launcher. Setup builds SoundLink.exe locally and optionally creates a desktop shortcut. It may leave build files, logs and downloaded dependencies in that directory.
3. [src/SoundLink.cs](src/SoundLink.cs) contains the mixer, controls, microphone capture, monitoring and YouTube playback. Microphone samples are mixed locally and routed to the selected device. Muting the mix does not release the mic; stop the session to release it. Device and volume preferences are saved in choices.txt. There is no RVC model in this release.

## Downloads and permissions / 외부 의존성

- NuGet: NAudio 1.10.0 when NAudio.dll is absent. No independent package digest check in the installer.
- Optional WinGet installs: yt-dlp.yt-dlp, Gyan.FFmpeg, DenoLand.Deno. Versions are not pinned. These are separate third-party programs. Playback passes the video ID to yt-dlp, which makes network requests, then decodes audio with FFmpeg.
- Optional VB-CABLE from [VB-Audio](https://www.vb-cable.com/), donationware; contributions welcome. The installer downloads Pack46, checks the driver installer signature and publisher, and requests Windows administrator approval. A reboot may be necessary.
- SoundLink does not uninstall those packages. Remove the app directory and shortcut separately from optional packages. Review downloaded components independently.

## Verify without running the installer

Reference signed EXE SHA-256 (not the ZIP):
    93b7c9333442bace102dfe1aed9a738f82369364005c014f7867aaafcb08441d

Run from this folder with Python 3:
    python verify.py /path/to/SoundLink-0.4.1-Beta.zip

This checks the installer in the ZIP, not other ZIP entries. It checks the exact local reference hash and embedded C# text. It does not check publisher trust, third-party packages or behavior at runtime. The reference is self-signed; do not install a root certificate or disable OS protection. The generated application is not signed.

## Optional full rebuild

Use a clean copy on Linux x86-64 with Python 3, GCC 14.2.0 and GNU binutils 2.44 (matching the original environment). Keep LF line endings and UTF-8. No Windows binary needs to run for this comparison.

    sh build.sh
    python3 verify.py /path/to/SoundLink-0.4.1-Beta.zip

build.sh regenerates the USER32 import library from u.def. GNU ld reports missing DLL exports for the definition-only stub; the build uses the import archive, not the dummy DLL. The conversion script is specific to the original compiler and object layout. The comparison accounts for PE build timestamp, checksum, signature table and alignment. A different toolchain may yield a different binary. Signing keys and third-party sources are not included.

## 한국어 요약

설치기는 사용자 PC의 .NET 컴파일러로 앱을 만듭니다. 마이크는 로컬 믹서에서 처리하며, 재생 도구와 가상 케이블은 별도 외부 구성 요소입니다. 마이크 음소거 중에도 장치 접근은 유지되므로 종료하려면 테스트 또는 송출을 중지하세요.
위 검증 명령은 설치 파일을 실행하지 않고 보관본의 EXE 해시와 내장 C# 소스를 비교합니다. 소스 공개나 자체 서명만으로 안전성이 보장되지는 않습니다. 별도 이용허락 조건은 아직 정하지 않았습니다.
