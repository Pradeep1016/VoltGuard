@echo off
setlocal
cd /d "%~dp0"

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo .NET Framework 4 compiler not found.
    exit /b 1
)

"%CSC%" /nologo /optimize /platform:anycpu /target:winexe /out:"VoltGuard.exe" ^
    /win32icon:"assets\voltguard.ico" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Runtime.Serialization.dll ^
    /r:System.Management.dll ^
    "src\AssemblyInfo.cs" ^
    "src\Models.cs" ^
    "src\SettingsStore.cs" ^
    "src\NativeMethods.cs" ^
    "src\BatteryMonitor.cs" ^
    "src\PowerEngine.cs" ^
    "src\ProcessGuard.cs" ^
    "src\Theme.cs" ^
    "src\Controls.cs" ^
    "src\MainForm.cs" ^
    "src\Program.cs"

if errorlevel 1 exit /b 1
echo Built VoltGuard.exe
endlocal
