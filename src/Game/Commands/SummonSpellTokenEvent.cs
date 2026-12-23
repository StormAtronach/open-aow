// Translated from SummonSpells.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Commands;

// UnitIndices
public class SummonSpellTokenEvent(CustomNode? owner) : SpellTokenEvent(owner)
{

    // SummonSpells.pas:171
    public new const int ClassId = 135_947;

    public UnitIndexList UnitIndices { get; } = new();

    // SummonSpells.pas:165
    public override void Dispose() => base.Dispose();

    // SummonSpells.pas:176
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.UnitIndexList(name: "UnitIndices", list: UnitIndices);
    }

    // SummonSpells.pas:182
    public override bool Process(Troop source, int executeCount)
    {
        _ = base.Process(source, executeCount);
        bool done = false;
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        foreach (CatalogSlot<int> unitRow in CatalogSequence.Forward(UnitIndices.Items))
        {
            int slot = unitRow.Slot;
            Unit unit = new(null) { Holder = CreationHolder() };
            int unitIndex = UnitIndices.Items[slot];
            unit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(unitIndex));
            using (unit.PinOperation())
            {
                ArmyHexSprite? armyHexSprite = unit.Place(x, y, L: mapLevel, source.Player, mode: UnitPlaceModes.ScanArea);
                if (armyHexSprite is not null)
                {
                    int hexY = armyHexSprite.HexY;
                    int hexX = armyHexSprite.HexX;
                    if (HexGeometry.DeltaHexToRadius(x, y, hexX, hexY) <= 2)
                    {
                        if (unit.ExpandAbility(AbilityId.Summoned))
                        {
                            UnitEnchantment? enchantment = unit.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
                            enchantment.SetUpkeep(GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].ManaUpkeep);
                            enchantment.SetSource(source.Player);
                            enchantment.DispelResistance = GetEngine().GamePack.SpellControl.GetSpell<SummonSpell>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).GetDispelResistance(unit).TruncateToSByte();
                            AIGroup? group = source.Group;
                            _ = (group?.AddUnit(unit));
                        }

                        done = true;
                    }
                    else
                    {
                        unit.RetireForLeavePlay();
                        unit.SetOwner(null);
                    }
                }
                else
                {
                    unit.RetireForLeavePlay();
                }

                unit.EndCreationHold();
            }
        }

        if (done)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (source.Player == strategicMap.SeatedPlayer)
            {
                strategicMap.MakeVisible(x, y, mapLevel, radius: 3);
            }

            _ = GetEngine().StrategicMap.ValidateObservation(source.Player, x, y, mapLevel, radius: 0);
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if (engineStrategicMap.Visible(x, y, L: mapLevel, radius: 0))
            {
                GamePack gamePack = GetEngine().GamePack;
                if (gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.GetImageSequence(0) is not null)
                {
                    ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                    animation.SetImageSequence(gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastImages.ImageSequences[0]);
                    _ = engineStrategicMap.PlaceHex(animation, x, y, L: mapLevel);
                }

                StrategicMap watchingStrategicMap = GetEngine().StrategicMap;
                if (source.Player == watchingStrategicMap.SeatedPlayer || watchingStrategicMap.Watching(x, y, L: mapLevel, radius: 0))
                {
                    _ = GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastSounds.Play(0);
                }
            }

            GamePack engineGamePack = GetEngine().GamePack;
            Spell? spell = engineGamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))];
            engineGamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: spell.BaseManaCost);
        }
        else
        {
            if (source.Player == GetEngine().StrategicMap.SeatedPlayer)
            {
                string noSummonLocationFound = AbilityRules.TranslateResourceString(GetEngine(), S: s_noSummonLocationFoundText);
                GetEngine().StrategicMap.ShowMessage(noSummonLocationFound);
            }
        }

        return false;
    }

    private static readonly string s_noSummonLocationFoundText = "No nearby summon location found";
}
