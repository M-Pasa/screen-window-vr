@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "BUILD=FishTankVR\Builds\Classroom-Windows"
set "EXE=%BUILD%\FishTankVR.exe"
set "MODE=%~1"
if defined MODE goto select
echo.
echo   1  Green ArUco on green    [recommended]
echo   2  Black and white markers on white or green
echo   3  Markerless green
echo   4  Laptop inset
echo   5  External monitor with paper markers
echo.
choice /c 12345 /n /m "Select profile [1-5]: "
set "MODE=%errorlevel%"
:select
set "PROFILE="
if "%MODE%"=="1" set "PROFILE=window_laptop_green_aruco.json"
if "%MODE%"=="2" set "PROFILE=window_laptop_fullscreen.json"
if "%MODE%"=="3" set "PROFILE=window_laptop_markerless.json"
if "%MODE%"=="4" set "PROFILE=window_laptop_digital.json"
if "%MODE%"=="5" set "PROFILE=window_config.json"
if not defined PROFILE exit /b 2
for %%F in (camera_main.json %PROFILE%) do (
    if not exist "configs\%%F" (
        echo Missing configs\%%F
        exit /b 1
    )
)
if /i "%~2"=="--check" (
    echo Configuration found: %PROFILE%
    exit /b 0
)
if not exist "%EXE%" (
    echo Build the Windows player first. See README.md.
    goto fail
)
if not exist "%BUILD%\configs" mkdir "%BUILD%\configs"
for %%F in (camera_main.json %PROFILE%) do (
    copy /y "configs\%%F" "%BUILD%\configs\%%F" >nul || goto fail
)
start "" /d "%~dp0%BUILD%" "%~dp0%EXE%" -screen-fullscreen 0 -screen-width 1280 -screen-height 720 --window-profile %PROFILE%
if errorlevel 1 goto fail
exit /b 0
:fail
echo Check the Windows build and the JSON files in configs.
pause
exit /b 1
