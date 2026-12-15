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
        check(props.get('TargetFramework') == 'net10.0-windows', 'TargetFramework must remain net10.0-windows')
        check(props.get('UseWPF', '').lower() == 'true', 'UseWPF must remain true')
        check(props.get('Version') == '9.8.1', 'Project version does not match 9.8.1')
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
    check('<assemblyIdentity version="9.8.1.0"' in m_txt, 'app.manifest assemblyIdentity version must match 9.8.1.0')

check((ROOT.parent / 'global.json').is_file(), 'global.json SDK policy is missing at solution root')
check((ROOT / 'BUILD_RELEASE.ps1').is_file(), 'BUILD_RELEASE.ps1 is missing')

# Regression guard: the removed local Scan-folder feature must not return.
source_text = '\n'.join(p.read_text(encoding='utf-8-sig') for p in ROOT.rglob('*.cs'))
ui_text = (ROOT / 'MainWindow.Provisioning.cs').read_text(encoding='utf-8-sig')
check('CreateScanFolderOnly' not in source_text, 'Removed CreateScanFolderOnly implementation/reference is still present')
check('SetupAndShareScanFolder' not in source_text and 'UnshareScanFolder' not in source_text,
      'Legacy Scan-folder sharing methods are still present')
check('Create Scan Folder Only' not in ui_text and 'إنشاء مجلد Scan فقط' not in ui_text,
      'Removed Scan-folder button is still present in the UI')


# Regression guard: elevated headless browser PDF export must not return.
check('ExportFullPdfReport' not in source_text, 'Removed ExportFullPdfReport implementation/reference is still present')
check('FindChromiumBrowser' not in source_text, 'Removed FindChromiumBrowser implementation/reference is still present')
check('ExportSystemPdfReportAsync' not in source_text, 'Removed ExportSystemPdfReportAsync reference is still present')

# Regression guards for v9.8.1 hardening.
check('RunCmd(' not in source_text, 'Legacy RunCmd shell interface must not return')
check('RunHidden("' not in source_text, 'Legacy string-argument RunHidden interface must not return')
check('RelaxPointAndPrintPolicy' not in source_text, 'Point-and-Print relaxation must not return')
check("$wg = 'winget'" not in source_text, 'Winget PATH fallback must not return')

print(f'Files checked: {len(cs_files)} C#; {len(xml_files)} XML/XAML/config/manifest')
print(f'Checks run: {checks}')
if errors:
    print('FAILED:')
    for error in errors:
        print(f' - {error}')
    sys.exit(1)
print('PASS: structural source checks completed.')
print('LIMIT: this does not compile C# or execute WPF/Windows APIs.')
