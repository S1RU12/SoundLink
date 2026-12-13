# SoundLink

A lightweight soundboard and real-time microphone mixer for Windows.

## [Download SoundLink 0.9.6 Beta · Windows x64](https://raw.githubusercontent.com/S1RU12/SoundLink/main/downloads/SoundLink-0.9.6-Beta.zip)

ZIP 전체를 풀고 **SoundLink-0.9.6-Setup.exe**를 실행하세요. [한국어 설치 및 사용 안내](source-0.9.6/안내.txt)

Extract the entire archive before running the installer. This experimental build adjusts buffering after interruptions and starts preloading earlier when enabled. Windows, live YouTube and in-game playback still need real-world testing.

**ZIP SHA-256:** `0bcbc327191272aa50a2c0b9ae3a4dc04f292617f539ad3780b902011357d3a6`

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
[GitHub Releases](https://github.com/S1RU12/SoundLink/releases)

## Version
0.9.6 Beta — Experimental

## Developer
시루떡 (S1RU12)

## Notice
The installer and application are self-signed (시루떡), not signed by a publicly trusted authority.
Please respect the voice chat rules of each server.

## Source code · 소스 코드
[0.9.6 Beta: mixer](source-0.9.6/src/SoundLink.cs) · [Installer](source-0.9.6/src/Setup.cs) · [Build instructions](source-0.9.6/src/BUILD.txt)

For source-only builds, place NAudio 1.10.0 (lib/net35/NAudio.dll) in source-0.9.6/ before compiling. The distribution ZIP already includes this dependency and its license.

[0.4.1 Beta: source, build instructions and verification](source-0.4.1/SOURCE.md) · [Mixer](source-0.4.1/src/SoundLink.cs) · [Installer](source-0.4.1/src/Setup.in) · [Launcher](source-0.4.1/src/boot.c)
