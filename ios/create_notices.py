import importlib.metadata as md
from pathlib import Path
parts = ['BAV iOS backend: pymobiledevice3 11.55.0 (GPL-3.0). Source: https://pypi.org/project/pymobiledevice3/11.55.0/\nBridge source: https://github.com/BeatNiz/BAV/tree/main/ios\nPython: https://www.python.org/downloads/source/\nBundled package notices:\n']
for package in sorted(md.distributions(), key=lambda d:d.metadata['Name']):
    parts.append('\n=== '+package.metadata['Name']+' '+package.version+' ===\n')
    for file in package.files or []:
        if any(k in file.name.lower() for k in ('license','copying','notice')) and ('.dist-info' in str(file) or '.egg-info' in str(file)):
            try: parts.append(package.locate_file(file).read_text(encoding='utf-8',errors='replace'))
            except (OSError,UnicodeError): pass
import pytun_pmd3
parts.append((Path(pytun_pmd3.__file__).parent / 'wintun' / 'LICENSE.txt').read_text(encoding='utf-8'))
import av
parts.append('\n=== FFmpeg ' + av.ffmpeg_version_info + ' (bundled by PyAV) ===\n'
             'Source and build information: https://ffmpeg.org/download.html\n'
             'PyAV source/wheel build: https://github.com/PyAV-Org/PyAV\n'
             'Unmodified shared libraries distributed in the PyAV wheel.\n'
             'Library-reported license: ' + av._core.library_meta['libavcodec']['license'] + '\n'
             'Configuration: ' + av._core.library_meta['libavcodec']['configuration'] + '\n')
parts.append(Path('ios/COPYING.FFmpeg.LGPLv3').read_text(encoding='utf-8'))
Path('ios/THIRD-PARTY-NOTICES.txt').write_text('\n'.join(parts),encoding='utf-8')
