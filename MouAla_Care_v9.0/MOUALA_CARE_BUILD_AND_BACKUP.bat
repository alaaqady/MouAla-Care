@echo off
setlocal
title MouAla Care v9.3.1 IT Pro - Build and Source Backup

:: Locate MouAla Care project directory (checks script folder first)
set "PROJ_DIR=%~dp0"
if "%PROJ_DIR:~-1%"=="\" set "PROJ_DIR=%PROJ_DIR:~0,-1%"

if not exist "%PROJ_DIR%\MouAlaCare.csproj" (
    echo [ERROR] Could not find MouAlaCare.csproj!
    echo Checked: %PROJ_DIR%
    pause
    exit /b 1
)

set "CSPROJ=%PROJ_DIR%\MouAlaCare.csproj"
set "PUBLISH_DIR=%PROJ_DIR%\Publish"
set "DEPLOY_DIR=%USERPROFILE%\Desktop\MouAla_Care"
set "BACKUP_TXT=%USERPROFILE%\Desktop\MouAla_Care_FULL_SOURCE.txt"

echo ============================================================================
echo   MouAla Care (v9.3.1 IT Pro - Build ^& Quality Foundation Phase 5) - .NET 8 LTS Build and Backup
echo ============================================================================
echo [INFO] Project: %PROJ_DIR%
echo.

:: Step 1: Clean only generated build output (never force-close a running app)
echo [1/3] Cleaning old bin, obj, and Publish folders...
if exist "%PROJ_DIR%\bin" rmdir /s /q "%PROJ_DIR%\bin"
if exist "%PROJ_DIR%\obj" rmdir /s /q "%PROJ_DIR%\obj"
if exist "%PUBLISH_DIR%" rmdir /s /q "%PUBLISH_DIR%"

:: Step 3: Restore & Publish Self-Contained Single-File EXE (.NET 8 LTS)
echo [2/3] Restoring and publishing MouAla_Care.exe (.NET 8 LTS win-x64)...
dotnet restore "%CSPROJ%" -r win-x64
if errorlevel 1 (
    echo [ERROR] dotnet restore failed! Make sure .NET 8 SDK is installed.
    pause
    exit /b 1
)

dotnet publish "%CSPROJ%" -c Release -r win-x64 --self-contained true -o "%PUBLISH_DIR%" -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false
if errorlevel 1 (
    echo [ERROR] dotnet publish failed! See errors above.
    pause
    exit /b 1
)

:: Step 4: Deploy EXE to Desktop\MouAla_Care and export clean source bundle
echo [3/3] Updating Desktop\MouAla_Care and exporting clean source bundle...
if not exist "%DEPLOY_DIR%" mkdir "%DEPLOY_DIR%"

if exist "%PUBLISH_DIR%\MouAla_Care.exe" (
    copy /y "%PUBLISH_DIR%\MouAla_Care.exe" "%DEPLOY_DIR%\MouAla_Care.exe" >nul
    echo       Updated EXE: %DEPLOY_DIR%\MouAla_Care.exe
) else (
    echo [ERROR] MouAla_Care.exe was not found in %PUBLISH_DIR%
    pause
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$root=$env:PROJ_DIR; $out=$env:BACKUP_TXT; $files=Get-ChildItem -Path $root -Recurse -File -Include *.csproj,*.manifest,*.xaml,*.cs | Where-Object {$_.FullName -notmatch '\\(bin|obj|Publish|\.vs)\\'} | Sort-Object FullName; $sb=New-Object System.Text.StringBuilder; [void]$sb.AppendLine('=== MOUALA CARE (v9.3.1 IT PRO - SMART DIAGNOSTICS PHASE 4) FULL SOURCE BUNDLE ==='); [void]$sb.AppendLine('Exported: '+(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')); [void]$sb.AppendLine('Total Files: '+$files.Count); foreach($f in $files){$rel=$f.FullName.Substring($root.Length).TrimStart('\'); [void]$sb.AppendLine(''); [void]$sb.AppendLine('===================================================================='); [void]$sb.AppendLine('FILE: '+$rel); [void]$sb.AppendLine('===================================================================='); [void]$sb.AppendLine([System.IO.File]::ReadAllText($f.FullName)); }; [System.IO.File]::WriteAllText($out,$sb.ToString(),(New-Object System.Text.UTF8Encoding($false))); Write-Host ('      Exported '+$files.Count+' source files -> '+$out)"

echo.
echo ============================================================================
echo   [SUCCESS] MouAla Care v9.3.1 IT Pro built, deployed, and backed up!
echo   App Folder:    %DEPLOY_DIR%
echo   Source Bundle: %BACKUP_TXT%
echo ============================================================================
echo.

set /p "RUN_NOW=Launch MouAla_Care.exe now? (Y/N): "
if /i "%RUN_NOW%"=="Y" start "" "%DEPLOY_DIR%\MouAla_Care.exe"
pause
endlocal
