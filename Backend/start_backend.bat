@echo off
REM One-click start for Windows. First run creates a virtual environment and installs packages.
cd /d "%~dp0"
if not exist .venv (
    echo Creating virtual environment...
    python -m venv .venv
    call .venv\Scripts\activate.bat
    python -m pip install --upgrade pip
    pip install -r requirements.txt
) else (
    call .venv\Scripts\activate.bat
)
REM Input order of boss_model.onnx: srs (default, best fit on real play) or alphabetical. Check with scripts\check_boss_order.py
if "%BOSS_FEATURE_ORDER%"=="" set BOSS_FEATURE_ORDER=srs
echo boss_model.onnx input order: %BOSS_FEATURE_ORDER%
echo Starting Nexus Arena backend on http://127.0.0.1:8000  (API docs: http://127.0.0.1:8000/docs)
python run_server.py
pause
