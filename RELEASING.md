# Release guide / Подготовка релиза · v1.4.2

## Русский

Используйте чистую копию проекта на Windows x64, Python 3.11+ и компилятор .NET Framework 4.8. Сверьте номер версии в `release.py` с первыми тремя числами версии сборки в `source/Program.cs`. Выполните команды ниже из корня проекта в PowerShell.

~~~powershell
python prepare.py
Invoke-WebRequest https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin -OutFile models/ggml-base.bin
python release.py
.\source\test-speakers.ps1 -Application .\dist\MeetingText.exe
~~~

Сценарий `release.py` проверяет контрольные суммы зависимостей, собирает приложение и создаёт в `dist` два ZIP по списку разрешённых файлов. В Portable входит Whisper Base. Lite загружает выбранную модель при первом использовании. FFmpeg, CUDA и компоненты разделения голосов загружаются отдельно.

1. Распакуйте каждый архив в отдельную папку и проверьте расшифровку короткого диалога, подписи участников и экспорт TXT и SRT. Укажите в описании релиза, подписана ли сборка.
2. Создайте релиз GitHub с тегом `v1.4.2` на проверенном коммите. Прикрепите четыре файла из таблицы ниже. Сохраните точное имя Portable, по нему предыдущие версии проверяют доступность обновления.
3. Проверьте ссылки в обоих README и контрольные суммы опубликованных архивов. GitHub упакует исходный код автоматически. Рабочая папка может содержать личные записи и дополнительные компоненты. Не публикуйте её целиком.

## English

Use a clean project checkout on Windows x64 with Python 3.11+ and the .NET Framework 4.8 compiler. Match the version in `release.py` to the first three parts of the assembly version in `source/Program.cs`. Run the PowerShell commands above from the project root.

The `release.py` script verifies dependency checksums, builds the app and creates two ZIPs in `dist` from an explicit list of files. Portable includes Whisper Base. Lite downloads the selected model on first use. Both editions download FFmpeg, CUDA and speaker analysis components separately as needed.

1. Extract the two archives into separate folders. Test a short two-speaker recording, check speaker labels and verify TXT and SRT output. State whether the build is signed in the release notes.
2. Create a GitHub release tagged `v1.4.2` at the tested commit. Attach the four files listed below. Keep the exact Portable filename so previous versions can detect the update.
3. Verify both READMEs’ download links and the published ZIP checksums. GitHub generates source archives automatically. Keep populated working directories private, as they can contain recordings and separately licensed components.

## Файлы релиза / Release assets

| ZIP | SHA-256 |
| --- | --- |
| `MeetingText-1.4.2-Portable-win-x64.zip` | `MeetingText-1.4.2-Portable-win-x64.zip.sha256` |
| `MeetingText-1.4.2-Lite-win-x64.zip` | `MeetingText-1.4.2-Lite-win-x64.zip.sha256` |
