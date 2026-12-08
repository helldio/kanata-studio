#!/usr/bin/env python3
"""Copy license files for the packages actually present in the published app."""
import json
import pathlib
import shutil
import sys

repo, publish = map(pathlib.Path, sys.argv[1:])
assets = json.loads((repo / 'src/KanataStudio/obj/project.assets.json').read_text())
deps = json.loads((publish / 'KanataStudio.deps.json').read_text())
notices = publish / 'Third-party notices'
shutil.copytree(repo / 'packaging/windows/notices', notices)
for name, library in deps['libraries'].items():
    if library['type'] not in ('package', 'runtimepack'):
        continue
    package = name.lower().removeprefix('runtimepack.')
    directory = next((pathlib.Path(root) / package for root in assets['packageFolders']
                      if (pathlib.Path(root) / package).is_dir()), None)
    if directory is None:
        raise SystemExit(f'Could not locate restored package {name}')
    for source in directory.iterdir():
        if source.is_file() and source.name.lower().split('.')[0] in (
                'license', 'licence', 'third-party-notices'):
            destination = notices / package.split('/')[0]
            destination.mkdir(exist_ok=True)
            shutil.copy2(source, destination / source.name)
