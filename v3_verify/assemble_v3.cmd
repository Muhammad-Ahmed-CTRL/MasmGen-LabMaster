@echo off
setlocal
cd /d "F:\reema\MasmGen"
copy /y dependency\Kernel32_x86.lib dependency\Kernel32.lib >nul
copy /y dependency\User32_x86.lib dependency\User32.lib >nul
call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=x86 -host_arch=x64 >nul
ml /nologo /c /coff /Fo"F:\reema\MasmGen\v3_verify\01_student_stack.obj" "F:\reema\MasmGen\v3_verify\01_student_stack.asm" || exit /b 1
link /nologo /SUBSYSTEM:CONSOLE /SAFESEH:NO /OUT:"F:\reema\MasmGen\v3_verify\01_student_stack.exe" "F:\reema\MasmGen\v3_verify\01_student_stack.obj" || exit /b 1
ml /nologo /c /coff /Fo"F:\reema\MasmGen\v3_verify\02_structure_string.obj" "F:\reema\MasmGen\v3_verify\02_structure_string.asm" || exit /b 1
link /nologo /SUBSYSTEM:CONSOLE /SAFESEH:NO /OUT:"F:\reema\MasmGen\v3_verify\02_structure_string.exe" "F:\reema\MasmGen\v3_verify\02_structure_string.obj" || exit /b 1
ml /nologo /c /coff /Fo"F:\reema\MasmGen\v3_verify\05_sort_search_color.obj" "F:\reema\MasmGen\v3_verify\05_sort_search_color.asm" || exit /b 1
link /nologo /SUBSYSTEM:CONSOLE /SAFESEH:NO /OUT:"F:\reema\MasmGen\v3_verify\05_sort_search_color.exe" "F:\reema\MasmGen\v3_verify\05_sort_search_color.obj" || exit /b 1
copy /y dependency\Kernel32_x64.lib dependency\Kernel32.lib >nul
copy /y dependency\User32_x64.lib dependency\User32.lib >nul
call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=amd64 -host_arch=x64 >nul
ml64 /nologo /c /Fo"F:\reema\MasmGen\v3_verify\03_bits_i64.obj" "F:\reema\MasmGen\v3_verify\03_bits_i64.asm" || exit /b 1
link /nologo /SUBSYSTEM:CONSOLE /ENTRY:main /OUT:"F:\reema\MasmGen\v3_verify\03_bits_i64.exe" "F:\reema\MasmGen\v3_verify\03_bits_i64.obj" || exit /b 1
ml64 /nologo /c /Fo"F:\reema\MasmGen\v3_verify\04_arithmetic_i64.obj" "F:\reema\MasmGen\v3_verify\04_arithmetic_i64.asm" || exit /b 1
link /nologo /SUBSYSTEM:CONSOLE /ENTRY:main /OUT:"F:\reema\MasmGen\v3_verify\04_arithmetic_i64.exe" "F:\reema\MasmGen\v3_verify\04_arithmetic_i64.obj" || exit /b 1
exit /b 0
