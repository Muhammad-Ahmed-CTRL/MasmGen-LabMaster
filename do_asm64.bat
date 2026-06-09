@echo off
setlocal EnableDelayedExpansion
set ROOT=%~dp0
set OUTDIR=%ROOT%lab_master_tests_clean
copy /y "%ROOT%dependency\Kernel32_x64.lib" "%ROOT%dependency\Kernel32.lib" >nul
copy /y "%ROOT%dependency\User32_x64.lib" "%ROOT%dependency\User32.lib" >nul
set /a gen=0
set /a asm=0
set /a lnk=0
set /a run=0
if not exist "%OUTDIR%\list64.txt" exit /b 0
for /f "tokens=*" %%a in (%OUTDIR%\list64.txt) do (
    set /a gen+=1
    ml64 /nologo /c /Fo"%OUTDIR%\bin64\%%a.obj" "%OUTDIR%\%%a.asm" >nul 2>&1
    if not errorlevel 1 (
        set /a asm+=1
        link /nologo /SUBSYSTEM:CONSOLE /ENTRY:main /OUT:"%OUTDIR%\bin64\%%a.exe" "%OUTDIR%\bin64\%%a.obj" >nul 2>&1
        if not errorlevel 1 (
            set /a lnk+=1
            "%OUTDIR%\bin64\%%a.exe" <nul >nul 2>&1
            if not errorlevel 1 (
                set /a run+=1
                echo [PASS] %%a
            ) else (
                echo [FAIL-RUN] %%a
            )
        ) else (
            echo [FAIL-LINK] %%a
        )
    ) else (
        echo [FAIL-ASM] %%a
    )
)
echo --- 64-bit STATS ---
echo Generated: !gen!
echo Assembled: !asm!
echo Linked:    !lnk!
echo Executed:  !run!
exit /b 0
