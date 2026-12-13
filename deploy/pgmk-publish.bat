@echo off
rem Builds pgmk, the Design view's renderer, and puts it beside Nuvo in the folder dotnet published, with the bundle
rem of fonts it draws with. PupNet runs this after publishing on Windows (DotnetPostPublishOnWindows), with
rem BUILD_APP_BIN set to that folder and BUILD_ARCH to the architecture being packaged. pgmk is built for this
rem machine's architecture only. Set PGMK_SCRATCH_PATH to build somewhere other than PageMake\.build.
setlocal

if "%BUILD_APP_BIN%"=="" (
    echo pgmk-publish.bat: BUILD_APP_BIN isn't set. PupNet sets it to the published app. 1>&2
    exit /b 1
)
if not exist "%BUILD_APP_BIN%\" (
    echo pgmk-publish.bat: %BUILD_APP_BIN% isn't a folder. 1>&2
    exit /b 1
)
where swift >nul 2>&1 || (
    echo pgmk-publish.bat: swift wasn't found. 1>&2
    exit /b 1
)

set "host=%PROCESSOR_ARCHITECTURE%"
if /i "%host%"=="AMD64" set "host=x64"
if /i "%host%"=="ARM64" set "host=arm64"
if not "%BUILD_ARCH%"=="" if /i not "%BUILD_ARCH%"=="%host%" (
    echo pgmk-publish.bat: pgmk can't be built for %BUILD_ARCH% on this %host% machine. Package on a %BUILD_ARCH% machine. 1>&2
    exit /b 1
)

set "pagemake=%~dp0..\PageMake"
set "scratch=%PGMK_SCRATCH_PATH%"
if "%scratch%"=="" set "scratch=%pagemake%\.build\package-Windows"

swift build --package-path "%pagemake%" --scratch-path "%scratch%" -c release --product pgmk || exit /b 1
for /f "delims=" %%b in ('swift build --package-path "%pagemake%" --scratch-path "%scratch%" -c release --product pgmk --show-bin-path') do set "bin=%%b"

copy /y "%bin%\pgmk.exe" "%BUILD_APP_BIN%\pgmk.exe" >nul || exit /b 1
if exist "%BUILD_APP_BIN%\PageMake_PageMake.resources\" rmdir /s /q "%BUILD_APP_BIN%\PageMake_PageMake.resources"
xcopy /e /i /q /y "%bin%\PageMake_PageMake.resources" "%BUILD_APP_BIN%\PageMake_PageMake.resources" >nul || exit /b 1
echo pgmk-publish.bat: pgmk is in %BUILD_APP_BIN%.
