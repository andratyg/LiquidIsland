@echo off
rem Builds rust\target\release\tyg-rs.exe via Cargo
setlocal
set ROOT=%~dp0

cargo build --release --manifest-path "%ROOT%rust\Cargo.toml" %*
if errorlevel 1 (
  echo Build gagal.
  exit /b 1
)
if not exist "%ROOT%rust\target\release\tyg-rs.exe" (
  echo Binary tidak ditemukan: %ROOT%rust\target\release\tyg-rs.exe
  exit /b 1
)
echo Build OK: %ROOT%rust\target\release\tyg-rs.exe
