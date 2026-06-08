# MasmGen LabMaster

MasmGen LabMaster is an offline `.NET 10` console application that converts conversational English university lab prompts into ready-to-compile MASM `.asm` files for Irvine32 and Irvine64.

It is designed for Computer Organization and Assembly Language labs where students need complete logical assembly programs, not small code snippets.

## Features

* Generates Visual Studio-compatible MASM `.asm` files
* Supports Irvine32 and Irvine64 output
* Works offline
* Supports local USB dependency folder
* Supports Native AOT / self-contained publish
* Generates full lab scenarios such as:

  * Student result system
  * Array statistics
  * Bubble sort
  * Linear search
  * Calculator
  * Stack procedures
  * Structures
  * Character logic
  * Bit manipulation
  * Arithmetic instruction demos
  * 8-bit, 16-bit, 32-bit, and 64-bit register usage

## Example Commands

```bat
MasmGen.exe -i32 "student result system with name roll marks validation total average grade pass fail max min using stack procedures" -o output\StudentResult.asm --dep .\dependency
```

```bat
MasmGen.exe -i32 "copy one string to another using structure and procedure" -o output\StructStringCopy.asm --dep .\dependency
```

```bat
MasmGen.exe -i64 "perform ADD ADC SUB SBB INC DEC NEG MUL DIV using 8-bit 16-bit 32-bit and 64-bit registers" -o output\ArithmeticDemo64.asm --dep .\dependency
```

## Portable USB Layout

```text
MasmGenPortable\
  MasmGen.exe
  dependency\
    Irvine32.inc
    Irvine32.lib
    Irvine64.inc
    Irvine64.lib
    Kernel32.lib
    User32.lib
  output\
  examples\
```

## Publish Commands

Native AOT:

```bat
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishAot=true
```

Self-contained fallback:

```bat
dotnet publish -c Release -r win-x64 --self-contained true
```

## Note

Irvine dependency files are not included in this repository. Add them locally in the `dependency` folder when running the tool.
