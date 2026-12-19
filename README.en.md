<p align="center">
  <img src="docs/media/meetingtext.gif" width="100%" alt="MeetingText · Transcribe meetings on your Windows PC">
</p>

<h3 align="center">Transcribe meetings on your Windows PC</h3>
<p align="center">Drop in a video or audio file. Get a transcript with speaker names and timestamps, check a line against the recording and copy the text into your AI tool.</p>

<p align="center">
  <strong>Windows x64</strong>　·　<a href="https://github.com/g-pett/MeetingText/releases/download/v1.4.2/MeetingText-1.4.2-Portable-win-x64.zip"><strong>↓ Portable · 137.54 MB</strong></a>　·　<a href="https://github.com/g-pett/MeetingText/releases/download/v1.4.2/MeetingText-1.4.2-Lite-win-x64.zip"><strong>↓ Lite · 4.41 MB</strong></a><br>
  <a href="https://github.com/g-pett/MeetingText/releases/tag/v1.4.2">v1.4.2</a>　·　<a href="README.md">Русский</a>　·　<b>English</b>
</p>

<p align="center">
  <a href="docs/media/dark.png"><img src="docs/media/dark.png" width="49%" alt="MeetingText — Dark theme"></a>
  <a href="docs/media/light.png"><img src="docs/media/light.png" width="49%" alt="MeetingText — Light theme"></a>
</p>
<p align="center"><sub>The same sample meeting in dark and light mode. Click either screenshot to enlarge.</sub></p>

## First transcript

**Portable** includes Whisper Base. Choose **Lite** to download only the model you plan to use. Both editions run without an installer or account. The first transcription needs an internet connection to download FFmpeg and missing components. The interface is in Russian.

1. Extract the entire ZIP into a writable folder and run **MeetingText.exe**.
2. Drop a recording into the window or click **Выбрать файл** (Choose file). Supported formats include MP4, MKV, MOV, MP3 and WAV.
3. Choose the language and model. Keep the device on **Авто** (Auto) or select **Процессор · CPU** or **Видеокарта · CUDA**.
4. For speaker labels, enable **Разделять голоса**. Leave the speaker count on **Авто** or select the number of speakers. Click **Расшифровать** (Transcribe).

## How Auto chooses a device

The desktop app defaults to **Auto**. Base and Small start on the CPU. For Medium and Large V3 Turbo, MeetingText checks the first visible NVIDIA GPU. If it has at least 4 GiB of VRAM and a driver that supports CUDA 12.4 or newer, Auto prefers the GPU. Otherwise it selects the CPU. If the CUDA package is missing, you can accept the download or continue on the CPU.

On PCs with at least six logical processors, GPU transcription and CPU speaker detection run concurrently. Selecting one speaker keeps labels and timestamps and skips voice analysis. In **Auto**, a CUDA failure can trigger a CPU retry. File integrity failures stop processing.

On compatible PCs, `performance.tsv` stores processing time per second of audio for successful runs on recordings of at least 90 seconds. Once the same model and speaker detection mode have run on both devices on this PC, **Auto** selects the GPU if its time per second is more than 5% lower. Device choice can affect both time and wording. The file contains no recording names or transcripts. Close the app and delete this file to reset timings.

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

To upgrade, close the app, back up your files and extract the ZIP into a new folder. Copy any settings, history or timings you want to keep (theme.txt, history.tsv, glossary.txt, updates.txt, performance.tsv) and selected weights from **models** if present. Leave earlier results at their original paths for history. Use the new binaries.

## Requirements and downloads

Windows 10 version 1803 or later or Windows 11, x64, .NET Framework 4.8, and [Microsoft Visual C++ x64](https://aka.ms/vs/17/release/vc_redist.x64.exe). You may need to install the runtime if it is missing.

| Component | Availability |
| --- | --- |
| whisper.cpp for CPU | Included in both ZIPs |
| Whisper Base, about 148 MB | Included in Portable. Lite downloads it on first use of Base |
| FFmpeg, about 115 MB | First transcription |
| Speaker analysis, about 70 MB | First use with automatic speaker count or two or more speakers |
| Small 488 MB, Medium 1.53 GB or Large V3 Turbo 1.62 GB | Downloaded from Hugging Face on first use of the selected model |
| NVIDIA CUDA, about 685 MB | Downloaded from GitHub on first use of GPU acceleration |

MeetingText shows download progress, speed and estimated time remaining. If the server supports range requests, the app downloads a file in up to four parts at a time. When you retry an interrupted download, it reuses completed parts in `temp/downloads`.

Once the required files are present, transcription works offline. To move your setup to another personal PC, copy the folder including **bin**, **models** and **cuda** if present. Check **Результаты** for private files first. For public sharing use the original release ZIPs.

## Output and privacy

Each job gets its own directory. **transcript.txt** contains UTF-8 text with optional speaker labels and timestamps. **transcript.srt** contains subtitles without names. You can also keep **audio.wav**. Allow about 115 MB of temporary storage per hour of audio.

The local history.tsv lists up to 100 input and output paths. Previous results are imported on migration. Use the trash icon to forget one entry or «Очистить историю» to clear the list. Files remain on disk. A temporary WAV in temp is removed when you switch recordings or exit normally. A crash can leave temporary audio behind. Never share a populated app folder publicly.

MeetingText processes recordings locally. You choose whether to share a transcript with another service. Keep private recordings and transcripts out of public issues.

The first audio track is used. Speaker numbers apply to a single recording. Check short replies, overlapping speech, names and technical terms. Long recordings are loaded into memory in full.

## Verifying build 1.4.2

This build is unsigned. Windows may display an unknown publisher warning. Antivirus blocked two separate development test programs. Neither is distributed here. The exact cause is unconfirmed.

Before running, compare your ZIP’s SHA-256 with the checksum for [Portable](https://github.com/g-pett/MeetingText/releases/download/v1.4.2/MeetingText-1.4.2-Portable-win-x64.zip.sha256) or [Lite](https://github.com/g-pett/MeetingText/releases/download/v1.4.2/MeetingText-1.4.2-Lite-win-x64.zip.sha256). Run this command in PowerShell from your download folder. For the smaller archive, replace Portable with Lite.

~~~powershell
Get-FileHash .\MeetingText-1.4.2-Portable-win-x64.zip -Algorithm SHA256
~~~

A matching checksum confirms file integrity only. Stop and save the report if antivirus alerts appear. Keep protection enabled.

MeetingText verifies its helper executables, DLLs and selected models before processing. Unexpected DLLs in the application or **bin** folder block processing. GPU acceleration also checks the **cuda** folder. WAV playback uses the built-in .NET Framework media player. Transcription requires no audio output device.

## Build from source

Run these commands in PowerShell from the repository root with Python 3.11 or later.

~~~powershell
python prepare.py
.\source\build.ps1
~~~

The preparation script downloads dependencies from GitHub and verifies SHA-256 checksums. Source builds fetch the selected speech model on first use.

## Command line

~~~powershell
.\MeetingText.exe --transcribe "meeting.mp4" "results" --language en --model large-v3-turbo --speakers auto --auto-device
~~~

The CLI defaults to the CPU and Base. Choose one device flag — `--auto-device`, `--cpu` or `--cuda`. The CLI downloads missing components without a dialog. For a known speaker count, replace `--speakers auto` with `--speakers 2` or another number from 1 to 50. Omit `--speakers` and its value for plain text.

[MeetingText MIT license](LICENSE.txt) · [Component terms](THIRD-PARTY-NOTICES.txt) · [Release guide](RELEASING.md)
