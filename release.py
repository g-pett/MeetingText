"""Build the public ZIP from an explicit list. Never archive a working directory."""
from pathlib import Path
import hashlib
import zipfile
import subprocess, os
import json

root = Path(__file__).resolve().parent
output = root / 'dist'
output.mkdir(exist_ok=True)
name = 'MeetingText-1.4.0-Portable-win-x64.zip'
pins = json.loads((root / 'release-files.json').read_text(encoding='utf-8'))
files = ['MeetingText.exe', 'MeetingText.exe.config', 'LICENSE.txt', 'README.md',
         'README.en.md', 'THIRD-PARTY-NOTICES.txt', 'licenses/SharpZipLib.txt','licenses/Manrope.txt', *pins]

def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

for member, expected in pins.items():
    if member.startswith(('bin/', 'fonts/')) and ('{"'+member+'","'+expected+'"}') not in (root/'source/Components.cs').read_text('utf-8'):
        raise SystemExit('Runtime integrity pin missing: '+member)
    if digest(root / member) != expected:
        raise SystemExit('Unexpected dependency: ' + member)

compiler = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
subprocess.run([str(compiler),'/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output',
    '/out:MeetingText.exe','/win32manifest:source\\app.manifest','/win32icon:source\\app.ico',
    *['/reference:'+str(compiler.parent/'WPF'/lib) for lib in ('PresentationCore.dll','WindowsBase.dll')],
    '/reference:System.Runtime.Serialization.dll','source\\Preferences.cs','source\\Popup.cs',
    '/reference:System.Windows.Forms.dll' ,'/reference:System.Drawing.dll','/reference:System.Net.Http.dll','/reference:System.IO.Compression.dll', *map(str,sorted((root/'source/SharpZipLib').glob('*.cs'))),
    'source\\Desktop.cs','source\\Components.cs','source\\Speakers.cs','source\\Program.cs','source\\Transcriber.cs'],cwd=root,check=True)
archive = output/name
with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=3) as z:
    for member in files:
        z.write(root/member,'MeetingText/'+member)
with zipfile.ZipFile(archive) as z:
    if z.testzip() or set(z.namelist()) != {'MeetingText/'+m for m in files}:
        raise SystemExit('Invalid archive')
(output/(name+'.sha256')).write_text(digest(archive)+'  '+name+'\n',encoding='ascii')
print(archive, archive.stat().st_size)
