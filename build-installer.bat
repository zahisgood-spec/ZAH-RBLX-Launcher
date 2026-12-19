@echo off
setlocal
cd /d "%~dp0"
rem 版本號以 csproj 為準,避免兩邊不一致
set VER=
for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "([xml](Get-Content 'RobloxMultiLauncher\RobloxMultiLauncher.csproj' -Raw)).Project.PropertyGroup.Version ^| Where-Object { $_ }"`) do set VER=%%v
if "%VER%"=="" set VER=1.3.0

echo [1/2] Publishing app...
dotnet publish RobloxMultiLauncher\RobloxMultiLauncher.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
if errorlevel 1 goto fail

echo [2/2] Building installer...
set ISCC="%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist %ISCC% set ISCC="%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not exist %ISCC% (
  echo Inno Setup 6 not found. Install it from https://jrsoftware.org/isdl.php
  goto fail
)
%ISCC% /DAppVersion=%VER% installer\setup.iss
if errorlevel 1 goto fail

echo.
echo Done: installer-output\RBLX-Multi-Launcher-Setup-v%VER%.exe
pause
exit /b 0
:fail
echo Build failed.
pause
exit /b 1
