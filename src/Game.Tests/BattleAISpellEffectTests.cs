using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Emit;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 399: TCAI.CheckUnit switches on SpellTypes[spell] (AoWTC.pas:1234-1237, int19h/aow#1,
// AoWTCPCK.dpl 0x00415A09) and AbilTypes[ability] (AoWTC.pas:1457,1509-1511, int19h/aow#2,
// AoWTCPCK.dpl 0x00416DC2). Both binary jump tables include Geyser and Cloud and exclude Blood
// and HailImpact.
[Collection("Engine")]
[EngineState]
public sealed class BattleAISpellEffectTests
{
    private const byte ExitBranch = 0;
    private const byte SpellActiveBranch = 1;
    private const byte AbilityTouchBranch = 1;
    private const byte AbilityRangedBranch = 2;

    // Raw 48-byte index table from AoWTCPCK.dpl at 0x00415A09 (ordinals 0..47, jump table at
    // 0x00415A39: 0 -> exit 0x00416D29, 1 -> active 0x00415A41). Ordinals 48..49 take the ja exit.
    private static readonly byte[] s_spellJumpTable =
    [
        0, 1, 1, 1, 0, 1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 0,
        0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0, 1, 1, 1, 0,
        0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, 1, 1,
    ];

    // Raw 38-byte index table from AoWTCPCK.dpl at 0x00416DC2 (ordinals 0..37, jump table at
    // 0x00416DE8: 0 -> exit 0x00418053, 1 -> Touch 0x00416DF4, 2 -> Ranged 0x00417420). Ordinals
    // 38..49 take the ja exit.
    private static readonly byte[] s_abilityJumpTable =
    [
        0, 2, 2, 2, 1, 2, 2, 2, 0, 2, 2, 2, 2, 2, 2, 0,
        0, 0, 0, 0, 0, 0, 0, 2, 2, 2, 0, 0, 2, 2, 2, 0,
        0, 2, 0, 0, 0, 2,
    ];

    private sealed class PlacedUnitHexSprite(CustomNode? owner) : TacticalBattleUnitHexSprite(owner)
    {
        public override sbyte HexX => 2;

        public override sbyte HexY => 2;

        public override sbyte HexLevel => 0;
    }

    private sealed class ProbeSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : Spell(owner, holder: holder, spellId: spellId)
    {
        public bool CalledGetCombatInfo { get; private set; }

        public void Reset() => CalledGetCombatInfo = false;

        public override void GetCombatInfo(Troop? source, ref SpellCombatInfo info)
        {
            CalledGetCombatInfo = true;
            info = default;
        }

        public override void GetCombatDamageValues(CombatObject? source, CombatObject? target, ref AbilityDamageValues values) => values = default;
    }

    private sealed class ProbeAbility(CustomNode? owner, EngineObject holder, AbilityId abilityId) : TouchAbility(owner, holder: holder, abilityId: abilityId)
    {
        public byte RecordedBranch { get; private set; }

        public void Reset() => RecordedBranch = ExitBranch;

        public override void GetCombatInfo(AbilityOwner? owner, ref AbilityCombatInfo info) => info = default;

        public override bool CanTouch(CombatObject? source, CombatObject? target) => true;

        public override void TacticalBattleGetDamageValues(CombatObject? attacker, CombatObject? defender, ref AbilityDamageValues damageValues)
        {
            RecordedBranch = AbilityTouchBranch;
            damageValues = default;
        }

        public override int TacticalBattleGetDamageValue(CombatObject source, CombatObject? target)
        {
            RecordedBranch = AbilityRangedBranch;
            return 0;
        }
    }

    private static bool ExpectedSpellActive(BattleEffectType effect)
    {
        int ordinal = (int)effect;
        return ordinal < s_spellJumpTable.Length && s_spellJumpTable[ordinal] == SpellActiveBranch;
    }

    private static byte ExpectedAbilityBranch(BattleEffectType effect)
    {
        int ordinal = (int)effect;
        return ordinal < s_abilityJumpTable.Length ? s_abilityJumpTable[ordinal] : ExitBranch;
    }

    private static (TacticalBattleUnit Unit, TacticalBattleUnit AllyTarget, CombatMoveControlSettings Settings) CreateUnitPair()
    {
        Troop troop = new(null) { Holder = EngineFixture.Engine };
        TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine, MovePoints = 0 };
        unit.SetUnit(troop);
        PlacedUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        sprite.Initialize(unit);

        Troop allyTroop = new(null) { Holder = EngineFixture.Engine };
        TacticalBattleUnit allyTarget = new(null) { Holder = EngineFixture.Engine, MovePoints = 0 };
        allyTarget.SetUnit(allyTroop);

        CombatMoveControlSettings settings = new(null!) { Holder = EngineFixture.Engine };
        return (unit, allyTarget, settings);
    }

    private static readonly FrozenDictionary<OperandType, int> s_operandSizes = new Dictionary<OperandType, int>
    {
        [OperandType.InlineNone] = 0,
        [OperandType.ShortInlineBrTarget] = 1,
        [OperandType.ShortInlineI] = 1,
        [OperandType.ShortInlineVar] = 1,
        [OperandType.InlineVar] = 2,
        [OperandType.InlineBrTarget] = 4,
        [OperandType.InlineField] = 4,
        [OperandType.InlineI] = 4,
        [OperandType.InlineMethod] = 4,
        [OperandType.InlineSig] = 4,
        [OperandType.InlineString] = 4,
        [OperandType.InlineTok] = 4,
        [OperandType.InlineType] = 4,
        [OperandType.ShortInlineR] = 4,
        [OperandType.InlineI8] = 8,
        [OperandType.InlineR] = 8,
    }.ToFrozenDictionary();

    private static List<int[]> ReadSwitchTables(MethodInfo method)
    {
        byte[] il = method.GetMethodBody()?.GetILAsByteArray()
            ?? throw new InvalidOperationException("Method body IL is missing.");

        Dictionary<short, OpCode> singleByte = [];
        Dictionary<short, OpCode> multiByte = [];
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode opCode)
            {
                if (opCode.Size == 1)
                {
                    singleByte[opCode.Value] = opCode;
                }
                else
                {
                    multiByte[opCode.Value] = opCode;
                }
            }
        }

        List<int[]> tables = [];
        int offset = 0;
        while (offset < il.Length)
        {
            OpCode opCode;
            if (il[offset] == 0xFE)
            {
                short value = BinaryPrimitives.ReadInt16BigEndian(il.AsSpan(offset, length: 2));
                opCode = multiByte[value];
                offset += 2;
            }
            else
            {
                opCode = singleByte[il[offset]];
                offset += 1;
            }

            if (opCode.OperandType == OperandType.InlineSwitch)
            {
                int count = BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(offset, length: 4));
                offset += 4;
                int nextInstruction = offset + (count * 4);
                int[] targets = new int[count];
                for (int i = 0; i < count; i++)
                {
                    int delta = BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(offset + (i * 4), length: 4));
                    targets[i] = nextInstruction + delta;
                }

                tables.Add(targets);
                offset = nextInstruction;
            }
            else if (s_operandSizes.TryGetValue(opCode.OperandType, out int operandSize))
            {
                offset += operandSize;
            }
            else
            {
                throw new NotSupportedException($"Unsupported operand type {opCode.OperandType}.");
            }
        }

        return tables;
    }

    [Fact]
    public void CheckUnitSpellSwitchMatchesTheOriginalJumpTableForEverySpell()
    {
        GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
        using IDisposable packScope = EngineFixture.UsePack(pack);

        ProbeAbility castAbility = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.SpellCasting);
        pack.AbilityControl.RegisterAbility(castAbility);

        ProbeSpell[] spells = new ProbeSpell[TacticalTables.SpellTypes.Length];
        for (int spellIndex = 0; spellIndex < spells.Length; spellIndex++)
        {
            spells[spellIndex] = new ProbeSpell(null, holder: EngineFixture.Engine, spellId: SpellId.FromInt32(spellIndex));
            pack.SpellControl.RegisteredSpells.Add(spells[spellIndex]);
        }

        (TacticalBattleUnit unit, _, CombatMoveControlSettings settings) = CreateUnitPair();
        using BattleAI battleAI = new(EngineFixture.Engine);
        DelphiList<CombatAbilityRef> abilities = [];

        for (int spellIndex = 0; spellIndex < TacticalTables.SpellTypes.Length; spellIndex++)
        {
            spells[spellIndex].Reset();
            abilities.Clear();
            _ = abilities.Add(new CombatAbilityRef { Ability = AbilityId.SpellCasting, Spell = SpellId.FromOriginal(spellIndex) });

            battleAI.CheckUnit(targetX: 2, targetY: 3, hits: 1, hitPoints: 10, settings, unit, target: null, abilities, wall: null);

            bool expected = ExpectedSpellActive(TacticalTables.SpellTypes[spellIndex]);
            Assert.Equal(expected, actual: spells[spellIndex].CalledGetCombatInfo);
        }

        Assert.Equal(BattleEffectType.Cloud, TacticalTables.SpellTypes[SpellId.DiseaseCloud.Value]);
        Assert.Equal(BattleEffectType.Geyser, TacticalTables.SpellTypes[SpellId.Geyser.Value]);
        Assert.True(spells[SpellId.DiseaseCloud.Value].CalledGetCombatInfo);
        Assert.True(spells[SpellId.Geyser.Value].CalledGetCombatInfo);
        Assert.False(spells[SpellId.FrostBeam.Value].CalledGetCombatInfo);
        Assert.False(spells[SpellId.RecallSpirits.Value].CalledGetCombatInfo);
        Assert.False(spells[SpellId.AnimateDead.Value].CalledGetCombatInfo);
    }

    [Fact]
    public void CheckUnitAbilitySwitchMatchesTheOriginalJumpTableForEveryAbility()
    {
        GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
        using IDisposable packScope = EngineFixture.UsePack(pack);

        ProbeAbility[] probeAbilities = new ProbeAbility[TacticalTables.AbilityTypes.Length];
        for (int abilityIndex = 0; abilityIndex < probeAbilities.Length; abilityIndex++)
        {
            probeAbilities[abilityIndex] = new ProbeAbility(null, holder: EngineFixture.Engine, abilityId: AbilityId.FromInt32(abilityIndex));
            pack.AbilityControl.RegisterAbility(probeAbilities[abilityIndex]);
        }

        (TacticalBattleUnit unit, TacticalBattleUnit allyTarget, CombatMoveControlSettings settings) = CreateUnitPair();
        using BattleAI battleAI = new(EngineFixture.Engine);
        DelphiList<CombatAbilityRef> abilities = [];

        for (int abilityIndex = 0; abilityIndex < TacticalTables.AbilityTypes.Length; abilityIndex++)
        {
            AbilityId abilityId = AbilityId.FromInt32(abilityIndex);
            if (abilityId == AbilityId.SpellCasting)
            {
                continue;
            }

            probeAbilities[abilityIndex].Reset();
            abilities.Clear();
            _ = abilities.Add(new CombatAbilityRef { Ability = abilityId, Spell = null });

            battleAI.CheckUnit(targetX: 2, targetY: 3, hits: 1, hitPoints: 10, settings, unit, target: allyTarget, abilities, wall: null);

            byte expected = ExpectedAbilityBranch(TacticalTables.AbilityTypes[abilityId.Value]);
            Assert.Equal(expected, actual: probeAbilities[abilityIndex].RecordedBranch);
        }
    }

    // Reads the compiled IL jump tables emitted for BattleAI.CheckUnit and fails loudly by design
    // if compiler output changes shape. The runtime tests above carry the behavioral assertions.
    // Delphi trims trailing exit cases (48 and 38 entries in AoWTCPCK.dpl), while C# populates all
    // 50 enum values so both compiled IL switch tables have 50 entries.
    [Fact]
    public void CompiledCheckUnitSwitchesMatchTheOriginalJumpTablesForAllEnumValues()
    {
        MethodInfo checkUnit = typeof(BattleAI).GetMethod(nameof(BattleAI.CheckUnit))
            ?? throw new InvalidOperationException("BattleAI.CheckUnit was not found.");
        int effectCount = Enum.GetValues<BattleEffectType>().Length;
        Assert.Equal(48, s_spellJumpTable.Length);
        Assert.Equal(38, s_abilityJumpTable.Length);
        List<int[]> effectSwitches = [.. ReadSwitchTables(checkUnit).Where(table => table.Length >= 38 && table.Length <= effectCount)];

        Assert.Equal(2, effectSwitches.Count);

        int[] spellTargets = effectSwitches[0];
        Assert.Equal(effectCount, spellTargets.Length);
        int spellExitTarget = spellTargets[(int)BattleEffectType.None];
        int spellActiveTarget = spellTargets[(int)BattleEffectType.Arrow];
        Assert.NotEqual(spellExitTarget, spellActiveTarget);

        int[] abilityTargets = effectSwitches[1];
        Assert.Equal(effectCount, abilityTargets.Length);
        int abilityExitTarget = abilityTargets[(int)BattleEffectType.None];
        int abilityTouchTarget = abilityTargets[(int)BattleEffectType.Touch];
        int abilityRangedTarget = abilityTargets[(int)BattleEffectType.Arrow];
        Assert.NotEqual(abilityExitTarget, abilityTouchTarget);
        Assert.NotEqual(abilityExitTarget, abilityRangedTarget);
        Assert.NotEqual(abilityTouchTarget, abilityRangedTarget);

        foreach (BattleEffectType effect in Enum.GetValues<BattleEffectType>())
        {
            int ordinal = (int)effect;

            bool actualSpellActive = ordinal < spellTargets.Length && spellTargets[ordinal] == spellActiveTarget;
            Assert.Equal(ExpectedSpellActive(effect), actual: actualSpellActive);
            if (!actualSpellActive && ordinal < spellTargets.Length)
            {
                Assert.Equal(spellExitTarget, spellTargets[ordinal]);
            }

            byte actualAbilityBranch = ordinal >= abilityTargets.Length
                ? ExitBranch
                : abilityTargets[ordinal] == abilityTouchTarget
                    ? AbilityTouchBranch
                    : abilityTargets[ordinal] == abilityRangedTarget
                        ? AbilityRangedBranch
                        : ExitBranch;
            Assert.Equal(ExpectedAbilityBranch(effect), actual: actualAbilityBranch);
            if (actualAbilityBranch == ExitBranch && ordinal < abilityTargets.Length)
            {
                Assert.Equal(abilityExitTarget, abilityTargets[ordinal]);
            }
        }

        Assert.True(ExpectedSpellActive(BattleEffectType.Geyser));
        Assert.True(ExpectedSpellActive(BattleEffectType.Cloud));
        Assert.False(ExpectedSpellActive(BattleEffectType.Blood));
        Assert.False(ExpectedSpellActive(BattleEffectType.HailImpact));
        Assert.Equal(AbilityRangedBranch, ExpectedAbilityBranch(BattleEffectType.Geyser));
        Assert.Equal(AbilityRangedBranch, ExpectedAbilityBranch(BattleEffectType.Cloud));
        Assert.Equal(ExitBranch, ExpectedAbilityBranch(BattleEffectType.Blood));
        Assert.Equal(ExitBranch, ExpectedAbilityBranch(BattleEffectType.HailImpact));
    }
}
