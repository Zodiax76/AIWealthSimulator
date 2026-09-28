@echo off
rem One-time set-up for AI Wealth Simulator, safe to run again: creates the SQL Server database if SQL Server
rem is installed and the database is not there yet, and downloads the local AI models (it asks first).
"%~dp0AIWealthSimulator.exe" --setup %*
pause
