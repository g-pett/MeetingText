<p align="center">
  <img src="docs/media/meetingtext.gif" width="100%" alt="MeetingText · Transcribe meetings on your Windows PC">
</p>

<h3 align="center">Transcribe meetings on your Windows PC</h3>
<p align="center">Drop in a video or audio file. Get a transcript with speaker names and timestamps, check a line against the recording and copy the text into your AI tool.</p>

<p align="center">
  <a href="https://github.com/g-pett/MeetingText/releases/download/v1.4.0/MeetingText-1.4.0-Portable-win-x64.zip"><strong>↓ Download for Windows x64　·　Portable ZIP</strong></a>
 　·　<a href="https://github.com/g-pett/MeetingText/releases/latest">v1.4.0</a>　·　<a href="README.md">Русский</a>　·　<b>English</b>
</p>

<p align="center">
  <a href="docs/media/dark.png"><img src="docs/media/dark.png" width="49%" alt="MeetingText — Dark theme"></a>
  <a href="docs/media/light.png"><img src="docs/media/light.png" width="49%" alt="MeetingText — Light theme"></a>
</p>
<p align="center"><sub>The same sample meeting in dark and light mode. Click either screenshot to enlarge.</sub></p>

## First transcript

The app interface is in Russian. The labels below match the controls in the screenshots.

1. Extract the entire ZIP into a writable folder and run **MeetingText.exe**. No installer or account is required.
2. Drop a recording into the window or click **Выбрать файл** (Choose file). Supported formats include MP4, MKV, MOV, MP3 and WAV.
3. Choose your language and quality. **Быстро** (Fast, Base) is included. Small, Medium and **Large V3 Turbo** are optional downloads.
4. For speaker labels, enable **Разделять голоса**. Leave the count on **Авто** or select the number of speakers. Click **Расшифровать** (Transcribe).

The first transcription needs an internet connection to download FFmpeg and any selected components. Your recording is processed locally on the CPU.

## Review and export

Click a timestamp beside a speaker name to hear that line, or seek on the waveform. Use **Имена участников** to replace speaker numbers with names. Then click **Копировать** (Copy) or **Открыть папку** (Open folder).

> **Sample TXT**<br>
> [00:00:12] Anna: When can we show the first prototype?<br>
> [00:00:20] Ivan: Tuesday afternoon. By then I’ll have finished the upload screen and tested text export.

- **История** (History) reopens previous results. Keep the original file at its previous location or enable **Сохранить WAV** before transcription to replay the audio later.
- **Анимация** (Animation) pauses the wave and particles while transcription continues. Minimizing the window also stops the animation.
- **Theme** controls in the upper right let you follow Windows or select light or dark mode. Your choice is saved in theme.txt.

## Glossary and updates

Open **Словарь** and enter one term per line. Use “Meeting Text = MeetingText” to replace a phrase within one turn or subtitle line on the next run. Matching ignores case. Hints may affect other words. Terms that cannot pass losslessly through the Windows code page are used for text correction only. Clear and save to turn it off.

The local glossary.txt file and process arguments can expose terms to local diagnostics. Avoid secrets. Models can invent words on non-speech audio. Check the recording.

**Обновления** checks GitHub manually or weekly if enabled. Automatic checks are off by default. GitHub receives the IP and app version. Click the new version to view the release in your browser, defer or skip it. Downloads and installation remain manual.

To upgrade from 1.3.0, close the app, back up your files and extract the ZIP into a new folder. Copy theme.txt, history.tsv, glossary.txt, updates.txt and selected weights from models if present. Leave earlier results at their original paths for history. Use the new binaries. Missing components download again on first use.

## Requirements and downloads

Windows 10 version 1803 or later or Windows 11, x64, .NET Framework 4.8, and [Microsoft Visual C++ x64](https://aka.ms/vs/17/release/vc_redist.x64.exe). You may need to install the runtime if it is missing.

| Component | Availability |
| --- | --- |
| Whisper Base and whisper.cpp | Included in the release ZIP |
| FFmpeg, about 115 MB | First transcription |
| Speaker analysis, about 70 MB | First transcription with speaker labels enabled |
| Small 488 MB, Medium 1.53 GB or Large V3 Turbo 1.62 GB | Downloaded from Hugging Face when selected |

Once the required files are present, transcription works offline. To move your setup to another personal PC, copy the folder including **bin** and **models**. Check **Результаты** for private files first. For public sharing use the original release ZIP.

## Output and privacy

Each job gets its own directory. **transcript.txt** contains UTF-8 text with optional speaker labels and timestamps. **transcript.srt** contains subtitles without names. You can also keep **audio.wav**. Allow about 115 MB of temporary storage per hour of audio.

The local history.tsv lists up to 100 input and output paths. Previous results are imported on migration. Use the trash icon to forget one entry or «Очистить историю» to clear the list. Files remain on disk. A temporary WAV in temp is removed when you switch recordings or exit normally. A crash can leave temporary audio behind. Never share a populated app folder publicly.

MeetingText processes recordings locally. You choose whether to share a transcript with another service. Keep private recordings and transcripts out of public issues.

The first audio track is used. Speaker numbers apply to a single recording. Check short replies, overlapping speech, names and technical terms. Long recordings are loaded into memory in full.

## Verifying build 1.4.0

This build is unsigned. Windows may display an unknown publisher warning. Antivirus blocked two separate development test programs. Neither is distributed here. The exact cause is unconfirmed.

Extract to a separate folder. Compare the archive SHA-256 with the release checksum before running. Stop and save the report if antivirus alerts appear. Keep protection enabled. A matching checksum confirms file integrity only.

MeetingText verifies its helper executables, DLLs and selected models before processing. Unexpected DLLs in the application or bin folder block processing. WAV playback uses the built-in .NET Framework media player. Transcription requires no audio output device.

## Build from source

Run these commands in PowerShell from the repository root with Python 3.11 or later.

~~~powershell
python prepare.py
.\source\build.ps1
~~~

The preparation script downloads dependencies from GitHub and verifies SHA256 checksums. Source builds fetch the selected speech model on first use. For CLI transcription replace auto with a speaker count or omit --speakers and its value for plain text.

~~~powershell
.\MeetingText.exe --transcribe "meeting.mp4" "results" --language en --speakers auto
~~~

[MeetingText MIT license](LICENSE.txt) · [Component terms](THIRD-PARTY-NOTICES.txt) · [Release guide](RELEASING.md)
