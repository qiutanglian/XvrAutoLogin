@echo off
chcp 65001 >nul
cd /d "%~dp0"

echo ============================================
echo   XVR 自動登入 - 建立免安裝執行檔
echo ============================================
echo.

set HAS_SDK=
for /f %%i in ('dotnet --list-sdks 2^>nul') do set HAS_SDK=1
if not defined HAS_SDK (
    echo [錯誤] 這台電腦沒有安裝 .NET SDK，無法建置。
    echo 請安裝 .NET 8 SDK（只有建置的這台電腦需要）：
    echo https://dotnet.microsoft.com/download/dotnet/8.0
    start "" "https://dotnet.microsoft.com/download/dotnet/8.0"
    pause
    exit /b 1
)

if exist dist rmdir /s /q dist

echo 建置中，第一次執行需要下載套件，請稍候...
echo.
dotnet publish XvrAutoLogin.csproj -c Release -o dist
if errorlevel 1 (
    echo.
    echo [錯誤] 建置失敗，請查看上方訊息。
    pause
    exit /b 1
)

echo.
echo ============================================
echo   完成！檔案位置：dist\XvrAutoLogin.exe
echo   將這個 exe 複製到任何 Windows 電腦即可直接使用
echo ============================================
explorer dist
pause
