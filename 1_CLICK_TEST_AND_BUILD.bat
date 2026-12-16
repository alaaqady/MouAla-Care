@echo off
setlocal
title MouAla Care v9.9.2 - 1-Click Test ^& Build
cd /d "%~dp0"

echo ============================================================================
echo   MouAla Care v9.9.2 (Security Hardened - .NET 10 LTS)
echo   1-Click Restore, Security Tests ^& EXE Build
echo ============================================================================
echo.

where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] .NET SDK is not installed!
    echo Run this command in PowerShell to install .NET 10 SDK:
    echo     winget install Microsoft.DotNet.SDK.10 -e
    echo Then close this window and run 1_CLICK_TEST_AND_BUILD.bat again.
    pause
    exit /b 1
)

dotnet --list-sdks | findstr /r "^10\.0\." >nul 2>&1
if errorlevel 1 (
    echo [ERROR] .NET 10 SDK was not found.
    echo Installing .NET 10 SDK via winget...
    winget install Microsoft.DotNet.SDK.10 -e --accept-package-agreements --accept-source-agreements
    echo.
    echo If .NET 10 SDK finished installing, CLOSE this window and double-click
    echo 1_CLICK_TEST_AND_BUILD.bat again!
    pause
    exit /b 1
)

echo [0/4] Cleaning previous build caches (bin/obj)...
if exist "MouAla_Care_v9.0\bin" rmdir /s /q "MouAla_Care_v9.0\bin"
if exist "MouAla_Care_v9.0\obj" rmdir /s /q "MouAla_Care_v9.0\obj"
if exist "MouAlaCare.Tests\bin" rmdir /s /q "MouAlaCare.Tests\bin"
if exist "MouAlaCare.Tests\obj" rmdir /s /q "MouAlaCare.Tests\obj"

echo [1/4] Restoring NuGet packages...
dotnet restore MouAlaCare.sln
if errorlevel 1 (
    echo [ERROR] dotnet restore failed.
    pause
    exit /b 1
)

echo.
echo [2/4] Running Security ^& Engine xUnit Tests...
dotnet test MouAlaCare.sln -c Release --no-restore --verbosity normal
if errorlevel 1 (
    echo [ERROR] One or more tests failed! Review the output above.
    pause
    exit /b 1
)

echo.
echo [3/4] Building single-file MouAla_Care.exe...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0MouAla_Care_v9.0\BUILD_RELEASE.ps1" -Configuration Release -NoBackup
if errorlevel 1 (
    echo [ERROR] Build failed! Review the output above.
    pause
    exit /b 1
)

echo.
echo [4/4] Copying MouAla_Care.exe to Desktop\MouAla_Care...
set "DEPLOY_DIR=%USERPROFILE%\Desktop\MouAla_Care"
if not exist "%DEPLOY_DIR%" mkdir "%DEPLOY_DIR%"
copy /y "%~dp0MouAla_Care_v9.0\artifacts\publish\MouAla_Care.exe" "%DEPLOY_DIR%\MouAla_Care.exe" >nul

echo.
echo ============================================================================
echo   SUCCESS! MouAla_Care.exe is ready at:
echo   %DEPLOY_DIR%\MouAla_Care.exe
echo ============================================================================
explorer "%DEPLOY_DIR%"
pause
endlocal
