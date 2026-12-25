using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Layout;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Covers the real path where a human player completes spell research with no next choice,
// opening SpellBook in Mode 3 with ResearchSpellId cleared to null, and drawing ResearchIcn
// without ever constructing or indexing SpellId(0).
[Collection("Engine")]
[EngineState]
public sealed class SpellBookResearchIconTests
{
    private sealed class RecordingLibraryImage(CustomImageLibrary owner) : LibraryImage(owner)
    {
        public int DrawCount { get; private set; }
        public int LastX { get; private set; }
        public int LastY { get; private set; }

        public override byte ClassVersion() => 3;

        public override void Show(int x, int y, in LockedSurface lockedSurface)
        {
            DrawCount++;
            LastX = x;
            LastY = y;
        }
    }

    [Fact]
    public void ResearchIcnDrawAfterResearchCompletionUsesResearchedSpellWithoutIndexingSlotZero()
    {
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;

        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        StrategicMap map = new(null, holder: EngineFixture.Engine)
        {
            SeatedPlayer = PlayerId.Player1,
            Day = 2,
        };
        map.SynchronizeBegin();
        using IDisposable mapScope = EngineFixture.UseMap(map);
        using UIContext ui = new(EngineFixture.Engine);
        using ImageLibrary researchedLibrary = new(null);
        using ImageLibrary sentinelLibrary = new(null);

        try
        {
            LegacyApplication.MessageHandler = static _ => { };
            ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
            Flood researchedSpell = new(null, holder: EngineFixture.Engine);
            RecordingLibraryImage researchedImage = new(researchedLibrary);
            researchedLibrary.Add(researchedImage);
            researchedSpell.CastImages.Dispose();
            researchedSpell.CastImages = new ImageSequenceList(imageLibraryManager, imageLibrary: researchedLibrary);
            ImageSequence researchedSequence = new(researchedSpell.CastImages);
            researchedSpell.CastImages.Add(10, sequence: researchedSequence);
            researchedSequence.LinkToImageLibrary();
            pack.SpellControl.RegisterSpell(researchedSpell);

            Player? human = map.Players.GetPlayers(PlayerId.Player1);
            Assert.NotNull(human);
            human.PlayerType = PlayerType.Human;

            Leader leader = new(null) { Holder = EngineFixture.Engine };
            leader.SetPlayer(PlayerId.Player1);
            Assert.NotNull(map.UnitControl);
            map.UnitControl.RegisterUnit(leader);
            human.Leader = leader;

            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            _ = ui.Load(session, module: new MagicWindow(ui));
            SpellBook spellBook = ui.Load(session, module: new SpellBook(ui));

            human.MagicControl.ResearchSpellId = SpellId.Flood;
            human.MagicControl.ResearchPointsLeft = 0;

            human.MagicControl.NewTurn();

            Assert.Null(human.MagicControl.ResearchSpellId);
            Assert.NotEqual(-1, human.MagicControl.Spells.IndexOf(SpellId.Flood.Value));
            Assert.True(human.EventLogbook.GetCount() > 0);
            PlayerMagicEventLog researchedLog = Assert.IsType<PlayerMagicEventLog>(
                human.EventLogbook[human.EventLogbook.GetCount() - 1]);
            Assert.Equal(PlayerMagicEventLog.EventMode.SpellResearched, researchedLog.Mode);
            Assert.Equal(SpellId.Flood, researchedLog.SpellId);

            spellBook.ShowResearchedEvent(researchedLog, done: static _ => { });

            Assert.Equal(3, spellBook.Mode);
            Assert.True(spellBook.ResearchPanel.Visible);
            Assert.Equal(researchedSpell.SpellName, spellBook.ResearchNameLabel.Text);

            // Sentinel in slot 0 with a recording image: if ResearchIcnDraw builds SpellId(0)
            // from null ResearchSpellId and indexes slot 0, sentinelImage draws instead of
            // researchedImage.
            Flood slotZeroSentinel = new(null, holder: EngineFixture.Engine);
            RecordingLibraryImage sentinelImage = new(sentinelLibrary);
            sentinelLibrary.Add(sentinelImage);
            slotZeroSentinel.CastImages.Dispose();
            slotZeroSentinel.CastImages = new ImageSequenceList(imageLibraryManager, imageLibrary: sentinelLibrary);
            ImageSequence sentinelSequence = new(slotZeroSentinel.CastImages);
            slotZeroSentinel.CastImages.Add(10, sequence: sentinelSequence);
            sentinelSequence.LinkToImageLibrary();
            pack.SpellControl.RegisteredSpells[0] = slotZeroSentinel;

            Image researchIcon = new(spellBook)
            {
                Window = spellBook.ResearchPanel,
                WinLeft = 10,
                WinTop = 2,
            };
            LockedSurface emptySurface = default;
            spellBook.ResearchIcnDraw(researchIcon, lockedSurface: emptySurface);

            Assert.Equal(0, sentinelImage.DrawCount);
            Assert.Equal(1, researchedImage.DrawCount);
            Assert.Equal(spellBook.ResearchPanel.AbsoluteLeft + 10, researchedImage.LastX);
            Assert.Equal(spellBook.ResearchPanel.AbsoluteTop + 2, researchedImage.LastY);
        }
        finally
        {
            pack.SpellControl.RegisteredSpells[0] = null;
            ui.Find<SpellBook>()?.Dispose();
            ui.Find<MagicWindow>()?.Dispose();
            ui.Find<General>()?.Dispose();
            map.Dispose();
            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    [Fact]
    public void DispelMagicSpellCombatActionWithNullSpellIdDoesNotIndexSlotZero()
    {
        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        Flood registeredSpell = new(null, holder: EngineFixture.Engine);
        pack.SpellControl.RegisterSpell(registeredSpell);
        SpellCastingAbility spellCastingAbility = new(null, holder: EngineFixture.Engine);
        pack.AbilityControl.RegisterAbility(spellCastingAbility);

        // Sentinel at slot 0 with Flood's SpellId: with a null SpellId, Execute skips
        // CastingDone instead of indexing slot 0 and clearing the hero's ready spell.
        Flood slotZeroSentinel = new(null, holder: EngineFixture.Engine);
        pack.SpellControl.RegisteredSpells[0] = slotZeroSentinel;

        StrategicMap map = new(null, holder: EngineFixture.Engine)
        {
            Day = 2,
        };
        map.SynchronizeBegin();
        using IDisposable mapScope = EngineFixture.UseMap(map);
        using Leader hero = new(null) { Holder = EngineFixture.Engine };
        using HeroResource heroResource = new(null) { Holder = EngineFixture.Engine };
        hero.HeroResource = heroResource;
        using Battle combat = new(null) { Holder = EngineFixture.Engine };
        combat.Status = CombatStatuses.Executing;

        CombatUnit? sourceUnit = null;
        try
        {
            Player? casterPlayer = map.Players.GetPlayers(PlayerId.Player1);
            Assert.NotNull(casterPlayer);
            casterPlayer.PlayerType = PlayerType.Human;
            casterPlayer.MagicControl.SetMana(200);

            hero.SetPlayer(PlayerId.Player1);
            _ = hero.ExpandAbility(AbilityId.SpellCasting);
            Assert.True(hero.ExecuteStartCasting(SpellId.Flood));
            for (int turn = 0; turn < 20 && !hero.CastingReady(); turn++)
            {
                hero.NewTurn(PlayerId.Player1);
            }

            Assert.True(hero.CastingReady());
            Assert.Equal(SpellId.Flood, hero.CastingSpellId);
            int expectedProgress = hero.CastingProgress;
            int expectedMana = casterPlayer.MagicControl.Mana;

            sourceUnit = new CombatUnit(combat.CombatData.CombatObjects)
            {
                Id = 1,
            };
            sourceUnit.SetUnit(hero);

            using DispelMagicSpellCombatAction action = new(null)
            {
                Holder = EngineFixture.Engine,
                SpellId = null,
                ManaCost = 10,
                SourceId = 1,
            };
            action.Execute(combat);

            Assert.Null(action.SpellId);
            Assert.Equal(SpellId.Flood, hero.CastingSpellId);
            Assert.Equal(expectedProgress, hero.CastingManaValue);
            Assert.Equal(expectedProgress, hero.CastingProgress);
            Assert.Equal(expectedMana, casterPlayer.MagicControl.Mana);
        }
        finally
        {
            combat.Status = CombatStatuses.None;
            sourceUnit?.SetUnit(null);
            pack.SpellControl.RegisteredSpells[0] = null;
            map.Dispose();
        }
    }
}
