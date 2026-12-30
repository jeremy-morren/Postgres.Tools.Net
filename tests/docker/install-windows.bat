@echo off
:: Installs the servers and tools of multiple PostgreSQL versions on Windows, in the same directories as the installer.
:: This is much faster than the installers, which can't run at the same time
:: Also installs the extensions of the seed database that don't have to be compiled: TimescaleDB, and pg_partman without its background worker
:: usage: install-windows.bat <version-build>...    e.g. install-windows.bat 17.12-1 18.7-1
setlocal EnableDelayedExpansion

set "root=%ProgramFiles%\PostgreSQL"
:: Git also has programs with these names, which are different
set "curl=%SystemRoot%\System32\curl.exe"
set "tar=%SystemRoot%\System32\tar.exe"

:: TimescaleDB only has builds of this version for PostgreSQL 16 and later
set "timescale=2.32.3"
set "partman=5.5.1"

set "versions="
set "urls="
for %%v in (%*) do for /f "delims=." %%m in ("%%v") do (
    if exist "%root%\%%m\bin\postgres.exe" (
        echo %root%\%%m already exists
    ) else (
        set "versions=!versions! %%v"
        set "urls=!urls! https://get.enterprisedb.com/postgresql/postgresql-%%v-windows-x64-binaries.zip"
        if %%m GEQ 16 set "urls=!urls! https://github.com/timescale/timescaledb/releases/download/%timescale%/timescaledb-postgresql-%%m-windows-amd64.zip"
    )
)
if not defined versions exit /b 0
set "urls=%urls% https://github.com/pgpartman/pg_partman/archive/refs/tags/v%partman%.zip"

set "download=%TEMP%\postgresql-%RANDOM%"
mkdir "%download%" || goto error
"%curl%" --fail --fail-early --silent --show-error --location --retry 5 --retry-all-errors ^
    --parallel --output-dir "%download%" --remote-name-all %urls% || goto error

:: The same as its Makefile does with NO_BGW=1
"%tar%" -xf "%download%\v%partman%.zip" -C "%download%" || goto error
set "partmanSource=%download%\pg_partman-%partman%"
set "partmanScript=%download%\pg_partman--%partman%.sql"
for %%d in (types tables functions procedures) do for %%f in ("%partmanSource%\sql\%%d\*.sql") do type "%%f" >> "%partmanScript%" || goto error

:: Without pgAdmin and the symbols, which are most of the download
for %%v in (%versions%) do for /f "delims=." %%m in ("%%v") do (
    if not exist "%root%\%%m" mkdir "%root%\%%m" || goto error
    "%tar%" -xf "%download%\postgresql-%%v-windows-x64-binaries.zip" -C "%root%\%%m" --strip-components 1 pgsql/bin pgsql/lib pgsql/share || goto error
    copy "%partmanSource%\pg_partman.control" "%root%\%%m\share\extension" > nul || goto error
    copy "%partmanScript%" "%root%\%%m\share\extension" > nul || goto error
    if %%m GEQ 16 (
        "%tar%" -xf "%download%\timescaledb-postgresql-%%m-windows-amd64.zip" -C "%root%\%%m\lib" --strip-components 1 "*.dll" || goto error
        "%tar%" -xf "%download%\timescaledb-postgresql-%%m-windows-amd64.zip" -C "%root%\%%m\share\extension" --strip-components 1 "*.control" "timescaledb/timescaledb--%timescale%.sql" || goto error
    )
    echo Installed %%v in %root%\%%m
)
rmdir /s /q "%download%"
exit /b 0

:error
:: In a loop, "exit /b 1" can return 0
exit /b 1
