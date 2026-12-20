# Подготовка релиза / Release guide · v1.6.0

## Русский

Используйте чистую копию проекта на Windows x64, Python 3.11+ и компилятор .NET Framework 4.8. Сверьте номер версии в `release.py` с первыми тремя числами версии сборки в `source/Program.cs`. Выполните команды ниже из корня проекта в PowerShell.

~~~powershell
python prepare.py
Invoke-WebRequest https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin -OutFile models/ggml-base.bin
python release.py
.\source\test-speakers.ps1 -Application .\dist\MeetingText.exe
.\source\test-15.ps1 -Application .\dist\MeetingText.exe
~~~

Сценарий `release.py` проверяет контрольные суммы зависимостей, собирает приложение и создаёт в `dist` два ZIP по списку разрешённых файлов. В Portable входит Whisper Base. Lite загружает выбранную модель при первом использовании. FFmpeg, CUDA и компоненты разделения голосов загружаются отдельно.

### Проверки перед публикацией

1. Распакуйте каждый ZIP в новую папку. Проверьте состав архивов и совпадение SHA-256 с файлами из `dist`. Модель Base входит только в Portable. В архивы не должны попасть история, тексты, записи, словари, статистика и тестовые программы.
2. Откройте аудио и видео. Сравните три режима, переключите CPU и «Авто», включите разделение голосов. Проверьте выбор Base через «Другие модели». На совместимом ПК дополнительно проверьте GPU. В журнале испытаний разделяйте фактические замеры, предварительные оценки и непроверенные сценарии.
3. Проверьте загрузку отдельно от обработки. На записи с речью от 90 секунд сравните прогноз до запуска и фактическое время, затем проверьте оценку по предыдущим запускам. Проверьте таймкоды, подписи участников, TXT и SRT.
4. Повторите запуск с другой моделью и проверьте обе версии после перезапуска приложения. Отмените ещё один запуск и откройте прежний результат. Проверьте импорт **копии** старого `history.tsv`, поиск перемещённого исходника и удаление строки истории с сохранением файлов.
5. Импортируйте тестовый TXT в UTF-8 в обоих режимах. Проверьте удаление повторов, ошибку при превышении ограничений, экспорт текста до сохранения и неизменность рабочего словаря после отмены. Сверьте номер версии в разделе «О программе» и убедитесь, что еженедельная проверка по умолчанию выключена.

### Публикация

Создайте релиз GitHub с тегом `v1.6.0` на проверенном коммите. Укажите, подписана ли сборка, и напомните о резервной копии истории перед обновлением. Прикрепите четыре файла из таблицы ниже. Сохраните точное имя Portable, по нему предыдущие версии проверяют доступность обновления.

Проверьте ссылки в обоих README и контрольные суммы опубликованных архивов. GitHub упакует исходный код автоматически. Рабочая папка может содержать личные записи и дополнительные компоненты. Не публикуйте её целиком.

## English

Use a clean project checkout on Windows x64 with Python 3.11+ and the .NET Framework 4.8 compiler. Match the version in `release.py` to the first three parts of the assembly version in `source/Program.cs`. Run the PowerShell commands above from the project root.

The `release.py` script verifies dependency checksums, builds the app and creates two ZIPs in `dist` from an explicit list of files. Portable includes Whisper Base. Lite downloads the selected model on first use. Both editions download FFmpeg, CUDA and speaker analysis components separately as needed.

### Pre-release checks

1. Extract each ZIP into a fresh folder. Check the contents and compare the SHA-256 sums with the files in `dist`. Only Portable should contain Base. Exclude history, transcripts, recordings, glossaries, performance data and test programs.
2. Open audio and video files. Compare all three modes, switch between CPU and **Авто** (Auto), and enable speaker detection. Check Base under **Другие модели** (Other models). Also test GPU on a compatible PC. Distinguish measured results, preliminary estimates and untested scenarios in the test report.
3. Check download and processing progress separately. For a recording with speech lasting at least 90 seconds, compare the initial estimate with the actual time and check the estimate from previous runs. Verify timestamps, speaker labels, TXT and SRT output.
4. Run the same recording with a different model and reopen both versions after restarting the app. Cancel another run and reopen the previous result. Test importing a **copy** of an older `history.tsv`, locating a moved recording and removing a history entry while retaining files.
5. Import a test UTF-8 glossary using both append and replace. Check deduplication, rejection of oversized input, export before saving and the unchanged active glossary after canceling. Verify the version under **О программе** (About) and confirm that weekly checks are off by default.

### Publishing

Create a GitHub release tagged `v1.6.0` at the tested commit. State whether the build is signed and remind users to back up history before updating. Attach the four files below. Keep the exact Portable filename so previous versions can detect the update.

Verify both READMEs’ download links and the published ZIP checksums. GitHub generates source archives automatically. Keep populated working directories private, as they can contain recordings and separately licensed components.

## Файлы релиза / Release assets

| ZIP | SHA-256 |
| --- | --- |
| `MeetingText-1.6.0-Portable-win-x64.zip` | `MeetingText-1.6.0-Portable-win-x64.zip.sha256` |
| `MeetingText-1.6.0-Lite-win-x64.zip` | `MeetingText-1.6.0-Lite-win-x64.zip.sha256` |
