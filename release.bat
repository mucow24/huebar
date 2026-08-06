@echo off
REM ---------------------------------------------------------------------------
REM  Build a release package for HueBar.
REM
REM  Double-click this file. It produces ONE self-contained executable in
REM  publish\ named after the commit it was built from, e.g.
REM
REM      publish\HueBar-127c5b1.exe
REM
REM  That file is the whole app. Nothing to unzip, nothing to pre-install: both
REM  .NET 10 and the Windows App Runtime are bundled inside it.
REM
REM  Optional argument selects the architecture (default x64):
REM      release.bat arm64
REM ---------------------------------------------------------------------------

setlocal EnableDelayedExpansion
cd /d "%~dp0"

REM  Validate the architecture argument rather than ignoring it. Silently building x64 for
REM  `release.bat x86` would hand you a package that looks right and targets the wrong machine.
set "RID=win-x64"
set "SUFFIX="
set "ARGOK=1"
if not "%~1"=="" set "ARGOK=0"
if /i "%~1"=="x64"       (set "RID=win-x64"   & set "SUFFIX="       & set "ARGOK=1")
if /i "%~1"=="win-x64"   (set "RID=win-x64"   & set "SUFFIX="       & set "ARGOK=1")
if /i "%~1"=="arm64"     (set "RID=win-arm64" & set "SUFFIX=-arm64" & set "ARGOK=1")
if /i "%~1"=="win-arm64" (set "RID=win-arm64" & set "SUFFIX=-arm64" & set "ARGOK=1")
if "!ARGOK!"=="0" (set "ERR=Unknown argument '%~1'. Use no argument for x64, or 'arm64'." & goto :fail)

where dotnet >nul 2>&1 || (set "ERR=The .NET SDK is not on PATH. Install .NET 10 from https://dotnet.microsoft.com/download/dotnet/10.0" & goto :fail)
where git    >nul 2>&1 || (set "ERR=git is not on PATH, so the commit hash can't be read." & goto :fail)

REM --- Identify the build ----------------------------------------------------
for /f "delims=" %%i in ('git rev-parse --short HEAD 2^>nul') do set "HASH=%%i"
if not defined HASH (set "ERR=Couldn't read a commit hash. Is this a git checkout with at least one commit?" & goto :fail)

REM A package built on top of uncommitted edits isn't really "that commit", so
REM say so in the filename rather than shipping something unreproducible.
set "DIRTY="
for /f "delims=" %%i in ('git status --porcelain 2^>nul') do set "DIRTY=-dirty"

set "STAGE=publish\stage-%RID%"
set "OUT=publish\HueBar-%HASH%%DIRTY%%SUFFIX%.exe"

echo.
echo  Building HueBar %HASH%%DIRTY% for %RID%
echo  =====================================================
echo.

REM --- Gate on the test suite ------------------------------------------------
REM  This repo's policy is that main stays green; don't hand out a package built
REM  from a red tree. Delete this block if you want packaging without the gate.
echo [1/3] Running tests...
call dotnet test HueBar.sln -c Release --nologo
if errorlevel 1 (set "ERR=Tests failed. No package was produced." & goto :fail)

REM --- Publish ---------------------------------------------------------------
REM  PublishSingleFile on WinUI 3 needs EnableMsixTooling: that's what embeds
REM  resources.pri (the Fluent control styles) into the exe instead of leaving
REM  it loose on disk. Without it the publish fails outright.
REM
REM  EnableCompressionInSingleFile takes the exe from 215 MB to 87 MB. Microsoft
REM  warns it costs startup time, but that applies to the default in-memory mode;
REM  the WinAppSDK targets force IncludeAllContentForSelfExtract, which writes the
REM  bundle to disk first, so the smaller file actually measured *faster* here
REM  (~1.5 s warm / ~3.1 s cold, vs ~2.4 s / ~3.4 s uncompressed). Re-measure
REM  before assuming that still holds if the publish settings change.
REM
REM  PublishTrimmed is deliberately NOT set, and must not be added casually. It
REM  would take the exe to ~53 MB, but PublishSingleFile trims far more
REM  aggressively than a folder publish: measured on the shipped artifact, it
REM  strips Microsoft.WinUI.dll from 7 MB to 303 KB and removes every concrete
REM  geometry projection (PathGeometry, GeometryGroup, ...). RoomIconGeometry.For
REM  resolves one by name via XamlBindingHelper.ConvertValue, so every room
REM  submenu would fail at runtime. Nothing catches this at build time and the
REM  Core-only test suite cannot see it.
REM
REM  If you want the size back: root the WinUI assemblies (TrimmerRootAssembly
REM  for Microsoft.WinUI, Microsoft.Windows.SDK.NET, WinRT.Runtime), then click
REM  through the tray menu, room icons and scene activation on the trimmed
REM  artifact against a real bridge before trusting it. See README.
echo.
echo [2/3] Publishing self-contained single-file exe...
if exist "%STAGE%" rmdir /s /q "%STAGE%"
call dotnet publish HueBar\HueBar.csproj -c Release -r %RID% --nologo -v quiet ^
    --self-contained true ^
    -p:WindowsAppSDKSelfContained=true ^
    -p:PublishSingleFile=true ^
    -p:EnableMsixTooling=true ^
    -p:EnableCompressionInSingleFile=true ^
    -o "%STAGE%"
if errorlevel 1 (set "ERR=Publish failed." & goto :fail)
if not exist "%STAGE%\HueBar.exe" (set "ERR=Publish reported success but produced no HueBar.exe." & goto :fail)

REM --- Collect the artifact --------------------------------------------------
REM  Only the exe ships; the staged .pri and .pdb are build residue, and the
REM  .pri in particular is already embedded in the exe.
echo.
echo [3/3] Packaging...
if exist "%OUT%" del /q "%OUT%"
move /y "%STAGE%\HueBar.exe" "%OUT%" >nul
if errorlevel 1 (set "ERR=Couldn't move the exe into publish\." & goto :fail)
rmdir /s /q "%STAGE%"

for %%F in ("%OUT%") do set /a "MB=%%~zF / 1048576"

echo.
echo  =====================================================
echo   Done.  %OUT%  (!MB! MB^)
echo.
echo   That single file is the entire app. Copy it anywhere
echo   and double-click it; no runtimes needed.
echo  =====================================================
echo.
pause
exit /b 0

:fail
REM Don't leave ~200 MB of staged publish output behind after a failed run.
if defined STAGE if exist "%STAGE%" rmdir /s /q "%STAGE%"
echo.
echo  -----------------------------------------------------
echo   BUILD FAILED
echo   !ERR!
echo  -----------------------------------------------------
echo.
pause
exit /b 1
