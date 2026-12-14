# MeetingText

**English** · **[Русский](README.md)** · [Third-party notices](THIRD-PARTY-NOTICES.txt)

Turn a meeting recording into a transcript on your Windows PC. Drop in a video, label speakers and copy the text into an AI tool of your choice. Processing runs on the CPU. No account or API key is required.

> **Sample TXT**  
> [00:00:12] Anna: When can we show the prototype?  
> [00:00:16] Ivan: Tuesday afternoon.

## New in 1.3.0

- Choose Быстро (Base), Баланс (Small) or Высокая точность (Medium).
- The animated wave shows estimated progress across stages. Pause the animation independently or minimize the window to stop drawing it.
- Click a timestamp or seek on the player waveform. История reopens previous results. Replay needs the original recording in its original location or a saved WAV.
- Select system, light or dark mode. The choice is stored in theme.txt. Fonts load locally for the app only.

To update, close MeetingText and merge the extracted MeetingText folder into the previous folder. Keep your existing bin, models and results.

## Quick start

The desktop interface is in Russian. The labels below match the buttons in the app.

1. Open **Releases** on the project page. Download **MeetingText-1.3.0-Portable-win-x64.zip** and extract the entire folder to a writable location.
2. Launch **MeetingText.exe**. Drag in an MP4, MKV, MOV, MP3 or WAV file, or use **Выбрать файл** (Choose file).
3. Select **English**, **Русский** (Russian) or **Автоопределение** (Detect language). To add speaker labels, check **Разделять по говорящим** and select **Авто** or a speaker count.
4. Click **Расшифровать** (Transcribe). On first use, allow the app to download the required components from GitHub.
5. Use **Имена участников** (Speaker names) to replace numbered labels. Save before opening another recording. Use **Копировать** (Copy text) or **Открыть папку** (Open output folder).

## Requirements and downloads

Windows 10 version 1803 or later or Windows 11, x64, .NET Framework 4.8, and [Microsoft Visual C++ x64](https://aka.ms/vs/17/release/vc_redist.x64.exe). You may need to install the runtime if it is missing.

| Component | Availability |
| --- | --- |
| Whisper Base and whisper.cpp | Included in the release ZIP |
| FFmpeg, about 115 MB | First transcription |
| Speaker analysis, about 70 MB | First transcription with speaker labels enabled |
| Small, 488 MB or Medium, 1.53 GB | Downloaded from Hugging Face when selected |

Once the required files are present, transcription works offline. To move your setup to another personal PC, copy the folder including **bin** and **models**. Check **Результаты** for private files first. For public sharing use the original release ZIP.

## Output and privacy

Each job gets its own directory. **transcript.txt** contains UTF-8 text with optional speaker labels and timestamps. **transcript.srt** contains subtitles without names. You can also keep **audio.wav**. Allow about 115 MB of temporary storage per hour of audio.

The local history.tsv lists up to 100 input and output paths. The default results folder is also scanned on startup. A temporary WAV in temp is removed when you switch recordings or exit normally. A crash can leave temporary audio behind. Never share a populated app folder publicly.

MeetingText processes recordings locally. You choose whether to share a transcript with another service. Keep private recordings and transcripts out of public issues.

The first audio track is used. Speaker numbers apply to a single recording. Check short replies, overlapping speech, names and technical terms. Long recordings are loaded into memory in full.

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
