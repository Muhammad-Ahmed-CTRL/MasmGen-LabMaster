@echo off
setlocal EnableDelayedExpansion

if "%~1"=="DO_ASM" goto DO_ASM

title MasmGen V3 Focused Logic Verification Tests

echo [1] Building MasmGen V3...
dotnet build -c Release -v:q
if %ERRORLEVEL% neq 0 exit /b %ERRORLEVEL%

set GENERATOR=dotnet bin\Release\net10.0\MasmGen.dll
set OUTDIR=focused_tests
if exist "%OUTDIR%" rmdir /s /q "%OUTDIR%"
mkdir "%OUTDIR%"
mkdir "%OUTDIR%\bin"

echo [2] Generating 10 Focused Scenario Logic Verifications...

set fail_count=0

call :TestScenario 1 i64 "write a 64-bit interactive age group counter program asking for 10 ages" "promptAge ReadInt inc"
call :TestScenario 2 i64 "write a 64-bit structure program to copy string Computer Science into another string" "StringRecord STRUCT stringRec"
call :TestScenario 3 i64 "write a 64-bit arithmetic instruction demo covering 8/16/32/64 bit ops and DIV" "add sub mul div al ax eax rax"
call :TestScenario 4 i32 "write a program with nested loops and counters" "main_outerLoop_1 main_innerLoop_1"
call :TestScenario 5 i64 "write a 64-bit vowel consonant checker asking for input alphabet" "ReadString WriteChar msgCons"
call :TestScenario 6 i64 "write an interactive program that takes 5 marks and computes total using stack procedure" "promptMark ReadInt CalcTotal push rbp"
call :TestScenario 7 i64 "write a 64-bit program using BubbleSort and LinearSearch with array of 8 elements asking for input" "promptNum ReadInt BubbleSortArray SearchArray_found_1"
call :TestScenario 8 i32 "write an interactive 32-bit program sorting and searching 6 array elements with colored output" "promptNum ReadInt BubbleSortArray SetTextColor"
call :TestScenario 9 i64 "write a 64-bit program combining bitwise DI, AX, and RAX operations" "and or xor di ax rax"
call :TestScenario 10 i64 "write a 64-bit stack procedure swap program without missing the actual Swap procedure" "SwapNumbers PROC rbp rsp"

echo.
echo =======================================================
if %fail_count% equ 0 (
    echo ALL FOCUSED LOGIC TESTS PASSED SUCCESSFULLY!
) else (
    echo %fail_count% TESTS FAILED LOGIC VERIFICATION. CHECK LOGS.
    exit /b 1
)

echo.
echo [3] Assembling, Linking, and Running 32-bit and 64-bit focused tests...
cmd /c "call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=x86 -host_arch=x64 >nul && "%~f0" DO_ASM 32"
cmd /c "call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=amd64 -host_arch=x64 >nul && "%~f0" DO_ASM 64"

exit /b 0

:TestScenario
set "id=%~1"
set "arch=%~2"
set "prompt=%~3"
set "keywords=%~4"

echo TEST %id%: [%arch%] %prompt%
%GENERATOR% -%arch% "%prompt%" -o "%OUTDIR%\test%id%.asm" --dep .\dependency >nul
if %ERRORLEVEL% neq 0 (
    echo [ERROR] Generation failed for Test %id%
    set /a fail_count+=1
    goto :eof
)

set "logic_failed=0"
for %%K in (%keywords%) do (
    findstr /C:"%%K" "%OUTDIR%\test%id%.asm" >nul
    if !ERRORLEVEL! neq 0 (
        echo [ERROR] Missing required keyword: "%%K"
        set "logic_failed=1"
    )
)

if "!logic_failed!"=="1" (
    echo [FAIL] Logic verification failed for Test %id%.
    set /a fail_count+=1
) else (
    echo [PASS] Logic verification successful for Test %id%.
)

if "%arch%"=="i32" (
  echo test%id%>> "%OUTDIR%\list32.txt"
) else (
  echo test%id%>> "%OUTDIR%\list64.txt"
)
goto :eof

:DO_ASM
set ROOT=%~dp0
set OUTDIR=%ROOT%focused_tests
if "%~2"=="32" (
    copy /y "%ROOT%dependency\Kernel32_x86.lib" "%ROOT%dependency\Kernel32.lib" >nul
    copy /y "%ROOT%dependency\User32_x86.lib" "%ROOT%dependency\User32.lib" >nul
    set /a gen=0
    set /a asm=0
    set /a lnk=0
    set /a run=0
    if not exist "%OUTDIR%\list32.txt" exit /b 0
    for /f "tokens=*" %%a in (%OUTDIR%\list32.txt) do (
        set /a gen+=1
        ml /nologo /c /coff /Fo"%OUTDIR%\bin\%%a.obj" "%OUTDIR%\%%a.asm" >nul 2>&1
        if not errorlevel 1 (
            set /a asm+=1
            link /nologo /SUBSYSTEM:CONSOLE /SAFESEH:NO /OUT:"%OUTDIR%\bin\%%a.exe" "%OUTDIR%\bin\%%a.obj" >nul 2>&1
            if not errorlevel 1 (
                set /a lnk+=1
                echo a> input.txt
                "%OUTDIR%\bin\%%a.exe" < input.txt >nul 2>&1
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
) else (
    copy /y "%ROOT%dependency\Kernel32_x64.lib" "%ROOT%dependency\Kernel32.lib" >nul
    copy /y "%ROOT%dependency\User32_x64.lib" "%ROOT%dependency\User32.lib" >nul
    set /a gen=0
    set /a asm=0
    set /a lnk=0
    set /a run=0
    if not exist "%OUTDIR%\list64.txt" exit /b 0
    for /f "tokens=*" %%a in (%OUTDIR%\list64.txt) do (
        set /a gen+=1
        ml64 /nologo /c /Fo"%OUTDIR%\bin\%%a.obj" "%OUTDIR%\%%a.asm" >nul 2>&1
        if not errorlevel 1 (
            set /a asm+=1
            link /nologo /SUBSYSTEM:CONSOLE /ENTRY:main /OUT:"%OUTDIR%\bin\%%a.exe" "%OUTDIR%\bin\%%a.obj" >nul 2>&1
            if not errorlevel 1 (
                set /a lnk+=1
                echo a> input.txt
                "%OUTDIR%\bin\%%a.exe" < input.txt >nul 2>&1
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
)
exit /b 0
