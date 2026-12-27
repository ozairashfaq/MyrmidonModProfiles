"""Builds the public download: comments are taken out of the window files that are kept inside the exe as text.

python3 tools/release.py <output folder>
"""
import os
import re
import shutil
import subprocess
import sys
import tempfile

source = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'src')
output = os.path.abspath(sys.argv[1])
with tempfile.TemporaryDirectory() as work:
    copy = os.path.join(work, 'pubsrc')
    shutil.copytree(source, copy, ignore=shutil.ignore_patterns('obj', 'bin', 'tests', 'art'))
    for name in ('Main.xaml', 'Theme.xaml'):
        path = os.path.join(copy, name)
        with open(path, encoding='utf-8') as f:
            text = f.read()
        with open(path, 'w', encoding='utf-8') as f:
            f.write(re.sub(r'\s*<!--.*?-->', '', text, flags=re.S))
    subprocess.run(['dotnet', 'build', os.path.join(copy, 'ModProfiles.csproj'), '-c', 'Release', '-o', output], check=True)
