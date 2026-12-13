"""Fetch pinned components for a local Windows build."""
from pathlib import Path
import hashlib
import shutil
import zipfile
import tarfile
import urllib.request

root = Path(__file__).resolve().parent
cache = root / '.cache'
for folder in [cache, root/'models', root/'bin']:
    folder.mkdir(exist_ok=True)

def fetch(name, url, sha):
    path = cache/name
    if not path.exists():
        print('Downloading', name, flush=True)
        with urllib.request.urlopen(url, timeout=180) as src, path.open('wb') as dst:
            shutil.copyfileobj(src, dst)
    with path.open('rb') as f:
        if hashlib.file_digest(f, 'sha256').hexdigest() != sha.lower():
            raise ValueError(f'Checksum failed for {path}. Check the download and remove the incomplete cache file.')
    return path

def unpack(path, names, dest='bin'):
    remaining = set(names)
    zipped = zipfile.is_zipfile(path)
    with (zipfile.ZipFile(path) if zipped else tarfile.open(path)) as archive:
        for member in (archive.namelist() if zipped else archive.getnames()):
            name = Path(member).name
            if name in remaining:
                with (archive.open(member) if zipped else archive.extractfile(member)) as src, (root/dest/name).open('wb') as dst:
                    shutil.copyfileobj(src, dst)
                remaining.remove(name)
    if remaining:
        raise ValueError(remaining)

base = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/'
unpack(fetch('sherpa.tar.bz2', base+'v1.12.20/sherpa-onnx-v1.12.20-win-x64-shared-no-tts.tar.bz2','C10A095DF39D10D48D97E22D9297EBD3BC12CCA80EC3BE70EB71F7A5B4A2F6C3'),
       ['sherpa-onnx-offline-speaker-diarization.exe','onnxruntime.dll','onnxruntime_providers_shared.dll'])
seg = 'sherpa-onnx-pyannote-segmentation-3-0.tar.bz2'
unpack(fetch(seg,base+'speaker-segmentation-models/'+seg,'24615EE884C897D9D2BA09BB4D30DA6BB1B15E685065962DB5B02E76E4996488'),['model.onnx'],'models')
emb = 'nemo_en_titanet_small.onnx'
shutil.copyfile(fetch(emb,base+'speaker-recongition-models/'+emb,'AD4A1802485D8B34C722D2A9D04249662F2ECE5D28A7A039063CA22F515A789E'),root/'models'/emb)
whisper = fetch('whisper-bin-x64.zip','https://github.com/ggml-org/whisper.cpp/releases/download/b5454/whisper-bin-x64.zip','6ba69e3482d7826214f90a6a9c84ca07782aec1e1d0c6a7c30c994fd5d816ccb')
with zipfile.ZipFile(whisper) as z:
    dlls = [Path(i).name for i in z.namelist() if Path(i).name.startswith('ggml') and i.endswith('.dll')]
unpack(whisper, dlls+['whisper-cli.exe','whisper.dll'])
unpack(fetch('ffmpeg.zip','https://github.com/GyanD/codexffmpeg/releases/download/9.0.2/ffmpeg-9.0.2-essentials_build.zip','60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba'),['ffmpeg.exe'])
# MeetingText downloads and verifies Whisper Base when first used.

