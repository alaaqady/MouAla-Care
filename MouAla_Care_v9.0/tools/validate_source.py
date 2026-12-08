#!/usr/bin/env python3
"""Dependency-free structural checks for MouAla Care source archives."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
errors = []
checks = 0

def check(condition, message):
    global checks
    checks += 1
    if not condition:
        errors.append(message)

project = ROOT / 'MouAlaCare.csproj'
check(project.is_file(), 'MouAlaCare.csproj is missing')
if project.is_file():
    try:
        tree = ET.parse(project)
        root = tree.getroot()
        props = {}
        for group in root.findall('PropertyGroup'):
            for item in group:
                props[item.tag] = item.text or ''
        check(props.get('TargetFramework') == 'net8.0-windows', 'TargetFramework must remain net8.0-windows')
        check(props.get('UseWPF', '').lower() == 'true', 'UseWPF must remain true')
        check(props.get('Version') == '9.3.1', 'Project version does not match 9.3.1')
        check(props.get('RuntimeIdentifier') == 'win-x64', 'Expected win-x64 RuntimeIdentifier')
    except ET.ParseError as exc:
        errors.append(f'Project XML parse failed: {exc}')

xml_files = sorted([*ROOT.rglob('*.xaml'), *ROOT.rglob('*.config'), *ROOT.rglob('*.manifest')])
check(bool(xml_files), 'No XAML/config/manifest files were found')
for path in xml_files:
    if any(part in {'bin', 'obj', 'artifacts'} for part in path.parts):
        continue
    try:
        ET.parse(path)
        checks += 1
    except ET.ParseError as exc:
        errors.append(f'{path.relative_to(ROOT)}: XML parse failed: {exc}')

cs_files = [p for p in ROOT.rglob('*.cs') if not any(x in {'bin','obj','artifacts'} for x in p.parts)]
check(bool(cs_files), 'No C# source files were found')
for path in cs_files:
    try:
        data = path.read_bytes()
        data.decode('utf-8-sig')
        check(len(data) > 0, f'{path.relative_to(ROOT)} is empty')
    except UnicodeDecodeError as exc:
        errors.append(f'{path.relative_to(ROOT)}: invalid UTF-8 source encoding: {exc}')

manifest_path = ROOT / 'app.manifest'
if manifest_path.is_file():
    m_txt = manifest_path.read_text(encoding='utf-8-sig')
    check(m_txt.lstrip().startswith('<?xml version="1.0"'), 'app.manifest XML declaration must use version="1.0"')
    check('<assemblyIdentity version="9.3.1.0"' in m_txt, 'app.manifest assemblyIdentity version must match 9.3.1.0')

check((ROOT / 'global.json').is_file(), 'global.json SDK policy is missing')
check((ROOT / 'BUILD_RELEASE.ps1').is_file(), 'BUILD_RELEASE.ps1 is missing')

print(f'Files checked: {len(cs_files)} C#; {len(xml_files)} XML/XAML/config/manifest')
print(f'Checks run: {checks}')
if errors:
    print('FAILED:')
    for error in errors:
        print(f' - {error}')
    sys.exit(1)
print('PASS: structural source checks completed.')
print('LIMIT: this does not compile C# or execute WPF/Windows APIs.')
