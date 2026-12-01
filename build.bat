@echo off
rem TickDesk.exe dosyasini kaynak koddan yeniden derler.
rem Ek kurulum gerekmez: Windows ile gelen .NET Framework 4 derleyicisini kullanir.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4 derleyicisi bulunamadi.
  pause
  exit /b 1
)

tasklist /fi "imagename eq TickDesk.exe" 2>nul | find /i "TickDesk.exe" >nul
if not errorlevel 1 (
  echo TickDesk su an calisiyor. Once tepsi simgesinden Cikis yap, sonra tekrar dene.
  pause
  exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:TickDesk.exe /win32icon:app.ico /resource:app.ico,TickDesk.app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 (
  echo.
  echo Derleme basarisiz.
  pause
  exit /b 1
)

echo TickDesk.exe hazir.
endlocal
