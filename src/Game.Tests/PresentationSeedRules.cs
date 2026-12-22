namespace Aow.Game.Tests;

/// <summary>
/// The reviewed rule list for the presentation seed scan (issue 457). A method is here because its
/// own instructions draw or write a game seed, or call a wrapper that does. A picture draw is not
/// on this list.
/// </summary>
internal static class PresentationSeedRules
{
    internal static readonly (string Site, string Reason)[] Sites = Build();

    // Each entry is a rule method a picture or dialog root reaches, the runtime path, and the
    // reason the draw stays a rule draw on that path. A name with no runtime path is absent, and
    // the walk proves the absence.
    internal static readonly (string Site, string Path, string Reason)[] AnimationReaches =
    [
        (
            "City.GenerateRebelUnits",
            "CityScreen.ShowCity > UpdateInfo > GetCivilStatus > GenerateRebelUnits",
            "A hostile or wary city draws its rebel roster while the city screen reads the civil status. The method writes the saved game seed back before it returns, so the seed guard stays off the call."),
        (
            "StrategicMap.Activate",
            "WorldMap.ShowBtnClick > UpdateCampaignState > General.StartGame > StrategicMap.Activate",
            "The show button advances a campaign, and the start state calls General.StartGame. That call draws the behavior of a player whose behavior is random. The draw is the game start."),
        (
            "BattleEffectSprite.NewFrame",
            "BattleEffectSprite.NewFrame",
            "The effect frame handler is a picture root and it draws the game seed. Those draws set path point counts, spawn counts and Done for the combat effect list. The list gates the ranged token, the touch move and the next recorded action."),
        (
            "AbstractHexagon.ChangeTerrain",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt CityWall.Activate >virt MapObject.RemoveFromMap > MapField.UpdateTerrain > MapField.TerrainChanged >virt AbstractHexagon.ChangeTerrain",
            "The fan-out crosses receivers. At runtime a terrain change runs in a terrain token or in map activation, and this override draws RandSeed through MapObjectResourceTerrainControl.GetRandomResource, which on a preview runs inside PresentationSeedGuard.ProtectGameSeed and is restored. The draw is a terrain rule result."),
        (
            "AbstractRoad.ChangeTerrain",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt CityWall.Activate >virt MapObject.RemoveFromMap > MapField.UpdateTerrain > MapField.TerrainChanged >virt AbstractRoad.ChangeTerrain",
            "The fan-out crosses receivers. At runtime a terrain change runs in a terrain token or in map activation, and this override draws RandSeed through MapObjectResourceTerrainControl.GetRandomResource, which on a preview runs inside PresentationSeedGuard.ProtectGameSeed and is restored. The draw is a terrain rule result."),
        (
            "CampaignTransferSettings.Retrieve",
            "Animation.DestroyEvent >virt Battle.Dispose > Battle.Finalize > StrategicMap.GameOver > PlayerControl.GameOver > PlayerControl.SetPlayerGameOverStatus > Player.SetGameOverStatus > Campaign.FinishScenario > CampaignTransferSettings.Retrieve",
            "The fan-out crosses receivers at Dispose. At runtime the campaign finish runs at game over, inside battle end and token execution. The transfer draw is a campaign rule result."),
        (
            "City.UpdateAIMigration",
            "Animation.DestroyEvent >virt Player.Dispose >virt City.SetPlayer > City.UpdateAIMigration",
            "The fan-out crosses receivers at Dispose. At runtime SetPlayer runs in a capture token or in map activation under SynchronizeBegin in StrategicMap.Activate. The migration draw is a city rule result."),
        (
            "FireMasteryEnchantment.UpdateFire",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt WatcherHexSprite.Activate >virt FireMasteryEnchantment.Activate > FireMasteryEnchantment.UpdateFire",
            "The fan-out crosses receivers at Activate. At runtime the enchantment activates in a spell token or in map activation. The fire draw is an enchantment rule result."),
        (
            "Hero.OfferToJoin",
            "Animation.DestroyEvent >virt Battle.Dispose > Battle.Finalize > StrategicMap.GameOver > PlayerControl.GameOver >virt SimultaneousPlayerControl.SetPlayerGameOverStatus >virt TurnPlayerControl.EndTurn >virt TurnPlayerControl.NewTurn > TurnPlayerControl.ReplayLogbook >virt HeroJoinEventLog.Execute >virt Hero.OfferToJoin",
            "The fan-out crosses receivers at Dispose and at the player controls. At runtime the join offer runs in the turn log replay under player control. The offer draw saves and restores RandSeed around the draw. The offer draw is a hero rule result."),
        (
            "Hex.ChangeTerrain",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt CityWall.Activate >virt MapObject.RemoveFromMap > MapField.UpdateTerrain > MapField.TerrainChanged >virt Hex.ChangeTerrain",
            "The fan-out crosses receivers. At runtime a terrain change runs in a terrain token or in map activation, and this override draws RandSeed through GamePack.HexControl.GetRandomResource, which on a preview runs inside PresentationSeedGuard.ProtectGameSeed and is restored. The draw is a terrain rule result."),
        (
            "MapObjectResourceTerrainControl.Place",
            "CityScreen.ShowCity > CombatMap.PlaceOverviewUnit > GameMap.PlaceHex >virt MapObject.MainPlace >virt FleeLocation.PlaceHex > MapObjectResourceTerrainControl.Place",
            "An overview unit is an OverviewUnitHexSprite, a UnitHexSprite and not a MapObject, so this Place never runs on a preview. At runtime this Place runs in map placement under synchronization. The draw is a placement rule result."),
        (
            "PlayerControl.NewDay",
            "Animation.DestroyEvent >virt Battle.Dispose > Battle.Finalize > StrategicMap.GameOver > PlayerControl.GameOver >virt SimultaneousPlayerControl.SetPlayerGameOverStatus >virt SimultaneousPlayerControl.EndTurn > PlayerControl.NewDay",
            "The fan-out crosses receivers at Dispose and at the player controls. At runtime NewDay runs in the end-turn token under token execution. The day draw is a turn rule result."),
        (
            "PlayerCropStructure.SetCropCount",
            "Animation.DestroyEvent >virt Player.Dispose >virt PlayerCropStructure.SetPlayer > PlayerCropStructure.UpdateCrops > PlayerCropStructure.SetCropCount",
            "The fan-out crosses receivers at Dispose. At runtime SetPlayer and the crop update run in map activation under SynchronizeBegin in StrategicMap.Activate or in a turn token. The crop draw is a structure rule result."),
        (
            "PoisonCloud.Activate",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt PoisonCloud.Activate",
            "The fan-out crosses receivers at Activate. At runtime the cloud activates in map activation under SynchronizeBegin in StrategicMap.Activate or in a spell token. The direction draw is a cloud rule result."),
        (
            "SmokeCloud.Activate",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt SmokeCloud.Activate",
            "The fan-out crosses receivers at Activate. At runtime the cloud activates in map activation under SynchronizeBegin in StrategicMap.Activate or in a spell token. The direction draw is a cloud rule result."),
        (
            "StrategicMap.ChangeTerrain(6)",
            "CityScreen.ShowCity > CombatMap.PlaceOverviewUnit > GameMap.PlaceHex > HexSprite.MainPlace >virt ArmyHexSprite.Place >virt ArmyHexSprite.MoveTo > Army.MovedTo > Troop.MovedTo >virt StrategicMap.ChangeTerrain(6)",
            "An overview unit is an OverviewUnitHexSprite, a UnitHexSprite, so ArmyHexSprite.Place, ArmyHexSprite.MoveTo, Army.MovedTo and Troop.MovedTo never run on a preview. At runtime ArmyHexSprite.MoveTo runs in move tokens under token execution, and Troop.MovedTo calls the strategic terrain change on that path. The sweep places the overview units of each city and production place, so that path holds dynamic backing."),
        (
            "StrategicMap.ChangeTerrain(7)",
            "CityScreen.ShowCity > CombatMap.PlaceOverviewUnit > GameMap.PlaceHex > HexSprite.MainPlace >virt ArmyHexSprite.Place >virt ArmyHexSprite.MoveTo > Army.MovedTo > Troop.MovedTo >virt StrategicMap.ChangeTerrain(7)",
            "An overview unit is an OverviewUnitHexSprite, a UnitHexSprite, so ArmyHexSprite.Place, ArmyHexSprite.MoveTo, Army.MovedTo and Troop.MovedTo never run on a preview. At runtime ArmyHexSprite.MoveTo runs in move tokens under token execution, and Troop.MovedTo calls the strategic terrain change on that path. The sweep places the overview units of each city and production place, so that path holds dynamic backing."),
        (
            "TerrainMapObject.ChangeTerrain",
            "WorldEffectHexSprite.NewFrame > StrategicMap.AddEffect >virt CityWall.Activate >virt MapObject.RemoveFromMap > MapField.UpdateTerrain > MapField.TerrainChanged >virt TerrainMapObject.ChangeTerrain",
            "The fan-out crosses receivers. At runtime a terrain change runs in a terrain token or in map activation, and a preview terrain change draws through the guarded pick. The draw is a terrain rule result."),
        (
            "EmailGameControl.CreateEmailGame",
            "SetupEvents.InitializeComponent > SetupEvents.DPlayMessage > SetupControl.DataReceived > SetupControl.PackageReceived > SetupControl.SetupMap > EmailGameControl.CreateEmailGame",
            "PBEM setup creates an EmailGame and stores it on the player. The draws choose its UniqueId and SecurityId. Those ids are a game-setup result."),
        (
            "SetupControl.PickMap",
            "FileDialogWindow.InitializeComponent > FileDialogWindow.OpenbutClick > FileDialogWindow.PickScenarioMap > SetupControl.PickMap",
            "Scenario setup calls Randomize after the preview and stores the resulting RandSeed in Settings.RandomSeed. The draw chooses the seed of the game being set up."),
        (
            "SpellSweepPlayerInput.ChooseCombatSpellTarget",
            "SpellBook.InitializeComponent > SpellBook.SpellButtonClick > SpellBook.SelectSpell > Hero.CastCombatSpell > Spell.ActivateCombat >virt SpellSweepPlayerInput.ChooseCombatSpellTarget",
            "The interface fan-out includes the headless spell sweep input. Spell.ActivateCombat reads Engine.LocalInput, which is the UI input in the game and SpellSweepPlayerInput only in the sweep harness. The seed writes in the harness choose the fixture's next roll."),
        (
            "Army.IncomingStorm",
            "ArmyHexSprite.MoveTo >virt PoisonCloud.ArmyArrived > PoisonCloud.ArmyPlaced > Army.IncomingStorm",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies the cloud as a movement result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "Army.TriggerFireDamage",
            "ArmyHexSprite.MoveTo >virt Fire.ArmyArrived > Fire.ArmyPlaced > Army.TriggerFireDamage",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies fire damage as a movement result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "HolyGround.TriggerArmyDamage",
            "ArmyHexSprite.MoveTo >virt HolyGround.ArmyArrived > HolyGround.ArmyPlaced > HolyGround.TriggerArmyDamage",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies holy ground damage as a movement result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "PoisonPlant.TriggerArmyDamage",
            "ArmyHexSprite.MoveTo >virt PoisonPlant.ArmyArrived > PoisonPlant.ArmyPlaced > PoisonPlant.TriggerArmyDamage",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies poison plant damage as a movement result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "UnholyGround.TriggerArmyDamage",
            "ArmyHexSprite.MoveTo >virt UnholyGround.ArmyArrived > UnholyGround.ArmyPlaced > UnholyGround.TriggerArmyDamage",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies unholy ground damage as a movement result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "CityWall.TakeFireDamage",
            "CombatFire.NewTurn >virt CityWall.TakeFireDamage",
            "CombatFire.NewTurn runs from CombatMap.NewTurn in TacticalBattleEndTurnTokenEvent. Fire damage is a tactical turn result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "CombatStructure.TakeFireDamage",
            "CombatFire.NewTurn >virt CombatStructure.TakeFireDamage",
            "CombatFire.NewTurn runs from CombatMap.NewTurn in TacticalBattleEndTurnTokenEvent. Fire damage is a tactical turn result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "CombatTerrain.TakeFireDamage",
            "CombatFire.NewTurn >virt CombatTerrain.TakeFireDamage",
            "CombatFire.NewTurn runs from CombatMap.NewTurn in TacticalBattleEndTurnTokenEvent. Fire damage is a tactical turn result. TokenManager.TokenExecutor.Executing holds StrategicMap.Synchronized."),
        (
            "TacticalBattleCorpseHexSprite.EndResurrection",
            "TacticalBattleCorpseHexSprite.EndResurrection",
            "CombatAbilityRangedTokenEvent calls EndResurrection while it resolves the resurrection. The method starts the animate or recall combat action. Its reseeds and action draws choose a combat result under token execution."),
        (
            "TacticalBattleUnitHexSprite.TakeAbilityStrike",
            "TacticalBattleUnitHexSprite.TakeAbilityStrike",
            "Ranged and touch combat tokens visit the target and execute the ability's combat action. The draw and the action are strike results under token execution."),
        (
            "TacticalBattleUnitHexSprite.TakeSpellStrike",
            "TacticalBattleUnitHexSprite.TakeSpellStrike",
            "Ranged combat tokens visit the target and execute the spell's combat action. The draw and the action are strike results under token execution."),
        (
            "StrategicMap.PersistFields",
            "CampaignJoinDialog.CustomizeLeader > EngineObject.Assign > TreeReader.ReadObject >virt EngineObject.Aow.Formats.Tree.IPersistable.Persist > EngineObject.MainPersist >virt StrategicMap.PersistFields",
            "The fan-out crosses receivers at Copy and Assign. HeroUpgradeDialog.ShowHeroUpgrade copies a Hero, and CampaignJoinDialog.CustomizeLeader assigns a Leader through LeaderSetupControl, so StrategicMap.PersistFields never runs on those paths. CreatePreviewHsm preview reads run inside PresentationSeedGuard.ProtectPreview, which restores RandSeed and the picture seed in port mode and keeps the original writes under emulation. The read holds no synchronized-stream draw."),
    ];

    // Each entry is a method with a synchronized-stream draw that a picture or dialog root
    // reaches, the Synchronized check that makes the reach safe, and the reason. A reach with
    // no entry here fails the scan, and an entry with no reach is stale.
    internal static readonly (string Site, string Check, string Reason)[] SynchronizedReaches =
    [
        (
            "TerrainMapObject.TerrainResourcePick",
            "StrategicMap.Synchronized in TerrainResourcePick",
            "The pick draws RandSeed outside a synchronized step and draws through PortRandom inside one, so a picture reach never draws the synchronized stream outside play."),
        (
            "StrategicMap.PortRandom",
            "StrategicMap.Synchronized in TerrainResourcePick",
            "The only picture reach of PortRandom runs through TerrainResourcePick, and that pick checks Synchronized before it calls PortRandom."),
        (
            "StrategicMap.Activate",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "Activate opens with SynchronizeBegin and closes with SynchronizeEnd, so its behavior draw runs inside a synchronized step."),
        (
            "StrategicMap.GenerateNewTurnOrder",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "StartNewMap calls GenerateNewTurnOrder inside the synchronized span of Activate, so the turn-order draw runs inside a synchronized step."),
        (
            "StrategicMap.ChangeTerrain(6)",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and terrain tokens",
            "An overview unit is an OverviewUnitHexSprite, a UnitHexSprite, so ArmyHexSprite.Place, ArmyHexSprite.MoveTo, Army.MovedTo and Troop.MovedTo never run on a preview. At runtime ArmyHexSprite.MoveTo runs in move tokens under token execution, and Troop.MovedTo calls the strategic terrain change on that path. The sweep places the overview units of each city and production place, so that path holds dynamic backing."),
        (
            "StrategicMap.ChangeTerrain(7)",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and terrain tokens",
            "An overview unit is an OverviewUnitHexSprite, a UnitHexSprite, so ArmyHexSprite.Place, ArmyHexSprite.MoveTo, Army.MovedTo and Troop.MovedTo never run on a preview. At runtime ArmyHexSprite.MoveTo runs in move tokens under token execution, and Troop.MovedTo calls the strategic terrain change on that path. The sweep places the overview units of each city and production place, so that path holds dynamic backing."),
        (
            "CampaignTransferSettings.Retrieve",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing at battle end",
            "The fan-out crosses receivers at Dispose. At runtime the campaign finish runs at game over, inside battle end and token execution."),
        (
            "City.UpdateAIMigration",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "The fan-out crosses receivers at Dispose. At runtime SetPlayer runs in a capture token or in map activation inside the synchronized span of Activate."),
        (
            "FireMasteryEnchantment.UpdateFire",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "The fan-out crosses receivers at Activate. At runtime the enchantment activates in a spell token or in map activation inside the synchronized span of Activate."),
        (
            "PlayerCropStructure.SetCropCount",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "The fan-out crosses receivers at Dispose. At runtime SetPlayer and the crop update run in map activation inside the synchronized span of Activate or in a turn token."),
        (
            "PoisonCloud.Activate",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "The fan-out crosses receivers at Activate. At runtime the cloud activates in map activation inside the synchronized span of Activate or in a spell token."),
        (
            "SmokeCloud.Activate",
            "SynchronizeBegin at the entry of StrategicMap.Activate",
            "The fan-out crosses receivers at Activate. At runtime the cloud activates in map activation inside the synchronized span of Activate or in a spell token."),
        (
            "Army.IncomingStorm",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and spell tokens",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies the cloud as a movement result."),
        (
            "Army.TriggerFireDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and spell tokens",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies fire damage as a movement result."),
        (
            "HolyGround.TriggerArmyDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and spell tokens",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies holy ground damage as a movement result."),
        (
            "PoisonPlant.TriggerArmyDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and spell tokens",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies poison plant damage as a movement result."),
        (
            "UnholyGround.TriggerArmyDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on move and spell tokens",
            "ArmyHexSprite.MoveTo runs in move and spell token execution. The arrival applies unholy ground damage as a movement result."),
        (
            "CityWall.TakeFireDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on tactical turn tokens",
            "CombatFire.NewTurn runs from CombatMap.NewTurn in TacticalBattleEndTurnTokenEvent. Fire damage is a tactical turn result."),
        (
            "CombatStructure.TakeFireDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on tactical turn tokens",
            "CombatFire.NewTurn runs from CombatMap.NewTurn in TacticalBattleEndTurnTokenEvent. Fire damage is a tactical turn result."),
        (
            "CombatTerrain.TakeFireDamage",
            "StrategicMap.Synchronized through TokenManager.TokenExecutor.Executing on tactical turn tokens",
            "CombatFire.NewTurn runs from CombatMap.NewTurn in TacticalBattleEndTurnTokenEvent. Fire damage is a tactical turn result."),
        (
            "DispelMagic.ExecuteSpell",
            "SynchronizeBegin in PresentationSeedGuard.ProtectCombatReplay and TokenManager.TokenExecutor.Executing on combat tokens",
            "CombatAbilityRangedTokenEvent calls EndResurrection, which executes the animate or recall action under token execution. CombatViewer replay runs inside ProtectCombatReplay. The guard swaps in the replay's current seed, and StrategicMap.Random continues from that seed during replay. Each exit saves the replay seed and restores both live seeds."),
    ];

    // Game-seed operations in each listed method, counted from the Debug IL once and pinned here.
    // A listed method absent from this dictionary has count 0. A picture draw that returns to a
    // listed method adds an operation and the count test fails.
    internal static readonly Dictionary<string, int> GameOps = new()
    {
        ["PresentationSeedGuard.ProtectGameSeed"] = 2,
        ["PresentationSeedGuard.ProtectPreview"] = 2,
        ["PresentationSeedGuard.ProtectCombatReplay"] = 4,
        ["FrameFixture.Run"] = 1,
        // Headless Main keeps the committed RandSeed assignment, writes the requested seed again
        // on the spell sweep path before activation, and reads RandSeed three more times for the
        // resume sample and the restored diagnostics.
        ["Program.Main"] = 5,
        ["SetupControl.PickMap"] = 2,
        ["TokenRecorder.WriteTrace"] = 1,
        ["AbilityRules.ExecuteDamageRole"] = 1,
        ["AbilityRules.PlaceRandomUnits"] = 2,
        ["AbstractHexagon.ChangeTerrain"] = 1,
        ["AbstractRoad.ChangeTerrain"] = 1,
        ["AIGroupProductionControl.Process"] = 1,
        ["AIGroupWanderControl.Process"] = 1,
        ["AnimateHero.ExecuteTokenEvent"] = 1,
        ["AnimateRuins.ExecuteTokenEvent"] = 2,
        ["Army.IncomingStorm"] = 2,
        ["Army.TriggerFireDamage"] = 2,
        ["Army.UpdateDesertion"] = 1,
        ["AutoProduceAIPlayerAction.Process"] = 1,
        ["Battle.Execute"] = 2,
        ["BattleEffectSprite.NewFrame"] = 46,
        ["BreathAbility.FastBattleExecuteCombatCommand"] = 2,
        ["CallHero.FindCallHero"] = 3,
        ["CampaignTransferSettings.GenerateTransferUnits"] = 1,
        ["CampaignTransferSettings.Retrieve"] = 2,
        ["CastSpellAIPlayerAction.ProcessStates"] = 1,
        ["City.CheckRebellion"] = 1,
        ["City.GenerateDefenders"] = 3,
        ["City.GenerateRebelUnits"] = 3,
        ["City.NewDay"] = 1,
        ["City.SetupRazeDefenderAIGroup"] = 1,
        ["City.UpdateAIMigration"] = 1,
        ["CityAIPlayerAction.ResearchProduction"] = 3,
        ["CityWall.TakeAbilityStrike"] = 2,
        ["CityWall.TakeFireDamage"] = 2,
        ["CityWall.TakeSpellStrike"] = 2,
        ["CombatAbilityRangedTokenEvent.Execute"] = 7,
        ["CombatAbilityTouchMoveTokenEvent.LastMove"] = 6,
        ["CombatEvents.MakeDamageEffectHexSpriteList"] = 3,
        ["CombatMoveTokenEvent.DefaultMove"] = 2,
        ["CombatSpell.FastBattleExecuteCombatCommand"] = 2,
        ["CombatStructure.TakeAbilityStrike"] = 2,
        ["CombatStructure.TakeFireDamage"] = 2,
        ["CombatStructure.TakeSpellStrike"] = 2,
        ["CombatTerrain.TakeAbilityStrike"] = 2,
        ["CombatTerrain.TakeFireDamage"] = 2,
        ["CombatTerrain.TakeSpellStrike"] = 2,
        ["CommandAbility.CreateTouchMoveCombatAction"] = 2,
        ["Crusade.ExecuteTokenEvent"] = 5,
        ["Crusade.PlaceParty"] = 1,
        ["DelphiListOperations.PickWeightedIndex"] = 1,
        ["DiplomacyAIPlayerAction.ExecuteDiplomacy"] = 6,
        ["DisbandUnitTokenEvent.Execute"] = 1,
        ["DisjunctionTokenEvent.Process"] = 1,
        ["DispelMagic.ExecuteSpell"] = 1,
        ["DispelMagicAbility.CreateTouchMoveCombatAction"] = 2,
        ["DispelMagicAbilityTokenEvent.Execute"] = 1,
        ["DispelMagicCombatAction.Generate"] = 1,
        ["Dungeon.GeneratePrisoners"] = 2,
        ["EffectPaths.CreateFire"] = 1,
        ["EffectPaths.MakeLightningPath"] = 4,
        ["EmailGameControl.CreateEmailGame"] = 1,
        ["EntangleAbility.CreateTouchMoveCombatAction"] = 2,
        ["ExplorationSite.GenerateDefenders"] = 2,
        ["ExplorationSite.SiteCombatMapName"] = 1,
        ["Fire.NewTurnDone"] = 3,
        ["FireBarrierTokenEvent.CreateFireBarrier"] = 2,
        ["FireControl.GetRandomFireResource"] = 1,
        ["FireMasteryEnchantment.UpdateFire"] = 3,
        ["FloodControl.Restore"] = 1,
        ["FloodEnchantment.NewTurn"] = 2,
        ["FreezeWaterTokenEvent.ChangeTerrain"] = 1,
        ["FreezeWaterTokenEvent.TerrainChanged"] = 1,
        ["Gems.GenerateGemsAmount"] = 4,
        ["HealingAbility.CreateTouchMoveCombatAction"] = 2,
        ["Hero.ExecuteUpgradeHeroAI"] = 3,
        ["Hero.OfferToJoin"] = 4,
        ["Hex.ChangeTerrain"] = 1,
        ["HitChance.HitRole"] = 1,
        ["HolyGround.TriggerArmyDamage"] = 2,
        ["HolyGroundSpellTokenEvent.CreateHolyGround"] = 2,
        ["IceStorm.ChangeStormTerrain"] = 1,
        ["IceStorm.StormTerrainChanged"] = 1,
        ["InvokeDeathAbility.CreateTouchMoveCombatAction"] = 2,
        ["ItemControl.GenerateItem"] = 1,
        ["ItemControl.GenerateItems"] = 2,
        ["ItemExplorationSite.Generate"] = 3,
        ["ItemHexSprite.GenerateItems"] = 3,
        ["MakeTribute.AnswerAI"] = 1,
        ["ManaCrystals.GenerateManaCrystalsAmount"] = 4,
        ["MapObjectResourceTerrainControl.CreateMapObject"] = 1,
        ["MapObjectResourceTerrainControl.GetRandomResource"] = 1,
        ["MapObjectResourceTerrainControl.Place"] = 2,
        ["MapObjectResourceTerrainControl.PlaceClass"] = 2,
        ["MoveTokenEvent.Execute"] = 1,
        ["OfferPeace.AnswerAI"] = 2,
        ["PatrolAIGroupControl.ProcessStates"] = 1,
        ["PatrolAIGroupControl.ResetPatrolToLocation"] = 2,
        ["Player.MakeHeroEmerge"] = 4,
        ["Player.UpdateHeroJoin"] = 1,
        ["PlayerControl.NewDay"] = 2,
        ["PlayerCropStructure.SetCropCount"] = 2,
        ["PlayerMagicControl.NewTurn"] = 1,
        ["PoisonCloud.Activate"] = 1,
        ["PoisonCloud.UpdateCloud"] = 2,
        ["PoisonPlant.TriggerArmyDamage"] = 2,
        ["PoisonPlantSpellTokenEvent.CreatePoisonPlant"] = 2,
        ["PossessAbility.CreateTouchMoveCombatAction"] = 2,
        ["ProductionControl.FindOptimalResearchProduction"] = 2,
        ["ProductionPlace.GenerateDefenders"] = 3,
        ["ProposeAlliance.AnswerAI"] = 2,
        ["RaceList.GetRandomRace"] = 1,
        ["RaiseTerrainTokenEvent.RaiseTerrain"] = 2,
        ["RandomBattleMapGenerator.PlaceCombatUnits"] = 1,
        ["RandomBattleMapGenerator.RandomMap"] = 22,
        ["RandomUnits.FillWithRandomUnits"] = 2,
        ["ResearchSpellAIPlayerAction.Process"] = 3,
        ["ResurrectHero.ExecuteTokenEvent"] = 1,
        ["RoundAttackAbility.FastBattleExecuteCombatCommand"] = 2,
        ["ScoutAIGroupControl.ProcessStates"] = 1,
        ["SmokeCloud.Activate"] = 1,
        ["SmokeCloud.UpdateCloud"] = 2,
        ["SpellControl.GetRandomSpell"] = 1,
        ["SpellSweep.DrainPlayer"] = 3,
        ["SpellSweepPlayerInput.ChooseCombatSpellTarget"] = 4,
        ["StrategicMap.Activate"] = 1,
        ["StrategicMap.ChangeTerrain(6)"] = 2,
        ["StrategicMap.ChangeTerrain(7)"] = 2,
        ["StrategicMap.GenerateNewTurnOrder"] = 1,
        ["StrategicMap.PersistFields"] = 1,
        ["StrategicMap.PlaceTerrain"] = 3,
        ["Structure.GenerateRazeDefenders"] = 1,
        ["SuggestWarDeclaration.AnswerAI"] = 2,
        ["SummonSpell.SetupSummonSpellTokenEvent"] = 1,
        ["TacticalBattleCorpseHexSprite.EndResurrection"] = 6,
        ["TacticalBattleEndTurnTokenEvent.Execute"] = 2,
        ["TacticalBattleMeleeMoveTokenEvent.ExecuteStrike"] = 2,
        ["TacticalBattleUnit.ExecuteDamageCore"] = 1,
        ["TacticalBattleUnitHexSprite.TakeAbilityStrike"] = 2,
        ["TacticalBattleUnitHexSprite.TakeSpellStrike"] = 2,
        ["Terrain.ValidateDeadTreeRegrow"] = 2,
        ["Terrain.ValidateDenseVegetationBurned"] = 1,
        ["TerrainMapObject.ChangeTerrain"] = 1,
        ["TerrainMapObject.FindDecorationResource"] = 1,
        // The branch with no map draws the direct game seed. The mapped branch is the synchronized count.
        ["TerrainMapObject.TerrainResourcePick"] = 1,
        ["Tornado.CalculateWarpLocation"] = 1,
        ["TornadoTokenEvent.Process"] = 1,
        ["TownQuake.ExecuteTokenEvent"] = 1,
        ["TurnUndeadAbility.CreateTouchMoveCombatAction"] = 2,
        ["UnholyGround.TriggerArmyDamage"] = 2,
        ["UnholyGroundSpellTokenEvent.CreateUnholyGround"] = 2,
        ["UnitIndexListCollection.GetRandomCollection"] = 1,
        ["WarpParty.CalculateWarpLocation"] = 1,
        ["WebAbility.CreateTouchMoveCombatAction"] = 2,
        ["CombatAbilityRangedTokenEvent.NextStrike"] = 32,
        ["EmailGameControl.GenerateSecurityId"] = 1,
        ["ResourceCollection.ValidateResourceId"] = 1,
        ["ResourceEditSettings.GetUniqueEditorName"] = 1,
    };

    // Draws that go through StrategicMap.PortRandom. The emulation branch stays inside that
    // method, so these counts are the port-mode calls and not game-seed operations.
    internal static readonly Dictionary<string, int> SynchronizedOps = new()
    {
        ["AIPlayerControl.GetRandomGroupBehavior"] = 2,
        ["TerrainMapObject.TerrainResourcePick"] = 1,
    };

    private static (string Site, string Reason)[] Build()
    {
        List<(string Site, string Reason)> list = [];
        Add(list, reason: "The call picks a sound sample and leaves the game seed alone.", sites:
        [
            "Anarchy.ShowAnimation",
            "AnimateRuins.ShowAnimation",
            "CombatMapEvents.CombatMapActivateMap",
            "FireStorm.UpdateStorm",
            "PrisonersJoinEventLog.Cancel",
            "SfxSequence.Play",
            "Structure.ShowRazeAnimation",
        ]);
        Add(list, reason: "The guard saves the game seed and the defenders seed, runs the picture, and writes both back.", sites:
        [
            "PresentationSeedGuard.ProtectGameSeed",
        ]);
        Add(list, reason: "The preview guard saves RandSeed and the picture seed, runs the preview, and writes both back in port mode.", sites:
        [
            "PresentationSeedGuard.ProtectPreview",
        ]);
        Add(list, reason: "The replay guard swaps the current replay seed into RandSeed and DefendersSeed on every viewer entry, continues direct and map draws on that stream, saves it on exit, and writes both live seeds back in port mode.", sites:
        [
            "PresentationSeedGuard.ProtectCombatReplay",
        ]);
        Add(list, reason: "The harness reads or writes the game seed around a recorded run.", sites:
        [
            "FrameFixture.Run",
            "Program.Main",
            "SetupControl.PickMap",
            "TokenRecorder.WriteTrace",
        ]);
        Add(list, reason: "The spell sweep saves the game seed and the defenders seed. It writes a seed that makes the next damage roll a critical hit or the next hit check succeed, and it writes DefendersSeed for dispel, rebellion and token rolls. It writes the saved seeds back. The writes are the fixture.", sites:
        [
            "SpellSweep.DrainPlayer",
            "SpellSweepPlayerInput.ChooseCombatSpellTarget",
        ]);
        Add(list, reason: "The draw or the seed write chooses a game result.", sites:
        [
            "AbilityRules.ExecuteDamageRole",
            "AbilityRules.PlaceRandomUnits",
            "AbstractHexagon.ChangeTerrain",
            "AbstractRoad.ChangeTerrain",
            "AIGroupProductionControl.Process",
            "AIGroupWanderControl.Process",
            "AIPlayerControl.GetRandomGroupBehavior",
            "AnimateHero.ExecuteTokenEvent",
            "AnimateRuins.ExecuteTokenEvent",
            "Army.IncomingStorm",
            "Army.TriggerFireDamage",
            "Army.UpdateDesertion",
            "AutoProduceAIPlayerAction.Process",
            "Battle.Execute",
            "BreathAbility.FastBattleExecuteCombatCommand",
            "CallHero.FindCallHero",
            "CampaignTransferSettings.GenerateTransferUnits",
            "CampaignTransferSettings.Retrieve",
            "CastSpellAIPlayerAction.ProcessStates",
            "City.CheckRebellion",
            "City.GenerateDefenders",
            "City.GenerateRebelUnits",
            "City.NewDay",
            "City.SetupRazeDefenderAIGroup",
            "City.UpdateAIMigration",
            "CityAIPlayerAction.ResearchProduction",
            "CityWall.TakeAbilityStrike",
            "CityWall.TakeFireDamage",
            "CityWall.TakeSpellStrike",
            "CombatAbilityRangedTokenEvent.Execute",
            "CombatAbilityTouchMoveTokenEvent.LastMove",
            "CombatMoveTokenEvent.DefaultMove",
            "CombatSpell.FastBattleExecuteCombatCommand",
            "CombatStructure.TakeAbilityStrike",
            "CombatStructure.TakeFireDamage",
            "CombatStructure.TakeSpellStrike",
            "CombatTerrain.TakeAbilityStrike",
            "CombatTerrain.TakeFireDamage",
            "CombatTerrain.TakeSpellStrike",
            "CommandAbility.CreateTouchMoveCombatAction",
            "Crusade.ExecuteTokenEvent",
            "Crusade.PlaceParty",
            "DelphiListOperations.PickWeightedIndex",
            "DiplomacyAIPlayerAction.ExecuteDiplomacy",
            "DisbandUnitTokenEvent.Execute",
            "DisjunctionTokenEvent.Process",
            "DispelMagic.ExecuteSpell",
            "DispelMagicAbility.CreateTouchMoveCombatAction",
            "DispelMagicAbilityTokenEvent.Execute",
            "DispelMagicCombatAction.Generate",
            "Dungeon.GeneratePrisoners",
            "EffectPaths.CreateFire",
            "EmailGameControl.CreateEmailGame",
            "EntangleAbility.CreateTouchMoveCombatAction",
            "ExplorationSite.GenerateDefenders",
            "ExplorationSite.SiteCombatMapName",
            "Fire.NewTurnDone",
            "FireBarrierTokenEvent.CreateFireBarrier",
            "FireControl.GetRandomFireResource",
            "FireMasteryEnchantment.UpdateFire",
            "FloodControl.Restore",
            "FloodEnchantment.NewTurn",
            "FreezeWaterTokenEvent.ChangeTerrain",
            "FreezeWaterTokenEvent.TerrainChanged",
            "Gems.GenerateGemsAmount",
            "HealingAbility.CreateTouchMoveCombatAction",
            "Hero.ExecuteUpgradeHeroAI",
            "Hero.OfferToJoin",
            "Hex.ChangeTerrain",
            "HitChance.HitRole",
            "HolyGround.TriggerArmyDamage",
            "HolyGroundSpellTokenEvent.CreateHolyGround",
            "IceStorm.ChangeStormTerrain",
            "IceStorm.StormTerrainChanged",
            "InvokeDeathAbility.CreateTouchMoveCombatAction",
            "ItemControl.GenerateItem",
            "ItemControl.GenerateItems",
            "ItemExplorationSite.Generate",
            "ItemHexSprite.GenerateItems",
            "MakeTribute.AnswerAI",
            "ManaCrystals.GenerateManaCrystalsAmount",
            "MapObjectResourceTerrainControl.CreateMapObject",
            "MapObjectResourceTerrainControl.GetRandomResource",
            "MapObjectResourceTerrainControl.Place",
            "MapObjectResourceTerrainControl.PlaceClass",
            "MoveTokenEvent.Execute",
            "OfferPeace.AnswerAI",
            "PatrolAIGroupControl.ProcessStates",
            "PatrolAIGroupControl.ResetPatrolToLocation",
            "Player.MakeHeroEmerge",
            "Player.UpdateHeroJoin",
            "PlayerControl.NewDay",
            "PlayerCropStructure.SetCropCount",
            "PlayerMagicControl.NewTurn",
            "PoisonCloud.Activate",
            "PoisonCloud.UpdateCloud",
            "PoisonPlant.TriggerArmyDamage",
            "PoisonPlantSpellTokenEvent.CreatePoisonPlant",
            "PossessAbility.CreateTouchMoveCombatAction",
            "ProductionControl.FindOptimalResearchProduction",
            "ProductionPlace.GenerateDefenders",
            "ProposeAlliance.AnswerAI",
            "RaceList.GetRandomRace",
            "RaiseTerrainTokenEvent.RaiseTerrain",
            "RandomBattleMapGenerator.PlaceCombatUnits",
            "RandomBattleMapGenerator.RandomMap",
            "RandomUnits.FillWithRandomUnits",
            "ResearchSpellAIPlayerAction.Process",
            "ResurrectHero.ExecuteTokenEvent",
            "RoundAttackAbility.FastBattleExecuteCombatCommand",
            "ScoutAIGroupControl.ProcessStates",
            "SmokeCloud.Activate",
            "SmokeCloud.UpdateCloud",
            "SpellControl.GetRandomSpell",
            "StrategicMap.Activate",
            "StrategicMap.ChangeTerrain(6)",
            "StrategicMap.ChangeTerrain(7)",
            "StrategicMap.GenerateNewTurnOrder",
            "StrategicMap.PersistFields",
            "StrategicMap.PlaceTerrain",
            "Structure.GenerateRazeDefenders",
            "SuggestWarDeclaration.AnswerAI",
            "SummonSpell.SetupSummonSpellTokenEvent",
            "TacticalBattleEndTurnTokenEvent.Execute",
            "TacticalBattleMeleeMoveTokenEvent.ExecuteStrike",
            "TacticalBattleUnitHexSprite.TakeAbilityStrike",
            "TacticalBattleUnitHexSprite.TakeSpellStrike",
            "Terrain.ValidateDeadTreeRegrow",
            "Terrain.ValidateDenseVegetationBurned",
            "TerrainMapObject.ChangeTerrain",
            "TerrainMapObject.FindDecorationResource",
            "TerrainMapObject.TerrainResourcePick",
            "Tornado.CalculateWarpLocation",
            "TornadoTokenEvent.Process",
            "TownQuake.ExecuteTokenEvent",
            "TurnUndeadAbility.CreateTouchMoveCombatAction",
            "UnholyGround.TriggerArmyDamage",
            "UnholyGroundSpellTokenEvent.CreateUnholyGround",
            "UnitIndexListCollection.GetRandomCollection",
            "WarpParty.CalculateWarpLocation",
            "WebAbility.CreateTouchMoveCombatAction",
        ]);
        Add(list, reason: "The projectile path draws set the point count. BattleEffectSprite reports Done from that count and CombatMap drops the effect. That releases the ranged token. The ActionDone pulse fires once per completed strike animation. The spell delay draw runs once per delay cycle of four to six executions during the tail wait after the last strike. Path geometry sets Done and token release for every ranged strike and sets that delay draw count in the spell tail.", sites:
        [
            "CombatAbilityRangedTokenEvent.NextStrike",
        ]);
        Add(list, reason: "The draw sets an effect path point count, a spawn count, or the frame on which the effect reports Done. CombatMap drops a done effect. The ranged token and the touch move wait on that list, and a recorded next action waits while combat effects remain. The same count sets how many times the spell tail draws the delay. The original call is Random on RandSeed. The frame handler runs once per game frame, so the count follows the effect frame counter.", sites:
        [
            "BattleEffectSprite.NewFrame",
            "CombatEvents.MakeDamageEffectHexSpriteList",
            "EffectPaths.MakeLightningPath",
            "TacticalBattleUnit.ExecuteDamageCore",
        ]);
        Add(list, reason: "The GeyserWater spawn count and each particle vertical speed set the arc point count. BattleEffectSprite reports Done from that count and CombatMap drops the effect. The ranged token calls this method from a strike execution, not from the frame handler, and it waits until the combat list is empty. The spell tail draws the delay once per cycle during that wait. The original call is Random on RandSeed. Horizontal speed and the direction draw stay on the picture seed. The two reseeds choose the combat action.", sites:
        [
            "TacticalBattleCorpseHexSprite.EndResurrection",
        ]);
        Add(list, reason: "The draw names an editor resource or a session id. It is not a picture.", sites:
        [
            "EmailGameControl.GenerateSecurityId",
            "ResourceCollection.ValidateResourceId",
            "ResourceEditSettings.GetUniqueEditorName",
        ]);
        return [.. list];
    }

    private static void Add(List<(string Site, string Reason)> list, string reason, params string[] sites)
    {
        foreach (string site in sites)
        {
            list.Add((site, reason));
        }
    }
}
