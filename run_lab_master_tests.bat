@echo off
setlocal

set ROOT=%~dp0
set RUNDIR=%TEMP%\MasmGenLabMasterRunner
if exist "%RUNDIR%" rmdir /s /q "%RUNDIR%"
mkdir "%RUNDIR%"

copy /y "%ROOT%Program.cs" "%RUNDIR%\Program.cs" >nul
dotnet new console --framework net10.0 --force --output "%RUNDIR%" >nul
copy /y "%ROOT%Program.cs" "%RUNDIR%\Program.cs" >nul
dotnet build "%RUNDIR%" -v:q
if errorlevel 1 exit /b 1

set OUTDIR=%ROOT%lab_master_tests
if exist "%OUTDIR%" rmdir /s /q "%OUTDIR%"
mkdir "%OUTDIR%"
mkdir "%OUTDIR%\bin32"
mkdir "%OUTDIR%\bin64"

call :GEN 01_StudentResult i32 "student marks system with array total average grade procedure" || exit /b 1
call :GEN 02_ArrayStats i32 "complete array statistics program input array of 5 elements calculate sum average maximum minimum" || exit /b 1
call :GEN 03_Calculator i32 "menu driven calculator program using procedures add subtract multiply divide modulo read two numbers" || exit /b 1
call :GEN 04_BubbleSort i32 "bubble sort program input array of 5 elements use nested loops compare swap values sort ascending" || exit /b 1
call :GEN 05_LinearSearch i32 "linear search program input array of 5 elements ask search key find element using loop" || exit /b 1
call :GEN 06_ReverseArray i32 "reverse array program input array of 6 elements reverse array in place using esi edi pointers" || exit /b 1
call :GEN 07_MultiplicationTable i32 "multiplication table program ask user for number and print table from 1 to 10" || exit /b 1
call :GEN 08_FactorialProgram i32 "factorial program ask user for number calculate factorial using loop based procedure" || exit /b 1
call :GEN 09_FibonacciProgram i32 "fibonacci program ask user for count print fibonacci sequence using eax ebx edx registers" || exit /b 1
call :GEN 10_PrimeChecker i32 "prime number checker ask user for number check prime using loop division remainder" || exit /b 1
call :GEN 11_EvenOddChecker i32 "even odd checker ask user for number check using test instruction" || exit /b 1
call :GEN 12_NestedLoops i32 "nested loops pattern program outer loop 5 inner loop 10 print numbers pattern" || exit /b 1
call :GEN 13_CounterProgram i32 "counter program count from 1 to 20 display each number on new line" || exit /b 1
call :GEN 14_StringOutput i32 "string output demonstration program display multiple formatted messages report header footer" || exit /b 1
call :GEN 15_RegisterDemo i32 "register demo program demonstrate byte word dword registers" || exit /b 1
call :GEN 16_ByteWordDwordDemo i32 "byte word dword demo declare byte word dword variables move values add them" || exit /b 1
call :GEN 17_MixedArithmetic i32 "mixed arithmetic program input two numbers perform add subtract multiply divide modulo" || exit /b 1
call :GEN 18_StructureSum i32 "sum of two numbers using structure fields and display result" || exit /b 1
call :GEN 19_StructureStringCopy i32 "copy one string to another using structure source destination fields and procedure" || exit /b 1
call :GEN 20_StructureStudentRecord i32 "student record using structure name roll marks grade display" || exit /b 1
call :GEN 21_ColorStringLoop i32 "display same string in four different colors using SetTextColor color loop restore normal color" || exit /b 1
call :GEN 22_RandomCharacterLocations i32 "display a single character at 100 random screen locations using GetMaxXY Gotoxy RandomRange Delay" || exit /b 1
call :GEN 23_CharacterNextPrevious i32 "read one character and display next five previous five characters with alphabet wrap around" || exit /b 1
call :GEN 24_VowelConsonant i32 "check vowel or consonant uppercase lowercase character" || exit /b 1
call :GEN 25_AgeGroupCounter i32 "input age of 50 people count age group 20 to 30 40 to 50 35 to 45 25 to 45 display counts" || exit /b 1
call :GEN 26_StackSwapProcedure i32 "swap two numbers using stack push pop procedure ebp stack frame" || exit /b 1
call :GEN 27_StackSumProcedure i32 "sum of two numbers using procedure with stack push parameters ebp" || exit /b 1
call :GEN 28_StackCharacterDemo i32 "demonstrate ESP movement while pushing and popping characters stack demo" || exit /b 1
call :GEN 29_NonZeroArrayScan i32 "scan array for nonzero value using conditional jump unconditional jump loop" || exit /b 1
call :GEN 30_ArrayGapSum i32 "sum gaps between successive sorted dword array elements" || exit /b 1
call :GEN 31_StringCopy i32 "copy string source to destination using esi edi loop" || exit /b 1
call :GEN 32_ReserveString i32 "reserve string Computer Science and display it" || exit /b 1
call :GEN 33_BitManipulationDI i32 "set rightmost 5 bits of DI using bit mask OR DI 001Fh display before after" || exit /b 1
call :GEN 34_BitManipulationAX i32 "set rightmost 4 bits of AX clear leftmost 3 bits invert 3 bits using mask" || exit /b 1
call :GEN 35_BitManipulationRAX i64 "clear leftmost 3 bits of RAX set rightmost 3 bits of RAX bit mask display before after" || exit /b 1
call :GEN 36_ArithmeticInstructionDemo i32 "demonstrate ADD ADC SUB SBB INC DEC NEG MUL DIV high low quotient remainder carry flag overflow flag instruction demo" || exit /b 1
call :GEN 37_AdvancedRegisterArithmetic64 i64 "advanced 64 bit register arithmetic demonstrate MUL DIV high low quotient remainder" || exit /b 1
call :GEN 38_MultiStageArithmetic i32 "multi stage arithmetic add multiply subtract divide result" || exit /b 1
call :GEN 39_TriangleArea i32 "calculate triangle area base height area equals base multiplied by height divided by 2" || exit /b 1
call :GEN 40_CubeProgram i32 "calculate cube of 32 bit number" || exit /b 1
call :GEN 41_TemperatureConversion i32 "convert Celsius to Fahrenheit using formula" || exit /b 1
call :GEN 42_ThreeNumberAddSub i32 "add and subtract three numbers" || exit /b 1
call :GEN 43_AverageFiveNumbers i32 "calculate average five numbers" || exit /b 1
call :GEN 44_FlagsVerificationDemo i32 "flags verification demo carry flag overflow flag add sub" || exit /b 1

exit /b 0

:GEN
set NAME=%~1
set ARCH=%~2
set LABPROMPT=%~3
set ASM=%OUTDIR%\%NAME%.asm
if /i "%ARCH%"=="i32" (
  copy /y "%ROOT%dependency\Kernel32_x86.lib" "%ROOT%dependency\Kernel32.lib" >nul
  copy /y "%ROOT%dependency\User32_x86.lib" "%ROOT%dependency\User32.lib" >nul
) else (
  copy /y "%ROOT%dependency\Kernel32_x64.lib" "%ROOT%dependency\Kernel32.lib" >nul
  copy /y "%ROOT%dependency\User32_x64.lib" "%ROOT%dependency\User32.lib" >nul
)
dotnet run --project "%RUNDIR%" -- -%ARCH% "%LABPROMPT%" -o "%ASM%" --dep .\dependency >nul
if errorlevel 1 exit /b 1
if /i "%ARCH%"=="i32" (
  call :ASSEMBLE32 "%ASM%" "%OUTDIR%\bin32\%NAME%.obj" "%OUTDIR%\bin32\%NAME%.exe"
) else (
  call :ASSEMBLE64 "%ASM%" "%OUTDIR%\bin64\%NAME%.obj" "%OUTDIR%\bin64\%NAME%.exe"
)
exit /b %errorlevel%

:ASSEMBLE32
setlocal
call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=x86 -host_arch=x64 >nul
ml /nologo /c /coff /Fo"%~2" "%~1" >nul
if errorlevel 1 (endlocal & exit /b 1)
link /nologo /SUBSYSTEM:CONSOLE /SAFESEH:NO /OUT:"%~3" "%~2" >nul
set RC=%errorlevel%
endlocal & exit /b %RC%

:ASSEMBLE64
setlocal
call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=amd64 -host_arch=x64 >nul
ml64 /nologo /c /Fo"%~2" "%~1" >nul
if errorlevel 1 (endlocal & exit /b 1)
link /nologo /SUBSYSTEM:CONSOLE /ENTRY:main /OUT:"%~3" "%~2" >nul
set RC=%errorlevel%
endlocal & exit /b %RC%
