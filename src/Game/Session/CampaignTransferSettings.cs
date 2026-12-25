// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Rtl;

using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Session;

// leader. heroes. items. units. research percentage. spells. research spell ID. research points
// left. selected heroes/items/units. gold/mana. spheres. points max. gold max. mana max. points
// left
public sealed class CampaignTransferSettings : EngineObject
{
    // Diplomacy.pas:1736
    public CampaignTransferSettings(CustomNode? owner) : base(owner)
    {
        Heroes = new HeroList(null) { Holder = CreationHolder() };
        Items = new ItemList(null) { Holder = CreationHolder() };
        Units = new UnitList(null) { Holder = CreationHolder() };
        _spells = [];
        _researchPercentage = 50;
        SelectedHeroes = [];
        SelectedItems = [];
        SelectedUnits = [];
        SelectedSpheres = [];
    }

    public Leader? Leader { get; private set; }

    public HeroList Heroes { get; }
    // The list has no empty slot, so every index below the count holds an item.
    public ItemList Items { get; }
    public UnitList Units { get; }

    private int _researchPercentage;
    private readonly List<int> _spells;

    // The stored default of _spells, 0 from the constructor. A load keeps a different one.
    private int _spellsDefault;
    private SpellId? _researchSpellId = null;
    private int _researchPointsLeft;

    public List<int> SelectedHeroes { get; }
    public List<int> SelectedItems { get; }
    public List<int> SelectedUnits { get; }
    public int SelectedTransferGold { get; private set; }
    public int SelectedTransferMana { get; private set; }
    public List<byte> SelectedSpheres { get; }
    public int TransferPointsMax { get; private set; }
    public int TransferGoldMax { get; private set; }
    public int TransferManaMax { get; private set; }
    public int TransferPointsLeft { get; private set; }

    // Diplomacy.pas:1750
    public override void Dispose()
    {
        Clear();
        Heroes.Dispose();
        Items.Dispose();
        Units.Dispose();
        // { Original bug: the three selected-index lists are never freed. }
        base.Dispose();
    }

    // Diplomacy.pas:1776
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Heroes", objectValue: Heroes);
        persister.Object("Items", objectValue: Items);
        persister.Object("Units", objectValue: Units);
        _spellsDefault = persister.Int32List(name: "Spells", list: _spells, defaultValue: _spellsDefault);
        _researchSpellId = persister.OptionalId("ResearchSpellId", value: _researchSpellId, width: IdWidth.Int32, fallback: 0);
        _researchPointsLeft = persister.Int32("ResearchPointsLeft", value: _researchPointsLeft);
        _researchPercentage = persister.Int32("ResearchPercentage", value: _researchPercentage);
        if (persister.Loading)
        {
            for (int i = 0; i < Heroes.Count; i++)
            {
                Heroes.GetHero(i).MarkScopeTemporary();
            }

            for (int i = 0; i < Units.Count; i++)
            {
                Units.GetUnit(i).MarkScopeTemporary();
            }

            Leader? leader = null;
            leader = persister.Created("Leader", objectValue: leader);
            leader?.MarkScopeTemporary();
            SetLeader(leader);
        }
        else
        {
            Leader = persister.Created("Leader", objectValue: Leader);
        }
    }

    // Diplomacy.pas:1762
    public override void Clear()
    {
        base.Clear();
        if (Leader is not null)
        {
            EndHeldLeader(Leader);
            Leader = null;
        }

        for (int i = Heroes.Count - 1; i >= 0; i--)
        {
            Hero hero = Heroes.GetHero(i);
            if (hero.IsScopeTemporary)
            {
                _ = Heroes.DropChild(hero);
                hero.DiscardScope();
            }
        }

        Heroes.Clear();
        Items.Clear();
        Units.Clear();
        _spells.Clear();
    }

    // Diplomacy.pas:1797
    public void SetLeader(Leader? leader)
    {
        if (ReferenceEquals(leader, Leader))
        {
            return;
        }

        // The settings take their reference on the new leader before they store it and before
        // the previous leader ends, which can throw. The original stored first and took the
        // reference last.
        Leader? previous = Leader;
        if (leader is not null && !leader.IsScopeTemporary)
        {
            _ = leader.AddRef();
        }

        Leader = leader;
        if (previous is not null)
        {
            EndHeldLeader(previous);
        }
    }

    // A scope leader ends through DiscardScope. Any other leader ends here when no live holder
    // remains. An open operation pin defers the dispose until that pin releases.
    private static void EndHeldLeader(Leader leader)
    {
        if (leader.IsScopeTemporary)
        {
            leader.DiscardScope();
            return;
        }

        if (!leader.IsDisposed && !HeroList.HasLiveHolder(leader, listBeingCleared: null))
        {
            leader.RetireForLeavePlay();
        }
    }

    // Diplomacy.pas:1804
    public void GenerateTransferUnits(UnitUserList units)
    {
        Span<int> levelCounts = stackalloc int[4];
        Units.Clear();
        DelphiList<Troop> candidates = [];
        int maxUnits = 10;
        levelCounts[1 - 1] = 8;
        levelCounts[2 - 1] = 4;
        levelCounts[3 - 1] = 1;
        // Only a campaign transfers units.
        levelCounts[4 - 1] = GetEngine().Campaign!.RaceHistory.Count > 2 ? 1 : 0;

        for (int level = 4; level >= 1; level--)
        {
            if (levelCounts[level - 1] != 0)
            {
                candidates.Clear();
                for (int i = 0, last = units.Count - 1; i <= last; i++)
                {
                    Troop? troop = units.GetUnit(i);
                    if (troop.UnitLevel == level && Units.IndexOf(troop) == -1)
                    {
                        _ = candidates.Add(troop);
                    }
                }

                // { Original bug: the per-level quota is tested but never decremented. }
                while (levelCounts[level - 1] != 0 && candidates.Count != 0 && Units.Count != maxUnits)
                {
                    // The index is below the count.
                    int index = Random(candidates.Count);
                    Troop abstractUnit = candidates[index]!;
                    _ = Units.AddUnit(abstractUnit);
                    candidates.Delete(index);
                }
            }
        }
    }

    // Diplomacy.pas:1842
    public void Retrieve()
    {
        Clear();
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null)
        {
            UnitUserList units = new(null)
            {
                Holder = CreationHolder()
            };
            // With no human player the read past the end gives player 0, as TByteList.Get does.
            sbyte player = (sbyte)strategicMap.Players.HumanPlayers.ItemOrDefault(0, defaultValue: (byte)0);
            // The scenario ends with a leader, because his death loses it.
            Leader = strategicMap.Players.GetPlayers(player).Leader!.Copy<Leader>(GetEngine());
            Leader.MarkScopeTemporary();
            Leader.RemoveEnchantments();
            Leader.RemoveHandicaps();
            _ = Leader.ExecuteCancelCasting();
            Item? item;
            Item copyItem;
            for (int j = Leader.Inventory.Items.Count - 1; j >= 0; j--)
            {
                item = Leader.Inventory.Items.GetItem(j);
                if (item is not null)
                {
                    copyItem = item.Copy<Item>(GetEngine());
                    copyItem.SetOwner(Items);
                    copyItem.ItemId = Leader.UnitId;
                    copyItem.DisposeIfUnheld();
                }
            }

            Leader.Inventory.Clear();
            for (int j = Leader.HeroItems.Items.Count - 1; j >= 0; j--)
            {
                item = Leader.HeroItems.Items.GetItem(j);
                if (item is not null)
                {
                    copyItem = item.Copy<Item>(GetEngine());
                    copyItem.SetOwner(Items);
                    copyItem.ItemId = Leader.UnitId;
                    copyItem.DisposeIfUnheld();
                }
            }

            Leader.HeroItems.Clear();
            for (int i = 0, last = GetEngine().StrategicMap.UnitControl.GetCount() - 1; i <= last; i++)
            {
                Troop troop = GetEngine().StrategicMap.UnitControl[i];
                if (PlayerIdExtensions.ToOriginal(troop.Player) == player && troop.GetUnitType() != UnitType.Machine && (troop.GetMoveTypes() & (MoveTypes.Walking | MoveTypes.Flying)) != MoveTypes.None && troop is not Magic.Abilities.Leader && !troop.GetAbilityEnabled(AbilityId.Summoned))
                {
                    if (troop is Hero)
                    {
                        Hero hero = troop.Copy<Hero>(GetEngine());
                        hero.MarkScopeTemporary();
                        hero.SetOwner(Heroes);
                        hero.RemoveEnchantments();
                        hero.RemoveHandicaps();
                        _ = hero.ExecuteCancelCasting();
                        for (int j = hero.Inventory.Items.Count - 1; j >= 0; j--)
                        {
                            item = hero.Inventory.Items.GetItem(j);
                            if (item is not null)
                            {
                                copyItem = item.Copy<Item>(GetEngine());
                                copyItem.SetOwner(Items);
                                copyItem.ItemId = hero.UnitId;
                                copyItem.DisposeIfUnheld();
                            }
                        }

                        hero.Inventory.Clear();
                        for (int j = hero.HeroItems.Items.Count - 1; j >= 0; j--)
                        {
                            item = hero.HeroItems.Items.GetItem(j);
                            if (item is not null)
                            {
                                copyItem = item.Copy<Item>(GetEngine());
                                copyItem.SetOwner(Items);
                                copyItem.ItemId = hero.UnitId;
                                copyItem.DisposeIfUnheld();
                            }
                        }

                        hero.HeroItems.Clear();
                    }
                    else
                    {
                        Troop newUnit = troop.Copy<Troop>(GetEngine());
                        newUnit.MarkScopeTemporary();
                        newUnit.RemoveEnchantments();
                        newUnit.RemoveHandicaps();
                        _ = units.AddUnit(newUnit);
                    }
                }
            }

            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            _researchPercentage = engineStrategicMap.Players.GetPlayers(player).MagicControl.ResearchPercentage;
            Player? players = engineStrategicMap.Players.GetPlayers(player);
            _spells.Clear();
            _spells.AddRange(players.MagicControl.Spells);
            // Assign copied the stored spell default with the items.
            _spellsDefault = players.MagicControl.SpellsDefault;
            _researchSpellId = engineStrategicMap.Players.GetPlayers(player).MagicControl.ResearchSpellId;
            _researchPointsLeft = engineStrategicMap.Players.GetPlayers(player).MagicControl.ResearchPointsLeft;
            RandSeed = engineStrategicMap.Random(16777215);
            GenerateTransferUnits(units);
            units.Dispose();
        }
    }

    // Diplomacy.pas:1944
    public void ClearSelection()
    {
        SelectedHeroes.Clear();
        SelectedItems.Clear();
        SelectedUnits.Clear();
        TransferPointsLeft = TransferPointsMax;
        SelectedTransferMana = 0;
        SelectedTransferGold = 0;
        SelectedSpheres.Clear();
    }

    // Diplomacy.pas:1955
    public bool AddItem(int index)
    {
        if (index >= 0 && index < Items.Count && SelectedItems.IndexOf(index) == -1 && Items.GetItem(index)!.CampaignTransferPoints <= TransferPointsLeft)
        {
            int campaignTransferPoints = Items.GetItem(index)!.CampaignTransferPoints;
            TransferPointsLeft -= campaignTransferPoints;
            SelectedItems.Add(index);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:1968
    public bool DeleteItem(int index)
    {
        if (SelectedItems.Remove(index))
        {
            int campaignTransferPoints = Items.GetItem(index)!.CampaignTransferPoints;
            TransferPointsLeft += campaignTransferPoints;
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:1978
    public bool AddHero(int index)
    {
        if (index >= 0 && index < Heroes.Count && SelectedHeroes.IndexOf(index) == -1 && Heroes.GetHero(index).GetCampaignTransferPoints() <= TransferPointsLeft)
        {
            int campaignTransferPoints = Heroes.GetHero(index).GetCampaignTransferPoints();
            TransferPointsLeft -= campaignTransferPoints;
            SelectedHeroes.Add(index);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:1991
    public bool DeleteHero(int index)
    {
        if (SelectedHeroes.Remove(index))
        {
            int campaignTransferPoints = Heroes.GetHero(index).GetCampaignTransferPoints();
            TransferPointsLeft += campaignTransferPoints;
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:2001
    public bool AddUnit(int index)
    {
        if (index >= 0 && index < Units.Count && SelectedUnits.IndexOf(index) == -1 && Units.GetUnit(index).GetCampaignTransferPoints() <= TransferPointsLeft)
        {
            int campaignTransferPoints = Units.GetUnit(index).GetCampaignTransferPoints();
            TransferPointsLeft -= campaignTransferPoints;
            SelectedUnits.Add(index);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:2014
    public bool DeleteUnit(int index)
    {
        if (SelectedUnits.Remove(index))
        {
            int campaignTransferPoints = Units.GetUnit(index).GetCampaignTransferPoints();
            TransferPointsLeft += campaignTransferPoints;
            return true;
        }
        else
        {
            return false;
        }
    }

    // Diplomacy.pas:2024
    public void SetSelectedTransferGold(int value)
    {
        int max = SelectedTransferGold + TransferPointsLeft;
        if (max > TransferGoldMax)
        {
            max = TransferGoldMax;
        }

        if (value > max)
        {
            value = max;
        }

        TransferPointsLeft -= value - SelectedTransferGold;
        SelectedTransferGold = value;
    }

    // Diplomacy.pas:2034
    public void SetSelectedTransferMana(int value)
    {
        int max = SelectedTransferMana + TransferPointsLeft;
        if (max > TransferManaMax)
        {
            max = TransferManaMax;
        }

        if (value > max)
        {
            value = max;
        }

        TransferPointsLeft -= value - SelectedTransferMana;
        SelectedTransferMana = value;
    }

    // Diplomacy.pas:2044
    // A refused preview leaves the selection as it was and returns false. The caller shows the file.
    public bool SetupSelection(string fileName)
    {
        StrategicMap? map = GetEngine().CreatePreviewHsm<StrategicMap>(fileName, profile: GameProfile.WorldMap);
        if (map is null)
        {
            return false;
        }

        ClearSelection();
        try
        {
            TransferPointsMax = map.CampaignSettings.TransferPointsMax;
            // Only a campaign selects what it transfers.
            if (GetEngine().Campaign!.DifficultyLevel == CampaignDifficultyLevel.Easy)
            {
                TransferPointsMax = Round(TransferPointsMax * 1.5);
            }

            if (GetEngine().Campaign!.DifficultyLevel == CampaignDifficultyLevel.Hard)
            {
                TransferPointsMax = Round(TransferPointsMax * 0.5);
            }

            TransferGoldMax = map.CampaignSettings.TransferGoldMax;
            TransferManaMax = map.CampaignSettings.TransferManaMax;
            TransferPointsLeft = TransferPointsMax;
            return true;
        }
        finally
        {
            // The original leaks this map on an exception (deviations.md section 109).
            map.Dispose();
        }
    }

    // Diplomacy.pas:2065
    public void AutoSelect()
    {
        ClearSelection();
        List<CampaignTransferCandidate> candidates = [];
        bool done = false;
        while (!done)
        {
            candidates.Clear();
            int points;
            for (int i = 0, last = Heroes.Count - 1; i <= last; i++)
            {
                if (SelectedHeroes.IndexOf(i) == -1)
                {
                    points = Heroes.GetHero(i).GetCampaignTransferPoints();
                    if (points <= TransferPointsLeft)
                    {
                        candidates.Add(new CampaignTransferCandidate(CampaignTransferKind.Hero, Index: i, Points: points));
                    }
                }
            }

            for (int i = 0, last = Items.Count - 1; i <= last; i++)
            {
                if (SelectedItems.IndexOf(i) == -1)
                {
                    points = Items.GetItem(i)!.CampaignTransferPoints;
                    if (points <= TransferPointsLeft)
                    {
                        candidates.Add(new CampaignTransferCandidate(CampaignTransferKind.Item, Index: i, Points: points));
                    }
                }
            }

            for (int i = 0, last = Units.Count - 1; i <= last; i++)
            {
                if (SelectedUnits.IndexOf(i) == -1)
                {
                    points = Units.GetUnit(i).GetCampaignTransferPoints();
                    if (points <= TransferPointsLeft)
                    {
                        candidates.Add(new CampaignTransferCandidate(CampaignTransferKind.Unit, Index: i, Points: points));
                    }
                }
            }

            candidates.SortDelphiDescending(key: static candidate => candidate.Points);
            if (candidates.Count != 0)
            {
                switch (candidates[0].Kind)
                {
                    case CampaignTransferKind.Hero:
                        _ = AddHero(candidates[0].Index);
                        break;
                    case CampaignTransferKind.Item:
                        _ = AddItem(candidates[0].Index);
                        break;
                    case CampaignTransferKind.Unit:
                        _ = AddUnit(candidates[0].Index);
                        break;
                    default:
                        break;
                }
            }
            else
            {
                done = true;
            }
        }

        SetSelectedTransferGold(TransferPointsMax);
        SetSelectedTransferMana(TransferPointsMax);
    }

    // Diplomacy.pas:2109
    public void ExecuteSelection()
    {
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null)
        {
            strategicMap.SynchronizeBegin();
            try
            {
                strategicMap.Players.Update();
                sbyte player = (sbyte)(strategicMap.Players.Count - 1);
                while (player > 1 && strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
                {
                    player = (sbyte)(player - 1);
                }

                // Only a campaign carries a selection to its next map.
                if (GetEngine().Campaign!.CompletedScenarios.Count != 0)
                {
                    strategicMap.Players.GetPlayers(player).MagicControl.ResearchPercentage = _researchPercentage;
                }

                strategicMap.Players.GetPlayers(player).MagicControl.ResearchSpellId = _researchSpellId;
                strategicMap.Players.GetPlayers(player).MagicControl.ResearchPointsLeft = _researchPointsLeft;
                List<int> spells = strategicMap.Players.GetPlayers(player).MagicControl.Spells;
                spells.Clear();
                spells.AddRange(_spells);
                // Assign copied the stored spell default with the items.
                strategicMap.Players.GetPlayers(player).MagicControl.SpellsDefault = _spellsDefault;
                Player? players = strategicMap.Players.GetPlayers(player);
                players.InitialGold += SelectedTransferGold;
                Player? fPlayersPlayers = strategicMap.Players.GetPlayers(player);
                fPlayersPlayers.MagicControl.ExternalMana += SelectedTransferMana;
                Leader? leader = strategicMap.Players.GetPlayers(player).Leader;
                // ValidateLeader gave the player a leader when the map started.
                MapCoordinate coordinate23 = leader!.GetLocation();
                int x = coordinate23.X;
                int y = coordinate23.Y;
                int l = coordinate23.MapLevel;
                Item? itemItem;
                if (Leader is not null)
                {
                    leader.Deactivate();
                    leader.Assign(Leader, engine: GetEngine());
                    leader.SetSpherePicksMax(checked(leader.SphereCount + SelectedSpheres.Count));
                    for (int i = 0, last = SelectedSpheres.Count - 1; i <= last; i++)
                    {
                        _ = leader.AddSphere((MagicSphere)SelectedSpheres[i]);
                    }

                    for (int j = SelectedItems.Count - 1; j >= 0; j--)
                    {
                        int item = SelectedItems[j];
                        itemItem = Items.GetItem(item)!;
                        if (leader.UnitId == itemItem.ItemId)
                        {
                            int fSelectedItemsItem = SelectedItems[j];
                            itemItem = Items.GetItem(fSelectedItemsItem)!.Copy<Item>(GetEngine());
                            if (leader.AutoPlaceItem(itemItem))
                            {
                                SelectedItems.RemoveAt(j);
                            }

                            itemItem.DisposeIfUnheld();
                        }
                    }

                    leader.UnitId = -1;
                    leader.SetPlayer(PlayerId.FromOriginal(player));
                    leader.Activate();
                }

                for (int i = SelectedUnits.Count - 1; i >= 0; i--)
                {
                    int item = SelectedUnits[i];
                    Troop troop = Units.GetUnit(item).Copy<Troop>(GetEngine());
                    troop.UnitId = -1;
                    _ = troop.Place(x, y, l, player: PlayerId.FromOriginal(player), mode: UnitPlaceModes.ScanArea);
                    troop.EndCreationHold();
                }

                for (int i = SelectedHeroes.Count - 1; i >= 0; i--)
                {
                    int item = SelectedHeroes[i];
                    Hero hero = Heroes.GetHero(item).Copy<Hero>(GetEngine());
                    for (int j = SelectedItems.Count - 1; j >= 0; j--)
                    {
                        int fSelectedItemsItem = SelectedItems[j];
                        itemItem = Items.GetItem(fSelectedItemsItem)!;
                        if (hero.UnitId == itemItem.ItemId)
                        {
                            int item2 = SelectedItems[j];
                            itemItem = Items.GetItem(item2)!.Copy<Item>(GetEngine());
                            if (hero.AutoPlaceItem(itemItem))
                            {
                                SelectedItems.RemoveAt(j);
                            }

                            itemItem.DisposeIfUnheld();
                        }
                    }

                    hero.UnitId = -1;
                    hero.Mode |= HeroModes.SkipLibraryUpdate;
                    try
                    {
                        _ = hero.Place(x, y, l, player: PlayerId.FromOriginal(player), mode: UnitPlaceModes.ScanArea);
                    }
                    finally
                    {
                        hero.Mode &= ~HeroModes.SkipLibraryUpdate;
                    }

                    hero.EndCreationHold();
                }

                for (int i = SelectedItems.Count - 1; i >= 0; i--)
                {
                    int item = SelectedItems[i];
                    itemItem = Items.GetItem(item)!.Copy<Item>(GetEngine());
                    GetEngine().StrategicMap.ItemControl.RegisterItem(itemItem);
                    if (!itemItem.IsDisposed)
                    {
                        _ = itemItem.PlaceOnMap(GetEngine().StrategicMap, (sbyte)x, (sbyte)y, (sbyte)l);
                    }

                    itemItem.DisposeIfUnheld();
                }
            }
            finally
            {
                // Failure closes the bracket as well (deviations.md section 111).
                strategicMap.SynchronizeEnd();
            }
        }
    }

    private enum CampaignTransferKind
    {
        Hero = 0,
        Item = 1,
        Unit = 2,
    }

    private readonly record struct CampaignTransferCandidate(CampaignTransferKind Kind, int Index, int Points);
}
