@echo off
setlocal
pushd "%~dp0"

echo ================================================
echo  ModuBlog Macro v2.6.4 Build
echo ================================================
echo Folder: %CD%
echo.

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
    echo [ERROR] .NET Framework 4.x csc.exe not found.
    goto :fail
)
set "CSC=%FW%\csc.exe"
set "WPF=%FW%\WPF"
echo [1/3] Compiler: "%CSC%"

if not exist "%WPF%\UIAutomationClient.dll" (
    echo [ERROR] UIAutomationClient.dll not found in %WPF%
    goto :fail
)
echo [2/3] WPF Ref : "%WPF%"

if not exist "MacroAppV2.cs" ( echo [ERROR] Missing MacroAppV2.cs & goto :fail )
if not exist "MacroCore.cs"  ( echo [ERROR] Missing MacroCore.cs  & goto :fail )
if not exist "WindowsMacro.cs" ( echo [ERROR] Missing WindowsMacro.cs & goto :fail )

echo [3/3] Compiling ModuBlogMacro_v2_6_4.exe ...
"%CSC%" /nologo /target:winexe /out:"ModuBlogMacro_v2_6_4.exe" /codepage:65001 ^
  /reference:System.dll ^
  /reference:System.Core.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /reference:System.Xml.dll ^
  /reference:System.Xml.Linq.dll ^
  /reference:"%WPF%\UIAutomationClient.dll" ^
  /reference:"%WPF%\UIAutomationTypes.dll" ^
  /reference:"%WPF%\WindowsBase.dll" ^
  MacroAppV2.cs MacroCore.cs WindowsMacro.cs

if errorlevel 1 (
    echo.
    echo [ERROR] Build failed. Close any running ModuBlogMacro_v2_6_4.exe and try again.
    goto :fail
)

echo.
echo [SUCCESS] Built: %CD%\ModuBlogMacro_v2_6_4.exe
echo.
popd
pause
exit /b 0

:fail
echo.
popd
pause
exit /b 1
