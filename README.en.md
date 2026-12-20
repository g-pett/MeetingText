<p align="center">
  <img src="docs/media/meetingtext.gif" width="100%" alt="MeetingText · Transcribe meetings on your Windows PC">
</p>

<h3 align="center">Transcribe meetings on your Windows PC</h3>
<p align="center">Drop in an audio or video file, compare processing times across models and get a transcript with timestamps. Run it again to save a separate version.</p>

<p align="center">
  <strong>Windows x64</strong>　·　<a href="https://github.com/g-pett/MeetingText/releases/download/v1.6.0/MeetingText-1.6.0-Portable-win-x64.zip"><strong>↓ Portable</strong></a>　·　<a href="https://github.com/g-pett/MeetingText/releases/download/v1.6.0/MeetingText-1.6.0-Lite-win-x64.zip"><strong>↓ Lite</strong></a><br>
  <a href="https://github.com/g-pett/MeetingText/releases/tag/v1.6.0">v1.6.0</a>　·　<a href="README.md">Русский</a>　·　<b>English</b>
</p>

<p align="center">
  <a href="docs/media/dark.png"><img src="docs/media/dark.png" width="49%" alt="MeetingText — Dark theme"></a>
  <a href="docs/media/light.png"><img src="docs/media/light.png" width="49%" alt="MeetingText — Light theme"></a>
</p>
<p align="center"><sub>Dark and light themes. Click either screenshot to enlarge.</sub></p>

<details>
<summary>More screenshots from 1.6.0 · Processing, transcript, glossary, history and model selection</summary>

<a href="docs/media/processing.png"><img src="docs/media/processing.png" width="49%" alt="Processing"></a>
<a href="docs/media/result.png"><img src="docs/media/result.png" width="49%" alt="Result and rerun"></a>
<a href="docs/media/dark-CreateDictionary.png"><img src="docs/media/dark-CreateDictionary.png" width="49%" alt="Glossary"></a>
<a href="docs/media/versions.png"><img src="docs/media/versions.png" width="49%" alt="Version history"></a>
<a href="docs/media/planning.png"><img src="docs/media/planning.png" width="49%" alt="Model selection"></a>
</details>

## What's new in 1.6.0

- Interactive transcript with hover and active-cue highlighting, click-to-play anywhere on a cue, and smooth waveform seeking.
- Compact player with five-second skips, 0.75–2× playback speed and optional automatic scrolling.
- Search transcript and speaker names, edit cues and undo the latest edit. TXT and SRT update automatically.
- Add multiple glossary corrections directly from the cue editor.
- Vertical history and version lists, themed scrollbars, denser layout and refined processing animation.

## First transcript

Both editions run without an installer or account. **Portable** includes Whisper Base. Choose **Lite** if you plan to use a different model. The first transcription needs an internet connection to download FFmpeg and missing components. The desktop app defaults to **Small**, which both editions download on first use. The interface is in Russian.

1. Extract the entire ZIP into a writable folder and run **MeetingText.exe**.
2. Drop a recording into the window or click **Выбрать файл** (Choose file). Supported formats include WAV, MP3, M4A, FLAC, MP4, MKV and MOV.
3. Under **Язык записи** (Recording language), choose **English**, **Русский** (Russian) or **Автоопределение** (Detect automatically). For speaker labels, enable **Разделять голоса** and leave the count on **Авто** or specify the number of speakers. Enable **Сохранить WAV** to keep an audio copy. Both switches are off by default.
4. Compare the three time estimates. Leave **Устройство** (Device) on **Авто** or choose **CPU** or **GPU**. Click **Расшифровать** (Transcribe) and confirm any required downloads.

## Choosing a model and estimating time

| Mode | Model | Suggested use |
| --- | --- | --- |
| Быстро (Fast) | Small | A first draft or a short recording |
| Баланс (Balanced) | Medium | An interview or a long discussion |
| Детально (Detailed) | Large V3 Turbo | Complex speech or specialized vocabulary |

To use the **Base** model included in Portable, open **Другие модели** (Other models) and choose **Base**. You can switch back to Small through the same menu. Treat the mode names as suggestions. Compare speed and accuracy on your own recordings.

The estimate depends on recording length, model, device and speaker detection. The first range is a rough estimate. Once the app has timings for the selected settings, it uses previous runs on this PC to refine the estimate. If the file duration is unavailable, look for an estimate during processing.

Downloads are separate. Before you start, the app shows the maximum expected download size, including missing components. During processing, it shows the stage, percentage and elapsed time. The remaining time updates as work progresses. If the engine stops reporting progress for a while, **Уточняю оставшееся время…** means the app is waiting for new data.

## How Auto chooses a device

The desktop app defaults to **Auto**. Base and Small start on the CPU. For Medium and Large V3 Turbo, MeetingText checks the first visible NVIDIA GPU. If it has at least 4 GiB of VRAM and a driver that supports CUDA 12.4 or newer, Auto prefers the GPU. Otherwise it selects the CPU. If the CUDA package is missing, you can accept the download or continue on the CPU.

On PCs with at least six logical processors, GPU transcription and CPU speaker detection run concurrently. Selecting one speaker keeps labels and timestamps and skips voice analysis. In **Auto**, a CUDA failure can trigger a CPU retry. File integrity failures stop processing.

MeetingText stores local performance statistics in `performance.tsv` next to the executable. It uses successful runs that produced a transcript from a recording of at least 90 seconds. Once both devices have timings for the same model and speaker detection mode, **Auto** selects the GPU if its expected processing time is more than 5% lower than the CPU’s. When detailed timings and the recording duration are available, the desktop app accounts for engine startup time. Otherwise the comparison uses time per second of audio. Device choice can affect both time and wording. The file contains no recording names or transcripts. Close the app and delete this file to reset timings.

## Review and export

Click a cue to hear it. Drag the waveform cursor, use the five-second skip buttons or change playback speed. Search for text and speaker names below the player. Enable editing with the pencil button and undo the latest edit with the arrow. The editor can add corrections to the glossary. Use **Имена участников** to replace speaker numbers with names. **Экспорт TXT** (Export TXT) saves a separate copy of the automatically saved transcript.

> **Sample TXT**<br>
> [00:00:12] Anna: When can we show the first prototype?<br>
> [00:00:20] Ivan: Tuesday afternoon. By then I’ll have finished the upload screen and tested text export.

## Comparing two transcripts

1. Under **Повторная расшифровка** (Transcribe again), choose another model. You can also change the device or speaker settings.
2. Click **Расшифровать заново** (Run again). The app saves the new result in a separate folder. Canceling a repeat run keeps the previous result available.
3. Click **Все версии** (All versions) to see results for this recording. New entries show the version number, model, device actually used and processing time. Click **Вся история** (Full history) to see the complete list.

If you moved the original recording, locate it when prompted on the next run and confirm the new path in history. For playback from history, keep the recording in its original location or enable **Сохранить WAV** before processing.

Use the theme menu in the upper right to choose **Как в системе** (Follow Windows), **Светлая** (Light) or **Тёмная** (Dark). Your choice is saved in `theme.txt`.

## Glossary and TXT files

Open **Словарь** (Glossary) and enter one term per line. For replacements, use “heard phrase = preferred spelling”. A project glossary might look like this.

~~~text
Anna Wilson
Meeting Text = MeetingText
~~~

- **Импорт TXT** (Import TXT) opens a UTF-8 file. Choose whether to append to the current list or replace it. The app checks the entries and removes duplicate lines regardless of case. Review the result in the editor and click **Сохранить** (Save) to update the active glossary.
- **Экспорт TXT** (Export TXT) saves the current editor contents as a UTF-8 file. Use it to move a project’s glossary to another PC or keep a copy before replacing it.
- Import files up to 4 KiB. The glossary allows up to 40 lines, 80 characters per line and 400 characters in total including separators. Use a single replacement for each term. To turn the glossary off, clear the editor and save.

Replacements apply within a single turn or subtitle line on the next run. Matching ignores case. Hints may affect other words. Terms that cannot pass losslessly through the Windows code page are used for text correction only.

The active glossary is stored in `glossary.txt` next to the executable. Terms passed to the local whisper-cli process as arguments can appear in system logs. Avoid secrets. Models can invent words on non-speech audio. Check the recording.

## About and updates

Open **О программе** (About) to see your version, check GitHub for updates or turn on weekly checks. Automatic checks are off by default. GitHub receives your IP address and the app version during a check. When an update is available, you can open the release page or skip that version. Downloads and installation remain manual.

**Before upgrading**, close the app and back up your previous folder, including `history.tsv`. Extract the ZIP into a new folder. Copy any settings, history or timings you want to keep (`theme.txt`, `history.tsv`, `glossary.txt`, `updates.txt`, `performance.tsv`) and selected weights from **models** if present. Leave earlier results in place because history uses absolute paths. Use the new binaries.

Version 1.5 reads previous history files and upgrades the format when it saves changes. Older versions can skip entries in the new format. If you downgrade, restore the older app’s backup of `history.tsv`.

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

The local `history.tsv` lists up to 100 recent results, including input and output paths, settings and processing times. Versions are grouped by the original file path. Use the trash icon to forget one entry or **Очистить историю** to clear the list. Files remain on disk. The app removes a temporary WAV in `temp` when you switch recordings or exit normally. A crash can leave temporary audio behind. Never share a populated app folder publicly.

The shield beside **Локально на компьютере** (Local processing) indicates that MeetingText processes recordings on your PC. Open **О программе** (About) for details about local processing. You choose whether to share a transcript with another service. Keep private recordings and transcripts out of public issues.

The first audio track is used. Speaker numbers apply to a single recording. Check short replies, overlapping speech, names and technical terms. Long recordings are loaded into memory in full.

## Verifying build 1.6.0

This build is unsigned. Windows may display an unknown publisher warning. Antivirus blocked two separate development test programs. Neither is distributed here. The exact cause is unconfirmed.

Before running, compare your ZIP’s SHA-256 with the checksum for [Portable](https://github.com/g-pett/MeetingText/releases/download/v1.6.0/MeetingText-1.6.0-Portable-win-x64.zip.sha256) or [Lite](https://github.com/g-pett/MeetingText/releases/download/v1.6.0/MeetingText-1.6.0-Lite-win-x64.zip.sha256). Run this command in PowerShell from your download folder. For the smaller archive, replace Portable with Lite.

~~~powershell
Get-FileHash .\MeetingText-1.6.0-Portable-win-x64.zip -Algorithm SHA256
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

Add `--save-audio` to keep the WAV file. CLI runs save output files without creating entries in the desktop app’s history.

[MeetingText MIT license](LICENSE.txt) · [Component terms](THIRD-PARTY-NOTICES.txt) · [Release guide](RELEASING.md) · [Roadmap](docs/ROADMAP.md)
