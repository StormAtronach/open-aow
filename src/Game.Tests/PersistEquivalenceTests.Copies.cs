using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Schema;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

// PE-3-h: EngineObject.Assign, Copy and Compare and the original object images of the game set
// files go through the tree (persistence-tree.md 13). Each case compares the tree path with the
// stream path it replaced: TEngine.WriteEObject of the source, ReadEObject into the target, and
// the images that Compare compared.
public sealed partial class PersistEquivalenceTests
{
    // Every class on the tree, blank and with each integer member a schema name binds set to a
    // value of its own: a copy, an assignment into an object holding other values, an assignment
    // of a blank object (the load clears the target first and gives each absent member its
    // fallback), the comparisons and the object image end alike on both paths, with the same state
    // or the same error.
    [Theory]
    [MemberData(nameof(CopiedClasses))]
    public void AClassCopiesAssignsAndComparesAsTheStreamDid(string className)
    {
        WithOriginalBugs(() =>
        {
            EngineClass[] enlisted = EnlistCopiedClasses();
            try
            {
                WithDestroyingMap(_ => CopyAlike(className));
            }
            finally
            {
                EngineFixture.Engine.UnregisterEngineClasses(enlisted);
            }
        });
    }

    // A unit of an army, with its resource in the game set.
    [Fact]
    public void AnArmyWithAUnitCopiesAsTheStreamDid()
    {
        WithUnitResource(resource => WithDestroyingMap(_ =>
        {
            Army army = new(null) { Holder = EngineFixture.Engine };
            Unit unit = new(null) { Holder = EngineFixture.Engine, UnitResource = resource, UnitId = 7, GroupId = 2, MoraleValue = -3, Player = PlayerId.Player1 };
            unit.SetOwner(army);
            Army other = new(null) { Holder = EngineFixture.Engine };
            SameCopies(army, other);
            Discard(other);
            Discard(army);
        }));
    }

    // A hero with an item in its inventory, and Hero.CompatibleHero, which compares two heroes
    // with their group ids cleared.
    [Fact]
    public void AHeroWithAnItemCopiesAndComparesAsTheStreamDid()
    {
        WithDestroyingMap(_ =>
        {
            Hero hero = new(null) { Holder = EngineFixture.Engine, HeroName = "Source", Player = PlayerId.Player2, LibraryId = 4, GroupId = 3 };
            PlainItem(itemId: 9, name: "Ring").SetOwner(hero.Inventory);
            Hero other = new(null) { Holder = EngineFixture.Engine, HeroName = "Other", Player = PlayerId.Player5 };
            SameCopies(hero, other);
            Hero copy = (Hero)hero.Copy(EngineFixture.Engine);
            copy.GroupId = 8;
            Assert.True(hero.CompatibleHero(copy));
            Assert.Equal(StreamCompare(hero, copy), actual: hero.Compare(copy, engine: EngineFixture.Engine));
            Assert.Equal(3, hero.GroupId);
            Assert.Equal(8, copy.GroupId);
            copy.HeroName = "Changed";
            Assert.False(hero.CompatibleHero(copy));
            Discard(copy);
            Discard(other);
            Discard(hero);
        });
    }

    // DiplomaticActionEventLog.SetDiplomaticAction copies the action, and the log copies with it.
    [Fact]
    public void ADiplomaticActionLogCopiesItsActionAsTheStreamDid()
    {
        EngineClass[] enlisted = EnlistCopiedClasses();
        try
        {
            WithDestroyingMap(_ =>
            {
                DiplomaticProposal proposal = DiplomaticProposal.FromFields(kind: 9, gold: 70, mana: 5) with { Message = ["Hail", "Neighbor"] };
                using DiplomaticAction action = new(null) { Holder = EngineFixture.Engine, Proposal = proposal, Source = PlayerId.Player1, Target = PlayerId.Player2, OtherPlayer = PlayerId.Player3, Day = 9 };
                DiplomaticActionEventLog log = new(null, holder: EngineFixture.Engine);
                log.SetDiplomaticAction(action);
                Assert.NotSame(action, log.Action);
                Assert.Equal(proposal, log.Action.Proposal);
                EqualBytes(Image(StreamCopy(action)), actual: Image(log.Action), label: "DiplomaticAction copy");
                DiplomaticActionEventLog other = new(null, holder: EngineFixture.Engine);
                SameCopies(log, other);
                Discard(other);
                Discard(log);
            });
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
        }
    }

    // CombatLogbook.SetInitialData assigns the combat data, which holds a party and a combat unit
    // with a hero, and CombatViewer assigns the logbook's data back to the battle's data.
    [Fact]
    public void CombatDataAssignsAsTheStreamDid()
    {
        EngineClass[] enlisted = EnlistCopiedClasses();
        try
        {
            WithDestroyingMap(destroyingMap =>
            {
                CombatData data = new(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(4, 5, 1), Round = 2, Header = "Fight" };
                data.TurnOrder.Add(1);
                data.TurnOrder.Add(0);
                new CombatParty(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(4, 5, 0), PlayerIndex = 1 }.SetOwner(data.Parties);
                Hero hero = new(null) { Holder = EngineFixture.Engine, HeroName = "Fighter", Player = PlayerId.Player1 };
                CombatUnit unit = new(null) { Holder = EngineFixture.Engine, Id = 3, Position = 1 };
                unit.SetUnit(hero);
                _ = hero.Release();
                unit.SetOwner(data.CombatObjects);
                CombatLogbook logbook = new(null) { Holder = EngineFixture.Engine };
                logbook.SetInitialData(data);
                CombatData expected = new(null) { Holder = EngineFixture.Engine };
                StreamAssign(expected, source: data);
                EqualBytes(Image(expected), actual: Image(logbook.InitialData), label: "CombatLogbook initial data");
                CombatData other = new(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(9, 0, 0), Header = "Other" };
                SameCopies(data, other);
                SameCopies(logbook, other: new CombatLogbook(null) { Holder = EngineFixture.Engine });
                Discard(other);
                Discard(expected);
                Discard(logbook);
                Discard(data);
            });
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
        }
    }

    // A battle's combat objects are tactical battle units, which keep the class id of a combat unit.
    // The original ReadWrite of the combat data stored that id, and its load created the class the
    // engine table holds there, a combat unit in the game's table. The tree copy creates the same
    // class. The stream copy was the reference until issue 185 PE-3-i part 4 deleted that ReadWrite.
    // The streams now store combat data through the original backend, whose game table does not
    // hold a tactical battle unit, so the reference is combat data that holds a combat unit.
    [Fact]
    public void AClassWithItsParentsIdComesBackAsTheRegisteredClass()
    {
        WithDestroyingMap(destroyingMap =>
        {
            CombatData data = new(null) { Holder = EngineFixture.Engine, Round = 1 };
            new TacticalBattleUnit(null) { Holder = EngineFixture.Engine, Id = 5, Position = 2 }.SetOwner(data.CombatObjects);
            CombatData expected = new(null) { Holder = EngineFixture.Engine, Round = 1 };
            new CombatUnit(null) { Holder = EngineFixture.Engine, Id = 5, Position = 2 }.SetOwner(expected.CombatObjects);
            CombatData viaTree = new(null) { Holder = EngineFixture.Engine };
            viaTree.Assign(data, engine: EngineFixture.Engine);
            Assert.Equal(1, viaTree.CombatObjects.GetCount());
            _ = Assert.IsType<CombatUnit>(viaTree.CombatObjects.GetChild(0));
            EqualBytes(Image(expected), actual: Image(viaTree), label: "CombatData with a tactical battle unit");
            Discard(expected);
            Discard(viaTree);
            Discard(data);
        });
    }

    // A player with a leader and an item, which PlayerCollection.Assign assigns player by player.
    [Fact]
    public void APlayerListAssignsItsPlayersAsTheStreamDid()
    {
        WithDestroyingMap(_ =>
        {
            PlayerCollection source = new(null) { Holder = EngineFixture.Engine };
            source.SetNumberOfPlayers(2);
            source.GetPlayers(1).Leader = new Leader(null) { Holder = EngineFixture.Engine, HeroName = "Chosen", Player = PlayerId.Player1 };
            source.GetPlayers(2).Day = 120;
            source.GetPlayers(2).Name = "Second";
            PlayerCollection viaTree = new(null) { Holder = EngineFixture.Engine };
            PlayerCollection viaStream = new(null) { Holder = EngineFixture.Engine };
            viaTree.Assign(source, engine: EngineFixture.Engine);
            viaStream.SetNumberOfPlayers(source.NumberOfPlayers);
            for (int index = 0; index < viaStream.Count; index++)
            {
                StreamAssign(viaStream.GetPlayers(index), source: source.GetPlayers(index));
            }

            for (int index = 0; index < viaStream.Count; index++)
            {
                EqualBytes(Image(viaStream.GetPlayers(index)), actual: Image(viaTree.GetPlayers(index)), label: $"Player {index}");
            }

            SameCopies(source.GetPlayers(1), other: source.GetPlayers(2));
            Discard(viaStream);
            Discard(viaTree);
            Discard(source);
        });
    }

    // CombatLogbook.Actions is a reference list. It holds a child with no owner, a child it owns
    // and a child another list owns. The write leaves every owner, and the copies hold the same
    // two children.
    [Fact]
    public void AReferenceListCopiesAsTheStreamDidAndKeepsItsOwners()
    {
        CombatActionList list = new(null) { Holder = EngineFixture.Engine };
        CombatActionList other = new(null) { Holder = EngineFixture.Engine };
        EngineObject? copy = null;
        EngineObject? expected = null;
        try
        {
            DamageCombatAction free = new(null) { Holder = EngineFixture.Engine, Damage = 9, SourceId = 3, TargetId = 4 };
            _ = list.AddChild(free);
            DamageCombatAction owned = new(null) { Holder = EngineFixture.Engine, Damage = 1 };
            _ = list.AddChild(owned);
            owned.SetOwnerWithoutNotify(list);
            DamageCombatAction elsewhere = new(null) { Holder = EngineFixture.Engine, Damage = 2 };
            _ = list.AddChild(elsewhere);
            elsewhere.SetOwnerWithoutNotify(other);
            copy = list.Copy(EngineFixture.Engine);
            Assert.Null(free.Owner);
            Assert.Same(list, owned.Owner);
            Assert.Same(other, elsewhere.Owner);
            expected = StreamCopy(list);
            Assert.Null(free.Owner);
            Assert.Same(list, owned.Owner);
            Assert.Same(other, elsewhere.Owner);
            Assert.Equal(2, ((CombatActionList)copy).Count);
            EqualBytes(Image(expected), actual: Image(copy), label: "CombatActionList copy");
        }
        finally
        {
            Discard(expected);
            Discard(copy);
            list.Dispose();
            other.Dispose();
        }
    }

    // The original image of a game set file: the image the stream wrote, and a load of it through
    // the tree ends where the stream load ended, for the classes the files hold.
    [Fact]
    public void GameSetImagesMatchTheStream()
    {
        WithUnitResource(resource =>
        {
            AbilityControl classes = new(null) { Holder = EngineFixture.Engine };
            SameObjectImage(classes, className: "AbilityControl", classTable: "game");
            UnitResourceList resources = new(null) { Holder = EngineFixture.Engine };
            _ = new UnitResource(resources) { Race = 3, Attack = 5, ObtainValue = 50 };
            SameObjectImage(resources, className: "UnitResourceList", classTable: "game");
            HeroLibrary library = new(null) { Holder = EngineFixture.Engine };
            new Hero(null) { Holder = EngineFixture.Engine, HeroName = "Library", Player = PlayerId.Player1 }.SetOwner(library);
            SameObjectImage(library, className: "HeroLibrary", classTable: "game");
            EmailGameList games = new(null) { Holder = EngineFixture.Engine };
            new EmailGame(null) { Holder = EngineFixture.Engine, UniqueLocalId = 2, UniqueId = 17 }.SetOwner(games);
            SameObjectImage(games, className: "EmailGameList", classTable: "game");
            Discard(games);
            Discard(library);
            Discard(resources);
            Discard(classes);
        });
    }

    // The file forms: WriteToFileCrc writes the stream's image between the two CRC words, and
    // ReadFromFileCrc loads it. A changed byte fails the check and loads nothing. The files go
    // through the layered file service, as on a host.
    [Fact]
    public void AGameSetFileRoundTripsBetweenItsCrcWords()
    {
        string root = Path.Combine(Path.GetTempPath(), $"open-aow-pe3h-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(Path.Combine(root, "root"));
        _ = Directory.CreateDirectory(Path.Combine(root, "user"));
        IFileSystem previous = RtlHost.Files;
        HeroResourceList resources = new(null) { Holder = EngineFixture.Engine };
        HeroResourceList loaded = new(null) { Holder = EngineFixture.Engine };
        HeroResourceList refused = new(null) { Holder = EngineFixture.Engine };
        try
        {
            RtlHost.Files = new LayeredFileSystem(Path.Combine(root, "root"), userDirectory: Path.Combine(root, "user"));
            string file = Path.Combine(root, "root", "HERORES.PFS");
            _ = new HeroResource(resources) { Name = "Elf" };
            _ = EngineFixture.Engine.WriteToFileCrc(file, objectValue: resources, progress: null);
            byte[] bytes;
            using (Stream stream = RtlHost.Files.Open(file, mode: FileOpenMode.Read))
            using (MemoryStream memory = new())
            {
                stream.CopyTo(memory);
                bytes = memory.ToArray();
            }
            EqualBytes(WrittenImage(resources), actual: bytes[4..^4], label: "HERORES.PFS image");
            Assert.True(EngineFixture.Engine.ReadFromFileCrc(file, objectValue: loaded, progress: null));
            EqualBytes(Image(resources), actual: Image(loaded), label: "HERORES.PFS load");
            bytes[10] ^= 1;
            using (Stream stream = RtlHost.Files.Open(file, mode: FileOpenMode.Create))
            {
                stream.Write(bytes);
            }

            Assert.False(EngineFixture.Engine.ReadFromFileCrc(file, objectValue: refused, progress: null));
            Assert.Equal(0, refused.Count);
        }
        finally
        {
            Discard(refused);
            Discard(loaded);
            Discard(resources);
            RtlHost.Files = previous;
            Directory.Delete(root, recursive: true);
        }
    }

    // The installed game set files, the system hero and item libraries included: a load through
    // the tree ends where the stream load ends, and the object image the tree writes is the image
    // the stream writes. The unit resources of Unitres.pfs are in the game set while the others
    // load, as the scenario set's load puts them there.
    [InstalledFact(
        "Release/Ability.pfs",
        "Release/Spells.pfs",
        "Release/Unitgfx.pfs",
        "Release/Unitres.pfs",
        "Release/HERORES.PFS",
        "Release/ITEMGFX.PFS",
        "Release/FACERES.PFS",
        "Release/TEXT.pfs",
        "Release/comb_res.pfs",
        "Release/HEROES.PFS",
        "Release/ITEMS.PFS")]
    public void TheInstalledGameSetFilesLoadAndWriteAsTheStreamDid()
    {
        (string Relative, string RootClass, string Table, bool Crc)[] files =
        [
            ("Release/Ability.pfs", "AbilityControl", "game", true),
            ("Release/Spells.pfs", "SpellControl", "game", true),
            ("Release/Unitgfx.pfs", "UnitGFXResourceList", "game", true),
            ("Release/Unitres.pfs", "UnitResourceList", "game", true),
            ("Release/HERORES.PFS", "HeroResourceList", "game", true),
            ("Release/ITEMGFX.PFS", "ItemGFXList", "game", true),
            ("Release/FACERES.PFS", "FaceResourceList", "game", true),
            ("Release/TEXT.pfs", "TextControl", "game", true),
            ("Release/comb_res.pfs", "MapObjectResourceList", "tactical", true),
            ("Release/HEROES.PFS", "HeroLibrary", "game", false),
            ("Release/ITEMS.PFS", "ItemLibrary", "game", false),
        ];
        EngineClass[] enlisted = EnlistCopiedClasses();
        GamePack? gameSet = EngineFixture.Engine.GamePack;
        UnitResourceList previous = gameSet.UnitResources;
        UnitResourceList unitResources = new(null) { Holder = EngineFixture.Engine };
        try
        {
            byte[] unitBytes = File.ReadAllBytes(Path.Combine(InstalledSave.Root, "Release", "Unitres.pfs"));
            EngineFixture.Engine.ReadObjectImage(unitBytes[4..^4], objectValue: unitResources, progress: null, classTable: "game");
            gameSet.UnitResources = unitResources;
            WithDestroyingMap(_ =>
            {
                foreach ((string relative, string rootClass, string table, bool crc) in files)
                {
                    byte[] bytes = File.ReadAllBytes(Path.Combine(InstalledSave.Root, relative));
                    byte[] image = crc ? bytes[4..^4] : bytes;
                    int seed = EngineFixture.Engine.Random.Seed;
                    EngineObject viaStream = Blank(rootClass);
                    EngineObject viaTree = Blank(rootClass);
                    try
                    {
                        if (table != "game")
                        {
                            // The tactical resources of comb_res.pfs: the storage streams of the
                            // fixture's engine read class ids in the game table, which does not
                            // hold them. The reference was the original ReadWrite of the resource
                            // list, which read each child through that table and skipped the
                            // unknown ones. It went with issue 185 PE-3-i part 4, so the tree's
                            // image of the loaded list loads back into the same image.
                            BeginLoadPath(seed);
                            EngineFixture.Engine.ReadObjectImage(image, objectValue: viaTree, progress: null, classTable: table);
                            byte[] treeImage = EngineFixture.Engine.WriteObjectImage(viaTree, progress: null, classTable: table);
                            BeginLoadPath(seed);
                            EngineFixture.Engine.ReadObjectImage(treeImage, objectValue: viaStream, progress: null, classTable: table);
                            EqualBytes(treeImage, actual: EngineFixture.Engine.WriteObjectImage(viaStream, progress: null, classTable: table), label: $"{relative} reload");
                            Assert.True(treeImage.Length > 64, userMessage: $"{relative} loads {treeImage.Length} bytes");
                            continue;
                        }

                        BeginLoadPath(seed);
                        ReadWritten(viaStream, image);
                        int streamSeed = EngineFixture.Engine.Random.Seed;
                        BeginLoadPath(seed);
                        EngineFixture.Engine.ReadObjectImage(image, objectValue: viaTree, progress: null, classTable: table);
                        Assert.True(streamSeed == EngineFixture.Engine.Random.Seed, userMessage: $"{relative} ends on seed {EngineFixture.Engine.Random.Seed}, the stream load on {streamSeed}");
                        byte[] written = WrittenImage(viaStream);
                        EqualBytes(written, actual: WrittenImage(viaTree), label: $"{relative} load");
                        EqualBytes(written, actual: EngineFixture.Engine.WriteObjectImage(viaTree, progress: null, classTable: table), label: $"{relative} write");
                        // The ability and spell controls load only the slots of registered
                        // abilities and spells, and a blank control has none.
                        if (rootClass is not ("AbilityControl" or "SpellControl"))
                        {
                            Assert.True(written.Length > 64, userMessage: $"{relative} loads {written.Length} bytes");
                        }
                    }
                    finally
                    {
                        Discard(viaTree);
                        Discard(viaStream);
                    }
                }
            });
        }
        finally
        {
            gameSet.UnitResources = previous;
            unitResources.Dispose();
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
        }
    }

    private static void CopyAlike(string className)
    {
        EngineObject source = Blank(className);
        EngineObject target = Blank(className);
        EngineObject blank = Blank(className);
        try
        {
            SchemaClass classValue = s_schema.Get(className);
            _ = StoredNameBindingTests.Fill(source, classValue: classValue, skip: s_sizes);
            _ = StoredNameBindingTests.Fill(target, classValue: classValue, first: 130, skip: s_sizes);
            // An item sprite with no item removes itself when its item list changes.
            foreach (ItemHexSprite sprite in new[] { source, target, blank }.OfType<ItemHexSprite>())
            {
                PlainItem(itemId: 3, name: "Ring").SetOwner(sprite.Items);
            }
            // A class that refuses its field visit (a sort node) is not a copy case. The object
            // image raises. Copy finishes, because the object write leaves an empty tree when the
            // root fails.
            Exception refused = Record.Exception(() => Image(source));
            if (refused is not null)
            {
                _ = Assert.IsType<NotSupportedException>(refused);
                Discard(source.Copy(EngineFixture.Engine));
                return;
            }
            // A catalog class with no id of its own refuses registry construction, so its copy refuses.
            if (CatalogIdentityTests.CatalogClassesThatRefuse.Contains(source.GetType()))
            {
                _ = Assert.Throws<NotSupportedException>(() => source.Copy(EngineFixture.Engine));
                return;
            }
            SameCopies(source, other: target);
            SameCopies(blank, other: target);
            SameObjectImage(classTable: classValue.Engines.Count == 0 || classValue.Engines.Contains("game") ? "game" : classValue.Engines[0], source: source, className: className);
        }
        finally
        {
            Discard(blank);
            Discard(target);
            Discard(source);
        }
    }

    // Copy, Assign and Compare on the tree against the stream: the copy, the assignment of source
    // into a copy of other and the comparisons with the copy and with other. Each step starts from
    // the same game seed and the same picture seed on both paths, as an image sequence draws on
    // its load, and both paths end on the same seeds.
    private static void SameCopies(EngineObject source, EngineObject other)
    {
        string label = source.GetType().Name;
        int seed = EngineFixture.Engine.Random.Seed;
        int streamSeed = 0;
        int treeSeed = 0;
        EngineObject? viaTree = null;
        EngineObject? viaStream = null;
        try
        {
            bool copied = AlikeOutcome(
                () =>
                {
                    BeginLoadPath(seed);
                    viaStream = StreamCopy(source);
                    streamSeed = EngineFixture.Engine.Random.Seed;
                },
                viaPersist: () =>
                {
                    BeginLoadPath(seed);
                    viaTree = source.Copy(EngineFixture.Engine);
                    treeSeed = EngineFixture.Engine.Random.Seed;
                },
                label: $"{label} copy");
            if (!copied)
            {
                return;
            }

            Assert.Equal(streamSeed, treeSeed);
            SameImages(viaStream!, viaTree!, label: $"{label} copy");
            Assert.Equal(StreamCompare(source, viaTree!), actual: source.Compare(viaTree!, engine: EngineFixture.Engine));
            Assert.Equal(StreamCompare(source, other), actual: source.Compare(other, engine: EngineFixture.Engine));
            Assert.Equal(StreamCompare(other, source), actual: other.Compare(source, engine: EngineFixture.Engine));
            if (AssignOverridden(source.GetType()))
            {
                return;
            }

            Discard(viaTree);
            Discard(viaStream);
            viaTree = null;
            viaStream = null;
            EngineObject stream = viaStream = other.Copy(EngineFixture.Engine);
            EngineObject tree = viaTree = other.Copy(EngineFixture.Engine);
            bool assigned = AlikeOutcome(
                () =>
                {
                    BeginLoadPath(seed);
                    StreamAssign(stream, source);
                    streamSeed = EngineFixture.Engine.Random.Seed;
                },
                viaPersist: () =>
                {
                    BeginLoadPath(seed);
                    tree.Assign(source, engine: EngineFixture.Engine);
                    treeSeed = EngineFixture.Engine.Random.Seed;
                },
                label: $"{label} assign");
            if (!assigned)
            {
                return;
            }

            Assert.Equal(streamSeed, treeSeed);
            SameImages(stream, tree, label: $"{label} assign");
        }
        finally
        {
            Discard(viaTree);
            Discard(viaStream);
        }
    }

    // One load path starts from the same game seed and the same picture seed.
    private static void BeginLoadPath(int seed)
    {
        EngineFixture.Engine.Random.Seed = seed;
        PresentationRandom.SetSeed(seed, emulate: false);
    }

    // The images of two objects, or the same failure of both writes (a sort node refuses to be
    // written).
    private static void SameImages(EngineObject expected, EngineObject actual, string label)
    {
        byte[]? left = null;
        byte[]? right = null;
        if (AlikeOutcome(() => left = Image(expected), viaPersist: () => right = Image(actual), label: label))
        {
            EqualBytes(left, actual: right, label: label);
        }
    }

    // The object image of the game set files: WriteObjectImage writes the stream's image, and
    // ReadObjectImage loads it where the stream load ends.
    private static void SameObjectImage(EngineObject source, string className, string classTable)
    {
        byte[]? expected = null;
        byte[]? actual = null;
        if (!AlikeOutcome(() => expected = WrittenImage(source), viaPersist: () => actual = EngineFixture.Engine.WriteObjectImage(source, progress: null, classTable: classTable), label: $"{className} object image"))
        {
            return;
        }

        EqualBytes(expected, actual: actual, label: $"{className} object image");
        int seed = EngineFixture.Engine.Random.Seed;
        EngineObject viaStream = Blank(className);
        EngineObject viaTree = Blank(className);
        try
        {
            BeginLoadPath(seed);
            ReadWritten(viaStream, image: expected!);
            int streamSeed = EngineFixture.Engine.Random.Seed;
            BeginLoadPath(seed);
            EngineFixture.Engine.ReadObjectImage(expected!, objectValue: viaTree, progress: null, classTable: classTable);
            Assert.Equal(streamSeed, EngineFixture.Engine.Random.Seed);
            EqualBytes(Image(viaStream), actual: Image(viaTree), label: $"{className} object image load");
        }
        finally
        {
            Discard(viaTree);
            Discard(viaStream);
        }
    }

    // Whether a class assigns through an override of its own, which the original also had
    // (PlayerCollection assigns player by player). The base brackets of CustomNode and
    // ObservableNode are part of the stream assignment below.
    private static bool AssignOverridden(Type type)
    {
        Type? declaring = type.GetMethod(nameof(EngineObject.Assign), types: [typeof(EngineObject), typeof(GameEngine)])!.DeclaringType;
        return declaring != typeof(EngineObject) && declaring != typeof(CustomNode) && declaring != typeof(ObservableNode);
    }

    // The stream copy PE-3-h replaced (Engine.pas 2543): WriteEObject, a new object of the class,
    // ReadEObject into it.
    private static EngineObject StreamCopy(EngineObject source)
    {
        byte[] image = WrittenImage(source);
        EngineObject result = source.EngineClass.CreateInstance(null, holder: EngineFixture.Engine);
        ReadWritten(result, image);
        return result;
    }

    // The stream assignment PE-3-h replaced (Engine.pas 2529), with the brackets of the node
    // overrides: ObservableNode calls BeginUpdate and EndUpdate around CustomNode's, which
    // clears the node first.
    private static void StreamAssign(EngineObject target, EngineObject source)
    {
        using ObservableNode.UpdateBatch batch = target is ObservableNode node ? node.BeginUpdate() : default;
        (target as CustomNode)?.Clear();
        ReadWritten(target, image: WrittenImage(source));
    }

    // The stream comparison PE-3-h replaced (Engine.pas 2511): the same class and equal images.
    private static bool StreamCompare(EngineObject left, EngineObject right)
        => left.EngineClass.ClassId == right.EngineClass.ClassId && WrittenImage(left).AsSpan().SequenceEqual(WrittenImage(right));

    // TEngine.WriteEObject: the object at id 0 of the outer table.
    private static byte[] WrittenImage(EngineObject objectValue)
    {
        string table = GameBoundary.PacketClassTable(s_schema.Get(Factory.ClassName(objectValue)));
        return EngineFixture.Engine.WriteObjectImage(objectValue, progress: null, classTable: table);
    }

    // TEngine.ReadEObject.
    private static void ReadWritten(EngineObject objectValue, byte[] image)
    {
        string table = GameBoundary.PacketClassTable(s_schema.Get(Factory.ClassName(objectValue)));
        EngineFixture.Engine.ReadObjectImage(image, objectValue: objectValue, progress: null, classTable: table);
    }

    // The classes whose write touches files beside the scenario set, that need a map the fixture
    // does not give a blank instance, or that are the engine or an abstract node.
    private static readonly HashSet<string> s_copyExceptions =
        ["GameMap", "StrategicMap", "CombatMap", "GamePack", "MapContainer", "MapLevel", "CombatMapLevel", "MapField", "DynamicIsometricHex", "FlagControl", "HeroLibraryManager", "ItemLibraryManager", "GameEngine", "ECustomNode"];

    // The members that size an array the object keeps beside them. A value of their own would
    // write past that array on both paths.
    private static readonly HashSet<string> s_sizes = ["AbilityCount", "Width", "Height"];

    public static TheoryData<string> CopiedClasses()
    {
        SortedSet<string> names = [with(StringComparer.Ordinal)];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            Type type = engineClass.Type;
            if (type.Assembly != typeof(GamePack).Assembly || type.IsAbstract)
            {
                continue;
            }

            if (EngineObject.TreePersistenceRefusal(type) is not null)
            {
                continue;
            }

            if (FormatSchema.Current.Find(engineClass.StorageKey) is null || s_copyExceptions.Contains(engineClass.StorageKey))
            {
                continue;
            }

            _ = names.Add(engineClass.StorageKey);
        }
        TheoryData<string> data = [.. names];

        return data;
    }

    // The game enlists the classes of its screens, the AI and combat when they start, and the
    // fixture engine holds only the classes of the engine's start. Each class id is enlisted once.
    private static EngineClass[] EnlistCopiedClasses()
    {
        Dictionary<int, EngineClass?> table = EngineFixture.Engine.ClassTable;
        Dictionary<int, EngineClass> added = [];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            if (engineClass.Type.Assembly != typeof(GamePack).Assembly)
            {
                continue;
            }

            if (table.ContainsKey(engineClass.ClassId) || added.ContainsKey(engineClass.ClassId))
            {
                continue;
            }

            added[engineClass.ClassId] = engineClass;
        }
        EngineClass[] classes = [.. added.Values];
        EngineFixture.Engine.RegisterEngineClasses(classes);
        return classes;
    }
}
