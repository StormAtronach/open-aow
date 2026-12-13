using System.Reflection;
using System.Reflection.Emit;
using Aow.Game.Commands;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

// Issue 478 guard. Scans the IL of the Game, Engine, Rtl and Graphics assemblies for the
// stale struct copy shape. Engine types are compiled into the Game assembly. A struct local
// is copied from another local or from an element. The original then changes through a field
// store, a whole value store, an instance method call, or a by-reference call. The copy is
// still read after that change, or the method has a loop and both a change and a read happen.
// It also flags a copy local that receives a field write and is then never stored back and
// never read. An undecodable method and an unresolvable member in a scanned type are
// findings, not silent skips. The limits are in the report. One limit sits here: a
// struct local captured by a port lambda is lifted into a display class field, and a
// copy from that field is a field source, which this scan does not track.
public sealed class StructCopyGuardTests
{
    private sealed record Instruction(OpCode OpCode, int LocalIndex, int Operand, int Offset);

    private static readonly Dictionary<short, OpCode> s_opCodes = BuildOpCodeTable();

    private static Dictionary<short, OpCode> BuildOpCodeTable()
    {
        Dictionary<short, OpCode> table = [];
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode opCode)
            {
                table[opCode.Value] = opCode;
            }
        }
        return table;
    }

    private static readonly Dictionary<OperandType, int> s_operandSizes = new()
    {
        [OperandType.InlineNone] = 0,
        [OperandType.ShortInlineI] = 1,
        [OperandType.ShortInlineBrTarget] = 1,
        [OperandType.ShortInlineVar] = 1,
        [OperandType.InlineVar] = 2,
        [OperandType.ShortInlineR] = 4,
        [OperandType.InlineI] = 4,
        [OperandType.InlineBrTarget] = 4,
        [OperandType.InlineField] = 4,
        [OperandType.InlineMethod] = 4,
        [OperandType.InlineSig] = 4,
        [OperandType.InlineTok] = 4,
        [OperandType.InlineType] = 4,
        [OperandType.InlineString] = 4,
        [OperandType.InlineI8] = 8,
        [OperandType.InlineR] = 8,
    };

    private static int OperandSize(OpCode opCode, byte[] il, int position)
    {
        return opCode.OperandType == OperandType.InlineSwitch
            ? 4 + (4 * BitConverter.ToInt32(il, startIndex: position))
            : s_operandSizes.TryGetValue(opCode.OperandType, out int size) ? size : 0;
    }

    private static int FixedLocalIndex(OpCode opCode)
    {
        return (opCode == OpCodes.Ldloc_0 || opCode == OpCodes.Stloc_0) ? 0
            : (opCode == OpCodes.Ldloc_1 || opCode == OpCodes.Stloc_1) ? 1
            : (opCode == OpCodes.Ldloc_2 || opCode == OpCodes.Stloc_2) ? 2
            : (opCode == OpCodes.Ldloc_3 || opCode == OpCodes.Stloc_3) ? 3 : -1;
    }

    private static List<Instruction> Decode(byte[] il, out bool complete)
    {
        List<Instruction> instructions = [];
        complete = true;
        int position = 0;
        while (position < il.Length)
        {
            int offset = position;
            short value;
            if (il[position] == 0xFE)
            {
                value = unchecked((short)(0xFE00 | il[position + 1]));
                position += 2;
            }
            else
            {
                value = il[position];
                position += 1;
            }
            if (!s_opCodes.TryGetValue(value, out OpCode opCode))
            {
                complete = false;
                break;
            }
            int localIndex = FixedLocalIndex(opCode);
            if (localIndex < 0 && opCode.OperandType == OperandType.ShortInlineVar)
            {
                localIndex = il[position];
            }
            else if (localIndex < 0 && opCode.OperandType == OperandType.InlineVar)
            {
                localIndex = BitConverter.ToUInt16(il, startIndex: position);
            }
            int operandSize = OperandSize(opCode, il, position: position);
            int operand = operandSize >= 4 ? BitConverter.ToInt32(il, startIndex: position)
                : operandSize == 1 ? unchecked((sbyte)il[position]) : 0;
            instructions.Add(new Instruction(OpCode: opCode, LocalIndex: localIndex, Operand: operand, Offset: offset));
            position += operandSize;
        }
        return instructions;
    }

    private static bool IsLoadLocal(Instruction instruction)
    {
        return instruction.LocalIndex >= 0 && instruction.OpCode != OpCodes.Ldloca && instruction.OpCode != OpCodes.Ldloca_S
            && instruction.OpCode.Name is not null && instruction.OpCode.Name.StartsWith("ldloc", comparisonType: StringComparison.Ordinal);
    }

    private static bool IsStoreLocal(Instruction instruction) => instruction.LocalIndex >= 0 && instruction.OpCode.Name is not null && instruction.OpCode.Name.StartsWith("stloc", comparisonType: StringComparison.Ordinal);

    private static bool IsAddressLocal(Instruction instruction) => instruction.LocalIndex >= 0 && (instruction.OpCode == OpCodes.Ldloca || instruction.OpCode == OpCodes.Ldloca_S);

    public static List<string> FindStaleStructCopies(params Assembly[] assemblies)
    {
        List<string> findings = [];
        foreach (Assembly assembly in assemblies)
        {
            foreach (Type type in assembly.GetTypes())
            {
                IEnumerable<MethodBase> methods = type
                    .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Cast<MethodBase>()
                    .Concat(type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly));
                foreach (MethodBase method in methods)
                {
                    ScanOneMethod(type: type, method: method, findings: findings);
                }
            }
        }
        return [.. findings.Distinct()];
    }

    public static List<string> FindStaleStructCopiesForMethod(MethodBase method)
    {
        List<string> findings = [];
        ScanOneMethod(type: method.DeclaringType!, method: method, findings: findings);
        return findings;
    }

    private static void ScanOneMethod(Type type, MethodBase method, List<string> findings)
    {
        MethodBody? body = method.GetMethodBody();
        if (body is null)
        {
            return;
        }
        byte[]? il = body.GetILAsByteArray();
        if (il is null || il.Length == 0)
        {
            return;
        }
        IList<LocalVariableInfo> locals = body.LocalVariables;
        List<Instruction> instructions = Decode(il, out bool complete);
        if (!complete)
        {
            findings.Add($"{type.FullName}.{method.Name}: undecodable method IL was not scanned");
            return;
        }
        ScanMethod(type: type, method: method, locals: locals, instructions: instructions, findings: findings);
        ScanElementCopies(type: type, method: method, locals: locals, instructions: instructions, findings: findings);
    }

    private static MethodBase? ResolveCallee(Instruction instruction, Module module, MethodBase method, string methodName, List<string> findings)
    {
        try
        {
            Type[] typeArguments = method.DeclaringType is not null && method.DeclaringType.IsGenericType ? method.DeclaringType.GetGenericArguments() : [];
            Type[] methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : [];
            return module.ResolveMember(instruction.Operand, genericTypeArguments: typeArguments, genericMethodArguments: methodArguments) as MethodBase;
        }
        catch (ArgumentException)
        {
            findings.Add($"{methodName}: unresolvable member token in scanned method");
            return null;
        }
        catch (InvalidOperationException)
        {
            findings.Add($"{methodName}: unresolvable member token in scanned method");
            return null;
        }
    }

    private static bool IsMutatingAddressUse(List<Instruction> instructions, int index, Module module, MethodBase method, Type? sourceType, string methodName, List<string> findings)
    {
        for (int k = index + 1; k < Math.Min(instructions.Count, index + 64); k++)
        {
            if (instructions[k].OpCode == OpCodes.Stfld || instructions[k].OpCode == OpCodes.Stobj)
            {
                return true;
            }
            if (instructions[k].OpCode != OpCodes.Call && instructions[k].OpCode != OpCodes.Callvirt)
            {
                continue;
            }
            MethodBase? callee = ResolveCallee(instructions[k], module: module, method: method, methodName: methodName, findings: findings);
            if (callee is null)
            {
                continue;
            }
            if (callee.GetParameters().Any(parameter => parameter.ParameterType.IsByRef))
            {
                return true;
            }
            if (sourceType is not null && !callee.IsStatic && (!callee.IsSpecialName || callee.Name.StartsWith("set_", comparisonType: StringComparison.Ordinal)) && callee.DeclaringType == sourceType)
            {
                return true;
            }
        }
        return false;
    }

    private static int CopyStoreIndex(List<Instruction> instructions, int loadIndex)
    {
        for (int k = loadIndex + 1; k < Math.Min(instructions.Count, loadIndex + 6); k++)
        {
            if (IsStoreLocal(instructions[k]))
            {
                return k;
            }
            string? name = instructions[k].OpCode.Name;
            bool allowed = name is not null && (name.StartsWith("ldobj", comparisonType: StringComparison.Ordinal)
                || name.StartsWith("ldind", comparisonType: StringComparison.Ordinal)
                || name.StartsWith("ldc", comparisonType: StringComparison.Ordinal)
                || name is "call" or "callvirt");
            if (!allowed)
            {
                return -1;
            }
        }
        return -1;
    }

    private static bool HasByRefCall(List<Instruction> instructions, int start, int window, Module module, MethodBase method, string methodName, List<string> findings)
    {
        for (int k = start; k < Math.Min(instructions.Count, start + window); k++)
        {
            if (instructions[k].OpCode != OpCodes.Call && instructions[k].OpCode != OpCodes.Callvirt)
            {
                continue;
            }
            MethodBase? callee = ResolveCallee(instructions[k], module: module, method: method, methodName: methodName, findings: findings);
            if (callee is not null && callee.GetParameters().Any(parameter => parameter.ParameterType.IsByRef))
            {
                return true;
            }
        }
        return false;
    }

    private static void ScanElementCopies(Type type, MethodBase method, IList<LocalVariableInfo> locals, List<Instruction> instructions, List<string> findings)
    {
        string methodName = $"{type.FullName}.{method.Name}";
        bool hasLoop = instructions.Any(instruction => instruction.OpCode.Name is not null && instruction.OpCode.Name.StartsWith("br", comparisonType: StringComparison.Ordinal) && instruction.Operand < 0);
        for (int i = 0; i < instructions.Count; i++)
        {
            if (!IsStoreLocal(instructions[i]))
            {
                continue;
            }
            int copy = instructions[i].LocalIndex;
            if (copy < 0 || copy >= locals.Count)
            {
                continue;
            }
            Type copyType = locals[copy].LocalType;
            if (!copyType.IsValueType || copyType.IsPrimitive || copyType.IsEnum || (copyType.Namespace is not null && copyType.Namespace.StartsWith("System", comparisonType: StringComparison.Ordinal)))
            {
                continue;
            }
            int arrayLocal = -1;
            for (int k = Math.Max(0, i - 8); k < i; k++)
            {
                if ((instructions[k].OpCode.Name == "ldelema" && k >= 1 && IsLoadLocal(instructions[k - 1])) || (instructions[k].OpCode.Name == "ldelema" && k >= 2 && IsLoadLocal(instructions[k - 2])))
                {
                    arrayLocal = IsLoadLocal(instructions[k - 1]) ? instructions[k - 1].LocalIndex : instructions[k - 2].LocalIndex;
                }

                if (instructions[k].OpCode == OpCodes.Add)
                {
                    for (int m = Math.Max(0, k - 5); m < k; m++)
                    {
                        if (IsAddressLocal(instructions[m]))
                        {
                            arrayLocal = instructions[m].LocalIndex;
                        }
                    }
                }
            }
            if (arrayLocal < 0 || arrayLocal == copy || arrayLocal >= locals.Count || locals[arrayLocal].LocalType == copyType)
            {
                continue;
            }
            int firstMutation = -1;
            bool copyReadAfterMutation = false;
            bool copyRead = false;
            for (int j = i + 1; j < instructions.Count; j++)
            {
                if ((IsLoadLocal(instructions[j]) || IsAddressLocal(instructions[j])) && instructions[j].LocalIndex == copy)
                {
                    copyRead = true;
                    if (firstMutation >= 0)
                    {
                        copyReadAfterMutation = true;
                    }
                }
                if ((IsLoadLocal(instructions[j]) || IsAddressLocal(instructions[j])) && instructions[j].LocalIndex == arrayLocal)
                {
                    for (int k = j + 1; k < Math.Min(instructions.Count, j + 6); k++)
                    {
                        bool elementAddress = instructions[k].OpCode.Name is "ldelema" or "add";
                        if (elementAddress && HasByRefCall(instructions, start: k, window: 12, module: method.Module, method: method, methodName: methodName, findings: findings) && firstMutation < 0)
                        {
                            firstMutation = j;
                        }
                    }
                }
            }
            if (firstMutation >= 0 && (copyReadAfterMutation || (hasLoop && copyRead)))
            {
                findings.Add($"{type.FullName}.{method.Name}: struct {copyType.Name} copy local {copy} from element of local {arrayLocal} is read after the element is passed by reference");
            }
        }
    }

    private static void ScanMethod(Type type, MethodBase method, IList<LocalVariableInfo> locals, List<Instruction> instructions, List<string> findings)
    {
        string methodName = $"{type.FullName}.{method.Name}";
        bool hasLoop = instructions.Any(instruction => instruction.OpCode.Name is not null && instruction.OpCode.Name.StartsWith("br", comparisonType: StringComparison.Ordinal) && instruction.Operand < 0);
        for (int i = 0; i + 1 < instructions.Count; i++)
        {
            int storeIndex = (IsLoadLocal(instructions[i]) || IsAddressLocal(instructions[i])) ? CopyStoreIndex(instructions, loadIndex: i) : -1;
            if (storeIndex < 0)
            {
                continue;
            }
            int source = instructions[i].LocalIndex;
            int copy = instructions[storeIndex].LocalIndex;
            if (source == copy || source >= locals.Count || copy >= locals.Count)
            {
                continue;
            }
            Type rawSourceType = locals[source].LocalType;
            Type sourceType = rawSourceType.IsByRef ? rawSourceType.GetElementType()! : rawSourceType;
            if (!sourceType.IsValueType || sourceType != locals[copy].LocalType || sourceType.IsPrimitive || sourceType.IsEnum
                || (sourceType.Namespace is not null && sourceType.Namespace.StartsWith("System", comparisonType: StringComparison.Ordinal)))
            {
                continue;
            }
            int firstMutation = -1;
            bool copyWrittenByRef = false;
            bool storedBack = false;
            bool staleRead = false;
            bool copyReadAfterWrite = false;
            for (int j = storeIndex + 1; j < instructions.Count; j++)
            {
                bool mutatesSource = false;
                if (IsStoreLocal(instructions[j]) && instructions[j].LocalIndex == source)
                {
                    mutatesSource = true;
                }
                if (IsAddressLocal(instructions[j]) && instructions[j].LocalIndex == source && IsMutatingAddressUse(instructions, index: j, module: method.Module, method: method, sourceType: sourceType, methodName: methodName, findings: findings))
                {
                    mutatesSource = true;
                }
                if (rawSourceType.IsByRef && IsLoadLocal(instructions[j]) && instructions[j].LocalIndex == source
                    && IsMutatingAddressUse(instructions, index: j, module: method.Module, method: method, sourceType: sourceType, methodName: methodName, findings: findings))
                {
                    mutatesSource = true;
                }
                if (mutatesSource && firstMutation < 0)
                {
                    firstMutation = j;
                }
                if (IsAddressLocal(instructions[j]) && instructions[j].LocalIndex == copy)
                {
                    for (int k = j + 1; k < Math.Min(instructions.Count, j + 9); k++)
                    {
                        if (instructions[k].OpCode == OpCodes.Stfld)
                        {
                            copyWrittenByRef = true;
                        }
                    }
                }
                if (copyWrittenByRef && IsLoadLocal(instructions[j]) && instructions[j].LocalIndex == copy)
                {
                    copyReadAfterWrite = true;
                }
                if ((IsLoadLocal(instructions[j]) || IsAddressLocal(instructions[j])) && instructions[j].LocalIndex == copy && firstMutation >= 0)
                {
                    staleRead = true;
                }
                if (IsLoadLocal(instructions[j]) && instructions[j].LocalIndex == copy && j + 1 < instructions.Count && IsStoreLocal(instructions[j + 1]) && instructions[j + 1].LocalIndex == source)
                {
                    storedBack = true;
                }
            }
            bool loopStale = hasLoop && firstMutation >= 0 && instructions.Skip(storeIndex + 1).Any(instruction => (IsLoadLocal(instruction) || IsAddressLocal(instruction)) && instruction.LocalIndex == copy);
            if ((staleRead && firstMutation >= 0) || loopStale)
            {
                findings.Add($"{type.FullName}.{method.Name}: struct {sourceType.Name} copy local {copy} from local {source} is read after local {source} is passed by reference");
            }
            else if (copyWrittenByRef && !storedBack && !copyReadAfterWrite)
            {
                findings.Add($"{type.FullName}.{method.Name}: struct {sourceType.Name} copy local {copy} from local {source} is written by reference and never stored back");
            }
        }
    }

    // One ruled site from the issue 478 census, matched exactly. BattleAI.MakeTerrainPath
    // takes a fresh MapCoordinate copy of a path element on each use and the element
    // coordinate never changes while a copy lives. Only the MoveCost of a step changes,
    // through a with expression that stores a whole new step back. The catch caption is a
    // lambda, and that closure local shifts these indices by one from the census numbers.
    private const string RuledBattleAiFinding = "Aow.Game.Combat.BattleAI.MakeTerrainPath: struct MapCoordinate copy local 10 from element of local 5 is read after the element is passed by reference";

    // Two Rtl sites ruled by reading. Both are readonly struct methods. Rect.Intersect
    // builds the intersection once and copies it to the out result. Ptr.Reinterpret
    // builds a view from the pointer value and never changes the source between the
    // copy and its reads. The flagged pass by reference is the read of the value.
    private const string RuledRectFinding = "Aow.Rtl.Rect.Intersect: struct Rect copy local 0 from local 2 is read after local 2 is passed by reference";
    private const string RuledPtrFinding = "Aow.Rtl.Ptr`1.Reinterpret: struct Ptr`1 copy local 4 from local 3 is read after local 3 is passed by reference";

    // WindowManager.DrawSurface copies a blit rectangle into a temp, passes the temp by
    // ref, and stores the temp back into the list element on the next line. That is the
    // temp and store back pattern, so the write reaches the element.
    private const string RuledWindowManagerFinding = "Aow.Game.UI.Controls.WindowManager.DrawSurface: struct Rect copy local 2 from element of local 12 is read after the element is passed by reference";

    // Palette.Remap reads each entry copy to build a with copy and stores that copy back
    // into this[i] in the same statement. The source entry never changes while the copy
    // lives. The four findings are the four format branches of that statement.
    private const string RuledPaletteFinding1 = "Aow.Game.Draw.Palette.Remap: struct Entry copy local 8 from local 7 is read after local 7 is passed by reference";
    private const string RuledPaletteFinding2 = "Aow.Game.Draw.Palette.Remap: struct Entry copy local 8 from local 11 is read after local 11 is passed by reference";
    private const string RuledPaletteFinding3 = "Aow.Game.Draw.Palette.Remap: struct Entry copy local 8 from local 16 is read after local 16 is passed by reference";
    private const string RuledPaletteFinding4 = "Aow.Game.Draw.Palette.Remap: struct Entry copy local 8 from local 19 is read after local 19 is passed by reference";

    private static Assembly[] ProductAssemblies()
    {
        return
        [
            typeof(HexNumberWalkData).Assembly,
            typeof(Rect).Assembly,
            Assembly.Load(new AssemblyName("Aow.Graphics")),
        ];
    }

    [Fact]
    public void ProductAssembliesHaveNoStaleStructCopies()
    {
        string[] ruled =
        [
            RuledBattleAiFinding, RuledRectFinding, RuledPtrFinding, RuledWindowManagerFinding,
            RuledPaletteFinding1, RuledPaletteFinding2, RuledPaletteFinding3, RuledPaletteFinding4,
        ];
        List<string> findings = [.. FindStaleStructCopies(ProductAssemblies()).Where(finding => !ruled.Contains(finding))];
        Assert.True(findings.Count == 0, userMessage: string.Join("\n", values: findings));
    }

    [Fact]
    public void UnholyGroundWalkHasNoStaleStructCopy()
    {
        MethodInfo method = typeof(UnholyGroundSpellTokenEvent).GetMethod(name: nameof(UnholyGroundSpellTokenEvent.CreateUnholyGround), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!;
        Assert.NotNull(@object: method);
        List<string> findings = FindStaleStructCopiesForMethod(method);
        Assert.True(findings.Count == 0, userMessage: string.Join("\n", values: findings));
    }

    [Fact]
    public void WalkRecordVisitsTheCentreAndTheFirstRingThenStops()
    {
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX: 3, hexY: 3, radius: 0);
        int visits = 0;
        while (walk.Radius <= 1)
        {
            visits++;
            HexNumberWalkData.WalkToNextHexNumber(ref walk);
            Assert.True(visits <= 20, userMessage: "the walk did not stop");
        }
        Assert.Equal(expected: 7, actual: visits);
    }
}
