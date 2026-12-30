@echo off
rem Installs the servers and tools of multiple PostgreSQL versions on Windows, in the same directories as the installer.
rem This is much faster than the installers, which can't run at the same time
rem usage: install-windows.bat <version-build>...    e.g. install-windows.bat 17.12-1 18.7-1
setlocal EnableDelayedExpansion

set "root=%ProgramFiles%\PostgreSQL"
rem Git also has programs with these names, which are different
set "curl=%SystemRoot%\System32\curl.exe"
set "tar=%SystemRoot%\System32\tar.exe"

set "versions="
set "urls="
for %%v in (%*) do for /f "delims=." %%m in ("%%v") do (
    if exist "%root%\%%m\bin\postgres.exe" (
        echo %root%\%%m already exists
    ) else (
        set "versions=!versions! %%v"
        set "urls=!urls! https://get.enterprisedb.com/postgresql/postgresql-%%v-windows-x64-binaries.zip"
    )
)
if not defined versions exit /b 0

set "download=%TEMP%\postgresql-%RANDOM%"
mkdir "%download%" || goto error
"%curl%" --fail --fail-early --silent --show-error --location --retry 5 --retry-all-errors ^
    --parallel --output-dir "%download%" --remote-name-all %urls% || goto error

for %%v in (%versions%) do for /f "delims=." %%m in ("%%v") do (
    if not exist "%root%\%%m" mkdir "%root%\%%m" || goto error
    rem Without pgAdmin and the symbols, which are most of it
    "%tar%" -xf "%download%\postgresql-%%v-windows-x64-binaries.zip" -C "%root%\%%m" --strip-components 1 pgsql/bin pgsql/lib pgsql/share || goto error
    echo Installed %%v in %root%\%%m
)
rmdir /s /q "%download%"
exit /b 0

:error
rem In a loop, "exit /b 1" can return 0
exit /b 1
