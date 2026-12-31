@echo off
chcp 65001 >nul
rem 打包 Windows 單一執行檔，需要 .NET 10 SDK
cd /d "%~dp0"
dotnet publish ToolBox.csproj -c Release -r win-x64 -o dist --nologo || exit /b 1
del /q "dist\*.lib" 2>nul
move /y "dist\ToolBox.exe" "dist\剛好全能工具箱.exe"
echo 完成：dist\剛好全能工具箱.exe
