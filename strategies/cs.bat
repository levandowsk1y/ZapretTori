@echo off
chcp 65001 > nul
:: 65001 - UTF-8

cd /d "%~dp0"
echo:

set "BIN=%~dp0..\bin\"
set "LISTS=%~dp0..\lists\"
cd /d "%BIN%" || exit /b 1

set "ZAPRET_LAUNCH="
if not defined ZAPRET_TORI set ZAPRET_LAUNCH=start "zapret: %~n0" /min
%ZAPRET_LAUNCH% "%BIN%winws.exe" --debug=1 --wf-raw-part=@"%LISTS%cs.txt" ^
--filter-udp=10000-65535 --dpi-desync=fake --dpi-desync-repeats=12 --dpi-desync-any-protocol=1 --dpi-desync-fake-unknown-udp="%BIN%quic_initial_dbankcloud_ru.bin"