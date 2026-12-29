@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "PY=calibration\.venv\Scripts\python.exe"
if not exist "%PY%" (
    echo Python environment missing. Follow the setup in README.md first.
    pause
    exit /b 1
)
if /i "%~1"=="--check" (
    "%PY%" calibration\show_laptop_markers.py --help
    exit /b
)
if "%~1"=="" (
    "%PY%" calibration\show_laptop_markers.py --green-aruco
) else (
    "%PY%" calibration\show_laptop_markers.py %*
)
if errorlevel 1 (
    pause
    exit /b 1
)
