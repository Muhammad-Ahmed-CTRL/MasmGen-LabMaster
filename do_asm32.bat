@echo off
setlocal EnableDelayedExpansion
set ROOT=%~dp0
set OUTDIR=%ROOT%lab_master_tests_clean
copy /y "%ROOT%dependency\Kernel32_x86.lib" "%ROOT%dependency\Kernel32.lib" >nul
copy /y "%ROOT%dependency\User32_x86.lib" "%ROOT%dependency\User32.lib" >nul
set /a gen=0
set /a asm=0
set /a lnk=0
set /a run=0
if not exist "%OUTDIR%\list32.txt" exit /b 0
for /f "tokens=*" %%a in (%OUTDIR%\list32.txt) do (
    set /a gen+=1
    ml /nologo /c /coff /Fo"%OUTDIR%\bin32\%%a.obj" "%OUTDIR%\%%a.asm" >nul 2>&1
    if not errorlevel 1 (
        set /a asm+=1
        link /nologo /SUBSYSTEM:CONSOLE /SAFESEH:NO /OUT:"%OUTDIR%\bin32\%%a.exe" "%OUTDIR%\bin32\%%a.obj" >nul 2>&1
        if not errorlevel 1 (
            set /a lnk+=1
            "%OUTDIR%\bin32\%%a.exe" <nul >nul 2>&1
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
echo --- 32-bit STATS ---
echo Generated: !gen!
echo Assembled: !asm!
echo Linked:    !lnk!
echo Executed:  !run!
exit /b 0
