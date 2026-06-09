@echo off
setlocal EnableDelayedExpansion

set ROOT=%~dp0
set OUTDIR=%ROOT%lab_master_tests
if exist "%OUTDIR%" rmdir /s /q "%OUTDIR%"
mkdir "%OUTDIR%"
mkdir "%OUTDIR%\bin32"
mkdir "%OUTDIR%\bin64"

dotnet build -v:q
if errorlevel 1 exit /b 1

set RUNDIR=%ROOT%bin\Debug\net10.0
set GEN=dotnet "%RUNDIR%\MasmGen.dll"

echo Generating 44 files...

call :GEN 01_StudentResult i32 "student marks system with array total average grade procedure"
call :GEN 02_ArrayStats i32 "complete array statistics program input array of 5 elements calculate sum average maximum minimum"
call :GEN 03_Calculator i32 "menu driven calculator program using procedures add subtract multiply divide modulo read two numbers"
call :GEN 04_BubbleSort i32 "bubble sort program input array of 5 elements use nested loops compare swap values sort ascending"
call :GEN 05_LinearSearch i32 "linear search program input array of 5 elements ask search key find element using loop"
call :GEN 06_ReverseArray i32 "reverse array program input array of 6 elements reverse array in place using esi edi pointers"
call :GEN 07_MultiplicationTable i32 "multiplication table program ask user for number and print table from 1 to 10"
call :GEN 08_FactorialProgram i32 "factorial program ask user for number calculate factorial using loop based procedure"
call :GEN 09_FibonacciProgram i32 "fibonacci program ask user for count print fibonacci sequence using eax ebx edx registers"
call :GEN 10_PrimeChecker i32 "prime number checker ask user for number check prime using loop division remainder"
call :GEN 11_EvenOddChecker i32 "even odd checker ask user for number check using test instruction"
call :GEN 12_NestedLoops i32 "nested loops pattern program outer loop 5 inner loop 10 print numbers pattern"
call :GEN 13_CounterProgram i32 "counter program count from 1 to 20 display each number on new line"
call :GEN 14_StringOutput i32 "string output demonstration program display multiple formatted messages report header footer"
call :GEN 15_RegisterDemo i32 "register demo program demonstrate byte word dword registers"
call :GEN 16_ByteWordDwordDemo i32 "byte word dword demo declare byte word dword variables move values add them"
call :GEN 17_MixedArithmetic i32 "mixed arithmetic program input two numbers perform add subtract multiply divide modulo"
call :GEN 18_StructureSum i32 "sum of two numbers using structure fields and display result"
call :GEN 19_StructureStringCopy i32 "copy one string to another using structure source destination fields and procedure"
call :GEN 20_StructureStudentRecord i32 "student record using structure name roll marks grade display"
call :GEN 21_ColorStringLoop i32 "display same string in four different colors using SetTextColor color loop restore normal color"
call :GEN 22_RandomCharacterLocations i32 "display a single character at 100 random screen locations using GetMaxXY Gotoxy RandomRange Delay"
call :GEN 23_CharacterNextPrevious i32 "read one character and display next five previous five characters with alphabet wrap around"
call :GEN 24_VowelConsonant i32 "check vowel or consonant uppercase lowercase character"
call :GEN 25_AgeGroupCounter i32 "input age of 50 people count age group 20 to 30 40 to 50 35 to 45 25 to 45 display counts"
call :GEN 26_StackSwapProcedure i32 "swap two numbers using stack push pop procedure ebp stack frame"
call :GEN 27_StackSumProcedure i32 "sum of two numbers using procedure with stack push parameters ebp"
call :GEN 28_StackCharacterDemo i32 "demonstrate ESP movement while pushing and popping characters stack demo"
call :GEN 29_NonZeroArrayScan i32 "scan array for nonzero value using conditional jump unconditional jump loop"
call :GEN 30_ArrayGapSum i32 "sum gaps between successive sorted dword array elements"
call :GEN 31_StringCopy i32 "copy string source to destination using esi edi loop"
call :GEN 32_ReserveString i32 "reserve string Computer Science and display it"
call :GEN 33_BitManipulationDI i32 "set rightmost 5 bits of DI using bit mask OR DI 001Fh display before after"
call :GEN 34_BitManipulationAX i32 "set rightmost 4 bits of AX clear leftmost 3 bits invert 3 bits using mask"
call :GEN 35_BitManipulationRAX i64 "clear leftmost 3 bits of RAX set rightmost 3 bits of RAX bit mask display before after"
call :GEN 36_ArithmeticInstructionDemo i32 "demonstrate ADD ADC SUB SBB INC DEC NEG MUL DIV high low quotient remainder carry flag overflow flag instruction demo"
call :GEN 37_AdvancedRegisterArithmetic64 i64 "advanced 64 bit register arithmetic demonstrate MUL DIV high low quotient remainder"
call :GEN 38_MultiStageArithmetic i32 "multi stage arithmetic add multiply subtract divide result"
call :GEN 39_TriangleArea i32 "calculate triangle area base height area equals base multiplied by height divided by 2"
call :GEN 40_CubeProgram i32 "calculate cube of 32 bit number"
call :GEN 41_TemperatureConversion i32 "convert Celsius to Fahrenheit using formula"
call :GEN 42_ThreeNumberAddSub i32 "add and subtract three numbers"
call :GEN 43_AverageFiveNumbers i32 "calculate average five numbers"
call :GEN 44_FlagsVerificationDemo i32 "flags verification demo carry flag overflow flag add sub"

echo Generation complete.
echo.

echo Assembling and Linking 32-bit tests...
cmd /c "test32.bat"

echo Assembling and Linking 64-bit tests...
cmd /c "test64.bat"

exit /b 0

:GEN
%GEN% -%~2 "%~3" -o "%OUTDIR%\%~1.asm" --dep .\dependency >nul
if "%~2"=="i32" (
  echo %~1>> "%OUTDIR%\list32.txt"
) else (
  echo %~1>> "%OUTDIR%\list64.txt"
)
exit /b 0
