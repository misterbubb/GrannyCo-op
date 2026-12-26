@echo off
rem Starts a second copy of the game for testing co-op on one PC. Start the first copy from Steam.
set SteamAppId=962400
set SteamGameId=962400
start "" "%~dp0Granny.exe" -screen-fullscreen 0 -screen-width 1280 -screen-height 720
