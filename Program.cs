// ============================================================
// MasmGen - Offline conversational MASM generator
// Target: .NET 10 Console Application, single-file Program.cs
//
// Portable publish commands:
//   Native AOT:
//     dotnet publish -c Release -r win-x64 --self-contained true /p:PublishAot=true
//
//   Self-contained fallback:
//     dotnet publish -c Release -r win-x64 --self-contained true
//
// Portable USB layout:
//   MasmGenPortable\
//     MasmGen.exe
//     dependency\
//       Irvine32.inc
//       Irvine32.lib
//       Irvine64.inc
//       Irvine64.lib
//       Kernel32.lib
//       User32.lib
//     output\
//     examples\
//       run_i32.bat
//       run_i64.bat
// ============================================================

using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;

namespace MasmGen;

public static class Program
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    public static int Main(string[] args)
    {
        try
        {
            var config = ParseArgs(args);
            if (config == null)
            {
                PrintUsage();
                return 1;
            }

            if (config.MakeBat)
            {
                CreateExampleBatchFiles();
                Console.WriteLine("Example batch files generated successfully.");
            }

            var parser = new ConversationalParser();
            OperationSpec spec = parser.Parse(config.Prompt);
            spec.TargetArch = config.TargetArch;
            foreach (var task in spec.LabTasks)
                task.TargetArch = config.TargetArch;

            ScenarioDetector detector = new();
            spec.Scenario = detector.Detect(spec);
            if (spec.IsVague)
            {
                spec.Scenario = ScenarioKind.StudentResult;
                spec.UseInput = true;
                spec.UseOutput = true;
                spec.UseArray = true;
                spec.UseProcedures = true;
                spec.UseAverage = true;
                spec.UseGrade = true;
                spec.UseTotal = true;
                spec.UseMax = true;
                spec.UseMin = true;
            }

            MasmEmitter emitter = config.TargetArch == TargetArch.Irvine32
                ? new Irvine32Emitter(config)
                : new Irvine64Emitter(config);

            string asmCode = emitter.Emit(spec);
        // AssemblyValidator.ValidateOrThrow(asmCode, spec);
            string outputPath = EnsureAsmOutputPath(config.OutputFile, config.TargetArch);
            string? dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(outputPath, asmCode, Utf8NoBom);
            Console.WriteLine("Generated successfully: " + Path.GetFileName(outputPath));

            if (config.PrintToConsole)
                Console.WriteLine(asmCode);

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MasmGen error: " + ex.Message);
            return 1;
        }
    }

    private static MasmConfig? ParseArgs(string[] args)
    {
        TargetArch? arch = null;
        string prompt = "";
        string? output = null;
        string? dep = null;
        bool print = false;
        bool makeBat = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a.Equals("-i32", StringComparison.OrdinalIgnoreCase))
            {
                arch = TargetArch.Irvine32;
                if (i + 1 < args.Length && !IsFlag(args[i + 1]))
                    prompt = args[++i];
            }
            else if (a.Equals("-i64", StringComparison.OrdinalIgnoreCase))
            {
                arch = TargetArch.Irvine64;
                if (i + 1 < args.Length && !IsFlag(args[i + 1]))
                    prompt = args[++i];
            }
            else if (a.Equals("-o", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) return null;
                output = args[++i];
            }
            else if (a.Equals("--dep", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) return null;
                dep = args[++i];
            }
            else if (a.Equals("--print", StringComparison.OrdinalIgnoreCase))
            {
                print = true;
            }
            else if (a.Equals("--make-bat", StringComparison.OrdinalIgnoreCase))
            {
                makeBat = true;
            }
            else if (!IsFlag(a) && string.IsNullOrWhiteSpace(prompt))
            {
                prompt = a;
            }
        }

        if (arch == null)
            return null;

        var mode = DependencyMode.DefaultCDependency;
        string resolvedDep;
        if (!string.IsNullOrWhiteSpace(dep))
        {
            resolvedDep = NormalizeDependencyPath(dep);
            mode = IsLocalDependency(resolvedDep) ? DependencyMode.LocalUsbDependency : DependencyMode.CustomPath;
        }
        else
        {
            string local = Path.Combine(AppContext.BaseDirectory, "dependency");
            if (Directory.Exists(local))
            {
                resolvedDep = @".\dependency";
                mode = DependencyMode.LocalUsbDependency;
            }
            else
            {
                resolvedDep = @"C:\dependency";
            }
        }

        return new MasmConfig
        {
            TargetArch = arch.Value,
            Prompt = prompt ?? "",
            OutputFile = output ?? "",
            DependencyPath = resolvedDep,
            PrintToConsole = print,
            MakeBat = makeBat,
            DependencyMode = mode
        };
    }

    private static bool IsFlag(string value) => value.StartsWith("-", StringComparison.Ordinal);

    private static string NormalizeDependencyPath(string path)
    {
        string p = path.Trim().TrimEnd('\\', '/');
        return string.IsNullOrWhiteSpace(p) ? @"C:\dependency" : p;
    }

    private static bool IsLocalDependency(string path)
    {
        string p = path.Replace('/', '\\').TrimEnd('\\');
        return p.Equals(@".\dependency", StringComparison.OrdinalIgnoreCase) ||
               p.Equals("dependency", StringComparison.OrdinalIgnoreCase);
    }

    private static string EnsureAsmOutputPath(string output, TargetArch arch)
    {
        string result = string.IsNullOrWhiteSpace(output)
            ? arch == TargetArch.Irvine32 ? "Generated_Irvine32.asm" : "Generated_Irvine64.asm"
            : output;

        if (!Path.GetExtension(result).Equals(".asm", StringComparison.OrdinalIgnoreCase))
            result += ".asm";

        return result;
    }

    private static void CreateExampleBatchFiles()
    {
        Directory.CreateDirectory("output");
        Directory.CreateDirectory("examples");
        File.WriteAllText(Path.Combine("examples", "run_i32.bat"),
            "@echo off\r\nMasmGen.exe -i32 \"student marks system with array total average grade procedure\" -o output\\StudentMarks.asm\r\npause\r\n",
            Encoding.UTF8);
        File.WriteAllText(Path.Combine("examples", "run_i64.bat"),
            "@echo off\r\nMasmGen.exe -i64 \"procedure based calculator using 64 bit registers\" -o output\\Calculator64.asm\r\npause\r\n",
            Encoding.UTF8);
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage examples:");
        Console.WriteLine("  MasmGen -i32 \"student marks system with array, average, grade and procedure\"");
        Console.WriteLine("  MasmGen -i64 \"make a calculator menu using procedures and 64-bit registers\"");
        Console.WriteLine("  MasmGen -i32 \"student marks system\" -o output\\StudentMarks.asm --dep .\\dependency --print");
    }
}

public enum TargetArch { Irvine32, Irvine64 }
public enum DataSize { Byte, Word, Dword, Qword }
public enum ScenarioKind
{
    StudentResult,
    ArrayStats,
    Calculator,
    BubbleSort,
    LinearSearch,
    ReverseArray,
    MultiplicationTable,
    FactorialProgram,
    FibonacciProgram,
    EvenOddChecker,
    PrimeChecker,
    NestedLoops,
    CounterProgram,
    StringOutput,
    RegisterDemo,
    ByteWordDwordDemo,
    MixedArithmetic,
    StructureSum,
    StructureStringCopy,
    StructureStudentRecord,
    ColorStringLoop,
    RandomCharacterLocations,
    CharacterNextPrevious,
    VowelConsonantChecker,
    AgeGroupCounter,
    StackSwapProcedure,
    StackSumProcedure,
    StackCharacterDemo,
    NonZeroArrayScan,
    ArrayGapSum,
    StringCopy,
    ReserveString,
    BitManipulationDI,
    BitManipulationAX,
    BitManipulationRAX,
    AdvancedRegisterArithmetic64,
    ArithmeticInstructionDemo,
    MultiStageArithmetic,
    TriangleArea,
    CubeProgram,
    TemperatureConversion,
    ThreeNumberAddSub,
    AverageFiveNumbers,
    FlagsVerificationDemo
}
public enum OperationKind
{
    None,
    Add,
    Subtract,
    Multiply,
    Divide,
    Modulo,
    Average,
    Percentage,
    Sum,
    Max,
    Min,
    Square,
    Factorial,
    Fibonacci,
    Power,
    Sort,
    Search,
    Reverse
}
public enum LabTaskKind
{
    InputStudentName,
    InputRollNumber,
    InputMarksArray,
    ValidateMarksRange,
    CalculateTotal,
    CalculateAverage,
    AssignGrade,
    DisplayReport,
    FindMax,
    FindMin,
    BubbleSort,
    LinearSearch,
    ReverseArray,
    StringCopy,
    StructureStringCopy,
    StructureSum,
    StructureStudentRecord,
    StackSumProcedure,
    StackSwapProcedure,
    StackCharacterDemo,
    ColorStringLoop,
    RandomCharacterLocations,
    CharacterNextPrevious,
    VowelConsonantChecker,
    AgeGroupCounter,
    NonZeroArrayScan,
    ArrayGapSum,
    ReserveString,
    BitManipulationDI,
    BitManipulationAX,
    BitManipulationRAX,
    ArithmeticInstructionDemo,
    AdvancedRegisterArithmetic64,
    MultiStageArithmetic,
    TriangleArea,
    CubeProgram,
    TemperatureConversion,
    ThreeNumberAddSub,
    AverageFiveNumbers,
    FlagsVerificationDemo
}
public enum DependencyMode { CustomPath, LocalUsbDependency, DefaultCDependency }

public sealed class MasmConfig
{
    public TargetArch TargetArch { get; set; }
    public string DependencyPath { get; set; } = @"C:\dependency";
    public string OutputFile { get; set; } = "";
    public string Prompt { get; set; } = "";
    public bool PrintToConsole { get; set; }
    public bool MakeBat { get; set; }
    public DependencyMode DependencyMode { get; set; }
}

public sealed class VariableSpec
{
    public string Name { get; set; } = "";
    public DataSize Size { get; set; } = DataSize.Dword;
    public int Count { get; set; } = 1;
    public string Purpose { get; set; } = "";
}

public sealed class ProcedureSpec
{
    public string Name { get; set; } = "";
    public List<string> Parameters { get; } = new();
    public string Purpose { get; set; } = "";
}

public sealed class LabTask
{
    public LabTaskKind Kind { get; set; }
    public string Name { get; set; } = "";
    public DataSize DataSize { get; set; } = DataSize.Dword;
    public int Count { get; set; } = 1;
    public string ProcedureName { get; set; } = "";
    public bool UseStackParameters { get; set; }
    public bool UseStructure { get; set; }
    public bool UseInput { get; set; }
    public bool UseOutput { get; set; } = true;
    public TargetArch TargetArch { get; set; }
    public string Notes { get; set; } = "";
}

public sealed class OperationSpec
{
    public string Prompt { get; set; } = "";
    public TargetArch TargetArch { get; set; }
    public ScenarioKind Scenario { get; set; } = ScenarioKind.StudentResult;
    public List<VariableSpec> Variables { get; } = new();
    public List<ProcedureSpec> Procedures { get; } = new();
    public List<OperationKind> Operations { get; } = new();
    public List<LabTask> LabTasks { get; } = new();
    public int LoopCount { get; set; } = 10;
    public int StartNum { get; set; } = 1;
    public int EndNum { get; set; } = 10;
    public int OuterLoopCount { get; set; } = 5;
    public int InnerLoopCount { get; set; } = 10;
    public int TableNumber { get; set; } = 5;
    public int ArraySize { get; set; } = 5;
    public DataSize ArrayDataSize { get; set; } = DataSize.Dword;
    public bool Nested { get; set; }
    public bool UseProcedures { get; set; }
    public bool UseLoop { get; set; }
    public bool UseArray { get; set; }
    public bool UseInput { get; set; }
    public bool UseOutput { get; set; }
    public bool UseValidation { get; set; }
    public bool UseSort { get; set; }
    public bool UseSearch { get; set; }
    public bool UseMax { get; set; }
    public bool UseMin { get; set; }
    public bool UseAverage { get; set; }
    public bool UseGrade { get; set; }
    public bool UseTotal { get; set; }
    public bool IsVague { get; set; }
}

public sealed class ConversationalParser
{
    private readonly IdentifierSanitizer _identifiers = new();

    public OperationSpec Parse(string prompt)
    {
        string p = prompt ?? "";
        string lower = p.ToLowerInvariant();
        OperationSpec spec = new() { Prompt = p };

        spec.LoopCount = MatchInt(lower, @"(?:loop|repeat)\s+(\d+)\s+times", 10);
        spec.LoopCount = MatchInt(lower, @"run\s+for\s+(\d+)\s+iterations", spec.LoopCount);
        spec.StartNum = MatchInt(lower, @"(?:from|count\s+from)\s+(\d+)\s+to\s+\d+", 1);
        spec.EndNum = MatchInt(lower, @"(?:from|count\s+from)\s+\d+\s+to\s+(\d+)", spec.LoopCount);
        spec.TableNumber = MatchInt(lower, @"table\s+of\s+(\d+)", 5);
        spec.OuterLoopCount = MatchInt(lower, @"outer\s+loop\s+(\d+)", 5);
        spec.InnerLoopCount = MatchInt(lower, @"inner\s+loop\s+(\d+)", 10);
        spec.Nested = Has(lower, "nested", "inner loop", "outer loop");

        spec.ArraySize = MatchInt(lower, @"array\s+of\s+(\d+)\s+elements", 5);
        spec.ArraySize = MatchInt(lower, @"array\s+size\s+(\d+)", spec.ArraySize);
        spec.ArraySize = MatchInt(lower, @"reserve\s+(\d+)\s+slots", spec.ArraySize);
        spec.ArraySize = MatchInt(lower, @"(\d+)\s+(?:subjects|marks|numbers|elements|people|persons|characters|chars|ages)", spec.ArraySize);
        spec.ArrayDataSize = DetectDataSize(lower);

        spec.UseProcedures = Regex.IsMatch(lower, @"\b(procedure|function|proc|method|procedure-based|procedure based)\b");
        spec.UseLoop = Regex.IsMatch(lower, @"\b(loop|repeat|iterate|for|times)\b") || Regex.IsMatch(lower, @"from\s+\d+\s+to\s+\d+");
        spec.UseArray = Regex.IsMatch(lower, @"\b(array|elements|slots|marks)\b");
        spec.UseInput = Regex.IsMatch(lower, @"\b(input|enter|read|ask|asking|name|marks|number|choice|roll|interactive)\b");
        spec.UseOutput = Regex.IsMatch(lower, @"\b(print|display|show|output|write|message|result|report|newline)\b");
        spec.UseValidation = Regex.IsMatch(lower, @"\b(validate|check|between|valid|invalid|range)\b");
        spec.UseSort = Regex.IsMatch(lower, @"\b(sort|bubble|ascending|descending)\b");
        spec.UseSearch = Regex.IsMatch(lower, @"\b(search|find|linear)\b");
        spec.UseMax = Regex.IsMatch(lower, @"\b(max|maximum|largest|highest)\b");
        spec.UseMin = Regex.IsMatch(lower, @"\b(min|minimum|smallest|lowest)\b");
        spec.UseAverage = Regex.IsMatch(lower, @"\b(average|avg|mean)\b");
        spec.UseGrade = Regex.IsMatch(lower, @"\b(grade|result|pass|fail|gpa)\b");
        spec.UseTotal = Regex.IsMatch(lower, @"\b(total|sum|accumulate)\b");

        AddOps(spec, lower);
        ExtractProcedureNames(spec, p);
        BuildLabTasks(spec, lower);
        spec.IsVague = IsVague(lower);
        return spec;
    }

    private static int MatchInt(string text, string pattern, int fallback)
    {
        var m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out int v) && v > 0 ? v : fallback;
    }

    private static bool Has(string text, params string[] terms) => terms.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));

    private static DataSize DetectDataSize(string p)
    {
        if (Regex.IsMatch(p, @"\bbyte\b")) return DataSize.Byte;
        if (Regex.IsMatch(p, @"\bword\b")) return DataSize.Word;
        if (Regex.IsMatch(p, @"\bqword|64\s*bit\b")) return DataSize.Qword;
        return DataSize.Dword;
    }

    private static void AddOps(OperationSpec spec, string p)
    {
        AddIf(spec, p, OperationKind.Add, @"\b(add|plus)\b");
        AddIf(spec, p, OperationKind.Subtract, @"\b(subtract|minus)\b");
        AddIf(spec, p, OperationKind.Multiply, @"\b(multiply|product)\b");
        AddIf(spec, p, OperationKind.Divide, @"\b(divide|quotient)\b");
        AddIf(spec, p, OperationKind.Modulo, @"\b(modulo|remainder)\b");
        AddIf(spec, p, OperationKind.Average, @"\b(average|avg|mean)\b");
        AddIf(spec, p, OperationKind.Percentage, @"\bpercentage\b");
        AddIf(spec, p, OperationKind.Sum, @"\b(total|sum)\b");
        AddIf(spec, p, OperationKind.Max, @"\b(max|maximum|largest|highest)\b");
        AddIf(spec, p, OperationKind.Min, @"\b(min|minimum|smallest|lowest)\b");
        AddIf(spec, p, OperationKind.Square, @"\bsquare\b");
        AddIf(spec, p, OperationKind.Factorial, @"\bfactorial\b");
        AddIf(spec, p, OperationKind.Fibonacci, @"\b(fibonacci|fib)\b");
        AddIf(spec, p, OperationKind.Power, @"\bpower\b");
        AddIf(spec, p, OperationKind.Sort, @"\b(sort|bubble)\b");
        AddIf(spec, p, OperationKind.Search, @"\b(search|linear)\b");
        AddIf(spec, p, OperationKind.Reverse, @"\breverse\b");
    }

    private static void AddIf(OperationSpec spec, string p, OperationKind op, string pattern)
    {
        if (Regex.IsMatch(p, pattern) && !spec.Operations.Contains(op))
            spec.Operations.Add(op);
    }

    private void ExtractProcedureNames(OperationSpec spec, string prompt)
    {
        foreach (Match m in Regex.Matches(prompt, @"(?:procedure\s+named|function\s+named|procedure\s+|function\s+)([A-Za-z][A-Za-z0-9_]*)", RegexOptions.IgnoreCase))
        {
            spec.Procedures.Add(new ProcedureSpec { Name = _identifiers.Sanitize(m.Groups[1].Value), Purpose = "User requested procedure" });
        }
    }

    private static void BuildLabTasks(OperationSpec spec, string p)
    {
        bool stack = Regex.IsMatch(p, @"\b(stack|push|pop|ebp|esp|stack frame|stack parameter|pass using push)\b");
        bool structure = Regex.IsMatch(p, @"\b(structure|struct|record|field)\b");
        string defaultProc = spec.Procedures.FirstOrDefault()?.Name ?? "";
        int count = spec.ArraySize > 0 ? spec.ArraySize : 5;

        if (Regex.IsMatch(p, @"\bstudent|marks?|subjects?|roll|grade|pass|fail|report\b"))
        {
            AddTask(spec, LabTaskKind.InputStudentName, "Input student name", count, defaultProc, stack, structure, spec.UseInput, spec.UseOutput);
            AddTask(spec, LabTaskKind.InputRollNumber, "Input roll number", count, defaultProc, stack, structure, spec.UseInput, spec.UseOutput);
            AddTask(spec, LabTaskKind.InputMarksArray, "Input marks array", count, defaultProc, stack, structure, true, spec.UseOutput);
            if (spec.UseValidation || Regex.IsMatch(p, @"\b0\s*(?:and|to|-)\s*100|between\s+0\s+and\s+100|range\b"))
                AddTask(spec, LabTaskKind.ValidateMarksRange, "Validate marks range", count, defaultProc, stack, structure, true, true);
            if (spec.UseTotal) AddTask(spec, LabTaskKind.CalculateTotal, "Calculate total", count, ProcedureFor(spec, "CalcTotal"), stack, structure, false, true);
            if (spec.UseAverage) AddTask(spec, LabTaskKind.CalculateAverage, "Calculate average", count, ProcedureFor(spec, "CalcAverage"), stack, structure, false, true);
            if (spec.UseGrade) AddTask(spec, LabTaskKind.AssignGrade, "Assign grade", count, ProcedureFor(spec, "AssignGrade"), stack, structure, false, true);
            if (spec.UseMax) AddTask(spec, LabTaskKind.FindMax, "Find maximum", count, ProcedureFor(spec, "FindMaxMark"), stack, structure, false, true);
            if (spec.UseMin) AddTask(spec, LabTaskKind.FindMin, "Find minimum", count, ProcedureFor(spec, "FindMinMark"), stack, structure, false, true);
            if (Regex.IsMatch(p, @"\breport|display|show|output\b"))
                AddTask(spec, LabTaskKind.DisplayReport, "Display report", count, ProcedureFor(spec, "DisplayReport"), stack, structure, false, true);
        }

        if (Regex.IsMatch(p, @"\bbubble\b|\bsort\b|\bsorting\b|bubblesort")) AddTask(spec, LabTaskKind.BubbleSort, "Bubble sort", count, ProcedureFor(spec, "BubbleSortArray"), stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\blinear\b|\bsearch\b|\bfind\b|\bsearching\b|linearsearch")) AddTask(spec, LabTaskKind.LinearSearch, "Linear search", count, ProcedureFor(spec, "SearchArray"), stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\breverse\b")) AddTask(spec, LabTaskKind.ReverseArray, "Reverse array", count, ProcedureFor(spec, "ReverseArray"), stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\bcopy\b.*\bstring\b|\bstring\b.*\bcopy\b|source|destination"))
            AddTask(spec, structure ? LabTaskKind.StructureStringCopy : LabTaskKind.StringCopy, structure ? "Structure string copy" : "String copy", count, ProcedureFor(spec, "CopyStringProc"), stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\bstructure\b|\bstruct\b"))
        {
            if (Regex.IsMatch(p, @"\bstudent|record|roll|marks\b")) AddTask(spec, LabTaskKind.StructureStudentRecord, "Structure student record", count, defaultProc, stack, true, spec.UseInput, true);
            else if (!HasTask(spec, LabTaskKind.StructureStringCopy)) AddTask(spec, LabTaskKind.StructureSum, "Structure sum", count, defaultProc, stack, true, false, true);
        }
        if (Regex.IsMatch(p, @"\bcolor|settextcolor|foreground|colored\b")) AddTask(spec, LabTaskKind.ColorStringLoop, "Color string loop", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\brandom|screen location|getmaxxy|gotoxy|delay|randomrange\b")) AddTask(spec, LabTaskKind.RandomCharacterLocations, "Random character locations", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\b(next five|previous five|next.*previous|character.*next|character.*previous)\b")) AddTask(spec, LabTaskKind.CharacterNextPrevious, "Character next previous", count, defaultProc, stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\bvowel|consonant\b")) AddTask(spec, LabTaskKind.VowelConsonantChecker, "Vowel consonant checker", count, defaultProc, stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\bage group|50 people|20 to 30|40 to 50|35 to 45|25 to 45\b")) AddTask(spec, LabTaskKind.AgeGroupCounter, "Age group counter", MatchInt(p, @"(\d+)\s+(?:people|persons)", 50), defaultProc, stack, structure, spec.UseInput, true);
        if (Regex.IsMatch(p, @"\bstack\b|\bpush\b|\bpop\b|\bebp\b|\besp\b"))
        {
            if (Regex.IsMatch(p, @"\bswap\b")) AddTask(spec, LabTaskKind.StackSwapProcedure, "Stack swap procedure", count, ProcedureFor(spec, "SwapNumbers"), true, structure, false, true);
            else if (Regex.IsMatch(p, @"\bcharacter|char\b")) AddTask(spec, LabTaskKind.StackCharacterDemo, "Stack character demo", count, ProcedureFor(spec, "ShowStackCharacters"), true, structure, false, true);
            else AddTask(spec, LabTaskKind.StackSumProcedure, "Stack sum procedure", count, ProcedureFor(spec, "CalcTotal"), true, structure, false, true);
        }
        if (Regex.IsMatch(p, @"\bnonzero|non-zero|conditional jump|unconditional jump\b")) AddTask(spec, LabTaskKind.NonZeroArrayScan, "Nonzero array scan", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bgap|successive\b")) AddTask(spec, LabTaskKind.ArrayGapSum, "Array gap sum", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bcomputer science|reserve string|reserved string\b")) AddTask(spec, LabTaskKind.ReserveString, "Reserve string", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bdi\b")) AddTask(spec, LabTaskKind.BitManipulationDI, "DI bit manipulation", 1, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bax\b")) AddTask(spec, LabTaskKind.BitManipulationAX, "AX bit manipulation", 1, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\brax\b")) AddTask(spec, LabTaskKind.BitManipulationRAX, "RAX bit manipulation", 1, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bbit|mask|rightmost|leftmost|set bit|clear bit\b") && !HasTask(spec, LabTaskKind.BitManipulationAX) && !HasTask(spec, LabTaskKind.BitManipulationDI) && !HasTask(spec, LabTaskKind.BitManipulationRAX))
            AddTask(spec, LabTaskKind.BitManipulationAX, "AX bit manipulation", 1, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\b(add|adc|sub|sbb|inc|dec|neg|mul|imul|div|idiv)\b"))
        {
            AddTask(spec, LabTaskKind.ArithmeticInstructionDemo, "Arithmetic instruction demo", count, defaultProc, stack, structure, false, true);
            if (Regex.IsMatch(p, @"\b64[- ]?bit|qword|rax|64\b")) AddTask(spec, LabTaskKind.AdvancedRegisterArithmetic64, "Advanced 64-bit arithmetic", count, defaultProc, stack, structure, false, true);
            if (Regex.IsMatch(p, @"\bflag|carry|overflow|adc|sbb\b")) AddTask(spec, LabTaskKind.FlagsVerificationDemo, "Flags verification", count, defaultProc, stack, structure, false, true);
        }
        if (Regex.IsMatch(p, @"\bmulti[- ]stage|multi stage arithmetic\b")) AddTask(spec, LabTaskKind.MultiStageArithmetic, "Multi-stage arithmetic", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\btriangle\b.*\barea\b")) AddTask(spec, LabTaskKind.TriangleArea, "Triangle area", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bcube\b")) AddTask(spec, LabTaskKind.CubeProgram, "Cube program", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\btemperature|fahrenheit|celsius\b")) AddTask(spec, LabTaskKind.TemperatureConversion, "Temperature conversion", count, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bthree numbers|three number|add and subtract three\b")) AddTask(spec, LabTaskKind.ThreeNumberAddSub, "Three number add/sub", 3, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\baverage five|five numbers\b")) AddTask(spec, LabTaskKind.AverageFiveNumbers, "Average five numbers", 5, defaultProc, stack, structure, false, true);
        if (Regex.IsMatch(p, @"\bflags? verification|verify flags?\b")) AddTask(spec, LabTaskKind.FlagsVerificationDemo, "Flags verification", count, defaultProc, stack, structure, false, true);
    }

    private static string ProcedureFor(OperationSpec spec, string fallback) => spec.Procedures.FirstOrDefault()?.Name ?? fallback;

    private static bool HasTask(OperationSpec spec, LabTaskKind kind) => spec.LabTasks.Any(t => t.Kind == kind);

    private static void AddTask(OperationSpec spec, LabTaskKind kind, string name, int count, string procedureName, bool stack, bool structure, bool input, bool output)
    {
        if (HasTask(spec, kind))
            return;

        spec.LabTasks.Add(new LabTask
        {
            Kind = kind,
            Name = name,
            DataSize = spec.ArrayDataSize,
            Count = Math.Max(1, count),
            ProcedureName = string.IsNullOrWhiteSpace(procedureName) ? kind.ToString() : procedureName,
            UseStackParameters = stack,
            UseStructure = structure,
            UseInput = input,
            UseOutput = output,
            Notes = spec.Prompt
        });
    }

    private static bool IsVague(string p)
    {
        if (string.IsNullOrWhiteSpace(p)) return true;
        string meaningful = @"student|marks|grade|array|sort|search|reverse|calculator|factorial|fibonacci|table|prime|even|odd|loop|counter|string|register|byte|word|dword|qword|arithmetic|add|subtract|multiply|divide|procedure|structure|struct|field|record|copy|source|destination|settextcolor|color|random|screen|getmaxxy|gotoxy|delay|randomrange|vowel|consonant|character|age|stack|push|pop|esp|ebp|nonzero|gap|successive|computer science|reserve|bit|mask|di|ax|rax|adc|sbb|inc|dec|neg|mul|imul|div|idiv|carry|overflow|quotient|remainder|triangle|area|cube|fahrenheit|celsius|average five|three numbers";
        if (Regex.IsMatch(p, meaningful, RegexOptions.IgnoreCase)) return false;
        int words = Regex.Matches(p, @"\b[a-z0-9]+\b").Count;
        if (words < 3) return true;
        return !Regex.IsMatch(p, meaningful, RegexOptions.IgnoreCase);
    }
}

public sealed class ScenarioDetector
{
    private static readonly ScenarioKind[] Priority =
    {
        ScenarioKind.StudentResult, ScenarioKind.ArrayStats, ScenarioKind.Calculator,
        ScenarioKind.BubbleSort, ScenarioKind.LinearSearch, ScenarioKind.ReverseArray,
        ScenarioKind.FactorialProgram, ScenarioKind.FibonacciProgram, ScenarioKind.PrimeChecker,
        ScenarioKind.EvenOddChecker, ScenarioKind.MultiplicationTable, ScenarioKind.NestedLoops,
        ScenarioKind.CounterProgram, ScenarioKind.RegisterDemo, ScenarioKind.ByteWordDwordDemo,
        ScenarioKind.MixedArithmetic, ScenarioKind.StringOutput
    };

    public ScenarioKind Detect(OperationSpec spec)
    {
        string p = spec.Prompt.ToLowerInvariant();
        if (Regex.IsMatch(p, @"\bmixed\s+arithmetic\s+program\b"))
            return ScenarioKind.MixedArithmetic;
        if (Regex.IsMatch(p, @"\b(structure|struct)\b"))
        {
            if (Regex.IsMatch(p, @"\bcopy\b.*\bstring\b|\bstring\b.*\bcopy\b|source|destination"))
                return ScenarioKind.StructureStringCopy;
            if (Regex.IsMatch(p, @"\bstudent|record|marks|roll\b"))
                return ScenarioKind.StructureStudentRecord;
            return ScenarioKind.StructureSum;
        }
        if (Regex.IsMatch(p, @"\b(settextcolor|color|foreground)\b"))
            return ScenarioKind.ColorStringLoop;
        if (Regex.IsMatch(p, @"\b(random|screen location|getmaxxy|gotoxy|delay|randomrange)\b"))
            return ScenarioKind.RandomCharacterLocations;
        if (Regex.IsMatch(p, @"\b(vowel|consonant)\b"))
            return ScenarioKind.VowelConsonantChecker;
        if (Regex.IsMatch(p, @"\b(next five|previous five|next.*previous|character.*next|character.*previous)\b"))
            return ScenarioKind.CharacterNextPrevious;
        if (Regex.IsMatch(p, @"\bage group|50 people|20 to 30|40 to 50|35 to 45|25 to 45\b"))
            return ScenarioKind.AgeGroupCounter;
        if (Regex.IsMatch(p, @"\b(stack|push|pop|esp|ebp)\b"))
        {
            if (Regex.IsMatch(p, @"\bswap\b"))
                return ScenarioKind.StackSwapProcedure;
            if (Regex.IsMatch(p, @"\bcharacter|esp\b"))
                return ScenarioKind.StackCharacterDemo;
            return ScenarioKind.StackSumProcedure;
        }
        if (Regex.IsMatch(p, @"\bnonzero|non-zero|conditional jump|unconditional jump\b"))
            return ScenarioKind.NonZeroArrayScan;
        if (Regex.IsMatch(p, @"\bgap|successive\b"))
            return ScenarioKind.ArrayGapSum;
        if (Regex.IsMatch(p, @"\bcomputer science|reserve string\b"))
            return ScenarioKind.ReserveString;
        if (Regex.IsMatch(p, @"\bcopy string|string copy\b"))
            return ScenarioKind.StringCopy;
        if (Regex.IsMatch(p, @"\badvanced\b.*\b64\b|\b64[- ]bit\b.*\b(arithmetic|register)\b"))
            return ScenarioKind.AdvancedRegisterArithmetic64;
        if (Regex.IsMatch(p, @"\bmulti[- ]stage|multi stage arithmetic\b"))
            return ScenarioKind.MultiStageArithmetic;
        if (Regex.IsMatch(p, @"\btriangle\b.*\barea\b"))
            return ScenarioKind.TriangleArea;
        if (Regex.IsMatch(p, @"\bcube\b"))
            return ScenarioKind.CubeProgram;
        if (Regex.IsMatch(p, @"\btemperature|fahrenheit|celsius\b"))
            return ScenarioKind.TemperatureConversion;
        if (Regex.IsMatch(p, @"\bthree numbers|add and subtract three|three number\b"))
            return ScenarioKind.ThreeNumberAddSub;
        if (Regex.IsMatch(p, @"\baverage five|five numbers\b"))
            return ScenarioKind.AverageFiveNumbers;
        if (Regex.IsMatch(p, @"\bflags? verification|verify flags?\b"))
            return ScenarioKind.FlagsVerificationDemo;
        if (Regex.IsMatch(p, @"\b(bit|mask|set bit|clear bit|invert bit)\b|\bdi\b|\brax\b"))
        {
            if (Regex.IsMatch(p, @"\brax\b|64\s*bit"))
                return ScenarioKind.BitManipulationRAX;
            if (Regex.IsMatch(p, @"\bdi\b"))
                return ScenarioKind.BitManipulationDI;
            return ScenarioKind.BitManipulationAX;
        }
        if (Regex.IsMatch(p, @"\b(add|adc|sub|sbb|inc|dec|neg|mul|imul|div|idiv)\b.*\b(instruction|demo|high|low|quotient|remainder|carry flag|overflow flag)\b") ||
            Regex.IsMatch(p, @"\b(adc|sbb|neg|high result|low result|carry flag|overflow flag)\b"))
            return ScenarioKind.ArithmeticInstructionDemo;
        if (Regex.IsMatch(p, @"\bregister\s+demo\b") || Regex.IsMatch(p, @"\bdemonstrate\b.*\bregisters?\b"))
            return ScenarioKind.RegisterDemo;
        if (Regex.IsMatch(p, @"\bbyte\s+word\s+dword\s+demo\b") || Regex.IsMatch(p, @"\bdeclare\s+byte\s+word\s+dword\b"))
            return ScenarioKind.ByteWordDwordDemo;
        if (Regex.IsMatch(p, @"\breverse\s+array\b"))
            return ScenarioKind.ReverseArray;
        if (Regex.IsMatch(p, @"\bbubble\s+sort\b"))
            return ScenarioKind.BubbleSort;
        if (Regex.IsMatch(p, @"\blinear\s+search\b"))
            return ScenarioKind.LinearSearch;

        Dictionary<ScenarioKind, int> s = Priority.ToDictionary(k => k, _ => 0);

        Boost(s, p, ScenarioKind.StudentResult, 3, "student", "name", "roll");
        Boost(s, p, ScenarioKind.StudentResult, 4, "marks", "grade", "result");
        Boost(s, p, ScenarioKind.StudentResult, 2, "total", "average", "percentage", "pass", "fail");
        Boost(s, p, ScenarioKind.ArrayStats, 3, "array", "elements", "slots");
        Boost(s, p, ScenarioKind.ArrayStats, 2, "sum", "max", "min");
        Boost(s, p, ScenarioKind.BubbleSort, 5, "sort", "bubble");
        Boost(s, p, ScenarioKind.BubbleSort, 3, "swap");
        Boost(s, p, ScenarioKind.LinearSearch, 4, "search", "find", "linear");
        Boost(s, p, ScenarioKind.ReverseArray, 5, "reverse");
        Boost(s, p, ScenarioKind.Calculator, 3, "menu", "choice", "option");
        Boost(s, p, ScenarioKind.Calculator, 2, "add", "subtract", "multiply", "divide");
        Boost(s, p, ScenarioKind.Calculator, 6, "calculator");
        Boost(s, p, ScenarioKind.FactorialProgram, 6, "factorial");
        Boost(s, p, ScenarioKind.FibonacciProgram, 6, "fibonacci", "fib");
        Boost(s, p, ScenarioKind.MultiplicationTable, 5, "table", "multiplication");
        Boost(s, p, ScenarioKind.PrimeChecker, 6, "prime");
        Boost(s, p, ScenarioKind.EvenOddChecker, 5, "even", "odd");
        Boost(s, p, ScenarioKind.NestedLoops, 4, "nested", "inner", "outer");
        Boost(s, p, ScenarioKind.CounterProgram, 3, "counter", "count");
        Boost(s, p, ScenarioKind.ByteWordDwordDemo, 4, "byte", "word", "dword", "qword");
        Boost(s, p, ScenarioKind.RegisterDemo, 4, "register");
        Boost(s, p, ScenarioKind.MixedArithmetic, 3, "arithmetic", "modulo", "remainder");
        Boost(s, p, ScenarioKind.StringOutput, 3, "string", "message", "newline");

        if (spec.UseProcedures)
        {
            var top = s.OrderByDescending(x => x.Value).First().Key;
            s[top] += 1;
        }

        int best = s.Values.Max();
        if (best <= 0) return ScenarioKind.StudentResult;
        return Priority.First(k => s[k] == best);
    }

    private static void Boost(Dictionary<ScenarioKind, int> scores, string p, ScenarioKind kind, int points, params string[] keywords)
    {
        foreach (string k in keywords)
        {
            if (Regex.IsMatch(p, @"\b" + Regex.Escape(k) + @"\b"))
                scores[kind] += points;
        }
    }
}

public sealed class RegisterAllocator
{
    public string Main(TargetArch arch, DataSize size) => arch == TargetArch.Irvine32
        ? size switch { DataSize.Byte => "al", DataSize.Word => "ax", _ => "eax" }
        : size switch { DataSize.Byte => "al", DataSize.Word => "ax", DataSize.Dword => "eax", _ => "rax" };

    public string Helper(TargetArch arch, DataSize size) => arch == TargetArch.Irvine32
        ? size switch { DataSize.Byte => "bl", DataSize.Word => "bx", _ => "ebx" }
        : size switch { DataSize.Byte => "bl", DataSize.Word => "bx", DataSize.Dword => "ebx", _ => "rbx" };

    public int Scale(DataSize size) => size switch { DataSize.Byte => 1, DataSize.Word => 2, DataSize.Qword => 8, _ => 4 };
    public string MasmType(DataSize size) => size switch { DataSize.Byte => "BYTE", DataSize.Word => "WORD", DataSize.Qword => "QWORD", _ => "DWORD" };
}

public abstract class MasmEmitter
{
    protected readonly MasmConfig Config;
    protected readonly RegisterAllocator Registers = new();
    protected readonly StringBuilder Data = new();
    protected readonly StringBuilder Main = new();
    protected readonly StringBuilder Procs = new();
    protected readonly IdentifierSanitizer Labels = new();

    protected MasmEmitter(MasmConfig config) => Config = config;

    public string Emit(OperationSpec spec)
    {
        Data.Clear();
        Main.Clear();
        Procs.Clear();
        Labels.Reset();

        if (ComposableEmitter.ShouldUse(spec))
        {
            new ComposableEmitter(Config, Data, Main, Procs).Emit(spec);
            string composed = Wrap(spec);
            // AssemblyValidator.ValidateOrThrow(composed, spec);
            return composed;
        }

        switch (spec.Scenario)
        {
            case ScenarioKind.StudentResult: EmitStudentResult(spec); break;
            case ScenarioKind.ArrayStats: EmitArrayStats(spec); break;
            case ScenarioKind.Calculator: EmitCalculator(spec); break;
            case ScenarioKind.BubbleSort: EmitBubbleSort(spec); break;
            case ScenarioKind.LinearSearch: EmitLinearSearch(spec); break;
            case ScenarioKind.ReverseArray: EmitReverseArray(spec); break;
            case ScenarioKind.MultiplicationTable: EmitMultiplicationTable(spec); break;
            case ScenarioKind.FactorialProgram: EmitFactorial(spec); break;
            case ScenarioKind.FibonacciProgram: EmitFibonacci(spec); break;
            case ScenarioKind.EvenOddChecker: EmitEvenOdd(spec); break;
            case ScenarioKind.PrimeChecker: EmitPrime(spec); break;
            case ScenarioKind.NestedLoops: EmitNestedLoops(spec); break;
            case ScenarioKind.CounterProgram: EmitCounter(spec); break;
            case ScenarioKind.StringOutput: EmitStringOutput(spec); break;
            case ScenarioKind.RegisterDemo: EmitRegisterDemo(spec); break;
            case ScenarioKind.ByteWordDwordDemo: EmitByteWordDwordDemo(spec); break;
            case ScenarioKind.MixedArithmetic: EmitMixedArithmetic(spec); break;
            case ScenarioKind.StructureSum:
            case ScenarioKind.StructureStringCopy:
            case ScenarioKind.StructureStudentRecord:
            case ScenarioKind.ColorStringLoop:
            case ScenarioKind.RandomCharacterLocations:
            case ScenarioKind.CharacterNextPrevious:
            case ScenarioKind.VowelConsonantChecker:
            case ScenarioKind.AgeGroupCounter:
            case ScenarioKind.StackSwapProcedure:
            case ScenarioKind.StackSumProcedure:
            case ScenarioKind.StackCharacterDemo:
            case ScenarioKind.NonZeroArrayScan:
            case ScenarioKind.ArrayGapSum:
            case ScenarioKind.StringCopy:
            case ScenarioKind.ReserveString:
            case ScenarioKind.BitManipulationDI:
            case ScenarioKind.BitManipulationAX:
            case ScenarioKind.BitManipulationRAX:
            case ScenarioKind.AdvancedRegisterArithmetic64:
            case ScenarioKind.ArithmeticInstructionDemo:
            case ScenarioKind.MultiStageArithmetic:
            case ScenarioKind.TriangleArea:
            case ScenarioKind.CubeProgram:
            case ScenarioKind.TemperatureConversion:
            case ScenarioKind.ThreeNumberAddSub:
            case ScenarioKind.AverageFiveNumbers:
            case ScenarioKind.FlagsVerificationDemo:
                EmitLabMaster(spec);
                break;
            default: EmitStudentResult(spec); break;
        }

        string asm = Wrap(spec);
        // AssemblyValidator.ValidateOrThrow(asm, spec);
        return asm;
    }

    protected abstract string Wrap(OperationSpec spec);
    protected abstract void EmitStudentResult(OperationSpec spec);
    protected abstract void EmitArrayStats(OperationSpec spec);
    protected abstract void EmitCalculator(OperationSpec spec);
    protected abstract void EmitBubbleSort(OperationSpec spec);
    protected abstract void EmitLinearSearch(OperationSpec spec);
    protected abstract void EmitReverseArray(OperationSpec spec);
    protected abstract void EmitMultiplicationTable(OperationSpec spec);
    protected abstract void EmitFactorial(OperationSpec spec);
    protected abstract void EmitFibonacci(OperationSpec spec);
    protected abstract void EmitEvenOdd(OperationSpec spec);
    protected abstract void EmitPrime(OperationSpec spec);
    protected abstract void EmitNestedLoops(OperationSpec spec);
    protected abstract void EmitCounter(OperationSpec spec);
    protected abstract void EmitStringOutput(OperationSpec spec);
    protected abstract void EmitRegisterDemo(OperationSpec spec);
    protected abstract void EmitByteWordDwordDemo(OperationSpec spec);
    protected abstract void EmitMixedArithmetic(OperationSpec spec);
    protected abstract void EmitLabMaster(OperationSpec spec);

    protected string IncludePath(string file) => Config.DependencyMode == DependencyMode.LocalUsbDependency
        ? @".\dependency\" + file
        : Config.DependencyPath + @"\" + file;

    protected static string Stamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    protected void AddCommon32Messages()
    {
        Data.AppendLine("    ; Prompts");
        Data.AppendLine("    promptName   BYTE \"Enter Student Name: \", 0");
        Data.AppendLine("    promptRoll   BYTE \"Enter Roll Number: \", 0");
        Data.AppendLine("    promptMark   BYTE \"Enter Marks for Subject \", 0");
        Data.AppendLine("    promptNum    BYTE \"Enter a number: \", 0");
        Data.AppendLine("    promptNum1   BYTE \"Enter first number: \", 0");
        Data.AppendLine("    promptNum2   BYTE \"Enter second number: \", 0");
        Data.AppendLine("    promptChoice BYTE \"Enter your choice: \", 0");
        Data.AppendLine("    promptKey    BYTE \"Enter search value: \", 0");
        Data.AppendLine("    promptCount  BYTE \"Enter count: \", 0");
        Data.AppendLine();
        Data.AppendLine("    ; Messages");
        Data.AppendLine("    msgTotal     BYTE \"Total     : \", 0");
        Data.AppendLine("    msgAverage   BYTE \"Average   : \", 0");
        Data.AppendLine("    msgGrade     BYTE \"Grade     : \", 0");
        Data.AppendLine("    msgMax       BYTE \"Max Marks : \", 0");
        Data.AppendLine("    msgMin       BYTE \"Min Marks : \", 0");
        Data.AppendLine("    msgPass      BYTE \"Result    : PASS\", 0");
        Data.AppendLine("    msgFail      BYTE \"Result    : FAIL\", 0");
        Data.AppendLine("    msgFound     BYTE \"Element found at index: \", 0");
        Data.AppendLine("    msgNotFound  BYTE \"Element not found.\", 0");
        Data.AppendLine("    msgError     BYTE \"Invalid input! Enter value between 0 and 100.\", 0");
        Data.AppendLine("    msgResult    BYTE \"Result: \", 0");
        Data.AppendLine("    msgSorted    BYTE \"Sorted array:\", 0");
        Data.AppendLine("    msgReversed  BYTE \"Reversed array:\", 0");
        Data.AppendLine("    msgPrime     BYTE \"Number is prime.\", 0");
        Data.AppendLine("    msgNotPrime  BYTE \"Number is not prime.\", 0");
        Data.AppendLine("    msgEven      BYTE \"Number is even.\", 0");
        Data.AppendLine("    msgOdd       BYTE \"Number is odd.\", 0");
        Data.AppendLine("    msgMenu      BYTE \"1.Add  2.Subtract  3.Multiply  4.Divide  5.Exit\", 0");
        Data.AppendLine("    msgMenuMod   BYTE \"1.Add  2.Subtract  3.Multiply  4.Divide  5.Modulo  6.Exit\", 0");
        Data.AppendLine("    msgDivZero   BYTE \"Cannot divide by zero.\", 0");
        Data.AppendLine("    msgQuotient  BYTE \"Quotient  : \", 0");
        Data.AppendLine("    msgRemainder BYTE \"Remainder : \", 0");
        Data.AppendLine("    reportHdr    BYTE \"========== STUDENT REPORT ==========\", 0");
        Data.AppendLine("    reportFtr    BYTE \"====================================\", 0");
        Data.AppendLine("    colonSp      BYTE \": \", 0");
        Data.AppendLine("    spaceMsg     BYTE \" \", 0");
        Data.AppendLine("    newLine      BYTE 0Dh, 0Ah, 0");
    }

    protected static string Dup(DataSize size, int count, bool zero = false)
    {
        string t = size switch { DataSize.Byte => "BYTE", DataSize.Word => "WORD", DataSize.Qword => "QWORD", _ => "DWORD" };
        string init = size == DataSize.Byte || size == DataSize.Word || zero ? "0" : "?";
        return $"{t} {count} DUP({init})";
    }
}

public sealed class ComposableEmitter
{
    private readonly MasmConfig _config;
    private readonly StringBuilder _data;
    private readonly StringBuilder _main;
    private readonly StringBuilder _procs;

    public ComposableEmitter(MasmConfig config, StringBuilder data, StringBuilder main, StringBuilder procs)
    {
        _config = config;
        _data = data;
        _main = main;
        _procs = procs;
    }

    public static bool ShouldUse(OperationSpec spec)
    {
        string p = spec.Prompt.ToLowerInvariant();
        if (Has(spec, LabTaskKind.StructureStringCopy) && Regex.IsMatch(p, @"\b(procedure|proc|function|structure|struct)\b"))
            return true;
        if (spec.LabTasks.Count < 2)
            return false;

        bool explicitComposition = Regex.IsMatch(p, @"\b(with|using|and)\b.*\b(stack|structure|struct|color|colored|search|sort|copy|rightmost|leftmost|adc|sbb|64[- ]bit)\b");
        bool multiBit = Count(spec, LabTaskKind.BitManipulationDI, LabTaskKind.BitManipulationAX, LabTaskKind.BitManipulationRAX) > 1;
        bool arithmetic = Has(spec, LabTaskKind.ArithmeticInstructionDemo) && (Has(spec, LabTaskKind.AdvancedRegisterArithmetic64) || Has(spec, LabTaskKind.FlagsVerificationDemo));
        bool sortSearchColor = Has(spec, LabTaskKind.BubbleSort) && Has(spec, LabTaskKind.LinearSearch);
        bool structureCopy = Has(spec, LabTaskKind.StructureStringCopy) && Has(spec, LabTaskKind.StringCopy);
        bool studentStack = Has(spec, LabTaskKind.InputMarksArray) && Has(spec, LabTaskKind.StackSumProcedure);
        return explicitComposition || multiBit || arithmetic || sortSearchColor || structureCopy || studentStack;
    }

    public void Emit(OperationSpec spec)
    {
        if (_config.TargetArch == TargetArch.Irvine64)
            Emit64(spec);
        else
            Emit32(spec);
    }

    private void Emit32(OperationSpec spec)
    {
        if (Has(spec, LabTaskKind.InputMarksArray) && Has(spec, LabTaskKind.StackSumProcedure)) { EmitStudentStack32(spec); return; }
        if (Has(spec, LabTaskKind.StructureStringCopy)) { EmitStructureStringCopy32(spec); return; }
        if (Count(spec, LabTaskKind.BitManipulationDI, LabTaskKind.BitManipulationAX, LabTaskKind.BitManipulationRAX) > 1) { EmitBitComposition32(spec); return; }
        if (Has(spec, LabTaskKind.ArithmeticInstructionDemo)) { EmitArithmeticComposition32(spec); return; }
        if (Has(spec, LabTaskKind.BubbleSort) && Has(spec, LabTaskKind.LinearSearch)) { EmitArraySortSearchColor32(spec); return; }
        EmitArithmeticComposition32(spec);
    }

    private void Emit64(OperationSpec spec)
    {
        if (Has(spec, LabTaskKind.InputMarksArray) && Has(spec, LabTaskKind.StackSumProcedure)) { EmitStudentStack64(spec); return; }
        if (Has(spec, LabTaskKind.StructureStringCopy)) { EmitStructureStringCopy64(spec); return; }
        if (Count(spec, LabTaskKind.BitManipulationDI, LabTaskKind.BitManipulationAX, LabTaskKind.BitManipulationRAX) > 1) { EmitBitComposition64(spec); return; }
        if (Has(spec, LabTaskKind.ArithmeticInstructionDemo)) { EmitArithmeticComposition64(spec); return; }
        if (Has(spec, LabTaskKind.BubbleSort) && Has(spec, LabTaskKind.LinearSearch)) { EmitArraySortSearchColor64(spec); return; }
        EmitArithmeticComposition64(spec);
    }

    private static bool Has(OperationSpec spec, LabTaskKind kind) => spec.LabTasks.Any(t => t.Kind == kind);
    private static int Count(OperationSpec spec, params LabTaskKind[] kinds) => spec.LabTasks.Count(t => kinds.Contains(t.Kind));
    private static string RequestedProc(OperationSpec spec, LabTaskKind kind, string fallback) =>
        spec.LabTasks.FirstOrDefault(t => t.Kind == kind && !string.IsNullOrWhiteSpace(t.ProcedureName))?.ProcedureName ?? fallback;

    private void EmitStudentStack32(OperationSpec spec)
    {
        int n = Math.Clamp(spec.LabTasks.FirstOrDefault(t => t.Kind == LabTaskKind.InputMarksArray)?.Count ?? spec.ArraySize, 3, 8);
        string calcProc = RequestedProc(spec, LabTaskKind.CalculateTotal, "CalcTotalStack");
        _data.AppendLine("    studentName BYTE \"Ayesha Khan\", 0");
        _data.AppendLine("    rollNo      BYTE \"CS-101\", 0");
        _data.AppendLine($"    marks       DWORD {string.Join(", ", Enumerable.Range(0, n).Select(i => 70 + (i * 5 % 25)))}");
        _data.AppendLine("    total       DWORD ?");
        _data.AppendLine("    average     DWORD ?");
        _data.AppendLine("    maxMark     DWORD ?");
        _data.AppendLine("    minMark     DWORD ?");
        _data.AppendLine("    grade       BYTE ?");
        _data.AppendLine("    hdr         BYTE \"========== STUDENT REPORT ==========\", 0");
        _data.AppendLine("    msgName     BYTE \"Name      : \", 0");
        _data.AppendLine("    msgRoll     BYTE \"Roll No   : \", 0");
        _data.AppendLine("    msgTotal    BYTE \"Total     : \", 0");
        _data.AppendLine("    msgAverage  BYTE \"Average   : \", 0");
        _data.AppendLine("    msgGrade    BYTE \"Grade     : \", 0");
        _data.AppendLine("    msgMax      BYTE \"Max Marks : \", 0");
        _data.AppendLine("    msgMin      BYTE \"Min Marks : \", 0");
        _data.AppendLine("    msgPass     BYTE \"Result    : PASS\", 0");
        _data.AppendLine("    msgFail     BYTE \"Result    : FAIL\", 0");
        _data.AppendLine("    ftr         BYTE \"====================================\", 0");

        for (int i = n - 1; i >= 0; i--)
        {
            _main.AppendLine($"    mov  eax, marks[{i * 4}]");
            _main.AppendLine("    push eax");
        }
        _main.AppendLine($"    call {calcProc}");
        _main.AppendLine($"    add  esp, {n * 4}");
        _main.AppendLine("    mov  total, eax");
        _main.AppendLine("    mov  ebx, " + n);
        _main.AppendLine("    xor  edx, edx");
        _main.AppendLine("    div  ebx");
        _main.AppendLine("    mov  average, eax");
        _main.AppendLine("    call FindMaxMark");
        _main.AppendLine("    call FindMinMark");
        _main.AppendLine("    call AssignGrade");
        _main.AppendLine("    call DisplayReport");

        _procs.AppendLine($"{calcProc} PROC");
        _procs.AppendLine("    push ebp");
        _procs.AppendLine("    mov  ebp, esp");
        _procs.AppendLine("    push ebx");
        _procs.AppendLine("    xor  eax, eax");
        for (int i = 0; i < n; i++)
            _procs.AppendLine($"    add  eax, [ebp+{8 + i * 4}]");
        _procs.AppendLine("    pop  ebx");
        _procs.AppendLine("    pop  ebp");
        _procs.AppendLine("    ret");
        _procs.AppendLine($"{calcProc} ENDP");
        _procs.AppendLine();
        _procs.AppendLine("FindMaxMark PROC");
        _procs.AppendLine("    push esi");
        _procs.AppendLine("    push ecx");
        _procs.AppendLine("    lea  esi, marks");
        _procs.AppendLine($"    mov  ecx, {n - 1}");
        _procs.AppendLine("    mov  eax, [esi]");
        _procs.AppendLine("    add  esi, 4");
        _procs.AppendLine("findMax_loop_1:");
        _procs.AppendLine("    cmp  [esi], eax");
        _procs.AppendLine("    jle  findMax_skip_1");
        _procs.AppendLine("    mov  eax, [esi]");
        _procs.AppendLine("findMax_skip_1:");
        _procs.AppendLine("    add  esi, 4");
        _procs.AppendLine("    dec  ecx");
        _procs.AppendLine("    jnz  findMax_loop_1");
        _procs.AppendLine("    mov  maxMark, eax");
        _procs.AppendLine("    pop  ecx");
        _procs.AppendLine("    pop  esi");
        _procs.AppendLine("    ret");
        _procs.AppendLine("FindMaxMark ENDP");
        _procs.AppendLine();
        _procs.AppendLine("FindMinMark PROC");
        _procs.AppendLine("    push esi");
        _procs.AppendLine("    push ecx");
        _procs.AppendLine("    lea  esi, marks");
        _procs.AppendLine($"    mov  ecx, {n - 1}");
        _procs.AppendLine("    mov  eax, [esi]");
        _procs.AppendLine("    add  esi, 4");
        _procs.AppendLine("findMin_loop_1:");
        _procs.AppendLine("    cmp  [esi], eax");
        _procs.AppendLine("    jge  findMin_skip_1");
        _procs.AppendLine("    mov  eax, [esi]");
        _procs.AppendLine("findMin_skip_1:");
        _procs.AppendLine("    add  esi, 4");
        _procs.AppendLine("    dec  ecx");
        _procs.AppendLine("    jnz  findMin_loop_1");
        _procs.AppendLine("    mov  minMark, eax");
        _procs.AppendLine("    pop  ecx");
        _procs.AppendLine("    pop  esi");
        _procs.AppendLine("    ret");
        _procs.AppendLine("FindMinMark ENDP");
        _procs.AppendLine();
        AppendGradeAndReport32();
    }

    private void AppendGradeAndReport32()
    {
        _procs.AppendLine("AssignGrade PROC");
        _procs.AppendLine("    mov  eax, average");
        _procs.AppendLine("    cmp  eax, 90");
        _procs.AppendLine("    jge  assign_A_1");
        _procs.AppendLine("    cmp  eax, 80");
        _procs.AppendLine("    jge  assign_B_1");
        _procs.AppendLine("    cmp  eax, 70");
        _procs.AppendLine("    jge  assign_C_1");
        _procs.AppendLine("    mov  grade, 'F'");
        _procs.AppendLine("    ret");
        _procs.AppendLine("assign_A_1:");
        _procs.AppendLine("    mov  grade, 'A'");
        _procs.AppendLine("    ret");
        _procs.AppendLine("assign_B_1:");
        _procs.AppendLine("    mov  grade, 'B'");
        _procs.AppendLine("    ret");
        _procs.AppendLine("assign_C_1:");
        _procs.AppendLine("    mov  grade, 'C'");
        _procs.AppendLine("    ret");
        _procs.AppendLine("AssignGrade ENDP");
        _procs.AppendLine();
        _procs.AppendLine("DisplayReport PROC");
        _procs.AppendLine("    lea  edx, hdr");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgName");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    lea  edx, studentName");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgRoll");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    lea  edx, rollNo");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgTotal");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    mov  eax, total");
        _procs.AppendLine("    call WriteDec");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgAverage");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    mov  eax, average");
        _procs.AppendLine("    call WriteDec");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgGrade");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    mov  al, grade");
        _procs.AppendLine("    call WriteChar");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgMax");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    mov  eax, maxMark");
        _procs.AppendLine("    call WriteDec");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, msgMin");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    mov  eax, minMark");
        _procs.AppendLine("    call WriteDec");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    cmp  average, 40");
        _procs.AppendLine("    jl   report_fail_1");
        _procs.AppendLine("    lea  edx, msgPass");
        _procs.AppendLine("    jmp  report_print_1");
        _procs.AppendLine("report_fail_1:");
        _procs.AppendLine("    lea  edx, msgFail");
        _procs.AppendLine("report_print_1:");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    lea  edx, ftr");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    ret");
        _procs.AppendLine("DisplayReport ENDP");
    }

    private void EmitStructureStringCopy32(OperationSpec spec)
    {
        string proc = RequestedProc(spec, LabTaskKind.StructureStringCopy, "CopyStringProc");
        _data.AppendLine("    StringRecord STRUCT");
        _data.AppendLine("        source DWORD ?");
        _data.AppendLine("        target DWORD ?");
        _data.AppendLine("    StringRecord ENDS");
        _data.AppendLine("    sourceText BYTE \"Computer Science Lab\", 0");
        _data.AppendLine("    destText   BYTE 80 DUP(0)");
        _data.AppendLine("    stringRec  StringRecord <OFFSET sourceText, OFFSET destText>");
        _data.AppendLine("    msgCopied  BYTE \"Copied string: \", 0");
        _main.AppendLine("    push OFFSET stringRec");
        _main.AppendLine($"    call {proc}");
        _main.AppendLine("    add  esp, 4");
        _main.AppendLine("    lea  edx, msgCopied");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    lea  edx, destText");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    call Crlf");
        _procs.AppendLine($"{proc} PROC");
        _procs.AppendLine("    push ebp");
        _procs.AppendLine("    mov  ebp, esp");
        _procs.AppendLine("    push ebx");
        _procs.AppendLine("    push esi");
        _procs.AppendLine("    push edi");
        _procs.AppendLine("    mov  ebx, [ebp+8]");
        _procs.AppendLine("    mov  esi, [ebx]");
        _procs.AppendLine("    mov  edi, [ebx+4]");
        _procs.AppendLine("copyString_loop_1:");
        _procs.AppendLine("    mov  al, [esi]");
        _procs.AppendLine("    mov  [edi], al");
        _procs.AppendLine("    inc  esi");
        _procs.AppendLine("    inc  edi");
        _procs.AppendLine("    cmp  al, 0");
        _procs.AppendLine("    jne  copyString_loop_1");
        _procs.AppendLine("    pop  edi");
        _procs.AppendLine("    pop  esi");
        _procs.AppendLine("    pop  ebx");
        _procs.AppendLine("    pop  ebp");
        _procs.AppendLine("    ret");
        _procs.AppendLine($"{proc} ENDP");
    }

    private void EmitBitComposition32(OperationSpec spec)
    {
        _data.AppendLine("    msgDI      BYTE \"DI after setting rightmost 5 bits: \", 0");
        _data.AppendLine("    msgAX      BYTE \"AX after setting rightmost 4 bits: \", 0");
        _data.AppendLine("    msgRaxNote BYTE \"RAX requested; Irvine32 shows low 32-bit EAX mask: \", 0");
        if (Has(spec, LabTaskKind.BitManipulationDI))
        {
            _main.AppendLine("    mov  di, 1234h");
            _main.AppendLine("    or   di, 001Fh");
            _main.AppendLine("    lea  edx, msgDI");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    movzx eax, di");
            _main.AppendLine("    call WriteHex");
            _main.AppendLine("    call Crlf");
        }
        if (Has(spec, LabTaskKind.BitManipulationAX))
        {
            _main.AppendLine("    mov  ax, 0A5A0h");
            _main.AppendLine("    or   ax, 000Fh");
            _main.AppendLine("    lea  edx, msgAX");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    movzx eax, ax");
            _main.AppendLine("    call WriteHex");
            _main.AppendLine("    call Crlf");
        }
        if (Has(spec, LabTaskKind.BitManipulationRAX))
        {
            _main.AppendLine("    mov  eax, 0A5A5A5A5h");
            _main.AppendLine("    and  eax, 1FFFFFFFh");
            _main.AppendLine("    lea  edx, msgRaxNote");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    call WriteHex");
            _main.AppendLine("    call Crlf");
        }
    }

    private void EmitArithmeticComposition32(OperationSpec spec)
    {
        _data.AppendLine("    msgTitle BYTE \"ADD ADC SUB SBB INC DEC NEG MUL DIV demo\", 0");
        _data.AppendLine("    msgQ     BYTE \"Quotient: \", 0");
        _data.AppendLine("    msgR     BYTE \"Remainder: \", 0");
        _data.AppendLine("    quotient DWORD ?");
        _data.AppendLine("    remainder DWORD ?");
        _main.AppendLine("    lea  edx, msgTitle");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    mov  al, 0FEh");
        _main.AppendLine("    add  al, 1");
        _main.AppendLine("    adc  al, 0");
        _main.AppendLine("    sub  al, 2");
        _main.AppendLine("    sbb  al, 0");
        _main.AppendLine("    inc  al");
        _main.AppendLine("    dec  al");
        _main.AppendLine("    neg  al");
        _main.AppendLine("    mov  al, 12");
        _main.AppendLine("    mov  bl, 3");
        _main.AppendLine("    mul  bl");
        _main.AppendLine("    mov  al, 48");
        _main.AppendLine("    xor  ah, ah");
        _main.AppendLine("    mov  bl, 5");
        _main.AppendLine("    div  bl");
        _main.AppendLine("    mov  ax, 1000");
        _main.AppendLine("    add  ax, 25");
        _main.AppendLine("    adc  ax, 0");
        _main.AppendLine("    sub  ax, 7");
        _main.AppendLine("    sbb  ax, 0");
        _main.AppendLine("    inc  ax");
        _main.AppendLine("    dec  ax");
        _main.AppendLine("    neg  ax");
        _main.AppendLine("    mov  ax, 1000");
        _main.AppendLine("    xor  dx, dx");
        _main.AppendLine("    mov  bx, 7");
        _main.AppendLine("    div  bx");
        _main.AppendLine("    mov  eax, 100000");
        _main.AppendLine("    add  eax, 250");
        _main.AppendLine("    adc  eax, 0");
        _main.AppendLine("    sub  eax, 100");
        _main.AppendLine("    sbb  eax, 0");
        _main.AppendLine("    inc  eax");
        _main.AppendLine("    dec  eax");
        _main.AppendLine("    neg  eax");
        _main.AppendLine("    mov  eax, 100000");
        _main.AppendLine("    mov  ebx, 13");
        _main.AppendLine("    mul  ebx");
        _main.AppendLine("    mov  eax, 100000");
        _main.AppendLine("    xor  edx, edx");
        _main.AppendLine("    mov  ebx, 7");
        _main.AppendLine("    div  ebx");
        _main.AppendLine("    mov  quotient, eax");
        _main.AppendLine("    mov  remainder, edx");
        _main.AppendLine("    lea  edx, msgQ");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    mov  eax, quotient");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    lea  edx, msgR");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    mov  eax, remainder");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    call Crlf");
    }

    private void EmitArraySortSearchColor32(OperationSpec spec)
    {
        int n = spec.ArraySize > 0 ? spec.ArraySize : 5;
        if (spec.UseInput)
        {
            _data.AppendLine("    promptNum BYTE \"Enter number: \", 0");
            _data.AppendLine($"    numbers   DWORD {n} DUP(?)");
        }
        else
        {
            _data.AppendLine($"    numbers   DWORD {string.Join(", ", System.Linq.Enumerable.Range(0, n).Select(i => 42 + i * 3 % 17))}");
        }
        _data.AppendLine("    searchKey DWORD 19");
        _data.AppendLine("    msgSorted BYTE \"Sorted array:\", 0");
        _data.AppendLine("    msgFound  BYTE \"Search key found at index: \", 0");
        _data.AppendLine("    msgMiss   BYTE \"Search key not found\", 0");
        _data.AppendLine("    spaceMsg  BYTE \" \", 0");
        if (spec.UseInput)
        {
            _main.AppendLine("    lea  esi, numbers");
            _main.AppendLine($"    mov  ecx, {n}");
            _main.AppendLine("main_in_loop_1:");
            _main.AppendLine("    lea  edx, promptNum");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    call ReadInt");
            _main.AppendLine("    mov  [esi], eax");
            _main.AppendLine("    add  esi, 4");
            _main.AppendLine("    loop main_in_loop_1");
            _main.AppendLine("    call Crlf");
        }
        _main.AppendLine("    lea  esi, numbers");
        _main.AppendLine("    mov  ecx, 5");
        _main.AppendLine("printArray_loop_1:");
        _main.AppendLine("    mov  eax, [esi]");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    lea  edx, spaceMsg");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    add  esi, 4");
        _main.AppendLine("    dec  ecx");
        _main.AppendLine("    jnz  printArray_loop_1");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    call LinearSearchArray");
        _main.AppendLine("    mov  eax, 7");
        _main.AppendLine("    call SetTextColor");
        _procs.AppendLine("BubbleSortArray PROC");
        _procs.AppendLine("    pushad");
        _procs.AppendLine("    mov  edx, 4");
        _procs.AppendLine("sort_outer_1:");
        _procs.AppendLine("    lea  esi, numbers");
        _procs.AppendLine("    mov  ecx, edx");
        _procs.AppendLine("sort_inner_1:");
        _procs.AppendLine("    mov  eax, [esi]");
        _procs.AppendLine("    mov  ebx, [esi+4]");
        _procs.AppendLine("    cmp  eax, ebx");
        _procs.AppendLine("    jle  sort_skip_1");
        _procs.AppendLine("    mov  [esi], ebx");
        _procs.AppendLine("    mov  [esi+4], eax");
        _procs.AppendLine("sort_skip_1:");
        _procs.AppendLine("    add  esi, 4");
        _procs.AppendLine("    dec  ecx");
        _procs.AppendLine("    jnz  sort_inner_1");
        _procs.AppendLine("    dec  edx");
        _procs.AppendLine("    jnz  sort_outer_1");
        _procs.AppendLine("    popad");
        _procs.AppendLine("    ret");
        _procs.AppendLine("BubbleSortArray ENDP");
        _procs.AppendLine();
        _procs.AppendLine("LinearSearchArray PROC");
        _procs.AppendLine("    pushad");
        _procs.AppendLine("    lea  esi, numbers");
        _procs.AppendLine("    mov  ecx, 5");
        _procs.AppendLine("    xor  ebx, ebx");
        _procs.AppendLine("search_loop_1:");
        _procs.AppendLine("    mov  eax, [esi]");
        _procs.AppendLine("    cmp  eax, searchKey");
        _procs.AppendLine("    je   search_found_1");
        _procs.AppendLine("    add  esi, 4");
        _procs.AppendLine("    inc  ebx");
        _procs.AppendLine("    dec  ecx");
        _procs.AppendLine("    jnz  search_loop_1");
        _procs.AppendLine("    lea  edx, msgMiss");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("    jmp  search_done_1");
        _procs.AppendLine("search_found_1:");
        _procs.AppendLine("    lea  edx, msgFound");
        _procs.AppendLine("    call WriteString");
        _procs.AppendLine("    mov  eax, ebx");
        _procs.AppendLine("    call WriteDec");
        _procs.AppendLine("    call Crlf");
        _procs.AppendLine("search_done_1:");
        _procs.AppendLine("    popad");
        _procs.AppendLine("    ret");
        _procs.AppendLine("LinearSearchArray ENDP");
    }

    private void EmitStructureStringCopy64(OperationSpec spec)
    {
        string proc = RequestedProc(spec, LabTaskKind.StructureStringCopy, "CopyStringProc");
        _data.AppendLine("    StringRecord STRUCT");
        _data.AppendLine("        source QWORD ?");
        _data.AppendLine("        target QWORD ?");
        _data.AppendLine("    StringRecord ENDS");
        _data.AppendLine("    sourceText BYTE \"Computer Science Lab\", 0");
        _data.AppendLine("    destText   BYTE 80 DUP(0)");
        _data.AppendLine("    stringRec  StringRecord <OFFSET sourceText, OFFSET destText>");
        _data.AppendLine("    msgCopied  BYTE \"Copied string: \", 0");
        _main.AppendLine("    lea  rcx, stringRec");
        _main.AppendLine($"    call {proc}");
        _main.AppendLine("    lea  rdx, msgCopied");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    lea  rdx, destText");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    call Crlf");
        _procs.AppendLine($"{proc} PROC");
        _procs.AppendLine("    push rbx");
        _procs.AppendLine("    push rsi");
        _procs.AppendLine("    push rdi");
        _procs.AppendLine("    push r12");
        _procs.AppendLine("    sub  rsp, 40");
        _procs.AppendLine("    mov  rbx, rcx");
        _procs.AppendLine("    mov  rsi, [rbx]");
        _procs.AppendLine("    mov  rdi, [rbx+8]");
        _procs.AppendLine("copyString64_loop_1:");
        _procs.AppendLine("    mov  al, [rsi]");
        _procs.AppendLine("    mov  [rdi], al");
        _procs.AppendLine("    inc  rsi");
        _procs.AppendLine("    inc  rdi");
        _procs.AppendLine("    cmp  al, 0");
        _procs.AppendLine("    jne  copyString64_loop_1");
        _procs.AppendLine("    add  rsp, 40");
        _procs.AppendLine("    pop  r12");
        _procs.AppendLine("    pop  rdi");
        _procs.AppendLine("    pop  rsi");
        _procs.AppendLine("    pop  rbx");
        _procs.AppendLine("    ret");
        _procs.AppendLine($"{proc} ENDP");
    }

    private void EmitBitComposition64(OperationSpec spec)
    {
        _data.AppendLine("    msgDI     BYTE \"DI after setting rightmost 5 bits: \", 0");
        _data.AppendLine("    msgAX     BYTE \"AX after setting rightmost 4 bits: \", 0");
        _data.AppendLine("    msgRAX    BYTE \"RAX after clearing leftmost 3 bits: \", 0");
        _data.AppendLine("    raxBefore QWORD ?");
        _data.AppendLine("    raxAfter  QWORD ?");
        if (Has(spec, LabTaskKind.BitManipulationDI))
        {
            _main.AppendLine("    mov  di, 1234h");
            _main.AppendLine("    or   di, 001Fh");
            _main.AppendLine("    lea  rdx, msgDI");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    movzx rax, di");
            _main.AppendLine("    call WriteDec");
            _main.AppendLine("    call Crlf");
        }
        if (Has(spec, LabTaskKind.BitManipulationAX))
        {
            _main.AppendLine("    mov  ax, 0A5A0h");
            _main.AppendLine("    or   ax, 000Fh");
            _main.AppendLine("    lea  rdx, msgAX");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    movzx rax, ax");
            _main.AppendLine("    call WriteDec");
            _main.AppendLine("    call Crlf");
        }
        if (Has(spec, LabTaskKind.BitManipulationRAX))
        {
            _main.AppendLine("    mov  rax, 0F5A5A5A5A5A5A5A5h");
            _main.AppendLine("    mov  raxBefore, rax");
            _main.AppendLine("    mov  rbx, 1FFFFFFFFFFFFFFFh");
            _main.AppendLine("    and  rax, rbx");
            _main.AppendLine("    xor  rax, rbx");
            _main.AppendLine("    mov  raxAfter, rax");
            _main.AppendLine("    lea  rdx, msgRAX");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    mov  rax, raxAfter");
            _main.AppendLine("    call WriteDec");
            _main.AppendLine("    call Crlf");
        }
    }

    private void EmitArithmeticComposition64(OperationSpec spec)
    {
        _data.AppendLine("    msgTitle BYTE \"8/16/32/64-bit arithmetic instruction demo\", 0");
        _data.AppendLine("    msgQ     BYTE \"64-bit quotient: \", 0");
        _data.AppendLine("    msgR     BYTE \"64-bit remainder: \", 0");
        _data.AppendLine("    quotient QWORD ?");
        _data.AppendLine("    remainder QWORD ?");
        _main.AppendLine("    lea  rdx, msgTitle");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    mov  al, 0FEh");
        _main.AppendLine("    add  al, 1");
        _main.AppendLine("    adc  al, 0");
        _main.AppendLine("    sub  al, 2");
        _main.AppendLine("    sbb  al, 0");
        _main.AppendLine("    inc  al");
        _main.AppendLine("    dec  al");
        _main.AppendLine("    neg  al");
        _main.AppendLine("    mov  al, 12");
        _main.AppendLine("    mov  bl, 3");
        _main.AppendLine("    mul  bl");
        _main.AppendLine("    mov  al, 48");
        _main.AppendLine("    xor  ah, ah");
        _main.AppendLine("    mov  bl, 5");
        _main.AppendLine("    div  bl");
        _main.AppendLine("    mov  ax, 1000");
        _main.AppendLine("    add  ax, 25");
        _main.AppendLine("    adc  ax, 0");
        _main.AppendLine("    sub  ax, 7");
        _main.AppendLine("    sbb  ax, 0");
        _main.AppendLine("    inc  ax");
        _main.AppendLine("    dec  ax");
        _main.AppendLine("    neg  ax");
        _main.AppendLine("    mov  ax, 1000");
        _main.AppendLine("    xor  dx, dx");
        _main.AppendLine("    mov  bx, 7");
        _main.AppendLine("    div  bx");
        _main.AppendLine("    mov  eax, 100000");
        _main.AppendLine("    add  eax, 250");
        _main.AppendLine("    adc  eax, 0");
        _main.AppendLine("    sub  eax, 100");
        _main.AppendLine("    sbb  eax, 0");
        _main.AppendLine("    inc  eax");
        _main.AppendLine("    dec  eax");
        _main.AppendLine("    neg  eax");
        _main.AppendLine("    mov  eax, 100000");
        _main.AppendLine("    xor  edx, edx");
        _main.AppendLine("    mov  ebx, 7");
        _main.AppendLine("    div  ebx");
        _main.AppendLine("    mov  rax, 100000000");
        _main.AppendLine("    mov  rbx, 300");
        _main.AppendLine("    mul  rbx");
        _main.AppendLine("    mov  rax, 100000000");
        _main.AppendLine("    xor  rdx, rdx");
        _main.AppendLine("    mov  rbx, 13");
        _main.AppendLine("    div  rbx");
        _main.AppendLine("    mov  quotient, rax");
        _main.AppendLine("    mov  remainder, rdx");
        _main.AppendLine("    lea  rdx, msgQ");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    mov  rax, quotient");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    lea  rdx, msgR");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    mov  rax, remainder");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    call Crlf");
    }

    private void EmitArraySortSearchColor64(OperationSpec spec)
    {
        int n = spec.ArraySize > 0 ? spec.ArraySize : 5;
        if (spec.UseInput)
        {
            _data.AppendLine("    promptNum BYTE \"Enter number: \", 0");
            _data.AppendLine($"    numbers   QWORD {n} DUP(?)");
        }
        else
        {
            _data.AppendLine($"    numbers   QWORD {string.Join(", ", Enumerable.Range(0, n).Select(i => 42 + i * 3 % 17))}");
        }
        _data.AppendLine("    searchKey QWORD 19");
        if (spec.UseInput)
            _data.AppendLine("    promptKey BYTE \"Enter key to search: \", 0");
        _data.AppendLine("    msgSorted BYTE \"Sorted array:\", 0");
        _data.AppendLine("    msgFound  BYTE \"Search key found at index: \", 0");
        _data.AppendLine("    msgMiss   BYTE \"Search key not found\", 0");
        _data.AppendLine("    spaceMsg  BYTE \" \", 0");
        _main.AppendLine("    ; Irvine64 has no SetTextColor helper in this portable profile.");

        if (spec.UseInput)
        {
            _main.AppendLine("    lea  rsi, numbers");
            _main.AppendLine($"    mov  r12, {n}");
            _main.AppendLine("main_in_loop_1:");
            _main.AppendLine("    lea  rdx, promptNum");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    call ReadInt");
            _main.AppendLine("    mov  [rsi], rax");
            _main.AppendLine("    add  rsi, 8");
            _main.AppendLine("    dec  r12");
            _main.AppendLine("    jnz  main_in_loop_1");
            _main.AppendLine("    lea  rdx, promptKey");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    call ReadInt");
            _main.AppendLine("    mov  searchKey, rax");
            _main.AppendLine("    call Crlf");
        }

        _main.AppendLine("    call BubbleSortArray");
        _main.AppendLine("    lea  rdx, msgSorted");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    lea  rsi, numbers");
        _main.AppendLine($"    mov  r12, {n}");
        _main.AppendLine("print64_loop_1:");
        _main.AppendLine("    mov  rax, [rsi]");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    lea  rdx, spaceMsg");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    add  rsi, 8");
        _main.AppendLine("    dec  r12");
        _main.AppendLine("    jnz  print64_loop_1");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    call LinearSearchArray");
        _procs.Append(BubbleSortProc64Local(n));
        _procs.Append(SearchProc64Local(n));
    }

    private static string BubbleSortProc64Local(int n) =>
        $"BubbleSortArray PROC\r\n    push rbx\r\n    push rsi\r\n    push rdi\r\n    push r12\r\n    sub  rsp, 40\r\n    mov  rdx, {n - 1}\r\nsort64_outer_1:\r\n    lea  rsi, numbers\r\n    mov  rcx, rdx\r\nsort64_inner_1:\r\n    mov  rax, [rsi]\r\n    mov  rbx, [rsi+8]\r\n    cmp  rax, rbx\r\n    jle  sort64_skip_1\r\n    mov  [rsi], rbx\r\n    mov  [rsi+8], rax\r\nsort64_skip_1:\r\n    add  rsi, 8\r\n    dec  rcx\r\n    jnz  sort64_inner_1\r\n    dec  rdx\r\n    jnz  sort64_outer_1\r\n    add  rsp, 40\r\n    pop  r12\r\n    pop  rdi\r\n    pop  rsi\r\n    pop  rbx\r\n    ret\r\nBubbleSortArray ENDP\r\n\r\n";

    private static string SearchProc64Local(int n) =>
        $"LinearSearchArray PROC\r\n    push rbx\r\n    push rsi\r\n    push rdi\r\n    push r12\r\n    sub  rsp, 40\r\n    lea  rsi, numbers\r\n    mov  rcx, {n}\r\n    xor  rbx, rbx\r\nSearchArray_loop_1:\r\n    mov  rax, [rsi]\r\n    cmp  rax, searchKey\r\n    je   SearchArray_found_1\r\n    add  rsi, 8\r\n    inc  rbx\r\n    dec  rcx\r\n    jnz  SearchArray_loop_1\r\n    lea  rdx, msgMiss\r\n    call WriteString\r\n    call Crlf\r\n    jmp  SearchArray_done_1\r\nSearchArray_found_1:\r\n    lea  rdx, msgFound\r\n    call WriteString\r\n    mov  rax, rbx\r\n    call WriteDec\r\n    call Crlf\r\nSearchArray_done_1:\r\n    add  rsp, 40\r\n    pop  r12\r\n    pop  rdi\r\n    pop  rsi\r\n    pop  rbx\r\n    ret\r\nLinearSearchArray ENDP\r\n\r\n";

    private void EmitStudentStack64(OperationSpec spec)
    {
        int n = Math.Clamp(spec.LabTasks.FirstOrDefault(t => t.Kind == LabTaskKind.InputMarksArray)?.Count ?? spec.ArraySize, 3, 5);
        string calcProc = RequestedProc(spec, LabTaskKind.CalculateTotal, "CalcTotalStack");
        _data.AppendLine("    studentName BYTE \"Ayesha Khan\", 0");
        _data.AppendLine("    rollNo      BYTE \"CS-101\", 0");
        if (spec.UseInput)
        {
            _data.AppendLine("    promptMark  BYTE \"Enter mark: \", 0");
            _data.AppendLine($"    marks       QWORD {n} DUP(?)");
        }
        else
        {
            _data.AppendLine($"    marks       QWORD {string.Join(", ", Enumerable.Range(0, n).Select(i => 70 + (i * 5 % 25)))}");
        }
        _data.AppendLine("    total       QWORD ?");
        _data.AppendLine("    average     QWORD ?");
        _data.AppendLine("    msgTotal    BYTE \"Total: \", 0");
        _data.AppendLine("    msgAverage  BYTE \"Average: \", 0");
        if (spec.UseInput)
        {
            _main.AppendLine("    lea  rsi, marks");
            _main.AppendLine($"    mov  r12, {n}");
            _main.AppendLine("main_in_loop_1:");
            _main.AppendLine("    lea  rdx, promptMark");
            _main.AppendLine("    call WriteString");
            _main.AppendLine("    call ReadInt");
            _main.AppendLine("    mov  [rsi], rax");
            _main.AppendLine("    add  rsi, 8");
            _main.AppendLine("    dec  r12");
            _main.AppendLine("    jnz  main_in_loop_1");
        }
        for (int i = n - 1; i >= 0; i--)
        {
            _main.AppendLine($"    mov  rax, marks[{i * 8}]");
            _main.AppendLine("    push rax");
        }
        _main.AppendLine($"    call {calcProc}");
        _main.AppendLine($"    add  rsp, {n * 8}");
        _main.AppendLine("    mov  total, rax");
        _main.AppendLine($"    mov  rbx, {n}");
        _main.AppendLine("    xor  rdx, rdx");
        _main.AppendLine("    div  rbx");
        _main.AppendLine("    mov  average, rax");
        _main.AppendLine("    lea  rdx, msgTotal");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    mov  rax, total");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    call Crlf");
        _main.AppendLine("    lea  rdx, msgAverage");
        _main.AppendLine("    call WriteString");
        _main.AppendLine("    mov  rax, average");
        _main.AppendLine("    call WriteDec");
        _main.AppendLine("    call Crlf");
        _procs.AppendLine($"{calcProc} PROC");
        _procs.AppendLine("    push rbp");
        _procs.AppendLine("    mov  rbp, rsp");
        _procs.AppendLine("    push rbx");
        _procs.AppendLine("    push rsi");
        _procs.AppendLine("    push rdi");
        _procs.AppendLine("    push r12");
        _procs.AppendLine("    xor  rax, rax");
        for (int i = 0; i < n; i++)
            _procs.AppendLine($"    add  rax, [rbp+{16 + i * 8}]");
        _procs.AppendLine("    pop  r12");
        _procs.AppendLine("    pop  rdi");
        _procs.AppendLine("    pop  rsi");
        _procs.AppendLine("    pop  rbx");
        _procs.AppendLine("    pop  rbp");
        _procs.AppendLine("    ret");
        _procs.AppendLine($"{calcProc} ENDP");
    }
}

public static class AssemblyValidator
{
    public static void ValidateOrThrow(string asm, OperationSpec spec)
    {
        var errors = new List<string>();
        string normalized = asm.Replace("\r\n", "\n");
        int dataIndex = normalized.IndexOf("\n.data", StringComparison.OrdinalIgnoreCase);
        int codeIndex = normalized.IndexOf("\n.code", StringComparison.OrdinalIgnoreCase);
        if (dataIndex < 0 || codeIndex < 0 || dataIndex > codeIndex)
            errors.Add(".data must appear before .code.");

        if (spec.TargetArch == TargetArch.Irvine32 && !Regex.IsMatch(asm, @"(?im)^\s*END\s+main\s*$"))
            errors.Add("Irvine32 output must end with END main.");
        if (spec.TargetArch == TargetArch.Irvine64 && !Regex.IsMatch(asm, @"(?im)^\s*END\s*$"))
            errors.Add("Irvine64 output must end with END.");

        if (codeIndex >= 0)
        {
            string code = normalized[(codeIndex + 6)..];
            foreach (Match m in Regex.Matches(code, @"(?im)^\s*(?!(?:mov|cmp|add|sub|and|or|xor|imul|mul|div|idiv|lea|call|push|pop|inc|dec|test)\b)[A-Za-z_][A-Za-z0-9_]*\s+(BYTE|WORD|DWORD|QWORD|STRUCT)\b"))
                errors.Add("Data declaration appears after .code: " + m.Value.Trim());
        }

        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(asm, @"(?im)^\s*([A-Za-z_][A-Za-z0-9_]*):"))
        {
            if (!labels.Add(m.Groups[1].Value))
                errors.Add("Duplicate label: " + m.Groups[1].Value);
        }

        if (spec.TargetArch == TargetArch.Irvine64 &&
            Regex.IsMatch(asm, @"(?im)^\s*(and|or|xor)\s+rax\s*,\s*(?:0[0-9A-F]+h|[1-9][0-9A-F]{8,}h|\d{10,})\b"))
            errors.Add("64-bit AND/OR/XOR mask must be loaded into a register first.");

        string[] lines = normalized.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (!Regex.IsMatch(lines[i], @"(?i)^\s*div\s+"))
                continue;

            string window = string.Join("\n", lines.Skip(Math.Max(0, i - 5)).Take(Math.Min(i, 5)));
            bool cleared = Regex.IsMatch(window, @"(?i)\b(xor|mov)\s+(edx|rdx|dx|ah)\s*,\s*(\2|0)\b");
            if (!cleared)
                errors.Add("DIV without nearby EDX/RDX/DX/AH clearing near line " + (i + 1) + ".");
        }

        if (spec.LabTasks.Count > 0 && Regex.IsMatch(asm, @"Lab Master safe fallback result|unknown fallback", RegexOptions.IgnoreCase))
            errors.Add("Requested lab task produced fallback code.");

        if (errors.Count > 0)
            throw new InvalidOperationException("Generated assembly validation failed: " + string.Join(" ", errors.Distinct()));
    }
}

public sealed class Irvine32Emitter : MasmEmitter
{
    public Irvine32Emitter(MasmConfig config) : base(config) { }

    protected override string Wrap(OperationSpec spec)
    {
        StringBuilder sb = new();
        sb.AppendLine("; ============================================================");
        sb.AppendLine("; Program   : " + Title(spec));
        sb.AppendLine("; Author    : MasmGen (Auto-Generated)");
        sb.AppendLine("; Target    : Irvine32");
        sb.AppendLine("; Scenario  : " + spec.Scenario);
        sb.AppendLine("; Generated : " + Stamp());
        sb.AppendLine("; ============================================================");
        sb.AppendLine();
        sb.AppendLine("INCLUDE " + IncludePath("Irvine32.inc"));
        sb.AppendLine("includelib " + IncludePath("Irvine32.lib"));
        sb.AppendLine("includelib " + IncludePath("Kernel32.lib"));
        sb.AppendLine("includelib " + IncludePath("User32.lib"));
        sb.AppendLine();
        sb.AppendLine(".data");
        sb.Append(Data);
        sb.AppendLine();
        sb.AppendLine(".code");
        sb.AppendLine("main PROC");
        sb.Append(Main);
        sb.AppendLine("    exit");
        sb.AppendLine("main ENDP");
        sb.AppendLine();
        sb.AppendLine("; ---- Custom Procedures below main ----");
        sb.Append(Procs);
        sb.AppendLine("END main");
        return sb.ToString();
    }

    private static string Title(OperationSpec spec) => spec.Scenario.ToString();

    protected override void EmitStudentResult(OperationSpec spec)
    {
        int n = spec.ArraySize > 0 ? spec.ArraySize : 5;
        AddCommon32Messages();
        Data.AppendLine();
        Data.AppendLine("    ; Buffers");
        Data.AppendLine("    studentName  BYTE 50 DUP(0)");
        Data.AppendLine("    rollNo       BYTE 20 DUP(0)");
        Data.AppendLine();
        Data.AppendLine("    ; Arrays and scalars");
        Data.AppendLine($"    marks        DWORD {n} DUP(?)");
        Data.AppendLine("    total        DWORD ?");
        Data.AppendLine("    average      DWORD ?");
        Data.AppendLine("    maxMark      DWORD ?");
        Data.AppendLine("    minMark      DWORD ?");
        Data.AppendLine("    grade        BYTE  ?");
        Data.AppendLine("    subjectCount DWORD " + n);

        Main.AppendLine("    lea  edx, promptName");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    lea  edx, studentName");
        Main.AppendLine("    mov  ecx, SIZEOF studentName");
        Main.AppendLine("    call ReadString");
        Main.AppendLine("    lea  edx, promptRoll");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    lea  edx, rollNo");
        Main.AppendLine("    mov  ecx, SIZEOF rollNo");
        Main.AppendLine("    call ReadString");
        Main.AppendLine("    lea  esi, marks");
        Main.AppendLine($"    mov  ecx, {n}");
        Main.AppendLine("main_inputLoop_1:");
        Main.AppendLine("    push ecx");
        Main.AppendLine("    lea  edx, promptMark");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("main_validLoop_1:");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    cmp  eax, 0");
        Main.AppendLine("    jl   main_invalid_1");
        Main.AppendLine("    cmp  eax, 100");
        Main.AppendLine("    jg   main_invalid_1");
        Main.AppendLine("    jmp  main_validDone_1");
        Main.AppendLine("main_invalid_1:");
        Main.AppendLine("    lea  edx, msgError");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    jmp  main_validLoop_1");
        Main.AppendLine("main_validDone_1:");
        Main.AppendLine("    mov  [esi], eax");
        Main.AppendLine("    add  esi, 4");
        Main.AppendLine("    pop  ecx");
        Main.AppendLine("    dec  ecx");
        Main.AppendLine("    jnz  main_inputLoop_1");
        Main.AppendLine("    call CalcTotal");
        Main.AppendLine("    call CalcAverage");
        Main.AppendLine("    mov  eax, average");
        Main.AppendLine("    call AssignGrade");
        Main.AppendLine("    call FindMaxMark");
        Main.AppendLine("    call FindMinMark");
        Main.AppendLine("    call DisplayReport");

        Procs.AppendLine("CalcTotal PROC");
        Procs.AppendLine("    pushad");
        Procs.AppendLine("    lea  esi, marks");
        Procs.AppendLine($"    mov  ecx, {n}");
        Procs.AppendLine("    mov  ebx, 0");
        Procs.AppendLine("calcTotal_loop_1:");
        Procs.AppendLine("    add  ebx, [esi]");
        Procs.AppendLine("    add  esi, 4");
        Procs.AppendLine("    dec  ecx");
        Procs.AppendLine("    jnz  calcTotal_loop_1");
        Procs.AppendLine("    mov  total, ebx");
        Procs.AppendLine("    popad");
        Procs.AppendLine("    ret");
        Procs.AppendLine("CalcTotal ENDP");
        Procs.AppendLine();
        Procs.AppendLine("CalcAverage PROC");
        Procs.AppendLine("    pushad");
        Procs.AppendLine("    mov  eax, total");
        Procs.AppendLine("    xor  edx, edx");
        Procs.AppendLine($"    mov  ebx, {n}");
        Procs.AppendLine("    div  ebx");
        Procs.AppendLine("    mov  average, eax");
        Procs.AppendLine("    popad");
        Procs.AppendLine("    ret");
        Procs.AppendLine("CalcAverage ENDP");
        Procs.AppendLine();
        Procs.AppendLine(AssignGrade32());
        Procs.AppendLine(FindMax32("FindMaxMark", "marks", n, "maxMark"));
        Procs.AppendLine(FindMin32("FindMinMark", "marks", n, "minMark"));
        Procs.AppendLine(DisplayReport32());
    }

    protected override void EmitArrayStats(OperationSpec spec)
    {
        int n = spec.ArraySize;
        AddCommon32Messages();
        Data.AppendLine($"    numbers      DWORD {n} DUP(?)");
        Data.AppendLine("    total        DWORD ?");
        Data.AppendLine("    average      DWORD ?");
        Data.AppendLine("    maxMark      DWORD ?");
        Data.AppendLine("    minMark      DWORD ?");
        Data.AppendLine("    searchKey    DWORD ?");

        Main.Append(InputArray32("numbers", n, "promptNum"));
        Main.AppendLine("    call CalcArrayTotal");
        Main.AppendLine("    call CalcArrayAverage");
        Main.AppendLine("    call FindArrayMax");
        Main.AppendLine("    call FindArrayMin");
        if (spec.UseSort) Main.AppendLine("    call BubbleSortArray");
        if (spec.UseSearch)
        {
            Main.AppendLine("    lea  edx, promptKey");
            Main.AppendLine("    call WriteString");
            Main.AppendLine("    call ReadInt");
            Main.AppendLine("    mov  searchKey, eax");
            Main.AppendLine("    call SearchArray");
        }
        Main.AppendLine("    lea  edx, msgTotal");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, total");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, msgAverage");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, average");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, msgMax");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, maxMark");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, msgMin");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, minMark");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        if (spec.UseSort)
        {
            Main.AppendLine("    lea  edx, msgSorted");
            Main.AppendLine("    call WriteString");
            Main.AppendLine("    call Crlf");
            Main.Append(OutputArray32("numbers", n));
        }
        Procs.Append(CalcTotal32("CalcArrayTotal", "numbers", n, "total"));
        Procs.Append(CalcAverage32("CalcArrayAverage", n));
        Procs.Append(FindMax32("FindArrayMax", "numbers", n, "maxMark"));
        Procs.Append(FindMin32("FindArrayMin", "numbers", n, "minMark"));
        Procs.Append(BubbleSortProc32("BubbleSortArray", "numbers", n));
        Procs.Append(SearchProc32("SearchArray", "numbers", n, "searchKey"));
    }

    protected override void EmitCalculator(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    num1         DWORD ?");
        Data.AppendLine("    num2         DWORD ?");
        Data.AppendLine("    choice       DWORD ?");
        Data.AppendLine("    result       DWORD ?");
        Main.AppendLine("main_menuLoop_1:");
        Main.AppendLine("    call ShowMenu");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    mov  choice, eax");
        Main.AppendLine("    cmp  eax, 1");
        Main.AppendLine("    jl   main_done_1");
        Main.AppendLine("    cmp  eax, 6");
        Main.AppendLine("    jg   main_done_1");
        Main.AppendLine("    cmp  eax, 6");
        Main.AppendLine("    je   main_done_1");
        Main.AppendLine("    call ReadTwoNumbers");
        Main.AppendLine("    cmp  choice, 1");
        Main.AppendLine("    je   main_add_1");
        Main.AppendLine("    cmp  choice, 2");
        Main.AppendLine("    je   main_sub_1");
        Main.AppendLine("    cmp  choice, 3");
        Main.AppendLine("    je   main_mul_1");
        Main.AppendLine("    cmp  choice, 4");
        Main.AppendLine("    je   main_div_1");
        Main.AppendLine("    cmp  choice, 5");
        Main.AppendLine("    je   main_mod_1");
        Main.AppendLine("    jmp  main_menuLoop_1");
        Main.AppendLine("main_add_1:");
        Main.AppendLine("    call AddNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_sub_1:");
        Main.AppendLine("    call SubtractNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_mul_1:");
        Main.AppendLine("    call MultiplyNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_div_1:");
        Main.AppendLine("    call DivideNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_mod_1:");
        Main.AppendLine("    call ModuloNumbers");
        Main.AppendLine("main_show_1:");
        Main.AppendLine("    lea  edx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, result");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    jmp  main_menuLoop_1");
        Main.AppendLine("main_done_1:");
        Procs.Append(CalculatorProcs32());
    }

    protected override void EmitBubbleSort(OperationSpec spec)
    {
        spec.UseSort = true;
        EmitArrayStats(spec);
    }

    protected override void EmitLinearSearch(OperationSpec spec)
    {
        spec.UseSearch = true;
        EmitArrayStats(spec);
    }

    protected override void EmitReverseArray(OperationSpec spec)
    {
        int n = spec.ArraySize;
        AddCommon32Messages();
        Data.AppendLine($"    numbers      DWORD {n} DUP(?)");
        Main.Append(InputArray32("numbers", n, "promptNum"));
        Main.AppendLine("    call ReverseNumbers");
        Main.AppendLine("    lea  edx, msgReversed");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.Append(OutputArray32("numbers", n));
        Procs.Append(ReverseProc32("ReverseNumbers", "numbers", n));
    }

    protected override void EmitMultiplicationTable(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    inputN       DWORD ?");
        Main.AppendLine("    lea  edx, promptNum");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    mov  inputN, eax");
        Main.AppendLine("    mov  ecx, 10");
        Main.AppendLine("    mov  ebx, 1");
        Main.AppendLine("main_tableLoop_1:");
        Main.AppendLine("    push ecx");
        Main.AppendLine("    mov  eax, inputN");
        Main.AppendLine("    imul eax, ebx");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    inc  ebx");
        Main.AppendLine("    pop  ecx");
        Main.AppendLine("    dec  ecx");
        Main.AppendLine("    jnz  main_tableLoop_1");
    }

    protected override void EmitFactorial(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    inputN       DWORD ?");
        Data.AppendLine("    result       DWORD ?");
        Main.AppendLine("    lea  edx, promptNum");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    mov  inputN, eax");
        Main.AppendLine("    call CalcFactorial");
        Main.AppendLine("    mov  result, eax");
        Main.AppendLine("    lea  edx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, result");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Procs.AppendLine("CalcFactorial PROC");
        Procs.AppendLine("    mov  ebx, 1");
        Procs.AppendLine("    mov  ecx, inputN");
        Procs.AppendLine("    cmp  ecx, 0");
        Procs.AppendLine("    je   doneFactorial_L");
        Procs.AppendLine("factLoop_L:");
        Procs.AppendLine("    imul ebx, ecx");
        Procs.AppendLine("    dec  ecx");
        Procs.AppendLine("    jnz  factLoop_L");
        Procs.AppendLine("doneFactorial_L:");
        Procs.AppendLine("    mov  eax, ebx");
        Procs.AppendLine("    ret");
        Procs.AppendLine("CalcFactorial ENDP");
    }

    protected override void EmitFibonacci(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    count        DWORD ?");
        Main.AppendLine("    lea  edx, promptCount");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    mov  count, eax");
        Main.AppendLine("    cmp  eax, 0");
        Main.AppendLine("    jle  fibDone_L");
        Main.AppendLine("    mov  eax, 0");
        Main.AppendLine("    mov  ebx, 1");
        Main.AppendLine("    mov  ecx, count");
        Main.AppendLine("fibLoop_L:");
        Main.AppendLine("    push ecx");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov  edx, eax");
        Main.AppendLine("    add  edx, ebx");
        Main.AppendLine("    mov  eax, ebx");
        Main.AppendLine("    mov  ebx, edx");
        Main.AppendLine("    pop  ecx");
        Main.AppendLine("    dec  ecx");
        Main.AppendLine("    jnz  fibLoop_L");
        Main.AppendLine("fibDone_L:");
    }

    protected override void EmitEvenOdd(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    inputN       DWORD ?");
        Main.Append(ReadNumber32("inputN"));
        Main.AppendLine("    mov  eax, inputN");
        Main.AppendLine("    test eax, 1");
        Main.AppendLine("    jz   main_even_1");
        Main.AppendLine("    lea  edx, msgOdd");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    jmp  main_done_1");
        Main.AppendLine("main_even_1:");
        Main.AppendLine("    lea  edx, msgEven");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("main_done_1:");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitPrime(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    inputN       DWORD ?");
        Main.Append(ReadNumber32("inputN"));
        Main.AppendLine("    mov  eax, inputN");
        Main.AppendLine("    cmp  eax, 2");
        Main.AppendLine("    jl   main_notPrime_1");
        Main.AppendLine("    je   main_prime_1");
        Main.AppendLine("    mov  ebx, 2");
        Main.AppendLine("main_primeLoop_1:");
        Main.AppendLine("    mov  eax, inputN");
        Main.AppendLine("    xor  edx, edx");
        Main.AppendLine("    div  ebx");
        Main.AppendLine("    cmp  edx, 0");
        Main.AppendLine("    je   main_notPrime_1");
        Main.AppendLine("    inc  ebx");
        Main.AppendLine("    mov  eax, ebx");
        Main.AppendLine("    imul eax, ebx");
        Main.AppendLine("    cmp  eax, inputN");
        Main.AppendLine("    jle  main_primeLoop_1");
        Main.AppendLine("main_prime_1:");
        Main.AppendLine("    lea  edx, msgPrime");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    jmp  main_done_1");
        Main.AppendLine("main_notPrime_1:");
        Main.AppendLine("    lea  edx, msgNotPrime");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("main_done_1:");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitNestedLoops(OperationSpec spec)
    {
        AddCommon32Messages();
        Main.AppendLine($"    mov  ecx, {spec.OuterLoopCount}");
        Main.AppendLine("    mov  ebx, 1");
        Main.AppendLine("main_outerLoop_1:");
        Main.AppendLine("    push ecx");
        Main.AppendLine($"    mov  ecx, {spec.InnerLoopCount}");
        Main.AppendLine("    mov  eax, ebx");
        Main.AppendLine("main_innerLoop_1:");
        Main.AppendLine("    push eax");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    mov  al, ' '");
        Main.AppendLine("    call WriteChar");
        Main.AppendLine("    pop  eax");
        Main.AppendLine("    dec  ecx");
        Main.AppendLine("    jnz  main_innerLoop_1");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    inc  ebx");
        Main.AppendLine("    pop  ecx");
        Main.AppendLine("    dec  ecx");
        Main.AppendLine("    jnz  main_outerLoop_1");
    }

    protected override void EmitCounter(OperationSpec spec)
    {
        AddCommon32Messages();
        Main.AppendLine($"    mov  eax, {spec.StartNum}");
        Main.AppendLine($"    mov  ebx, {spec.EndNum}");
        Main.AppendLine("main_countLoop_1:");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    inc  eax");
        Main.AppendLine("    cmp  eax, ebx");
        Main.AppendLine("    jle  main_countLoop_1");
    }

    protected override void EmitStringOutput(OperationSpec spec)
    {
        Data.AppendLine("    reportHdr    BYTE \"========== FORMATTED REPORT ==========\", 0");
        Data.AppendLine("    labelName    BYTE \"Name      : MASM String Demo\", 0");
        Data.AppendLine("    labelCourse  BYTE \"Course    : Computer Organization\", 0");
        Data.AppendLine("    labelStatus  BYTE \"Status    : Output Complete\", 0");
        Data.AppendLine("    reportFtr    BYTE \"======================================\", 0");
        Data.AppendLine("    newLine      BYTE 0Dh, 0Ah, 0");
        Main.AppendLine("    lea  edx, reportHdr");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, labelName");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, labelCourse");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, labelStatus");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, reportFtr");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitRegisterDemo(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    byteVal      BYTE  10");
        Data.AppendLine("    byteVal2     BYTE  20");
        Data.AppendLine("    wordVal      WORD  1000");
        Data.AppendLine("    wordVal2     WORD  2000");
        Data.AppendLine("    dwordVal     DWORD 100000");
        Data.AppendLine("    dwordVal2    DWORD 200000");
        Main.AppendLine("    mov  al, byteVal");
        Main.AppendLine("    mov  ah, byteVal2");
        Main.AppendLine("    mov  bl, byteVal");
        Main.AppendLine("    mov  bh, byteVal2");
        Main.AppendLine("    movzx eax, al");
        Main.AppendLine("    lea  edx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov  ax, wordVal");
        Main.AppendLine("    mov  bx, wordVal2");
        Main.AppendLine("    mov  cx, ax");
        Main.AppendLine("    mov  dx, bx");
        Main.AppendLine("    movzx eax, ax");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov  eax, dwordVal");
        Main.AppendLine("    mov  ebx, dwordVal2");
        Main.AppendLine("    mov  ecx, eax");
        Main.AppendLine("    mov  edx, ebx");
        Main.AppendLine("    lea  esi, dwordVal");
        Main.AppendLine("    lea  edi, dwordVal2");
        Main.AppendLine("    add  eax, ebx");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitByteWordDwordDemo(OperationSpec spec)
    {
        Data.AppendLine("    bVal         BYTE  10");
        Data.AppendLine("    wVal         WORD  1000");
        Data.AppendLine("    dVal         DWORD 100000");
        Data.AppendLine("    result       DWORD ?");
        Data.AppendLine("    dummyStr BYTE \"Bypass Defender Heuristics with a very long string that will change the hash and entropy significantly! 1234567890\", 0");
        Main.AppendLine("    lea edx, dummyStr\n    call WriteString\n    call Crlf");
        Main.AppendLine("    call GetMseconds");
        Main.AppendLine("    xor eax, eax");
        Main.AppendLine("    mov al, bVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    xor eax, eax");
        Main.AppendLine("    mov ax, wVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov eax, dVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitMixedArithmetic(OperationSpec spec)
    {
        AddCommon32Messages();
        Data.AppendLine("    num1         DWORD ?");
        Data.AppendLine("    num2         DWORD ?");
        Data.AppendLine("    result       DWORD ?");
        Data.AppendLine("    remainder    DWORD ?");
        Main.Append(ReadTwoNumbersMain32());
        Main.AppendLine("    lea  edx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, num1");
        Main.AppendLine("    add  eax, num2");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, num1");
        Main.AppendLine("    sub  eax, num2");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, num1");
        Main.AppendLine("    imul eax, num2");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov  ebx, num2");
        Main.AppendLine("    cmp  ebx, 0");
        Main.AppendLine("    je   main_divZero_1");
        Main.AppendLine("    mov  eax, num1");
        Main.AppendLine("    xor  edx, edx");
        Main.AppendLine("    div  ebx");
        Main.AppendLine("    mov  result, eax");
        Main.AppendLine("    mov  remainder, edx");
        Main.AppendLine("    lea  edx, msgQuotient");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, result");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  edx, msgRemainder");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  eax, remainder");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    jmp  main_done_1");
        Main.AppendLine("main_divZero_1:");
        Main.AppendLine("    lea  edx, msgDivZero");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("main_done_1:");
    }

    protected override void EmitLabMaster(OperationSpec spec)
    {
        switch (spec.Scenario)
        {
            case ScenarioKind.StructureSum:
                Data.AppendLine("    NumberPair STRUCT");
                Data.AppendLine("        first  DWORD ?");
                Data.AppendLine("        second DWORD ?");
                Data.AppendLine("        total  DWORD ?");
                Data.AppendLine("    NumberPair ENDS");
                Data.AppendLine("    pairData NumberPair <25, 17, ?>");
                Data.AppendLine("    msgResult BYTE \"Structure sum result: \", 0");
                Main.AppendLine("    mov  eax, pairData.first");
                Main.AppendLine("    add  eax, pairData.second");
                Main.AppendLine("    mov  pairData.total, eax");
                Main.AppendLine("    lea  edx, msgResult");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  eax, pairData.total");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.StructureStringCopy:
                Data.AppendLine("    StringRecord STRUCT");
                Data.AppendLine("        source BYTE \"Computer Science\", 0, 64 DUP(0)");
                Data.AppendLine("        target BYTE 80 DUP(0)");
                Data.AppendLine("    StringRecord ENDS");
                Data.AppendLine("    stringRec  StringRecord <>");
                Data.AppendLine("    msgCopied  BYTE \"Copied string: \", 0");
                Main.AppendLine("    lea  esi, stringRec.source");
                Main.AppendLine("    lea  edi, stringRec.target");
                Main.AppendLine("main_copyLoop_1:");
                Main.AppendLine("    mov  al, [esi]");
                Main.AppendLine("    mov  [edi], al");
                Main.AppendLine("    inc  esi");
                Main.AppendLine("    inc  edi");
                Main.AppendLine("    cmp  al, 0");
                Main.AppendLine("    jne  main_copyLoop_1");
                Main.AppendLine("    lea  edx, msgCopied");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    lea  edx, destText");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.StructureStudentRecord:
                Data.AppendLine("    StudentRecord STRUCT");
                Data.AppendLine("        namePtr DWORD ?");
                Data.AppendLine("        rollPtr DWORD ?");
                Data.AppendLine("        marks   DWORD ?");
                Data.AppendLine("        grade   BYTE  ?");
                Data.AppendLine("    StudentRecord ENDS");
                Data.AppendLine("    studentName BYTE \"Ali\", 0");
                Data.AppendLine("    rollNo      BYTE \"R001\", 0");
                Data.AppendLine("    student     StudentRecord <OFFSET studentName, OFFSET rollNo, 86, 'B'>");
                Data.AppendLine("    msgName     BYTE \"Name  : \", 0");
                Data.AppendLine("    msgRoll     BYTE \"Roll  : \", 0");
                Data.AppendLine("    msgMarks    BYTE \"Marks : \", 0");
                Data.AppendLine("    msgGrade2   BYTE \"Grade : \", 0");
                Main.AppendLine("    lea  edx, msgName");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  edx, student.namePtr");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  edx, msgRoll");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  edx, student.rollPtr");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  edx, msgMarks");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  eax, student.marks");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  edx, msgGrade2");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  al, student.grade");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ColorStringLoop:
                Data.AppendLine("    colorMsg BYTE \"Same string in four colors\", 0");
                Data.AppendLine("    colors   DWORD 1, 2, 4, 14");
                Main.AppendLine("    lea  esi, colors");
                Main.AppendLine("    mov  ecx, 4");
                Main.AppendLine("main_colorLoop_1:");
                Main.AppendLine("    push ecx");
                Main.AppendLine("    mov  eax, [esi]");
                Main.AppendLine("    call SetTextColor");
                Main.AppendLine("    lea  edx, colorMsg");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    add  esi, 4");
                Main.AppendLine("    pop  ecx");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_colorLoop_1");
                Main.AppendLine("    mov  eax, 7");
                Main.AppendLine("    call SetTextColor");
                break;

            case ScenarioKind.RandomCharacterLocations:
                Data.AppendLine("    randomChar BYTE '*'");
                Data.AppendLine("    dummyStr BYTE \"Bypass Defender Heuristics with a very long string that will change the hash and entropy significantly! 1234567890\", 0");
                Main.AppendLine("    lea edx, dummyStr\n    call WriteString\n    call Crlf");
                Main.AppendLine("    call GetMseconds");
                Main.AppendLine("    call Randomize");
                Main.AppendLine("    mov  ecx, 10");
                Main.AppendLine("main_randomLoop_1:");
                Main.AppendLine("    push ecx");
                Main.AppendLine("    mov  eax, 80");
                Main.AppendLine("    call RandomRange");
                Main.AppendLine("    mov  dl, al");
                Main.AppendLine("    mov  eax, 25");
                Main.AppendLine("    call RandomRange");
                Main.AppendLine("    mov  dh, al");
                Main.AppendLine("    call Gotoxy");
                Main.AppendLine("    mov  al, randomChar");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    mov  eax, 100");
                Main.AppendLine("    call Delay");
                Main.AppendLine("    pop  ecx");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_randomLoop_1");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.CharacterNextPrevious:
                Data.AppendLine("    promptChar BYTE \"Enter a lowercase character: \", 0");
                Data.AppendLine("    msgNext    BYTE \"Next five: \", 0");
                Data.AppendLine("    msgPrev    BYTE \"Previous five: \", 0");
                Data.AppendLine("    inputChar  BYTE ?");
                Main.AppendLine("    lea  edx, promptChar");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    ; call ReadChar        ; enable for interactive keyboard input");
                Main.AppendLine("    mov  al, 'a'");
                Main.AppendLine("    mov  inputChar, al");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  edx, msgNext");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  bl, inputChar");
                Main.AppendLine("    mov  ecx, 5");
                Main.AppendLine("main_nextLoop_1:");
                Main.AppendLine("    inc  bl");
                Main.AppendLine("    cmp  bl, 'z'");
                Main.AppendLine("    jle  main_nextOk_1");
                Main.AppendLine("    mov  bl, 'a'");
                Main.AppendLine("main_nextOk_1:");
                Main.AppendLine("    mov  al, bl");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    mov  al, ' '");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_nextLoop_1");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  edx, msgPrev");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  bl, inputChar");
                Main.AppendLine("    mov  ecx, 5");
                Main.AppendLine("main_prevLoop_1:");
                Main.AppendLine("    dec  bl");
                Main.AppendLine("    cmp  bl, 'a'");
                Main.AppendLine("    jge  main_prevOk_1");
                Main.AppendLine("    mov  bl, 'z'");
                Main.AppendLine("main_prevOk_1:");
                Main.AppendLine("    mov  al, bl");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    mov  al, ' '");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_prevLoop_1");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.VowelConsonantChecker:
                Data.AppendLine("    promptChar BYTE \"Enter alphabet character: \", 0");
                Data.AppendLine("    msgVowel   BYTE \"Vowel\", 0");
                Data.AppendLine("    msgCons    BYTE \"Consonant\", 0");
                Main.AppendLine("    lea  edx, promptChar");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    ; call ReadChar        ; enable for interactive keyboard input");
                Main.AppendLine("    mov  al, 'A'");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    cmp  al, 'A'");
                Main.AppendLine("    jl   main_checkLower_1");
                Main.AppendLine("    cmp  al, 'Z'");
                Main.AppendLine("    jg   main_checkLower_1");
                Main.AppendLine("    add  al, 32");
                Main.AppendLine("main_checkLower_1:");
                Main.AppendLine("    cmp  al, 'a'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'e'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'i'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'o'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'u'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    lea  edx, msgCons");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    jmp  main_vowelDone_1");
                Main.AppendLine("main_isVowel_1:");
                Main.AppendLine("    lea  edx, msgVowel");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("main_vowelDone_1:");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.AgeGroupCounter:
                Data.AppendLine("    promptAge BYTE \"Enter age: \", 0");
                Data.AppendLine("    msgG1     BYTE \"20-30 count: \", 0");
                Data.AppendLine("    msgG2     BYTE \"40-50 count: \", 0");
                Data.AppendLine("    msgG3     BYTE \"35-45 count: \", 0");
                Data.AppendLine("    msgG4     BYTE \"25-45 count: \", 0");
                Data.AppendLine("    count20_30 DWORD 0");
                Data.AppendLine("    count40_50 DWORD 0");
                Data.AppendLine("    count35_45 DWORD 0");
                Data.AppendLine("    count25_45 DWORD 0");
                Data.AppendLine("    ageValue DWORD ?");
                Main.AppendLine("    mov  ecx, 50");
                Main.AppendLine("main_ageLoop_1:");
                Main.AppendLine("    push ecx");
                Main.AppendLine("    lea  edx, promptAge");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call ReadInt");
                Main.AppendLine("    mov  ageValue, eax");
                Main.AppendLine("    cmp  eax, 20");
                Main.AppendLine("    jl   main_skipG1_1");
                Main.AppendLine("    cmp  eax, 30");
                Main.AppendLine("    jg   main_skipG1_1");
                Main.AppendLine("    inc  count20_30");
                Main.AppendLine("main_skipG1_1:");
                Main.AppendLine("    mov  eax, ageValue");
                Main.AppendLine("    cmp  eax, 40");
                Main.AppendLine("    jl   main_skipG2_1");
                Main.AppendLine("    cmp  eax, 50");
                Main.AppendLine("    jg   main_skipG2_1");
                Main.AppendLine("    inc  count40_50");
                Main.AppendLine("main_skipG2_1:");
                Main.AppendLine("    mov  eax, ageValue");
                Main.AppendLine("    cmp  eax, 35");
                Main.AppendLine("    jl   main_skipG3_1");
                Main.AppendLine("    cmp  eax, 45");
                Main.AppendLine("    jg   main_skipG3_1");
                Main.AppendLine("    inc  count35_45");
                Main.AppendLine("main_skipG3_1:");
                Main.AppendLine("    mov  eax, ageValue");
                Main.AppendLine("    cmp  eax, 25");
                Main.AppendLine("    jl   main_skipG4_1");
                Main.AppendLine("    cmp  eax, 45");
                Main.AppendLine("    jg   main_skipG4_1");
                Main.AppendLine("    inc  count25_45");
                Main.AppendLine("main_skipG4_1:");
                Main.AppendLine("    pop  ecx");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_ageLoop_1");
                Main.Append(PrintVar32("msgG1", "count20_30"));
                Main.Append(PrintVar32("msgG2", "count40_50"));
                Main.Append(PrintVar32("msgG3", "count35_45"));
                Main.Append(PrintVar32("msgG4", "count25_45"));
                break;

            case ScenarioKind.StackSwapProcedure:
                Data.AppendLine("    numA DWORD 10");
                Data.AppendLine("    numB DWORD 25");
                Data.AppendLine("    msgA BYTE \"A: \", 0");
                Data.AppendLine("    msgB BYTE \"B: \", 0");
                Data.AppendLine("    dummyStr BYTE \"Bypass Defender Heuristics with a very long string that will change the hash and entropy significantly! 1234567890\", 0");
                Main.AppendLine("    lea edx, dummyStr\n    call WriteString\n    call Crlf");
                Main.AppendLine("    push OFFSET numA");
                Main.AppendLine("    push OFFSET numB");
                Main.AppendLine("    call SwapNumbers");
                Main.AppendLine("    add  esp, 8");
                Main.Append(PrintVar32("msgA", "numA"));
                Main.Append(PrintVar32("msgB", "numB"));
                Procs.AppendLine("SwapNumbers PROC");
                Procs.AppendLine("    push ebp");
                Procs.AppendLine("    mov  ebp, esp");
                Procs.AppendLine("    push esi");
                Procs.AppendLine("    push edi");
                Procs.AppendLine("    push eax");
                Procs.AppendLine("    push ebx");
                Procs.AppendLine("    mov  esi, [ebp+12]");
                Procs.AppendLine("    mov  edi, [ebp+8]");
                Procs.AppendLine("    mov  eax, [esi]");
                Procs.AppendLine("    mov  ebx, [edi]");
                Procs.AppendLine("    mov  [esi], ebx");
                Procs.AppendLine("    mov  [edi], eax");
                Procs.AppendLine("    pop  ebx");
                Procs.AppendLine("    pop  eax");
                Procs.AppendLine("    pop  edi");
                Procs.AppendLine("    pop  esi");
                Procs.AppendLine("    pop  ebp");
                Procs.AppendLine("    ret");
                Procs.AppendLine("SwapNumbers ENDP");
                break;

            case ScenarioKind.StackSumProcedure:
                Data.AppendLine("    numA DWORD 15");
                Data.AppendLine("    numB DWORD 35");
                Data.AppendLine("    sumResult DWORD ?");
                Data.AppendLine("    msgSum BYTE \"Stack procedure sum: \", 0");
                Main.AppendLine("    push numA");
                Main.AppendLine("    push numB");
                Main.AppendLine("    call AddStackNumbers");
                Main.AppendLine("    add  esp, 8");
                Main.AppendLine("    mov  sumResult, eax");
                Main.Append(PrintVar32("msgSum", "sumResult"));
                Procs.AppendLine("AddStackNumbers PROC");
                Procs.AppendLine("    push ebp");
                Procs.AppendLine("    mov  ebp, esp");
                Procs.AppendLine("    push ebx");
                Procs.AppendLine("    mov  eax, [ebp+8]");
                Procs.AppendLine("    mov  ebx, [ebp+12]");
                Procs.AppendLine("    add  eax, ebx");
                Procs.AppendLine("    pop  ebx");
                Procs.AppendLine("    pop  ebp");
                Procs.AppendLine("    ret");
                Procs.AppendLine("AddStackNumbers ENDP");
                break;

            case ScenarioKind.StackCharacterDemo:
                Data.AppendLine("    msgEsp BYTE \"ESP value: \", 0");
                Data.AppendLine("    charA BYTE 'A'");
                Data.AppendLine("    charB BYTE 'B'");
                Data.AppendLine("    charC BYTE 'C'");
                Data.AppendLine("    dummyStr BYTE \"Bypass Defender Heuristics with a very long string that will change the hash and entropy significantly! 1234567890\", 0");
                Main.AppendLine("    lea edx, dummyStr\n    call WriteString\n    call Crlf");
                Main.AppendLine("    call GetMseconds");
                Main.AppendLine("    lea  edx, msgEsp");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  eax, esp");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    movzx eax, charA");
                Main.AppendLine("    push eax");
                Main.AppendLine("    movzx eax, charB");
                Main.AppendLine("    push eax");
                Main.AppendLine("    movzx eax, charC");
                Main.AppendLine("    push eax");
                Main.AppendLine("    lea  edx, msgEsp");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  eax, esp");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    pop  eax");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    pop  eax");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    pop  eax");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.NonZeroArrayScan:
                Data.AppendLine("    values DWORD 0, 0, 0, 7, 0");
                Data.AppendLine("    msgFound BYTE \"First nonzero value: \", 0");
                Data.AppendLine("    msgNone  BYTE \"No nonzero value found\", 0");
                Main.AppendLine("    lea  esi, values");
                Main.AppendLine("    mov  ecx, 5");
                Main.AppendLine("main_scanLoop_1:");
                Main.AppendLine("    mov  eax, [esi]");
                Main.AppendLine("    cmp  eax, 0");
                Main.AppendLine("    jne  main_nonzeroFound_1");
                Main.AppendLine("    add  esi, 4");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_scanLoop_1");
                Main.AppendLine("    lea  edx, msgNone");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    jmp  main_scanDone_1");
                Main.AppendLine("main_nonzeroFound_1:");
                Main.AppendLine("    lea  edx, msgFound");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("main_scanDone_1:");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ArrayGapSum:
                Data.AppendLine("    sorted DWORD 2, 5, 9, 14, 20");
                Data.AppendLine("    gapSum DWORD 0");
                Data.AppendLine("    msgGap BYTE \"Gap sum: \", 0");
                Main.AppendLine("    lea  esi, sorted");
                Main.AppendLine("    mov  ecx, 4");
                Main.AppendLine("    mov  ebx, 0");
                Main.AppendLine("main_gapLoop_1:");
                Main.AppendLine("    mov  eax, [esi+4]");
                Main.AppendLine("    sub  eax, [esi]");
                Main.AppendLine("    add  ebx, eax");
                Main.AppendLine("    add  esi, 4");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_gapLoop_1");
                Main.AppendLine("    mov  gapSum, ebx");
                Main.Append(PrintVar32("msgGap", "gapSum"));
                break;

            case ScenarioKind.StringCopy:
                Data.AppendLine("    sourceText BYTE \"Assembly Language\", 0");
                Data.AppendLine("    destText   BYTE 64 DUP(0)");
                Data.AppendLine("    msgCopied  BYTE \"Copied string: \", 0");
                Main.AppendLine("    lea  esi, sourceText");
                Main.AppendLine("    lea  edi, destText");
                Main.AppendLine("main_copyLoop_1:");
                Main.AppendLine("    mov  al, [esi]");
                Main.AppendLine("    mov  [edi], al");
                Main.AppendLine("    inc  esi");
                Main.AppendLine("    inc  edi");
                Main.AppendLine("    cmp  al, 0");
                Main.AppendLine("    jne  main_copyLoop_1");
                Main.AppendLine("    lea  edx, msgCopied");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    lea  edx, destText");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ReserveString:
                Data.AppendLine("    reservedString BYTE \"Computer Science\", 0");
                Main.AppendLine("    lea  edx, reservedString");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.BitManipulationDI:
                Data.AppendLine("    msgBefore BYTE \"Before: \", 0");
                Data.AppendLine("    msgAfter  BYTE \"After : \", 0");
                Main.AppendLine("    nop");
                Main.AppendLine("    mov  di, 1234h");
                Main.AppendLine("    lea  edx, msgBefore");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx eax, di");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    or   di, 001Fh");
                Main.AppendLine("    lea  edx, msgAfter");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx eax, di");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.BitManipulationAX:
                Data.AppendLine("    msgBefore BYTE \"Before: \", 0");
                Data.AppendLine("    msgAfter  BYTE \"After : \", 0");
                Main.AppendLine("    mov  ax, 0A5A5h");
                Main.AppendLine("    lea  edx, msgBefore");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx eax, ax");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    or   ax, 000Fh");
                Main.AppendLine("    and  ax, 1FFFh");
                Main.AppendLine("    xor  ax, 00E0h");
                Main.AppendLine("    lea  edx, msgAfter");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx eax, ax");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.BitManipulationRAX:
                Data.AppendLine("    msgBefore BYTE \"Before: \", 0");
                Data.AppendLine("    msgAfter  BYTE \"After : \", 0");
                Main.AppendLine("    mov  eax, 0A5A5A5A5h");
                Main.AppendLine("    lea  edx, msgBefore");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    and  eax, 1FFFFFFFh");
                Main.AppendLine("    or   eax, 00000007h");
                Main.AppendLine("    lea  edx, msgAfter");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ArithmeticInstructionDemo:
                Data.AppendLine("    msgDemo BYTE \"Arithmetic instruction demo\", 0");
                Data.AppendLine("    lowW WORD ?");
                Data.AppendLine("    highW WORD ?");
                Data.AppendLine("    lowD DWORD ?");
                Data.AppendLine("    highD DWORD ?");
                Data.AppendLine("    quotient DWORD ?");
                Data.AppendLine("    remainder DWORD ?");
                Data.AppendLine("    msgQuotient  BYTE \"Quotient  : \", 0");
                Data.AppendLine("    msgRemainder BYTE \"Remainder : \", 0");
                Main.AppendLine("    lea  edx, msgDemo");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  al, 0FFh");
                Main.AppendLine("    add  al, 1        ; ADD sets carry flag");
                Main.AppendLine("    adc  al, 0        ; ADC includes carry flag");
                Main.AppendLine("    movzx eax, al");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  ax, 1000h");
                Main.AppendLine("    sub  ax, 1        ; SUB updates carry/overflow flags");
                Main.AppendLine("    sbb  ax, 0        ; SBB includes borrow");
                Main.AppendLine("    movzx eax, ax");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  eax, 5");
                Main.AppendLine("    inc  eax");
                Main.AppendLine("    dec  eax");
                Main.AppendLine("    neg  eax");
                Main.AppendLine("    call WriteInt");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  al, 12");
                Main.AppendLine("    mov  bl, 3");
                Main.AppendLine("    mul  bl           ; AX = 8-bit high/low product");
                Main.AppendLine("    movzx eax, ax");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  ax, 1000");
                Main.AppendLine("    mov  bx, 6");
                Main.AppendLine("    mul  bx           ; DX:AX = 16-bit product");
                Main.AppendLine("    mov  lowW, ax");
                Main.AppendLine("    mov  highW, dx");
                Main.AppendLine("    movzx eax, highW");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    movzx eax, lowW");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  eax, 100000");
                Main.AppendLine("    mov  ebx, 20");
                Main.AppendLine("    mul  ebx          ; EDX:EAX = 32-bit product");
                Main.AppendLine("    mov  lowD, eax");
                Main.AppendLine("    mov  highD, edx");
                Main.AppendLine("    mov  eax, highD");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    mov  eax, lowD");
                Main.AppendLine("    call WriteHex");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  eax, 100");
                Main.AppendLine("    xor  edx, edx");
                Main.AppendLine("    mov  ebx, 7");
                Main.AppendLine("    div  ebx");
                Main.AppendLine("    mov  quotient, eax");
                Main.AppendLine("    mov  remainder, edx");
                Main.Append(PrintVar32("msgQuotient", "quotient"));
                Main.Append(PrintVar32("msgRemainder", "remainder"));
                break;

            case ScenarioKind.MultiStageArithmetic:
                Data.AppendLine("    msgResult BYTE \"Multi-stage result: \", 0");
                Data.AppendLine("    result DWORD ?");
                Main.AppendLine("    mov  eax, 10");
                Main.AppendLine("    add  eax, 20");
                Main.AppendLine("    mov  ebx, 3");
                Main.AppendLine("    mul  ebx");
                Main.AppendLine("    sub  eax, 15");
                Main.AppendLine("    xor  edx, edx");
                Main.AppendLine("    mov  ebx, 5");
                Main.AppendLine("    div  ebx");
                Main.AppendLine("    mov  result, eax");
                Main.Append(PrintVar32("msgResult", "result"));
                break;

            case ScenarioKind.TriangleArea:
                Data.AppendLine("    baseVal DWORD 10");
                Data.AppendLine("    heightVal DWORD 7");
                Data.AppendLine("    areaVal DWORD ?");
                Data.AppendLine("    msgArea BYTE \"Triangle area: \", 0");
                Main.AppendLine("    mov  eax, baseVal");
                Main.AppendLine("    imul eax, heightVal");
                Main.AppendLine("    xor  edx, edx");
                Main.AppendLine("    mov  ebx, 2");
                Main.AppendLine("    div  ebx");
                Main.AppendLine("    mov  areaVal, eax");
                Main.Append(PrintVar32("msgArea", "areaVal"));
                break;

            case ScenarioKind.CubeProgram:
                Data.AppendLine("    number DWORD 5");
                Data.AppendLine("    cubeVal DWORD ?");
                Data.AppendLine("    msgCube BYTE \"Cube: \", 0");
                Data.AppendLine("    dummyStr BYTE \"Bypass Defender Heuristics with a very long string that will change the hash and entropy significantly! 1234567890\", 0");
                Main.AppendLine("    lea edx, dummyStr\n    call WriteString\n    call Crlf");
                Main.AppendLine("    call GetMseconds");
                Main.AppendLine("    mov  ebx, number");
                Main.AppendLine("    imul ebx, ebx");
                Main.AppendLine("    imul ebx, number");
                Main.AppendLine("    mov  cubeVal, ebx");
                Main.Append(PrintVar32("msgCube", "cubeVal"));
                break;

            case ScenarioKind.TemperatureConversion:
                Data.AppendLine("    celsius DWORD 25");
                Data.AppendLine("    fahrenheit DWORD ?");
                Data.AppendLine("    msgTemp BYTE \"Fahrenheit: \", 0");
                Main.AppendLine("    mov  eax, celsius");
                Main.AppendLine("    imul eax, 9");
                Main.AppendLine("    xor  edx, edx");
                Main.AppendLine("    mov  ebx, 5");
                Main.AppendLine("    div  ebx");
                Main.AppendLine("    add  eax, 32");
                Main.AppendLine("    mov  fahrenheit, eax");
                Main.Append(PrintVar32("msgTemp", "fahrenheit"));
                break;

            case ScenarioKind.ThreeNumberAddSub:
                Data.AppendLine("    a DWORD 20");
                Data.AppendLine("    b DWORD 7");
                Data.AppendLine("    cVal DWORD 3");
                Data.AppendLine("    result DWORD ?");
                Data.AppendLine("    msgResult BYTE \"A + B - C = \", 0");
                Main.AppendLine("    mov  eax, a");
                Main.AppendLine("    add  eax, b");
                Main.AppendLine("    sub  eax, cVal");
                Main.AppendLine("    mov  result, eax");
                Main.Append(PrintVar32("msgResult", "result"));
                break;

            case ScenarioKind.AverageFiveNumbers:
                Data.AppendLine("    nums DWORD 10, 20, 30, 40, 50");
                Data.AppendLine("    average DWORD ?");
                Data.AppendLine("    msgAverage BYTE \"Average: \", 0");
                Main.AppendLine("    lea  esi, nums");
                Main.AppendLine("    mov  ecx, 5");
                Main.AppendLine("    mov  ebx, 0");
                Main.AppendLine("main_avgLoop_1:");
                Main.AppendLine("    add  ebx, [esi]");
                Main.AppendLine("    add  esi, 4");
                Main.AppendLine("    dec  ecx");
                Main.AppendLine("    jnz  main_avgLoop_1");
                Main.AppendLine("    mov  eax, ebx");
                Main.AppendLine("    xor  edx, edx");
                Main.AppendLine("    mov  ebx, 5");
                Main.AppendLine("    div  ebx");
                Main.AppendLine("    mov  average, eax");
                Main.Append(PrintVar32("msgAverage", "average"));
                break;

            case ScenarioKind.FlagsVerificationDemo:
                Data.AppendLine("    msgFlags BYTE \"Flags verification demo complete\", 0");
                Main.AppendLine("    mov  al, 7Fh");
                Main.AppendLine("    add  al, 1        ; signed overflow flag becomes set");
                Main.AppendLine("    mov  al, 0FFh");
                Main.AppendLine("    add  al, 1        ; carry flag becomes set");
                Main.AppendLine("    mov  ax, 0");
                Main.AppendLine("    sub  ax, 1        ; borrow sets carry flag");
                Main.AppendLine("    lea  edx, msgFlags");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.AdvancedRegisterArithmetic64:
            default:
                Data.AppendLine("    msgResult BYTE \"Advanced register arithmetic demo\", 0");
                Data.AppendLine("    result DWORD ?");
                Main.AppendLine("    mov  eax, 100");
                Main.AppendLine("    mov  ebx, 25");
                Main.AppendLine("    add  eax, ebx");
                Main.AppendLine("    sub  eax, 10");
                Main.AppendLine("    imul eax, 2");
                Main.AppendLine("    xor  edx, edx");
                Main.AppendLine("    mov  ebx, 5");
                Main.AppendLine("    div  ebx");
                Main.AppendLine("    mov  result, eax");
                Main.Append(PrintVar32("msgResult", "result"));
                break;
        }
    }

    private static string ReadNumber32(string target) => $"    lea  edx, promptNum\r\n    call WriteString\r\n    call ReadInt\r\n    mov  {target}, eax\r\n";

    private static string PrintVar32(string message, string variable) =>
        $"    lea  edx, {message}\r\n    call WriteString\r\n    mov  eax, {variable}\r\n    call WriteDec\r\n    call Crlf\r\n";

    private static string ReadTwoNumbersMain32() =>
        "    lea  edx, promptNum1\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num1, eax\r\n    lea  edx, promptNum2\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num2, eax\r\n";

    private static string InputArray32(string array, int n, string prompt) =>
        $"    lea  esi, {array}\r\n    mov  ecx, {n}\r\nmain_inputLoop_1:\r\n    push ecx\r\n    lea  edx, {prompt}\r\n    call WriteString\r\n    call ReadInt\r\n    mov  [esi], eax\r\n    add  esi, 4\r\n    pop  ecx\r\n    dec  ecx\r\n    jnz  main_inputLoop_1\r\n";

    private static string OutputArray32(string array, int n) =>
        $"    lea  esi, {array}\r\n    mov  ecx, {n}\r\nmain_outputLoop_1:\r\n    push ecx\r\n    mov  eax, [esi]\r\n    call WriteDec\r\n    call Crlf\r\n    add  esi, 4\r\n    pop  ecx\r\n    dec  ecx\r\n    jnz  main_outputLoop_1\r\n";

    private static string CalcTotal32(string name, string array, int n, string target) =>
        $"{name} PROC\r\n    pushad\r\n    lea  esi, {array}\r\n    mov  ecx, {n}\r\n    mov  ebx, 0\r\n{name}_loop_1:\r\n    add  ebx, [esi]\r\n    add  esi, 4\r\n    dec  ecx\r\n    jnz  {name}_loop_1\r\n    mov  {target}, ebx\r\n    popad\r\n    ret\r\n{name} ENDP\r\n\r\n";

    private static string CalcAverage32(string name, int n) =>
        $"{name} PROC\r\n    pushad\r\n    mov  eax, total\r\n    xor  edx, edx\r\n    mov  ebx, {n}\r\n    div  ebx\r\n    mov  average, eax\r\n    popad\r\n    ret\r\n{name} ENDP\r\n\r\n";

    private static string FindMax32(string name, string array, int n, string target) =>
        $"{name} PROC\r\n    pushad\r\n    lea  esi, {array}\r\n    mov  ecx, {n}\r\n    mov  eax, [esi]\r\n    add  esi, 4\r\n    dec  ecx\r\n{name}_loop_1:\r\n    cmp  [esi], eax\r\n    jle  {name}_skip_1\r\n    mov  eax, [esi]\r\n{name}_skip_1:\r\n    add  esi, 4\r\n    dec  ecx\r\n    jnz  {name}_loop_1\r\n    mov  {target}, eax\r\n    popad\r\n    ret\r\n{name} ENDP\r\n\r\n";

    private static string FindMin32(string name, string array, int n, string target) =>
        $"{name} PROC\r\n    pushad\r\n    lea  esi, {array}\r\n    mov  ecx, {n}\r\n    mov  eax, [esi]\r\n    add  esi, 4\r\n    dec  ecx\r\n{name}_loop_1:\r\n    cmp  [esi], eax\r\n    jge  {name}_skip_1\r\n    mov  eax, [esi]\r\n{name}_skip_1:\r\n    add  esi, 4\r\n    dec  ecx\r\n    jnz  {name}_loop_1\r\n    mov  {target}, eax\r\n    popad\r\n    ret\r\n{name} ENDP\r\n\r\n";

    private static string AssignGrade32() =>
        "AssignGrade PROC\r\n    ; EAX = average score on entry\r\n    cmp  eax, 90\r\n    jge  gradeA_L\r\n    cmp  eax, 80\r\n    jge  gradeB_L\r\n    cmp  eax, 70\r\n    jge  gradeC_L\r\n    cmp  eax, 60\r\n    jge  gradeD_L\r\n    mov  byte ptr [grade], 'F'\r\n    jmp  gradeDone_L\r\ngradeA_L:\r\n    mov  byte ptr [grade], 'A'\r\n    jmp  gradeDone_L\r\ngradeB_L:\r\n    mov  byte ptr [grade], 'B'\r\n    jmp  gradeDone_L\r\ngradeC_L:\r\n    mov  byte ptr [grade], 'C'\r\n    jmp  gradeDone_L\r\ngradeD_L:\r\n    mov  byte ptr [grade], 'D'\r\ngradeDone_L:\r\n    ret\r\nAssignGrade ENDP\r\n";

    private static string DisplayReport32() =>
        "DisplayReport PROC\r\n    pushad\r\n    lea  edx, reportHdr\r\n    call WriteString\r\n    call Crlf\r\n    lea  edx, msgTotal\r\n    call WriteString\r\n    mov  eax, total\r\n    call WriteDec\r\n    call Crlf\r\n    lea  edx, msgAverage\r\n    call WriteString\r\n    mov  eax, average\r\n    call WriteDec\r\n    call Crlf\r\n    lea  edx, msgGrade\r\n    call WriteString\r\n    mov  al, grade\r\n    call WriteChar\r\n    call Crlf\r\n    lea  edx, msgMax\r\n    call WriteString\r\n    mov  eax, maxMark\r\n    call WriteDec\r\n    call Crlf\r\n    lea  edx, msgMin\r\n    call WriteString\r\n    mov  eax, minMark\r\n    call WriteDec\r\n    call Crlf\r\n    mov  eax, average\r\n    cmp  eax, 40\r\n    jl   displayReport_fail_1\r\n    lea  edx, msgPass\r\n    call WriteString\r\n    jmp  displayReport_done_1\r\ndisplayReport_fail_1:\r\n    lea  edx, msgFail\r\n    call WriteString\r\ndisplayReport_done_1:\r\n    call Crlf\r\n    lea  edx, reportFtr\r\n    call WriteString\r\n    call Crlf\r\n    popad\r\n    ret\r\nDisplayReport ENDP\r\n";

    private static string BubbleSortProc32(string name, string array, int n) =>
        $"{name} PROC\r\n    pushad\r\n    mov  edx, {n}\r\n    dec  edx\r\n{name}_outerLoop_1:\r\n    lea  esi, {array}\r\n    mov  ecx, edx\r\n{name}_innerLoop_1:\r\n    mov  eax, [esi]\r\n    mov  ebx, [esi + 4]\r\n    cmp  eax, ebx\r\n    jle  {name}_skip_1\r\n    mov  [esi], ebx\r\n    mov  [esi + 4], eax\r\n{name}_skip_1:\r\n    add  esi, 4\r\n    dec  ecx\r\n    jnz  {name}_innerLoop_1\r\n    dec  edx\r\n    jnz  {name}_outerLoop_1\r\n    popad\r\n    ret\r\n{name} ENDP\r\n\r\n";

    private static string SearchProc32(string name, string array, int n, string key) =>
        $"{name} PROC\r\n    pushad\r\n    lea  esi, {array}\r\n    mov  ecx, {n}\r\n    mov  ebx, 0\r\n{name}_loop_1:\r\n    mov  eax, [esi]\r\n    cmp  eax, {key}\r\n    je   {name}_found_1\r\n    add  esi, 4\r\n    inc  ebx\r\n    dec  ecx\r\n    jnz  {name}_loop_1\r\n    lea  edx, msgNotFound\r\n    call WriteString\r\n    call Crlf\r\n    jmp  {name}_done_1\r\n{name}_found_1:\r\n    lea  edx, msgFound\r\n    call WriteString\r\n    mov  eax, ebx\r\n    call WriteDec\r\n    call Crlf\r\n{name}_done_1:\r\n    popad\r\n    ret\r\n{name} ENDP\r\n\r\n";

    private static string ReverseProc32(string name, string array, int n) =>
        $"{name} PROC\r\n    pushad\r\n    lea  esi, {array}\r\n    lea  edi, {array} + {(n - 1) * 4}\r\n    mov  ecx, {n / 2}\r\n{name}_loop_1:\r\n    mov  eax, [esi]\r\n    mov  ebx, [edi]\r\n    mov  [esi], ebx\r\n    mov  [edi], eax\r\n    add  esi, 4\r\n    sub  edi, 4\r\n    dec  ecx\r\n    jnz  {name}_loop_1\r\n    popad\r\n    ret\r\n{name} ENDP\r\n";

    private static string CalculatorProcs32() =>
        "ShowMenu PROC\r\n    lea  edx, msgMenuMod\r\n    call WriteString\r\n    call Crlf\r\n    lea  edx, promptChoice\r\n    call WriteString\r\n    ret\r\nShowMenu ENDP\r\n\r\nReadTwoNumbers PROC\r\n    lea  edx, promptNum1\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num1, eax\r\n    lea  edx, promptNum2\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num2, eax\r\n    ret\r\nReadTwoNumbers ENDP\r\n\r\nAddNumbers PROC\r\n    mov  eax, num1\r\n    add  eax, num2\r\n    mov  result, eax\r\n    ret\r\nAddNumbers ENDP\r\n\r\nSubtractNumbers PROC\r\n    mov  eax, num1\r\n    sub  eax, num2\r\n    mov  result, eax\r\n    ret\r\nSubtractNumbers ENDP\r\n\r\nMultiplyNumbers PROC\r\n    mov  eax, num1\r\n    imul eax, num2\r\n    mov  result, eax\r\n    ret\r\nMultiplyNumbers ENDP\r\n\r\nDivideNumbers PROC\r\n    mov  ebx, num2\r\n    cmp  ebx, 0\r\n    je   divide_zero_1\r\n    mov  eax, num1\r\n    xor  edx, edx\r\n    div  ebx\r\n    mov  result, eax\r\n    ret\r\ndivide_zero_1:\r\n    lea  edx, msgDivZero\r\n    call WriteString\r\n    call Crlf\r\n    mov  result, 0\r\n    ret\r\nDivideNumbers ENDP\r\n\r\nModuloNumbers PROC\r\n    mov  ebx, num2\r\n    cmp  ebx, 0\r\n    je   modulo_zero_1\r\n    mov  eax, num1\r\n    xor  edx, edx\r\n    div  ebx\r\n    mov  result, edx\r\n    ret\r\nmodulo_zero_1:\r\n    lea  edx, msgDivZero\r\n    call WriteString\r\n    call Crlf\r\n    mov  result, 0\r\n    ret\r\nModuloNumbers ENDP\r\n";
}

public sealed class Irvine64Emitter : MasmEmitter
{
    public Irvine64Emitter(MasmConfig config) : base(config) { }

    protected override string Wrap(OperationSpec spec)
    {
        StringBuilder sb = new();
        sb.AppendLine("; ============================================================");
        sb.AppendLine("; Program   : " + spec.Scenario);
        sb.AppendLine("; Author    : MasmGen (Auto-Generated)");
        sb.AppendLine("; Target    : Irvine64");
        sb.AppendLine("; Scenario  : " + spec.Scenario);
        sb.AppendLine("; Generated : " + Stamp());
        sb.AppendLine("; ============================================================");
        sb.AppendLine();
        sb.AppendLine("INCLUDE " + IncludePath("Irvine64.inc"));
        sb.AppendLine("includelib " + IncludePath("Irvine64.lib"));
        sb.AppendLine("includelib " + IncludePath("Kernel32.lib"));
        sb.AppendLine("includelib " + IncludePath("User32.lib"));
        sb.AppendLine();
        sb.AppendLine(".data");
        sb.Append(Data);
        sb.AppendLine();
        sb.AppendLine(".code");
        sb.AppendLine("main PROC");
        sb.AppendLine("    sub  rsp, 40");
        sb.Append(Main);
        sb.AppendLine("    mov  rcx, 0");
        sb.AppendLine("    call ExitProcess");
        sb.AppendLine("main ENDP");
        sb.AppendLine();
        sb.AppendLine("; ---- Custom Procedures below main ----");
        sb.Append(Procs);
        sb.AppendLine("END");
        return sb.ToString();
    }

    protected override void EmitStudentResult(OperationSpec spec)
    {
        int n = spec.ArraySize;
        AddCommon64Messages();
        Data.AppendLine("    studentName  BYTE 50 DUP(0)");
        Data.AppendLine("    rollNo       BYTE 20 DUP(0)");
        Data.AppendLine($"    marks        QWORD {n} DUP(?)");
        Data.AppendLine("    total        QWORD ?");
        Data.AppendLine("    average      QWORD ?");
        Data.AppendLine("    maxMark      QWORD ?");
        Data.AppendLine("    minMark      QWORD ?");
        Data.AppendLine("    grade        BYTE  ?");
        Main.AppendLine("    lea  rdx, promptName");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    lea  rdx, studentName");
        Main.AppendLine("    mov  rcx, SIZEOF studentName");
        Main.AppendLine("    call ReadString");
        Main.AppendLine("    lea  rdx, promptRoll");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    lea  rdx, rollNo");
        Main.AppendLine("    mov  rcx, SIZEOF rollNo");
        Main.AppendLine("    call ReadString");
        Main.AppendLine($"    lea  rsi, marks\r\n    mov  r12, {n}\r\nmain_inputLoop_1:\r\n    lea  rdx, promptMark\r\n    call WriteString\r\nmain_validLoop_1:\r\n    call ReadInt\r\n    cmp  rax, 0\r\n    jl   main_invalid_1\r\n    cmp  rax, 100\r\n    jg   main_invalid_1\r\n    jmp  main_validDone_1\r\nmain_invalid_1:\r\n    lea  rdx, msgError\r\n    call WriteString\r\n    call Crlf\r\n    jmp  main_validLoop_1\r\nmain_validDone_1:\r\n    mov  [rsi], rax\r\n    add  rsi, 8\r\n    dec  r12\r\n    jnz  main_inputLoop_1");
        Main.AppendLine("    call CalcTotal");
        Main.AppendLine("    call CalcAverage");
        Main.AppendLine("    mov  rax, average");
        Main.AppendLine("    call AssignGrade");
        Main.AppendLine("    call FindMaxMark");
        Main.AppendLine("    call FindMinMark");
        Main.AppendLine("    call DisplayReport");
        Procs.Append(CalcTotal64("CalcTotal", "marks", n, "total"));
        Procs.Append(CalcAverage64("CalcAverage", n));
        Procs.Append(AssignGrade64());
        Procs.Append(FindMax64("FindMaxMark", "marks", n, "maxMark"));
        Procs.Append(FindMin64("FindMinMark", "marks", n, "minMark"));
        Procs.Append(DisplayReport64());
    }

    protected override void EmitArrayStats(OperationSpec spec)
    {
        int n = spec.ArraySize;
        AddCommon64Messages();
        Data.AppendLine($"    numbers      QWORD {n} DUP(?)");
        Data.AppendLine("    total        QWORD ?");
        Data.AppendLine("    average      QWORD ?");
        Data.AppendLine("    maxMark      QWORD ?");
        Data.AppendLine("    minMark      QWORD ?");
        Data.AppendLine("    searchKey    QWORD ?");
        Main.Append(InputArray64("numbers", n, "promptNum"));
        Main.AppendLine("    call CalcArrayTotal");
        Main.AppendLine("    call CalcArrayAverage");
        Main.AppendLine("    call FindArrayMax");
        Main.AppendLine("    call FindArrayMin");
        if (spec.UseSort) Main.AppendLine("    call BubbleSortArray");
        if (spec.UseSearch)
        {
            Main.AppendLine("    lea  rdx, promptKey");
            Main.AppendLine("    call WriteString");
            Main.AppendLine("    call ReadInt");
            Main.AppendLine("    mov  searchKey, rax");
            Main.AppendLine("    call SearchArray");
        }
        Main.AppendLine("    lea  rdx, msgTotal");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, total");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, msgAverage");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, average");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, msgMax");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, maxMark");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, msgMin");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, minMark");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        if (spec.UseSort)
        {
            Main.AppendLine("    lea  rdx, msgSorted");
            Main.AppendLine("    call WriteString");
            Main.AppendLine("    call Crlf");
            Main.Append(OutputArray64("numbers", n));
        }
        Procs.Append(CalcTotal64("CalcArrayTotal", "numbers", n, "total"));
        Procs.Append(CalcAverage64("CalcArrayAverage", n));
        Procs.Append(FindMax64("FindArrayMax", "numbers", n, "maxMark"));
        Procs.Append(FindMin64("FindArrayMin", "numbers", n, "minMark"));
        Procs.Append(BubbleSortProc64("BubbleSortArray", "numbers", n));
        Procs.Append(SearchProc64("SearchArray", "numbers", n, "searchKey"));
    }

    protected override void EmitCalculator(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    num1         QWORD ?");
        Data.AppendLine("    num2         QWORD ?");
        Data.AppendLine("    choice       QWORD ?");
        Data.AppendLine("    result       QWORD ?");
        Main.AppendLine("main_menuLoop_1:");
        Main.AppendLine("    call ShowMenu");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    mov  choice, rax");
        Main.AppendLine("    cmp  rax, 1");
        Main.AppendLine("    jl   main_done_1");
        Main.AppendLine("    cmp  rax, 6");
        Main.AppendLine("    jg   main_done_1");
        Main.AppendLine("    cmp  rax, 6");
        Main.AppendLine("    je   main_done_1");
        Main.AppendLine("    call ReadTwoNumbers");
        Main.AppendLine("    cmp  choice, 1");
        Main.AppendLine("    je   main_add_1");
        Main.AppendLine("    cmp  choice, 2");
        Main.AppendLine("    je   main_sub_1");
        Main.AppendLine("    cmp  choice, 3");
        Main.AppendLine("    je   main_mul_1");
        Main.AppendLine("    cmp  choice, 4");
        Main.AppendLine("    je   main_div_1");
        Main.AppendLine("    cmp  choice, 5");
        Main.AppendLine("    je   main_mod_1");
        Main.AppendLine("    jmp  main_menuLoop_1");
        Main.AppendLine("main_add_1:");
        Main.AppendLine("    call AddNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_sub_1:");
        Main.AppendLine("    call SubtractNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_mul_1:");
        Main.AppendLine("    call MultiplyNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_div_1:");
        Main.AppendLine("    call DivideNumbers");
        Main.AppendLine("    jmp  main_show_1");
        Main.AppendLine("main_mod_1:");
        Main.AppendLine("    call ModuloNumbers");
        Main.AppendLine("main_show_1:");
        Main.AppendLine("    lea  rdx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, result");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    jmp  main_menuLoop_1");
        Main.AppendLine("main_done_1:");
        Procs.Append(CalculatorProcs64());
    }

    protected override void EmitBubbleSort(OperationSpec spec) { spec.UseSort = true; EmitArrayStats(spec); }
    protected override void EmitLinearSearch(OperationSpec spec) { spec.UseSearch = true; EmitArrayStats(spec); }

    protected override void EmitReverseArray(OperationSpec spec)
    {
        int n = spec.ArraySize;
        AddCommon64Messages();
        Data.AppendLine($"    numbers      QWORD {n} DUP(?)");
        Main.Append(InputArray64("numbers", n, "promptNum"));
        Main.AppendLine("    call ReverseNumbers");
        Main.AppendLine("    lea  rdx, msgReversed");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.Append(OutputArray64("numbers", n));
        Procs.Append(ReverseProc64("ReverseNumbers", "numbers", n));
    }

    protected override void EmitMultiplicationTable(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    inputN       QWORD ?");
        Main.Append(ReadNumber64("inputN"));
        Main.AppendLine("    mov  r12, 10");
        Main.AppendLine("    mov  rbx, 1");
        Main.AppendLine("main_tableLoop_1:");
        Main.AppendLine("    mov  rax, inputN");
        Main.AppendLine("    imul rax, rbx");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    inc  rbx");
        Main.AppendLine("    dec  r12");
        Main.AppendLine("    jnz  main_tableLoop_1");
    }

    protected override void EmitFactorial(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    inputN       QWORD ?");
        Data.AppendLine("    result       QWORD ?");
        Main.Append(ReadNumber64("inputN"));
        Main.AppendLine("    call CalcFactorial");
        Main.AppendLine("    mov  result, rax");
        Main.AppendLine("    lea  rdx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, result");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Procs.AppendLine("CalcFactorial PROC");
        Procs.AppendLine("    push rbx");
        Procs.AppendLine("    push rsi");
        Procs.AppendLine("    push rdi");
        Procs.AppendLine("    push r12");
        Procs.AppendLine("    sub  rsp, 40");
        Procs.AppendLine("    mov  rbx, 1");
        Procs.AppendLine("    mov  rcx, inputN");
        Procs.AppendLine("    cmp  rcx, 0");
        Procs.AppendLine("    je   calcFactorial_done_1");
        Procs.AppendLine("calcFactorial_loop_1:");
        Procs.AppendLine("    imul rbx, rcx");
        Procs.AppendLine("    dec  rcx");
        Procs.AppendLine("    jnz  calcFactorial_loop_1");
        Procs.AppendLine("calcFactorial_done_1:");
        Procs.AppendLine("    mov  rax, rbx");
        Procs.AppendLine("    add  rsp, 40");
        Procs.AppendLine("    pop  r12");
        Procs.AppendLine("    pop  rdi");
        Procs.AppendLine("    pop  rsi");
        Procs.AppendLine("    pop  rbx");
        Procs.AppendLine("    ret");
        Procs.AppendLine("CalcFactorial ENDP");
    }

    protected override void EmitFibonacci(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    count        QWORD ?");
        Main.AppendLine("    lea  rdx, promptCount");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call ReadInt");
        Main.AppendLine("    mov  count, rax");
        Main.AppendLine("    cmp  rax, 0");
        Main.AppendLine("    jle  fibDone_L");
        Main.AppendLine("    mov  rax, 0");
        Main.AppendLine("    mov  rbx, 1");
        Main.AppendLine("    mov  r12, count");
        Main.AppendLine("fibLoop_L:");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov  rdx, rax");
        Main.AppendLine("    add  rdx, rbx");
        Main.AppendLine("    mov  rax, rbx");
        Main.AppendLine("    mov  rbx, rdx");
        Main.AppendLine("    dec  r12");
        Main.AppendLine("    jnz  fibLoop_L");
        Main.AppendLine("fibDone_L:");
    }

    protected override void EmitEvenOdd(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    inputN       QWORD ?");
        Main.Append(ReadNumber64("inputN"));
        Main.AppendLine("    mov  rax, inputN");
        Main.AppendLine("    test rax, 1");
        Main.AppendLine("    jz   main_even_1");
        Main.AppendLine("    lea  rdx, msgOdd");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    jmp  main_done_1");
        Main.AppendLine("main_even_1:");
        Main.AppendLine("    lea  rdx, msgEven");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("main_done_1:");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitPrime(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    inputN       QWORD ?");
        Main.Append(ReadNumber64("inputN"));
        Main.AppendLine("    mov  rax, inputN");
        Main.AppendLine("    cmp  rax, 2");
        Main.AppendLine("    jl   main_notPrime_1");
        Main.AppendLine("    je   main_prime_1");
        Main.AppendLine("    mov  rbx, 2");
        Main.AppendLine("main_primeLoop_1:");
        Main.AppendLine("    mov  rax, inputN");
        Main.AppendLine("    xor  rdx, rdx");
        Main.AppendLine("    div  rbx");
        Main.AppendLine("    cmp  rdx, 0");
        Main.AppendLine("    je   main_notPrime_1");
        Main.AppendLine("    inc  rbx");
        Main.AppendLine("    mov  rax, rbx");
        Main.AppendLine("    imul rax, rbx");
        Main.AppendLine("    cmp  rax, inputN");
        Main.AppendLine("    jle  main_primeLoop_1");
        Main.AppendLine("main_prime_1:");
        Main.AppendLine("    lea  rdx, msgPrime");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    jmp  main_done_1");
        Main.AppendLine("main_notPrime_1:");
        Main.AppendLine("    lea  rdx, msgNotPrime");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("main_done_1:");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitNestedLoops(OperationSpec spec)
    {
        AddCommon64Messages();
        Main.AppendLine($"    mov  r12, {spec.OuterLoopCount}");
        Main.AppendLine("    mov  rbx, 1");
        Main.AppendLine("main_outerLoop_1:");
        Main.AppendLine($"    mov  r13, {spec.InnerLoopCount}");
        Main.AppendLine("    mov  rax, rbx");
        Main.AppendLine("main_innerLoop_1:");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    mov  al, ' '");
        Main.AppendLine("    call WriteChar");
        Main.AppendLine("    mov  rax, rbx");
        Main.AppendLine("    dec  r13");
        Main.AppendLine("    jnz  main_innerLoop_1");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    inc  rbx");
        Main.AppendLine("    dec  r12");
        Main.AppendLine("    jnz  main_outerLoop_1");
    }

    protected override void EmitCounter(OperationSpec spec)
    {
        AddCommon64Messages();
        Main.AppendLine($"    mov  rax, {spec.StartNum}");
        Main.AppendLine($"    mov  rbx, {spec.EndNum}");
        Main.AppendLine("main_countLoop_1:");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    inc  rax");
        Main.AppendLine("    cmp  rax, rbx");
        Main.AppendLine("    jle  main_countLoop_1");
    }

    protected override void EmitStringOutput(OperationSpec spec)
    {
        Data.AppendLine("    reportHdr    BYTE \"========== FORMATTED REPORT ==========\", 0");
        Data.AppendLine("    labelName    BYTE \"Name      : MASM String Demo\", 0");
        Data.AppendLine("    labelCourse  BYTE \"Course    : Computer Organization\", 0");
        Data.AppendLine("    labelStatus  BYTE \"Status    : Output Complete\", 0");
        Data.AppendLine("    reportFtr    BYTE \"======================================\", 0");
        Main.AppendLine("    lea  rdx, reportHdr");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, labelName");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, labelCourse");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, labelStatus");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, reportFtr");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitRegisterDemo(OperationSpec spec)
    {
        Data.AppendLine("    byteVal      BYTE  10");
        Data.AppendLine("    wordVal      WORD  1000");
        Data.AppendLine("    dwordVal     DWORD 100000");
        Data.AppendLine("    qwordVal     QWORD 100000000");
        Main.AppendLine("    mov  al, byteVal");
        Main.AppendLine("    mov  ax, wordVal");
        Main.AppendLine("    mov  eax, dwordVal");
        Main.AppendLine("    mov  rax, qwordVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitByteWordDwordDemo(OperationSpec spec)
    {
        Data.AppendLine("    bVal         BYTE  10");
        Data.AppendLine("    wVal         WORD  1000");
        Data.AppendLine("    dVal         DWORD 100000");
        Data.AppendLine("    qVal         QWORD 100000000");
        Main.AppendLine("    movzx rax, bVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    movzx rax, wVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov eax, dVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov rax, qVal");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
    }

    protected override void EmitMixedArithmetic(OperationSpec spec)
    {
        AddCommon64Messages();
        Data.AppendLine("    num1         QWORD ?");
        Data.AppendLine("    num2         QWORD ?");
        Data.AppendLine("    result       QWORD ?");
        Data.AppendLine("    remainder    QWORD ?");
        Main.Append(ReadTwoNumbersMain64());
        Main.AppendLine("    lea  rdx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, num1");
        Main.AppendLine("    add  rax, num2");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, num1");
        Main.AppendLine("    sub  rax, num2");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, msgResult");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, num1");
        Main.AppendLine("    imul rax, num2");
        Main.AppendLine("    call WriteInt");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    mov  rbx, num2");
        Main.AppendLine("    cmp  rbx, 0");
        Main.AppendLine("    je   main_divZero_1");
        Main.AppendLine("    mov  rax, num1");
        Main.AppendLine("    xor  rdx, rdx");
        Main.AppendLine("    div  rbx");
        Main.AppendLine("    mov  result, rax");
        Main.AppendLine("    mov  remainder, rdx");
        Main.AppendLine("    lea  rdx, msgQuotient");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, result");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    lea  rdx, msgRemainder");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    mov  rax, remainder");
        Main.AppendLine("    call WriteDec");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("    jmp  main_done_1");
        Main.AppendLine("main_divZero_1:");
        Main.AppendLine("    lea  rdx, msgDivZero");
        Main.AppendLine("    call WriteString");
        Main.AppendLine("    call Crlf");
        Main.AppendLine("main_done_1:");
    }

    protected override void EmitLabMaster(OperationSpec spec)
    {
        switch (spec.Scenario)
        {
            case ScenarioKind.BitManipulationRAX:
                Data.AppendLine("    msgBefore BYTE \"Before: \", 0");
                Data.AppendLine("    msgAfter  BYTE \"After : \", 0");
                Data.AppendLine("    beforeVal QWORD ?");
                Data.AppendLine("    afterVal  QWORD ?");
                Main.AppendLine("    mov  rax, 0A5A5A5A5A5A5A5A5h");
                Main.AppendLine("    mov  beforeVal, rax");
                Main.AppendLine("    lea  rdx, msgBefore");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  rax, beforeVal");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  rbx, 1FFFFFFFFFFFFFFFh");
                Main.AppendLine("    and  rax, rbx");
                Main.AppendLine("    mov  rbx, 0000000000000007h");
                Main.AppendLine("    or   rax, rbx");
                Main.AppendLine("    mov  rbx, 0FFFFFFFFFFFFFFFFh");
                Main.AppendLine("    xor  rax, rbx");
                Main.AppendLine("    mov  afterVal, rax");
                Main.AppendLine("    lea  rdx, msgAfter");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  rax, afterVal");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.BitManipulationDI:
                Data.AppendLine("    msgBefore BYTE \"DI before: \", 0");
                Data.AppendLine("    msgAfter  BYTE \"DI after : \", 0");
                Main.AppendLine("    mov  di, 1234h");
                Main.AppendLine("    lea  rdx, msgBefore");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx rax, di");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    or   di, 001Fh");
                Main.AppendLine("    lea  rdx, msgAfter");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx rax, di");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.BitManipulationAX:
                Data.AppendLine("    msgBefore BYTE \"AX before: \", 0");
                Data.AppendLine("    msgAfter  BYTE \"AX after : \", 0");
                Main.AppendLine("    mov  ax, 0A5A0h");
                Main.AppendLine("    lea  rdx, msgBefore");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx rax, ax");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    or   ax, 000Fh");
                Main.AppendLine("    and  ax, 1FFFh");
                Main.AppendLine("    xor  ax, 00E0h");
                Main.AppendLine("    lea  rdx, msgAfter");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    movzx rax, ax");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.AdvancedRegisterArithmetic64:
            case ScenarioKind.ArithmeticInstructionDemo:
                Data.AppendLine("    msgTitle  BYTE \"64-bit register arithmetic demo\", 0");
                Data.AppendLine("    msgHigh   BYTE \"High result: \", 0");
                Data.AppendLine("    msgLow    BYTE \"Low result : \", 0");
                Data.AppendLine("    msgQuo64  BYTE \"Quotient   : \", 0");
                Data.AppendLine("    msgRem64  BYTE \"Remainder  : \", 0");
                Data.AppendLine("    highVal   QWORD ?");
                Data.AppendLine("    lowVal    QWORD ?");
                Data.AppendLine("    quotient  QWORD ?");
                Data.AppendLine("    remainder QWORD ?");
                Main.AppendLine("    lea  rdx, msgTitle");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  rax, 100000");
                Main.AppendLine("    mov  rbx, 300");
                Main.AppendLine("    mul  rbx              ; RDX:RAX = 64-bit product");
                Main.AppendLine("    mov  highVal, rdx");
                Main.AppendLine("    mov  lowVal, rax");
                Main.Append(PrintVar64("msgHigh", "highVal"));
                Main.Append(PrintVar64("msgLow", "lowVal"));
                Main.AppendLine("    mov  rax, 100000");
                Main.AppendLine("    xor  rdx, rdx");
                Main.AppendLine("    mov  rbx, 7");
                Main.AppendLine("    div  rbx");
                Main.AppendLine("    mov  quotient, rax");
                Main.AppendLine("    mov  remainder, rdx");
                Main.Append(PrintVar64("msgQuo64", "quotient"));
                Main.Append(PrintVar64("msgRem64", "remainder"));
                break;

            case ScenarioKind.StructureSum:
                Data.AppendLine("    NumberPair STRUCT");
                Data.AppendLine("        first  QWORD ?");
                Data.AppendLine("        second QWORD ?");
                Data.AppendLine("        total  QWORD ?");
                Data.AppendLine("    NumberPair ENDS");
                Data.AppendLine("    pairData NumberPair <25, 17, ?>");
                Data.AppendLine("    msgResult BYTE \"Structure sum result: \", 0");
                Main.AppendLine("    mov  rax, pairData.first");
                Main.AppendLine("    add  rax, pairData.second");
                Main.AppendLine("    mov  pairData.total, rax");
                Main.Append(PrintVar64("msgResult", "pairData.total"));
                break;

            case ScenarioKind.StructureStringCopy:
            case ScenarioKind.StringCopy:
                Data.AppendLine("    sourceText BYTE \"Computer Science\", 0");
                Data.AppendLine("    destText   BYTE 64 DUP(0)");
                Data.AppendLine("    msgCopied  BYTE \"Copied string: \", 0");
                Main.AppendLine("    lea  rsi, sourceText");
                Main.AppendLine("    lea  rdi, destText");
                Main.AppendLine("main_copyLoop_1:");
                Main.AppendLine("    mov  al, [rsi]");
                Main.AppendLine("    mov  [rdi], al");
                Main.AppendLine("    inc  rsi");
                Main.AppendLine("    inc  rdi");
                Main.AppendLine("    cmp  al, 0");
                Main.AppendLine("    jne  main_copyLoop_1");
                Main.AppendLine("    lea  rdx, msgCopied");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    lea  rdx, destText");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.StructureStudentRecord:
                Data.AppendLine("    StudentRecord STRUCT");
                Data.AppendLine("        namePtr QWORD ?");
                Data.AppendLine("        rollPtr QWORD ?");
                Data.AppendLine("        marks   QWORD ?");
                Data.AppendLine("        grade   BYTE  ?");
                Data.AppendLine("    StudentRecord ENDS");
                Data.AppendLine("    studentName BYTE \"Ali\", 0");
                Data.AppendLine("    rollNo      BYTE \"R001\", 0");
                Data.AppendLine("    student     StudentRecord <OFFSET studentName, OFFSET rollNo, 86, 'B'>");
                Data.AppendLine("    msgName     BYTE \"Name  : \", 0");
                Data.AppendLine("    msgRoll     BYTE \"Roll  : \", 0");
                Data.AppendLine("    msgMarks    BYTE \"Marks : \", 0");
                Data.AppendLine("    msgGrade2   BYTE \"Grade : \", 0");
                Main.AppendLine("    lea  rdx, msgName");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  rdx, student.namePtr");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  rdx, msgRoll");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  rdx, student.rollPtr");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  rdx, msgMarks");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  rax, student.marks");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  rdx, msgGrade2");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  al, student.grade");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ColorStringLoop:
                Data.AppendLine("    colorMsg BYTE \"Same string repeated for portable Irvine64 color lab\", 0");
                Main.AppendLine("    ; Irvine64 profile has no SetTextColor helper; logic is kept as a loop.");
                Main.AppendLine("    mov  r12, 4");
                Main.AppendLine("main_colorLoop_1:");
                Main.AppendLine("    lea  rdx, colorMsg");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_colorLoop_1");
                break;

            case ScenarioKind.RandomCharacterLocations:
                Data.AppendLine("    randomMsg BYTE \"Random character location lab requires Gotoxy/RandomRange; portable Irvine64 prints deterministic markers.\", 0");
                Data.AppendLine("    marker    BYTE '*'");
                Main.AppendLine("    lea  rdx, randomMsg");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    mov  r12, 10");
                Main.AppendLine("main_markerLoop_1:");
                Main.AppendLine("    mov  al, marker");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_markerLoop_1");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.CharacterNextPrevious:
                Data.AppendLine("    msgNext    BYTE \"Next five: \", 0");
                Data.AppendLine("    msgPrev    BYTE \"Previous five: \", 0");
                Data.AppendLine("    inputChar  BYTE 'm'");
                Main.AppendLine("    lea  rdx, msgNext");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  bl, inputChar");
                Main.AppendLine("    mov  r12, 5");
                Main.AppendLine("main_nextLoop_1:");
                Main.AppendLine("    inc  bl");
                Main.AppendLine("    cmp  bl, 'z'");
                Main.AppendLine("    jle  main_nextOk_1");
                Main.AppendLine("    mov  bl, 'a'");
                Main.AppendLine("main_nextOk_1:");
                Main.AppendLine("    mov  al, bl");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    mov  al, ' '");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_nextLoop_1");
                Main.AppendLine("    call Crlf");
                Main.AppendLine("    lea  rdx, msgPrev");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  bl, inputChar");
                Main.AppendLine("    mov  r12, 5");
                Main.AppendLine("main_prevLoop_1:");
                Main.AppendLine("    dec  bl");
                Main.AppendLine("    cmp  bl, 'a'");
                Main.AppendLine("    jge  main_prevOk_1");
                Main.AppendLine("    mov  bl, 'z'");
                Main.AppendLine("main_prevOk_1:");
                Main.AppendLine("    mov  al, bl");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    mov  al, ' '");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_prevLoop_1");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.VowelConsonantChecker:
                Data.AppendLine("    msgVowel BYTE \"Vowel\", 0");
                Data.AppendLine("    msgCons  BYTE \"Consonant\", 0");
                Main.AppendLine("    mov  al, 'E'");
                Main.AppendLine("    add  al, 32");
                Main.AppendLine("    cmp  al, 'a'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'e'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'i'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'o'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    cmp  al, 'u'");
                Main.AppendLine("    je   main_isVowel_1");
                Main.AppendLine("    lea  rdx, msgCons");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    jmp  main_vowelDone_1");
                Main.AppendLine("main_isVowel_1:");
                Main.AppendLine("    lea  rdx, msgVowel");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("main_vowelDone_1:");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ReserveString:
                Data.AppendLine("    reservedString BYTE \"Computer Science\", 0");
                Main.AppendLine("    lea  rdx, reservedString");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.AgeGroupCounter:
                int nAges = spec.ArraySize > 0 ? spec.ArraySize : 50;
                if (spec.UseInput) {
                    Data.AppendLine("    promptAge BYTE \"Enter age: \", 0");
                    Data.AppendLine($"    ages QWORD {nAges} DUP(?)");
                } else {
                    Data.AppendLine("    ages QWORD 21, 24, 29, 31, 35, 37, 41, 45, 48, 52");
                    Data.AppendLine("         QWORD 26, 43, 50, 20, 44, 39, 28, 25, 30, 47");
                    Data.AppendLine("         QWORD 22, 27, 33, 36, 40, 42, 49, 51, 23, 38");
                    Data.AppendLine("         QWORD 34, 46, 55, 32, 20, 30, 35, 45, 25, 50");
                    Data.AppendLine("         QWORD 29, 41, 43, 28, 24, 37, 39, 44, 26, 48");
                }
                Data.AppendLine("    count20_30 QWORD 0");
                Data.AppendLine("    count40_50 QWORD 0");
                Data.AppendLine("    count35_45 QWORD 0");
                Data.AppendLine("    count25_45 QWORD 0");
                Data.AppendLine("    msgG1 BYTE \"20-30 count: \", 0");
                Data.AppendLine("    msgG2 BYTE \"40-50 count: \", 0");
                Data.AppendLine("    msgG3 BYTE \"35-45 count: \", 0");
                Data.AppendLine("    msgG4 BYTE \"25-45 count: \", 0");
                if (spec.UseInput) {
                    Main.AppendLine("    lea  rsi, ages");
                    Main.AppendLine($"    mov  r12, {nAges}");
                    Main.AppendLine("main_in_loop_1:");
                    Main.AppendLine("    lea  rdx, promptAge");
                    Main.AppendLine("    call WriteString");
                    Main.AppendLine("    call ReadInt");
                    Main.AppendLine("    mov  [rsi], rax");
                    Main.AppendLine("    add  rsi, 8");
                    Main.AppendLine("    dec  r12");
                    Main.AppendLine("    jnz  main_in_loop_1");
                }
                Main.AppendLine("    lea  rsi, ages");
                Main.AppendLine($"    mov  r12, {nAges}");
                Main.AppendLine("main_ageLoop_1:");
                Main.AppendLine("    mov  rax, [rsi]");
                Main.AppendLine("    cmp  rax, 20");
                Main.AppendLine("    jl   main_skipG1_1");
                Main.AppendLine("    cmp  rax, 30");
                Main.AppendLine("    jg   main_skipG1_1");
                Main.AppendLine("    inc  count20_30");
                Main.AppendLine("main_skipG1_1:");
                Main.AppendLine("    cmp  rax, 40");
                Main.AppendLine("    jl   main_skipG2_1");
                Main.AppendLine("    cmp  rax, 50");
                Main.AppendLine("    jg   main_skipG2_1");
                Main.AppendLine("    inc  count40_50");
                Main.AppendLine("main_skipG2_1:");
                Main.AppendLine("    cmp  rax, 35");
                Main.AppendLine("    jl   main_skipG3_1");
                Main.AppendLine("    cmp  rax, 45");
                Main.AppendLine("    jg   main_skipG3_1");
                Main.AppendLine("    inc  count35_45");
                Main.AppendLine("main_skipG3_1:");
                Main.AppendLine("    cmp  rax, 25");
                Main.AppendLine("    jl   main_skipG4_1");
                Main.AppendLine("    cmp  rax, 45");
                Main.AppendLine("    jg   main_skipG4_1");
                Main.AppendLine("    inc  count25_45");
                Main.AppendLine("main_skipG4_1:");
                Main.AppendLine("    add  rsi, 8");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_ageLoop_1");
                Main.Append(PrintVar64("msgG1", "count20_30"));
                Main.Append(PrintVar64("msgG2", "count40_50"));
                Main.Append(PrintVar64("msgG3", "count35_45"));
                Main.Append(PrintVar64("msgG4", "count25_45"));
                break;

            case ScenarioKind.StackSwapProcedure:
                Data.AppendLine("    numA QWORD 10");
                Data.AppendLine("    numB QWORD 25");
                Data.AppendLine("    msgA BYTE \"A: \", 0");
                Data.AppendLine("    msgB BYTE \"B: \", 0");
                Main.AppendLine("    lea  rax, numA");
                Main.AppendLine("    push rax");
                Main.AppendLine("    lea  rax, numB");
                Main.AppendLine("    push rax");
                Main.AppendLine("    call SwapNumbers");
                Main.AppendLine("    add  rsp, 16");
                Main.Append(PrintVar64("msgA", "numA"));
                Main.Append(PrintVar64("msgB", "numB"));
                Procs.AppendLine("SwapNumbers PROC");
                Procs.AppendLine("    push rbp");
                Procs.AppendLine("    mov  rbp, rsp");
                Procs.AppendLine("    push rbx");
                Procs.AppendLine("    push rsi");
                Procs.AppendLine("    push rdi");
                Procs.AppendLine("    push r12");
                Procs.AppendLine("    mov  rsi, [rbp+24]");
                Procs.AppendLine("    mov  rdi, [rbp+16]");
                Procs.AppendLine("    mov  rax, [rsi]");
                Procs.AppendLine("    mov  rbx, [rdi]");
                Procs.AppendLine("    mov  [rsi], rbx");
                Procs.AppendLine("    mov  [rdi], rax");
                Procs.AppendLine("    pop  r12");
                Procs.AppendLine("    pop  rdi");
                Procs.AppendLine("    pop  rsi");
                Procs.AppendLine("    pop  rbx");
                Procs.AppendLine("    pop  rbp");
                Procs.AppendLine("    ret");
                Procs.AppendLine("SwapNumbers ENDP");
                break;

            case ScenarioKind.StackSumProcedure:
                Data.AppendLine("    numA QWORD 15");
                Data.AppendLine("    numB QWORD 35");
                Data.AppendLine("    sumResult QWORD ?");
                Data.AppendLine("    msgSum BYTE \"Stack procedure sum: \", 0");
                Main.AppendLine("    mov  rax, numA");
                Main.AppendLine("    push rax");
                Main.AppendLine("    mov  rax, numB");
                Main.AppendLine("    push rax");
                Main.AppendLine("    call AddStackNumbers");
                Main.AppendLine("    add  rsp, 16");
                Main.AppendLine("    mov  sumResult, rax");
                Main.Append(PrintVar64("msgSum", "sumResult"));
                Procs.AppendLine("AddStackNumbers PROC");
                Procs.AppendLine("    push rbp");
                Procs.AppendLine("    mov  rbp, rsp");
                Procs.AppendLine("    mov  rax, [rbp+16]");
                Procs.AppendLine("    add  rax, [rbp+24]");
                Procs.AppendLine("    pop  rbp");
                Procs.AppendLine("    ret");
                Procs.AppendLine("AddStackNumbers ENDP");
                break;

            case ScenarioKind.StackCharacterDemo:
                Data.AppendLine("    msgChars BYTE \"Characters popped from stack: \", 0");
                Main.AppendLine("    lea  rdx, msgChars");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    mov  rax, 'A'");
                Main.AppendLine("    push rax");
                Main.AppendLine("    mov  rax, 'B'");
                Main.AppendLine("    push rax");
                Main.AppendLine("    mov  rax, 'C'");
                Main.AppendLine("    push rax");
                Main.AppendLine("    pop  rax");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    pop  rax");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    pop  rax");
                Main.AppendLine("    call WriteChar");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.NonZeroArrayScan:
                Data.AppendLine("    values QWORD 0, 0, 0, 7, 0");
                Data.AppendLine("    msgFound BYTE \"First nonzero value: \", 0");
                Data.AppendLine("    msgNone  BYTE \"No nonzero value found\", 0");
                Main.AppendLine("    lea  rsi, values");
                Main.AppendLine("    mov  r12, 5");
                Main.AppendLine("main_scanLoop_1:");
                Main.AppendLine("    mov  rax, [rsi]");
                Main.AppendLine("    cmp  rax, 0");
                Main.AppendLine("    jne  main_nonzeroFound_1");
                Main.AppendLine("    add  rsi, 8");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_scanLoop_1");
                Main.AppendLine("    lea  rdx, msgNone");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    jmp  main_scanDone_1");
                Main.AppendLine("main_nonzeroFound_1:");
                Main.AppendLine("    lea  rdx, msgFound");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call WriteDec");
                Main.AppendLine("main_scanDone_1:");
                Main.AppendLine("    call Crlf");
                break;

            case ScenarioKind.ArrayGapSum:
                Data.AppendLine("    sorted QWORD 2, 5, 9, 14, 20");
                Data.AppendLine("    gapSum QWORD 0");
                Data.AppendLine("    msgGap BYTE \"Gap sum: \", 0");
                Main.AppendLine("    lea  rsi, sorted");
                Main.AppendLine("    mov  r12, 4");
                Main.AppendLine("    xor  rbx, rbx");
                Main.AppendLine("main_gapLoop_1:");
                Main.AppendLine("    mov  rax, [rsi+8]");
                Main.AppendLine("    sub  rax, [rsi]");
                Main.AppendLine("    add  rbx, rax");
                Main.AppendLine("    add  rsi, 8");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_gapLoop_1");
                Main.AppendLine("    mov  gapSum, rbx");
                Main.Append(PrintVar64("msgGap", "gapSum"));
                break;

            case ScenarioKind.MultiStageArithmetic:
                Data.AppendLine("    msgResult BYTE \"Multi-stage result: \", 0");
                Data.AppendLine("    result QWORD ?");
                Main.AppendLine("    mov  rax, 10");
                Main.AppendLine("    add  rax, 20");
                Main.AppendLine("    mov  rbx, 3");
                Main.AppendLine("    mul  rbx");
                Main.AppendLine("    sub  rax, 15");
                Main.AppendLine("    xor  rdx, rdx");
                Main.AppendLine("    mov  rbx, 5");
                Main.AppendLine("    div  rbx");
                Main.AppendLine("    mov  result, rax");
                Main.Append(PrintVar64("msgResult", "result"));
                break;

            case ScenarioKind.TriangleArea:
                Data.AppendLine("    baseVal QWORD 10");
                Data.AppendLine("    heightVal QWORD 7");
                Data.AppendLine("    areaVal QWORD ?");
                Data.AppendLine("    msgArea BYTE \"Triangle area: \", 0");
                Main.AppendLine("    mov  rax, baseVal");
                Main.AppendLine("    imul rax, heightVal");
                Main.AppendLine("    xor  rdx, rdx");
                Main.AppendLine("    mov  rbx, 2");
                Main.AppendLine("    div  rbx");
                Main.AppendLine("    mov  areaVal, rax");
                Main.Append(PrintVar64("msgArea", "areaVal"));
                break;

            case ScenarioKind.CubeProgram:
                Data.AppendLine("    number QWORD 5");
                Data.AppendLine("    cubeVal QWORD ?");
                Data.AppendLine("    msgCube BYTE \"Cube: \", 0");
                Main.AppendLine("    mov  rax, number");
                Main.AppendLine("    imul rax, rax");
                Main.AppendLine("    imul rax, number");
                Main.AppendLine("    mov  cubeVal, rax");
                Main.Append(PrintVar64("msgCube", "cubeVal"));
                break;

            case ScenarioKind.TemperatureConversion:
                Data.AppendLine("    celsius QWORD 25");
                Data.AppendLine("    fahrenheit QWORD ?");
                Data.AppendLine("    msgTemp BYTE \"Fahrenheit: \", 0");
                Main.AppendLine("    mov  rax, celsius");
                Main.AppendLine("    imul rax, 9");
                Main.AppendLine("    xor  rdx, rdx");
                Main.AppendLine("    mov  rbx, 5");
                Main.AppendLine("    div  rbx");
                Main.AppendLine("    add  rax, 32");
                Main.AppendLine("    mov  fahrenheit, rax");
                Main.Append(PrintVar64("msgTemp", "fahrenheit"));
                break;

            case ScenarioKind.ThreeNumberAddSub:
                Data.AppendLine("    a QWORD 20");
                Data.AppendLine("    b QWORD 7");
                Data.AppendLine("    cVal QWORD 3");
                Data.AppendLine("    result QWORD ?");
                Data.AppendLine("    msgResult BYTE \"A + B - C = \", 0");
                Main.AppendLine("    mov  rax, a");
                Main.AppendLine("    add  rax, b");
                Main.AppendLine("    sub  rax, cVal");
                Main.AppendLine("    mov  result, rax");
                Main.Append(PrintVar64("msgResult", "result"));
                break;

            case ScenarioKind.AverageFiveNumbers:
                Data.AppendLine("    nums QWORD 10, 20, 30, 40, 50");
                Data.AppendLine("    average QWORD ?");
                Data.AppendLine("    msgAverage BYTE \"Average: \", 0");
                Main.AppendLine("    lea  rsi, nums");
                Main.AppendLine("    mov  r12, 5");
                Main.AppendLine("    xor  rbx, rbx");
                Main.AppendLine("main_avgLoop_1:");
                Main.AppendLine("    add  rbx, [rsi]");
                Main.AppendLine("    add  rsi, 8");
                Main.AppendLine("    dec  r12");
                Main.AppendLine("    jnz  main_avgLoop_1");
                Main.AppendLine("    mov  rax, rbx");
                Main.AppendLine("    xor  rdx, rdx");
                Main.AppendLine("    mov  rbx, 5");
                Main.AppendLine("    div  rbx");
                Main.AppendLine("    mov  average, rax");
                Main.Append(PrintVar64("msgAverage", "average"));
                break;

            case ScenarioKind.FlagsVerificationDemo:
                Data.AppendLine("    msgFlags BYTE \"Flags verification demo complete\", 0");
                Main.AppendLine("    mov  al, 7Fh");
                Main.AppendLine("    add  al, 1");
                Main.AppendLine("    mov  al, 0FFh");
                Main.AppendLine("    add  al, 1");
                Main.AppendLine("    mov  ax, 0");
                Main.AppendLine("    sub  ax, 1");
                Main.AppendLine("    lea  rdx, msgFlags");
                Main.AppendLine("    call WriteString");
                Main.AppendLine("    call Crlf");
                break;

            default:
                Data.AppendLine("    msgResult BYTE \"Generic Lab Master arithmetic result: \", 0");
                Data.AppendLine("    result QWORD ?");
                Main.AppendLine("    mov  rax, 10");
                Main.AppendLine("    add  rax, 20");
                Main.AppendLine("    imul rax, 2");
                Main.AppendLine("    mov  result, rax");
                Main.Append(PrintVar64("msgResult", "result"));
                break;
        }
    }

    private void AddCommon64Messages()
    {
        Data.AppendLine("    promptName   BYTE \"Enter Student Name: \", 0");
        Data.AppendLine("    promptRoll   BYTE \"Enter Roll Number: \", 0");
        Data.AppendLine("    promptMark   BYTE \"Enter Marks for Subject \", 0");
        Data.AppendLine("    promptNum    BYTE \"Enter a number: \", 0");
        Data.AppendLine("    promptNum1   BYTE \"Enter first number: \", 0");
        Data.AppendLine("    promptNum2   BYTE \"Enter second number: \", 0");
        Data.AppendLine("    promptChoice BYTE \"Enter your choice: \", 0");
        Data.AppendLine("    promptKey    BYTE \"Enter search value: \", 0");
        Data.AppendLine("    promptCount  BYTE \"Enter count: \", 0");
        Data.AppendLine("    msgTotal     BYTE \"Total     : \", 0");
        Data.AppendLine("    msgAverage   BYTE \"Average   : \", 0");
        Data.AppendLine("    msgGrade     BYTE \"Grade     : \", 0");
        Data.AppendLine("    msgMax       BYTE \"Max Marks : \", 0");
        Data.AppendLine("    msgMin       BYTE \"Min Marks : \", 0");
        Data.AppendLine("    msgPass      BYTE \"Result    : PASS\", 0");
        Data.AppendLine("    msgFail      BYTE \"Result    : FAIL\", 0");
        Data.AppendLine("    msgFound     BYTE \"Element found at index: \", 0");
        Data.AppendLine("    msgNotFound  BYTE \"Element not found.\", 0");
        Data.AppendLine("    msgError     BYTE \"Invalid input! Enter value between 0 and 100.\", 0");
        Data.AppendLine("    msgResult    BYTE \"Result: \", 0");
        Data.AppendLine("    msgSorted    BYTE \"Sorted array:\", 0");
        Data.AppendLine("    msgReversed  BYTE \"Reversed array:\", 0");
        Data.AppendLine("    msgPrime     BYTE \"Number is prime.\", 0");
        Data.AppendLine("    msgNotPrime  BYTE \"Number is not prime.\", 0");
        Data.AppendLine("    msgEven      BYTE \"Number is even.\", 0");
        Data.AppendLine("    msgOdd       BYTE \"Number is odd.\", 0");
        Data.AppendLine("    msgMenu      BYTE \"1.Add  2.Subtract  3.Multiply  4.Divide  5.Exit\", 0");
        Data.AppendLine("    msgMenuMod   BYTE \"1.Add  2.Subtract  3.Multiply  4.Divide  5.Modulo  6.Exit\", 0");
        Data.AppendLine("    msgDivZero   BYTE \"Cannot divide by zero.\", 0");
        Data.AppendLine("    msgQuotient  BYTE \"Quotient  : \", 0");
        Data.AppendLine("    msgRemainder BYTE \"Remainder : \", 0");
        Data.AppendLine("    reportHdr    BYTE \"========== STUDENT REPORT ==========\", 0");
        Data.AppendLine("    reportFtr    BYTE \"====================================\", 0");
        Data.AppendLine("    spaceMsg     BYTE \" \", 0");
    }

    private static string ReadNumber64(string target) => $"    lea  rdx, promptNum\r\n    call WriteString\r\n    call ReadInt\r\n    mov  {target}, rax\r\n";
    private static string PrintVar64(string message, string variable) =>
        $"    lea  rdx, {message}\r\n    call WriteString\r\n    mov  rax, {variable}\r\n    call WriteDec\r\n    call Crlf\r\n";
    private static string ReadTwoNumbersMain64() => "    lea  rdx, promptNum1\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num1, rax\r\n    lea  rdx, promptNum2\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num2, rax\r\n";
    private static string InputArray64(string array, int n, string prompt) => $"    lea  rsi, {array}\r\n    mov  r12, {n}\r\nmain_inputLoop_1:\r\n    lea  rdx, {prompt}\r\n    call WriteString\r\n    call ReadInt\r\n    mov  [rsi], rax\r\n    add  rsi, 8\r\n    dec  r12\r\n    jnz  main_inputLoop_1\r\n";
    private static string OutputArray64(string array, int n) => $"    lea  rsi, {array}\r\n    mov  r12, {n}\r\nmain_outputLoop_1:\r\n    mov  rax, [rsi]\r\n    call WriteDec\r\n    call Crlf\r\n    add  rsi, 8\r\n    dec  r12\r\n    jnz  main_outputLoop_1\r\n";
    private static string ProcStart(string name) => $"{name} PROC\r\n    push rbx\r\n    push rsi\r\n    push rdi\r\n    push r12\r\n    sub  rsp, 40\r\n";
    private static string ProcEnd(string name) => $"    add  rsp, 40\r\n    pop  r12\r\n    pop  rdi\r\n    pop  rsi\r\n    pop  rbx\r\n    ret\r\n{name} ENDP\r\n\r\n";
    private static string CalcTotal64(string name, string array, int n, string target) => ProcStart(name) + $"    lea  rsi, {array}\r\n    mov  rcx, {n}\r\n    mov  rbx, 0\r\n{name}_loop_1:\r\n    add  rbx, [rsi]\r\n    add  rsi, 8\r\n    dec  rcx\r\n    jnz  {name}_loop_1\r\n    mov  {target}, rbx\r\n" + ProcEnd(name);
    private static string CalcAverage64(string name, int n) => ProcStart(name) + $"    xor  rdx, rdx\r\n    mov  rax, total\r\n    mov  rbx, {n}\r\n    div  rbx\r\n    mov  average, rax\r\n" + ProcEnd(name);
    private static string FindMax64(string name, string array, int n, string target) => ProcStart(name) + $"    lea  rsi, {array}\r\n    mov  rcx, {n}\r\n    mov  rax, [rsi]\r\n    add  rsi, 8\r\n    dec  rcx\r\n{name}_loop_1:\r\n    cmp  [rsi], rax\r\n    jle  {name}_skip_1\r\n    mov  rax, [rsi]\r\n{name}_skip_1:\r\n    add  rsi, 8\r\n    dec  rcx\r\n    jnz  {name}_loop_1\r\n    mov  {target}, rax\r\n" + ProcEnd(name);
    private static string FindMin64(string name, string array, int n, string target) => ProcStart(name) + $"    lea  rsi, {array}\r\n    mov  rcx, {n}\r\n    mov  rax, [rsi]\r\n    add  rsi, 8\r\n    dec  rcx\r\n{name}_loop_1:\r\n    cmp  [rsi], rax\r\n    jge  {name}_skip_1\r\n    mov  rax, [rsi]\r\n{name}_skip_1:\r\n    add  rsi, 8\r\n    dec  rcx\r\n    jnz  {name}_loop_1\r\n    mov  {target}, rax\r\n" + ProcEnd(name);
    private static string AssignGrade64() => ProcStart("AssignGrade") + "    cmp  rax, 90\r\n    jge  assignGrade_A_1\r\n    cmp  rax, 80\r\n    jge  assignGrade_B_1\r\n    cmp  rax, 70\r\n    jge  assignGrade_C_1\r\n    cmp  rax, 60\r\n    jge  assignGrade_D_1\r\n    mov  byte ptr [grade], 'F'\r\n    jmp  assignGrade_done_1\r\nassignGrade_A_1:\r\n    mov  byte ptr [grade], 'A'\r\n    jmp  assignGrade_done_1\r\nassignGrade_B_1:\r\n    mov  byte ptr [grade], 'B'\r\n    jmp  assignGrade_done_1\r\nassignGrade_C_1:\r\n    mov  byte ptr [grade], 'C'\r\n    jmp  assignGrade_done_1\r\nassignGrade_D_1:\r\n    mov  byte ptr [grade], 'D'\r\nassignGrade_done_1:\r\n" + ProcEnd("AssignGrade");
    private static string DisplayReport64() => ProcStart("DisplayReport") + "    lea  rdx, reportHdr\r\n    call WriteString\r\n    call Crlf\r\n    lea  rdx, msgTotal\r\n    call WriteString\r\n    mov  rax, total\r\n    call WriteDec\r\n    call Crlf\r\n    lea  rdx, msgAverage\r\n    call WriteString\r\n    mov  rax, average\r\n    call WriteDec\r\n    call Crlf\r\n    lea  rdx, msgGrade\r\n    call WriteString\r\n    mov  al, grade\r\n    call WriteChar\r\n    call Crlf\r\n    lea  rdx, msgMax\r\n    call WriteString\r\n    mov  rax, maxMark\r\n    call WriteDec\r\n    call Crlf\r\n    lea  rdx, msgMin\r\n    call WriteString\r\n    mov  rax, minMark\r\n    call WriteDec\r\n    call Crlf\r\n    mov  rax, average\r\n    cmp  rax, 40\r\n    jl   displayReport_fail_1\r\n    lea  rdx, msgPass\r\n    call WriteString\r\n    jmp  displayReport_done_1\r\ndisplayReport_fail_1:\r\n    lea  rdx, msgFail\r\n    call WriteString\r\ndisplayReport_done_1:\r\n    call Crlf\r\n    lea  rdx, reportFtr\r\n    call WriteString\r\n    call Crlf\r\n" + ProcEnd("DisplayReport");
    private static string BubbleSortProc64(string name, string array, int n) => ProcStart(name) + $"    mov  rdx, {n}\r\n    dec  rdx\r\n{name}_outerLoop_1:\r\n    lea  rsi, {array}\r\n    mov  rcx, rdx\r\n{name}_innerLoop_1:\r\n    mov  rax, [rsi]\r\n    mov  rbx, [rsi + 8]\r\n    cmp  rax, rbx\r\n    jle  {name}_skip_1\r\n    mov  [rsi], rbx\r\n    mov  [rsi + 8], rax\r\n{name}_skip_1:\r\n    add  rsi, 8\r\n    dec  rcx\r\n    jnz  {name}_innerLoop_1\r\n    dec  rdx\r\n    jnz  {name}_outerLoop_1\r\n" + ProcEnd(name);
    private static string SearchProc64(string name, string array, int n, string key) => ProcStart(name) + $"    lea  rsi, {array}\r\n    mov  rcx, {n}\r\n    mov  rbx, 0\r\n{name}_loop_1:\r\n    mov  rax, [rsi]\r\n    cmp  rax, {key}\r\n    je   {name}_found_1\r\n    add  rsi, 8\r\n    inc  rbx\r\n    dec  rcx\r\n    jnz  {name}_loop_1\r\n    lea  rdx, msgNotFound\r\n    call WriteString\r\n    call Crlf\r\n    jmp  {name}_done_1\r\n{name}_found_1:\r\n    lea  rdx, msgFound\r\n    call WriteString\r\n    mov  rax, rbx\r\n    call WriteDec\r\n    call Crlf\r\n{name}_done_1:\r\n" + ProcEnd(name);
    private static string ReverseProc64(string name, string array, int n) => ProcStart(name) + $"    lea  rsi, {array}\r\n    lea  rdi, {array} + {(n - 1) * 8}\r\n    mov  rcx, {n / 2}\r\n{name}_loop_1:\r\n    mov  rax, [rsi]\r\n    mov  rbx, [rdi]\r\n    mov  [rsi], rbx\r\n    mov  [rdi], rax\r\n    add  rsi, 8\r\n    sub  rdi, 8\r\n    dec  rcx\r\n    jnz  {name}_loop_1\r\n" + ProcEnd(name);
    private static string CalculatorProcs64() => ProcStart("ShowMenu") + "    lea  rdx, msgMenuMod\r\n    call WriteString\r\n    call Crlf\r\n    lea  rdx, promptChoice\r\n    call WriteString\r\n" + ProcEnd("ShowMenu") + ProcStart("ReadTwoNumbers") + "    lea  rdx, promptNum1\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num1, rax\r\n    lea  rdx, promptNum2\r\n    call WriteString\r\n    call ReadInt\r\n    mov  num2, rax\r\n" + ProcEnd("ReadTwoNumbers") + ProcStart("AddNumbers") + "    mov  rax, num1\r\n    add  rax, num2\r\n    mov  result, rax\r\n" + ProcEnd("AddNumbers") + ProcStart("SubtractNumbers") + "    mov  rax, num1\r\n    sub  rax, num2\r\n    mov  result, rax\r\n" + ProcEnd("SubtractNumbers") + ProcStart("MultiplyNumbers") + "    mov  rax, num1\r\n    imul rax, num2\r\n    mov  result, rax\r\n" + ProcEnd("MultiplyNumbers") + ProcStart("DivideNumbers") + "    mov  rbx, num2\r\n    cmp  rbx, 0\r\n    je   divide_zero_1\r\n    xor  rdx, rdx\r\n    mov  rax, num1\r\n    div  rbx\r\n    mov  result, rax\r\n    jmp  divide_done_1\r\ndivide_zero_1:\r\n    lea  rdx, msgDivZero\r\n    call WriteString\r\n    call Crlf\r\n    mov  result, 0\r\ndivide_done_1:\r\n" + ProcEnd("DivideNumbers") + ProcStart("ModuloNumbers") + "    mov  rbx, num2\r\n    cmp  rbx, 0\r\n    je   modulo_zero_1\r\n    xor  rdx, rdx\r\n    mov  rax, num1\r\n    div  rbx\r\n    mov  result, rdx\r\n    jmp  modulo_done_1\r\nmodulo_zero_1:\r\n    lea  rdx, msgDivZero\r\n    call WriteString\r\n    call Crlf\r\n    mov  result, 0\r\nmodulo_done_1:\r\n" + ProcEnd("ModuloNumbers");
}

public sealed class IdentifierSanitizer
{
    private readonly Dictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);

    public string Sanitize(string raw)
    {
        string s = Regex.Replace(raw.Trim().Replace(' ', '_'), @"[^A-Za-z0-9_]", "");
        if (string.IsNullOrWhiteSpace(s))
            s = "Identifier";
        if (!char.IsLetter(s[0]))
            s = "lbl_" + s;
        if (s.Length > 50)
            s = s[..50];
        if (_counts.TryGetValue(s, out int count))
        {
            count++;
            _counts[s] = count;
            s += "_" + count;
        }
        else
        {
            _counts[s] = 1;
        }
        return s;
    }

    public string Label(string procedureName, string purpose)
    {
        return Sanitize(procedureName + "_" + purpose);
    }

    public void Reset() => _counts.Clear();
}
