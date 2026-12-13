# Release guide / Подготовка релиза

## Русский

Собирайте версию из чистого клона на Windows x64 с Python 3.11+. Выполните команды ниже. Сценарий release.py использует компилятор .NET Framework и собирает архив по перечню файлов. Проверяет хеши библиотек, лицензий и модели.

~~~powershell
python prepare.py
Invoke-WebRequest https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin -OutFile models/ggml-base.bin
python release.py
~~~

Проверьте распакованный архив на короткой записи с двумя голосами. В GitHub Releases создайте тег v1.1.1 на проверенном коммите. Добавьте ZIP и файл .sha256 из dist. Исходники GitHub упакует автоматически. Рабочую папку целиком не загружайте. В ней могут быть личные записи и зависимости, права на распространение которых требуют отдельной проверки.

## English

Use a fresh Windows x64 checkout with Python 3.11+ and run the commands above. The release script compiles the app with the .NET Framework compiler, verifies pinned files and packages only the listed files. Test the extracted archive with a short two-speaker clip. Create a GitHub Release tagged v1.1.1 at the tested commit. Attach the ZIP and its .sha256 file from dist. GitHub generates source archives automatically. Keep populated working directories private, as they can contain recordings and separately licensed dependencies.

## v1.1.1

**RU** Локальная расшифровка с разделением голосов для Windows x64. В архив входят Whisper Base и whisper.cpp. Первый запуск требует интернета для загрузки FFmpeg. Компоненты разделения скачиваются при первом использовании функции. Интерфейс на русском.

**EN** Local transcription with optional speaker labels for Windows x64. Whisper Base and whisper.cpp are included. Internet access is required for FFmpeg on first use and for speaker analysis when first enabled. The desktop interface is in Russian.
