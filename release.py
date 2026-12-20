"""Build the two Windows ZIPs from an explicit list. Never archive a working directory."""
from pathlib import Path
import hashlib
import json
import os
import re
import subprocess
import zipfile

root = Path(__file__).resolve().parent
version = '1.6.0'
base_model = 'models/ggml-base.bin'
common = ('MeetingText.exe.config', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt',
          'licenses/SharpZipLib.txt', 'licenses/Manrope.txt')


def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def readme(lite):
    ru = 'Lite загрузит выбранную модель при первом использовании.' if lite else 'В архив Portable входит модель Base. Другие модели загружаются по выбору.'
    en = 'Lite downloads your selected model on first use.' if lite else 'Portable includes Base. Other models download on demand.'
    return f"""MeetingText {version} · Windows x64

Русский

Эта версия выпущена без цифровой подписи. Если система защиты выдаёт
предупреждение, остановитесь и оставьте защиту включённой.
Распакуйте ZIP в новую папку с правом записи. Запустите MeetingText.exe.
Требуются .NET Framework 4.8 и Microsoft Visual C++ x64.

{ru}
Перетащите аудио или видео в окно, выберите язык и модель, нажмите
«Расшифровать». Сравните время обработки для Small, Medium и Large V3 Turbo.
Base доступна в меню «Другие модели». Время загрузки учитывается отдельно.
Оценка до запуска приблизительная. В готовом тексте можно сменить модель
и нажать «Расшифровать заново». Старый результат останется в своей папке.
При первом запуске обработки нужен интернет для загрузки
FFmpeg и недостающих компонентов. Готовые части загрузок хранятся
в temp/downloads до завершения загрузки. Условия в THIRD-PARTY-NOTICES.txt.
Запись и расшифровка остаются на компьютере.

В готовой расшифровке нажмите реплику для прослушивания. Перемещайте
указатель по волне, используйте кнопки ±5 секунд и скорость. Поиск по
тексту и именам участников доступен под плеером. Значок карандаша
включает редактирование реплик. Правки автоматически сохраняются в TXT
и SRT. Стрелка отменяет последнюю правку в открытой расшифровке.
Экспорт TXT сохраняет отдельную копию.

Откройте «Словарь» для импорта и экспорта TXT в UTF-8. Укажите по одному
термину на строку или пару «Митинг текст = MeetingText». До 40 строк,
80 знаков в строке и 400 знаков всего. При импорте словарь можно дополнить
или заменить. Нажмите «Сохранить», чтобы применить изменения.
В разделе «О программе» видны версия и проверка обновлений на GitHub.
Еженедельная проверка выключена по умолчанию.

Режим «Авто» начинает с CPU для Base и Small. Для Medium и Large V3 Turbo
он предпочитает первую доступную видеокарту NVIDIA с поддержкой CUDA 12.4
и минимум 4 ГиБ видеопамяти. Если она не подходит, используется CPU.
При необходимости программа предложит скачать пакет CUDA объёмом 685 МБ.
Для работы без этого пакета выберите CPU вручную.

При разделении голосов программа использует несколько потоков CPU.
На компьютерах с шестью и более логическими процессорами анализ голосов
может идти одновременно с распознаванием речи на видеокарте.

После успешной обработки записей от 90 секунд программа сохраняет
в performance.tsv относительное время работы по модели, устройству и режиму
разделения голосов. Когда есть замеры и CPU, и GPU, «Авто» учитывает их
при выборе устройства. Для одного участника анализ голосов пропускается. Чтобы сбросить замеры, закройте программу и удалите
performance.tsv. Файл не содержит имён записей и текста расшифровок.

English

This build is unsigned. Stop if your security software warns you
and leave protection enabled. Extract the ZIP to a new writable folder and
launch MeetingText.exe. Requires .NET Framework 4.8 and Microsoft Visual C++ x64.

{en}
The interface is in Russian. Drop an audio or video file into the window, select the language and model,
then press «Расшифровать» (Transcribe). Compare estimates for Small, Medium
and Large V3 Turbo. Select «Другие модели» (Other models) for Base.
Processing estimates exclude downloads. To create another version, select
a new model and press «Расшифровать заново» (Transcribe again). The earlier
transcript remains in its own folder. The first run requires internet
access to download FFmpeg and missing components. Completed download chunks
are cached in temp/downloads until the download finishes. See
THIRD-PARTY-NOTICES.txt for component terms. Recordings and transcripts
stay on your computer.

Click a transcript cue to play it. Drag the waveform cursor, use the
five-second skip buttons or change playback speed. Search for text or
speaker names below the player. Enable editing with the pencil button.
Edits are saved to TXT and SRT, with undo for the current transcript.
Export TXT saves a separate copy.

Open «Словарь» (Glossary) to import or export UTF-8 TXT. Use one term or
one replacement such as “Meeting text = MeetingText” per line. Limits are
40 lines, 80 characters per line and 400 characters in total. Choose to
merge or replace entries, review the result and press «Сохранить» (Save).
Open «О программе» (About) for the version and GitHub update checks.
Weekly checks are off by default.

Auto starts with CPU for Base and Small. For Medium and Large V3 Turbo
it prefers the first visible NVIDIA GPU if it supports CUDA 12.4 and has
at least 4 GiB of VRAM. Otherwise it uses the CPU. The app asks before
downloading the optional 685 MB CUDA package. Select CPU to skip the package.

Speaker detection uses multiple CPU threads. On computers with at least
six logical processors it can run alongside GPU speech recognition.

Successful recordings of at least 90 seconds contribute timing
ratios to performance.tsv, grouped by model, device and speaker detection
mode. Auto takes these into account once both CPU and GPU timings are
available. Choosing one participant skips speaker detection. Close the app and delete performance.tsv to reset the timings.
The file contains no recording names or transcripts.
""".replace('\n', '\r\n').encode('utf-8-sig')


def package(executable, output):
    pins = json.loads((root / 'release-files.json').read_text(encoding='utf-8'))
    components = (root / 'source/Components.cs').read_text(encoding='utf-8')
    allowed = re.compile(r'bin/(?:whisper-cli\.exe|(?:whisper|ggml(?:-base|-cpu-[a-z0-9]+)?)\.dll)'
                         r'|fonts/MeetingUI-(?:Bold|Regular|Display)\.ttf'
                         r'|models/ggml-base\.bin|licenses/(?:Whisper-model|whisper\.cpp)-LICENSE\.txt')
    for member, expected in pins.items():
        if not allowed.fullmatch(member):
            raise SystemExit('Unexpected member in manifest: ' + member)
        if member.startswith(('bin/', 'fonts/')) and ('{"'+member+'","'+expected+'"}') not in components:
            raise SystemExit('Runtime integrity pin missing: ' + member)
        if digest(root / member) != expected:
            raise SystemExit('Unexpected dependency: ' + member)

    output.mkdir(exist_ok=True)
    results = []
    for edition in ('Lite', 'Portable'):
        lite = edition == 'Lite'
        files = {member: root / member for member in (*common, *pins)}
        if lite:
            del files[base_model]
        files['MeetingText.exe'] = executable
        archive = output / f'MeetingText-{version}-{edition}-win-x64.zip'
        with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=3) as z:
            for member, source in files.items():
                z.write(source, 'MeetingText/' + member)
            z.writestr('MeetingText/README.txt', readme(lite))
        with zipfile.ZipFile(archive) as z:
            if z.namelist() != ['MeetingText/' + m for m in (*files, 'README.txt')]:
                raise SystemExit('Invalid archive contents')
            for member, source in files.items():
                with z.open('MeetingText/' + member) as stream:
                    actual = hashlib.file_digest(stream, 'sha256').hexdigest()
                expected = pins[member] if member in pins else digest(source)
                if actual != expected:
                    raise SystemExit('Bad packaged file: ' + member)
            if z.read('MeetingText/README.txt') != readme(lite):
                raise SystemExit('Invalid README')
        checksum = digest(archive)
        (output / (archive.name + '.sha256')).write_text(checksum + '  ' + archive.name + '\n', encoding='ascii')
        print(archive, archive.stat().st_size, checksum, flush=True)
        results.append((edition, archive))
    return results


def build(output=root / 'dist'):
    output = Path(output).resolve()
    output.mkdir(parents=True, exist_ok=True)
    executable = output / 'MeetingText.exe'
    compiler = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    subprocess.run([str(compiler), '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/utf8output',
        '/out:' + str(executable), '/win32manifest:source\\app.manifest', '/win32icon:source\\app.ico',
        *['/reference:' + str(compiler.parent/'WPF'/lib) for lib in ('PresentationCore.dll', 'WindowsBase.dll')],
        '/reference:System.Runtime.Serialization.dll', 'source\\Transfer.cs', 'source\\Preferences.cs', 'source\\Popup.cs',
        '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Net.Http.dll',
        '/reference:System.IO.Compression.dll', *map(str, sorted((root/'source/SharpZipLib').glob('*.cs'))),
        'source\\Desktop.cs', 'source\\Components.cs', 'source\\Speakers.cs', 'source\\Program.cs',
        'source\\Transcriber.cs', 'source\\Forecast.cs', 'source\\History.cs',
        'source\\Planning.cs', 'source\\Editor.cs', 'source\\ScrollRail.cs'], cwd=root, check=True)
    package(executable, output)


if __name__ == '__main__':
    build()
