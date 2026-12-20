#!/usr/bin/env python3
"""Dependency-free structural, XML, encoding, delimiter & regression checks for MouAla Care."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
REPO = ROOT.parent
errors = []
checks = 0

VALID_CS_ESCAPES = set('\'"\\0abfnrtvuxUe')


def check_cs_delimiters(text):
    stack = []
    i = 0
    n = len(text)
    line = 1
    while i < n:
        c = text[i]
        if c == '\n':
            line += 1
            i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '/':
            while i < n and text[i] != '\n':
                i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '*':
            i += 2
            while i + 1 < n and not (text[i] == '*' and text[i + 1] == '/'):
                if text[i] == '\n':
                    line += 1
                i += 1
            i += 2
            continue
        if c == "'":
            i += 1
            while i < n:
                if text[i] == '\\':
                    i += 2
                    continue
                if text[i] == "'":
                    i += 1
                    break
                i += 1
            continue
        if (c == '@' and i + 1 < n and text[i + 1] == '"') or \
           (c == '$' and i + 2 < n and text[i + 1] == '@' and text[i + 2] == '"') or \
           (c == '@' and i + 2 < n and text[i + 1] == '$' and text[i + 2] == '"'):
            i += 3 if (c == '$' or (i + 1 < n and text[i + 1] == '$')) else 2
            while i < n:
                if text[i] == '\n':
                    line += 1
                if text[i] == '"':
                    if i + 1 < n and text[i + 1] == '"':
                        i += 2
                        continue
                    i += 1
                    break
                i += 1
            continue
        if c == '"' or (c == '$' and i + 1 < n and text[i + 1] == '"'):
            is_interp = (c == '$')
            i += 2 if is_interp else 1
            interp_depth = 0
            while i < n:
                if text[i] == '\n':
                    line += 1
                if is_interp and text[i] == '{':
                    if i + 1 < n and text[i + 1] == '{':
                        i += 2
                        continue
                    interp_depth += 1
                    i += 1
                    continue
                if is_interp and text[i] == '}':
                    if i + 1 < n and text[i + 1] == '}':
                        i += 2
                        continue
                    if interp_depth > 0:
                        interp_depth -= 1
                    i += 1
                    continue
                if interp_depth == 0:
                    if text[i] == '\\':
                        i += 2
                        continue
                    if text[i] == '"':
                        i += 1
                        break
                else:
                    if text[i] == '"':
                        i += 1
                        while i < n:
                            if text[i] == '\\':
                                i += 2
                                continue
                            if text[i] == '"':
                                i += 1
                                break
                            i += 1
                        continue
                i += 1
            continue
        if c in '({[':
            stack.append((c, line))
        elif c in ')}]':
            pairs = {')': '(', '}': '{', ']': '['}
            if not stack or stack[-1][0] != pairs[c]:
                return f"line {line}: unexpected '{c}'"
            stack.pop()
        i += 1
    if stack:
        return f"unclosed '{stack[-1][0]}' from line {stack[-1][1]}"
    return None


def check_cs_strings(text):
    i = 0
    n = len(text)
    line = 1
    while i < n:
        c = text[i]
        if c == '\n':
            line += 1
            i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '/':
            while i < n and text[i] != '\n':
                i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '*':
            i += 2
            while i + 1 < n and not (text[i] == '*' and text[i + 1] == '/'):
                if text[i] == '\n':
                    line += 1
                i += 1
            i += 2
            continue
        if c == "'":
            start_line = line
            i += 1
            while i < n:
                if text[i] == '\n':
                    return f"line {start_line}: newline in char literal"
                if text[i] == '\\':
                    if i + 1 < n and text[i + 1] not in VALID_CS_ESCAPES:
                        return f"line {line}: unrecognized escape \\{text[i + 1]}"
                    i += 2
                    continue
                if text[i] == "'":
                    i += 1
                    break
                i += 1
            continue
        if (c == '@' and i + 1 < n and text[i + 1] == '"') or \
           (c == '$' and i + 2 < n and text[i + 1] == '@' and text[i + 2] == '"') or \
           (c == '@' and i + 2 < n and text[i + 1] == '$' and text[i + 2] == '"'):
            i += 3 if (c == '$' or (i + 1 < n and text[i + 1] == '$')) else 2
            while i < n:
                if text[i] == '\n':
                    line += 1
                if text[i] == '"':
                    if i + 1 < n and text[i + 1] == '"':
                        i += 2
                        continue
                    i += 1
                    break
                i += 1
            continue
        if c == '"' or (c == '$' and i + 1 < n and text[i + 1] == '"'):
            is_interp = (c == '$')
            start_line = line
            i += 2 if is_interp else 1
            interp_depth = 0
            while i < n:
                ch = text[i]
                if ch == '\n':
                    return f"line {start_line}: newline in non-verbatim string literal"
                if is_interp and ch == '{':
                    if i + 1 < n and text[i + 1] == '{':
                        i += 2
                        continue
                    interp_depth += 1
                    i += 1
                    continue
                if is_interp and ch == '}':
                    if i + 1 < n and text[i + 1] == '}':
                        i += 2
                        continue
                    if interp_depth > 0:
                        interp_depth -= 1
                    i += 1
                    continue
                if interp_depth == 0:
                    if ch == '\\':
                        if i + 1 < n and text[i + 1] not in VALID_CS_ESCAPES:
                            return f"line {line}: unrecognized escape \\{text[i + 1]}"
                        i += 2
                        continue
                    if ch == '"':
                        i += 1
                        break
                else:
                    if ch == '@' and i + 1 < n and text[i + 1] == '"':
                        i += 2
                        while i < n:
                            if text[i] == '"':
                                if i + 1 < n and text[i + 1] == '"':
                                    i += 2
                                    continue
                                i += 1
                                break
                            i += 1
                        continue
                    if ch == '"':
                        i += 1
                        while i < n:
                            if text[i] == '\n':
                                return f"line {line}: newline in nested interpolated string"
                            if text[i] == '\\':
                                if i + 1 < n and text[i + 1] not in VALID_CS_ESCAPES:
                                    return f"line {line}: unrecognized escape \\{text[i + 1]} in nested string"
                                i += 2
                                continue
                            if text[i] == '"':
                                i += 1
                                break
                            i += 1
                        continue
                i += 1
            continue
        i += 1
    return None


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
        proj_ver = (props.get('Version') or '').strip()
        check(bool(proj_ver), 'Project <Version> must be defined in MouAlaCare.csproj')
        check(props.get('RuntimeIdentifier') == 'win-x64', 'Expected win-x64 RuntimeIdentifier')
    except ET.ParseError as exc:
        errors.append(f'Project XML parse failed: {exc}')

xml_files = sorted([*REPO.rglob('*.csproj'), *REPO.rglob('*.xaml'), *REPO.rglob('*.config'), *REPO.rglob('*.manifest')])
check(bool(xml_files), 'No XML/XAML/csproj/manifest files were found')
for path in xml_files:
    if any(part in {'bin', 'obj', 'artifacts'} for part in path.parts):
        continue
    try:
        ET.parse(path)
        checks += 1
    except ET.ParseError as exc:
        errors.append(f'{path.relative_to(REPO)}: XML parse failed: {exc}')

cs_files = [p for p in REPO.rglob('*.cs') if not any(x in {'bin', 'obj', 'artifacts'} for x in p.parts)]
check(bool(cs_files), 'No C# source files were found')
for path in cs_files:
    try:
        data = path.read_bytes()
        decoded = data.decode('utf-8-sig')
        check(len(data) > 0, f'{path.relative_to(REPO)} is empty')
        delim_err = check_cs_delimiters(decoded)
        check(delim_err is None, f'{path.relative_to(REPO)}: syntax delimiter error ({delim_err})')
        str_err = check_cs_strings(decoded)
        check(str_err is None, f'{path.relative_to(REPO)}: string/escape syntax error ({str_err})')
        if 'using System.Management;' in decoded and 'using System.IO;' in decoded:
            check('new EnumerationOptions' not in decoded, f'{path.relative_to(REPO)}: qualify System.IO.EnumerationOptions to avoid CS0104 with System.Management')
    except UnicodeDecodeError as exc:
        errors.append(f'{path.relative_to(REPO)}: invalid UTF-8 source encoding: {exc}')

for bat_path in REPO.rglob('*.bat'):
    bat_raw = bat_path.read_bytes()
    check(not bat_raw.startswith(b'\xef\xbb\xbf'), f'{bat_path.relative_to(REPO)}: .bat file must not have a UTF-8 BOM')

for text_path in [*cs_files, *xml_files, *REPO.rglob('*.ps1'), *REPO.rglob('*.bat')]:
    if any(part in {'bin', 'obj', 'artifacts'} for part in text_path.parts):
        continue
    raw_bytes = text_path.read_bytes()
    bad_ctrl = [b for b in raw_bytes if b < 0x20 and b not in (0x09, 0x0A, 0x0D)]
    check(not bad_ctrl, f'{text_path.relative_to(REPO)}: contains invalid control characters {[hex(x) for x in bad_ctrl]}')

manifest_path = ROOT / 'app.manifest'
if manifest_path.is_file():
    m_txt = manifest_path.read_text(encoding='utf-8-sig')
    check(m_txt.lstrip().startswith('<?xml version="1.0"'), 'app.manifest XML declaration must use version="1.0"')
    expected_ver = proj_ver
    check(f'<assemblyIdentity version="{expected_ver}.0"' in m_txt, f'app.manifest assemblyIdentity version must match {expected_ver}.0')
    # Cross-file version & README command hygiene checks
    se_txt = (ROOT / 'Services' / 'SystemEngine.cs').read_text(encoding='utf-8-sig')
    check(f': "{expected_ver}";' in se_txt, f'SystemEngine.cs AppVersion fallback must match {expected_ver}')
    wb_txt = (ROOT / 'Services' / 'WingetBootstrapService.cs').read_text(encoding='utf-8-sig')
    check(f'MouAlaCare-WingetBootstrap/{expected_ver}' in wb_txt, f'WingetBootstrapService User-Agent must match {expected_ver}')
    br_txt = (ROOT / 'BUILD_RELEASE.ps1').read_text(encoding='utf-8-sig')
    check(expected_ver in br_txt, f'BUILD_RELEASE.ps1 must reference {expected_ver}')
    repo_root = ROOT.parent
    bat_p = repo_root / '1_CLICK_TEST_AND_BUILD.bat'
    if bat_p.exists():
        check(f'v{expected_ver}' in bat_p.read_text(encoding='utf-8-sig'), f'1_CLICK_TEST_AND_BUILD.bat must reference v{expected_ver}')
    readme_p = repo_root / 'README.md'
    if readme_p.exists():
        rb = readme_p.read_bytes()
        check(b'\x0b' not in rb and b'\x0c' not in rb, 'README.md must not contain control characters (0x0B/0x0C)')
        check(b'validate_source.py' in rb, 'README.md must contain intact validate_source.py path')
    check('level="requireAdministrator"' in m_txt, 'Single-EXE app.manifest must specify requireAdministrator')

check((REPO / 'global.json').is_file(), 'global.json SDK policy is missing at solution root')
check((ROOT / 'BUILD_RELEASE.ps1').is_file(), 'BUILD_RELEASE.ps1 is missing')

# Regression guards across production source files
prod_cs_files = [p for p in cs_files if 'MouAlaCare.Tests' not in p.parts]
source_text = '\n'.join(p.read_text(encoding='utf-8-sig') for p in prod_cs_files)
ui_text = (ROOT / 'MainWindow.Provisioning.cs').read_text(encoding='utf-8-sig')

# Removed features must not return
check(not (ROOT / 'MainWindow.Vpn.cs').exists(), 'Removed MainWindow.Vpn.cs must not return')
check(not (ROOT / 'Services' / 'VpnEngine.cs').exists(), 'Removed VpnEngine.cs must not return')
check('VpnEngine' not in source_text and 'BuildVpnPage' not in source_text, 'Removed VPN references must not return')
check('CreateScanFolderOnly' not in source_text, 'Removed CreateScanFolderOnly must not return')
check('SetupAndShareScanFolder' not in source_text and 'UnshareScanFolder' not in source_text, 'Legacy Scan-folder methods must not return')
check('Create Scan Folder Only' not in ui_text and 'إنشاء مجلد Scan فقط' not in ui_text, 'Removed Scan-folder button must not return')
check('ExportFullPdfReport' not in source_text and 'FindChromiumBrowser' not in source_text, 'Removed elevated PDF browser export must not return')
check('RunCmd(' not in source_text and 'RunHidden("' not in source_text, 'Legacy shell interfaces must not return')
check('RelaxPointAndPrintPolicy' not in source_text, 'Point-and-Print relaxation must not return')
check("$wg = 'winget'" not in source_text, 'Winget PATH fallback must not return')
check('GetStartupApps' not in source_text and 'GetTopProcesses' not in source_text and 'FixPrinterSharingRpcSafe' not in source_text,
      'Removed dead code methods must not return')

# Hardening & Portable Mode invariants
check('IsSafeCleanupPath(' in source_text, 'Strict cleanup path allowlist must remain present')
check('ApplyAndVerifyProtectedDirectoryAcl(appRoot' in source_text, 'ProgramData root ACL enforcement must remain present')
check('IsPortableModeEnabled(' in source_text, 'Portable Mode (portable.flag) support must remain present')
check('RunWingetImportFromValidatedJson(' in source_text, 'Protected Winget JSON staging must remain present')
check('WingetBootstrapService' in source_text and 'IsAllowedDownloadUri(' in source_text, 'Hardened Winget bootstrapper must remain present')
check('TryTerminateConnectionProcess(' in source_text, 'Protected process termination guard must remain present')
check('"https://"' not in (ROOT / 'Services' / 'SystemEngine.ProcessRunner.cs').read_text(encoding='utf-8-sig'), 'Unused https:// shell URI prefix must not return')
check('"winget install --id' not in (ROOT / 'WingetCatalogWindow.xaml.cs').read_text(encoding='utf-8-sig'), 'Bare winget PATH call in runas fallback must not return')

print(f'Files checked: {len(cs_files)} C#; {len(xml_files)} XML/XAML/csproj/manifest')
print(f'Checks run: {checks}')
if errors:
    print('FAILED:')
    for error in errors:
        print(f' - {error}')
    sys.exit(1)
print('PASS: structural source checks completed.')
print('LIMIT: this does not compile C# or execute WPF/Windows APIs.')
