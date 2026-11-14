@echo off
rem Bấm đúp để chạy Lovespot với AI nội bộ: PostgreSQL, Ollama, backend, mở trang thử API.
rem Thêm tham số: Chay-Lovespot-AI.cmd -Model lovespot-ai   hoặc   Chay-Lovespot-AI.cmd -Stop
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-local-ai.ps1" %*
pause
