# SoundLink

A lightweight soundboard and real-time microphone mixer for Windows.

## [Download SoundLink 0.9.7 Beta · Windows x64](https://raw.githubusercontent.com/S1RU12/SoundLink/main/downloads/SoundLink-0.9.7-Beta.zip)

ZIP 전체를 풀고 **SoundLink-0.9.7-Setup.exe**를 실행하세요. [한국어 설치 및 사용 안내](source-0.9.7/안내.txt)

Extract the entire archive before running the installer. This beta adds a 160 ms output option and a YouTube buffer indicator. It may take longer to start playback. Windows, live YouTube and in-game playback still need real-world testing.

**ZIP SHA-256:** `39c554936b905cf577dd4dfb83281ade79e2047d74c9173f3af52bbda37f6f50`

재생 중 끊기면 먼저 **설정 → 안정 100 ms**를 사용하세요. 버퍼가 충분한데도 끊기면 테스트와 송출을 종료한 후 **여유 160 ms**를 시도하세요. 버퍼가 바닥나면 홈에서 **유튜브 버퍼 늘리기**를 켜고 다시 재생하세요. 실제 환경에 따라 끊김이 남을 수 있습니다.

## Features
- Six independent sound pads, favorites, playlists and global hotkeys
- Mini player, tray controls, voice effects, ducking and noise gate
- YouTube URL playback
- Real-time microphone mixing
- Automatic microphone muting
- Independent volume controls
- Microphone amplification up to 300%
- Live audio monitoring
- VB-CABLE installation assistance

## Requirements
- Windows 10/11 (64-bit)
- .NET Framework 4.8, FFmpeg for media playback
- YouTube: internet connection, yt-dlp and Deno. Optional preloading makes network requests before playback.
- VB-CABLE for game output; headphones for local testing

## Previous releases
[0.9.6 Beta ZIP](https://raw.githubusercontent.com/S1RU12/SoundLink/main/downloads/SoundLink-0.9.6-Beta.zip) · [0.9.6 source](source-0.9.6/src/) · [GitHub Releases](https://github.com/S1RU12/SoundLink/releases)

## Version
0.9.7 Beta — Experimental

## Developer
시루떡 (S1RU12)

## Notice
The installer and application are self-signed (시루떡), not signed by a publicly trusted authority.
Please respect the voice chat rules of each server.

## Source code · 소스 코드
[0.9.7 Beta: mixer](source-0.9.7/src/SoundLink.cs) · [Installer](source-0.9.7/src/Setup.cs) · [Build instructions](source-0.9.7/src/BUILD.txt)

For source-only builds, place NAudio 1.10.0 (lib/net35/NAudio.dll) in source-0.9.7/ before compiling. The distribution ZIP already includes this dependency and its license.

[0.4.1 Beta: source, build instructions and verification](source-0.4.1/SOURCE.md) · [Mixer](source-0.4.1/src/SoundLink.cs) · [Installer](source-0.4.1/src/Setup.in) · [Launcher](source-0.4.1/src/boot.c)
