using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 349 pass P1: pins MapField.Ask, AskReference, Visit and Fold against the results of the
// original SendMapFieldMessage dispatch for visiting order, stop behavior, type filtering,
// family interface virtual/override dispatch, mid-walk list changes, re-entrancy and
// every combine shape the message census lists.
[Collection("Engine")]
[EngineState]
public sealed class MapFieldWalkTests
{
    private interface IWalkReceiver
    {
        string Name { get; }

        int? AnswerInt(MapFieldVisit visit) => null;

        string? AnswerText(MapFieldVisit visit) => null;

        void Notify(MapFieldVisit visit) { }
    }

    private interface IFieldConditionReceiver
    {
        bool IsConcealing(MapFieldVisit visit) => false;

        bool IsMagicShieldActive(MapFieldVisit visit) => false;

        bool ConnectsRoads(MapFieldVisit visit) => false;

        int? LastValue(MapFieldVisit visit) => null;
    }

    private interface ISplitFamily
    {
        int? MemberA(MapFieldVisit visit) => null;

        int? MemberB(MapFieldVisit visit) => null;
    }

    private sealed class PlainSprite(int priority = 2_130_706_432) : HexSprite(null!)
    {
        public override int GetShowPriority() => priority;
    }

    private class BaseReceiverSprite(string name, int priority = 2_130_706_432) : HexSprite(null!), IWalkReceiver
    {
        public string Name { get; } = name;
        public int WalkCalls { get; protected set; }
        public Func<MapFieldVisit, int?>? IntAnswer { get; init; }
        public Func<MapFieldVisit, string?>? TextAnswer { get; init; }
        public Action<MapFieldVisit>? OnVisit { get; init; }

        public override int GetShowPriority() => priority;

        public virtual int VirtualContribution(MapFieldVisit visit)
        {
            WalkCalls++;
            OnVisit?.Invoke(visit);
            return 1;
        }

        public virtual int? AnswerInt(MapFieldVisit visit)
        {
            WalkCalls++;
            OnVisit?.Invoke(visit);
            return IntAnswer?.Invoke(visit);
        }

        public virtual string? AnswerText(MapFieldVisit visit)
        {
            WalkCalls++;
            OnVisit?.Invoke(visit);
            return TextAnswer?.Invoke(visit);
        }

        public virtual void Notify(MapFieldVisit visit)
        {
            WalkCalls++;
            OnVisit?.Invoke(visit);
        }
    }

    private sealed class DerivedReceiverSprite(string name, int bonus, int priority = 2_130_706_432) : BaseReceiverSprite(name, priority: priority)
    {
        public override int VirtualContribution(MapFieldVisit visit)
        {
            WalkCalls++;
            OnVisit?.Invoke(visit);
            return bonus;
        }
    }

    private sealed class ConditionSprite(
        int priority,
        bool conceals,
        bool magicShield,
        bool connectsRoads,
        int? lastValue) : HexSprite(null!), IFieldConditionReceiver
    {
        public int BoolCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public bool IsConcealing(MapFieldVisit visit)
        {
            BoolCalls++;
            return conceals;
        }

        public bool IsMagicShieldActive(MapFieldVisit visit)
        {
            BoolCalls++;
            return magicShield;
        }

        public bool ConnectsRoads(MapFieldVisit visit)
        {
            BoolCalls++;
            return connectsRoads;
        }

        public int? LastValue(MapFieldVisit visit) => lastValue;
    }

    // Opus 2 shape: topmost implementer declares every family member public virtual so derived
    // types override individual members and calls through the interface never drop to defaults.
    private class SplitBaseSprite(int priority, int baseAnswer) : HexSprite(null!), ISplitFamily
    {
        public override int GetShowPriority() => priority;

        public virtual int? MemberA(MapFieldVisit visit) => baseAnswer;

        public virtual int? MemberB(MapFieldVisit visit) => null;
    }

    private sealed class SplitDerivedSprite(int priority, int baseAnswer, int derivedAnswer) : SplitBaseSprite(priority, baseAnswer: baseAnswer)
    {
        public override int? MemberB(MapFieldVisit visit) => derivedAnswer;
    }

    private sealed class ReentrantSprite(
        int priority,
        Action<MapFieldVisit> onOuter,
        Func<MapFieldVisit, int?> onInner) : HexSprite(null!), IWalkReceiver
    {
        public string Name => "";

        public override int GetShowPriority() => priority;

        public void Notify(MapFieldVisit visit) => onOuter(visit);

        public int? AnswerInt(MapFieldVisit visit) => onInner(visit);
    }

    private sealed class MutableQuery
    {
        public int Bits { get; set; }
        public int BestPriority { get; set; }
        public string? Winner { get; set; }
    }

    private static MapField CreateField() => new(null) { Holder = EngineFixture.Engine };

    [Fact]
    public void EmptyFieldReturnsNullAndVisitsNothing()
    {
        MapField field = CreateField();
        int visited = 0;

        Assert.Null(field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit)));
        Assert.Null(field.AskReference<IWalkReceiver, string>(static (receiver, visit) => receiver.AnswerText(visit)));
        Assert.Equal(5, field.Fold<IWalkReceiver, int>(5, fold: static (sum, receiver, visit) => sum + (receiver.AnswerInt(visit) ?? 0)));
        field.Visit<IWalkReceiver>((_, _) => visited++);

        Assert.Equal(0, visited);
    }

    [Fact]
    public void VisitingOrderFollowsPrioritiesAndTies()
    {
        MapField field = CreateField();
        List<string> walkLog = [];

        // Higher priority sits at a higher index and runs first. On equal priority, AddHexSprite
        // inserts newer sprites at lower indexes, so earlier-added sprites run first.
        (string Name, int Priority, int Hex)[] specs =
        [
            ("low-first", 2_130_706_432, 1),
            ("low-second", 2_130_706_432, 2),
            ("high-first", 2_130_706_440, 3),
            ("mid", 2_130_706_436, 4),
            ("high-second", 2_130_706_440, 5),
        ];

        foreach ((string name, int priority, int hex) in specs)
        {
            BaseReceiverSprite sprite = new(name, priority: priority)
            {
                OnVisit = visit =>
                {
                    Assert.Same(field, visit.Field);
                    walkLog.Add($"{name}:{visit.HexNumber}");
                },
            };
            _ = field.AddHexSprite(sprite, hexNumber: hex);
        }

        field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));

        Assert.Equal(["high-first:3", "high-second:5", "mid:4", "low-first:1", "low-second:2"], walkLog);
    }

    [Fact]
    public void WalkFiltersByInterfaceAndByBaseClass()
    {
        MapField field = CreateField();
        PlainSprite plain = new(priority: 2_130_706_440);
        BaseReceiverSprite baseSprite = new("base", priority: 2_130_706_435);
        DerivedReceiverSprite derived = new("derived", bonus: 7, priority: 2_130_706_432);
        _ = field.AddHexSprite(plain, hexNumber: 0);
        _ = field.AddHexSprite(baseSprite, hexNumber: 1);
        _ = field.AddHexSprite(derived, hexNumber: 2);

        List<string> interfaceNames = [];
        field.Visit<IWalkReceiver>((receiver, visit) => interfaceNames.Add($"{receiver.Name}:{visit.HexNumber}"));

        int sum = field.Fold<BaseReceiverSprite, int>(0, fold: static (total, sprite, visit) => total + sprite.VirtualContribution(visit));
        int? derivedOnly = field.Ask<DerivedReceiverSprite, int>(static (sprite, visit) => sprite.VirtualContribution(visit));

        Assert.Equal(["base:1", "derived:2"], interfaceNames);
        Assert.Equal(8, sum);
        Assert.Equal(7, derivedOnly);
    }

    [Fact]
    public void FamilyInterfaceWalkCallsBaseVirtualAndDerivedOverride()
    {
        MapField field = CreateField();
        SplitBaseSprite baseSprite = new(priority: 2_130_706_440, baseAnswer: 11);
        SplitDerivedSprite derivedSprite = new(priority: 2_130_706_432, baseAnswer: 13, derivedAnswer: 22);
        _ = field.AddHexSprite(baseSprite, hexNumber: 0);
        _ = field.AddHexSprite(derivedSprite, hexNumber: 0);

        int? firstA = field.Ask<ISplitFamily, int>(static (receiver, visit) => receiver.MemberA(visit));
        int? firstB = field.Ask<ISplitFamily, int>(static (receiver, visit) => receiver.MemberB(visit));
        int sumA = field.Fold<ISplitFamily, int>(0, fold: static (sum, receiver, visit) => sum + (receiver.MemberA(visit) ?? 0));
        int sumB = field.Fold<ISplitFamily, int>(0, fold: static (sum, receiver, visit) => sum + (receiver.MemberB(visit) ?? 0));

        Assert.Equal(11, firstA);
        Assert.Equal(22, firstB);
        Assert.Equal(24, sumA);
        Assert.Equal(22, sumB);
    }

    // The original dispatch continued past a receiver that did not answer and stopped at the first
    // answer, even an answer of 0. A field of receivers that all pass has no answer.
    [Fact]
    public void AskContinuesPastNullAnswersAndStopsOnTheFirstValueEvenZero()
    {
        MapField field = CreateField();
        List<string> walkOrder = [];

        BaseReceiverSprite first = new("first", priority: 2_130_706_440)
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("first");
                return null;
            },
        };
        BaseReceiverSprite second = new("second", priority: 2_130_706_436)
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("second");
                return 0;
            },
        };
        BaseReceiverSprite third = new("third", priority: 2_130_706_432)
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("third");
                return 42;
            },
        };
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(second, hexNumber: 0);
        _ = field.AddHexSprite(third, hexNumber: 0);

        int? answer = field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(0, answer);
        Assert.Equal(["first", "second"], walkOrder);
        Assert.Equal(0, third.WalkCalls);

        // When every receiver passes, the walk reaches the end and yields no answer.
        MapField allPassField = CreateField();
        BaseReceiverSprite passOnly = new("pass-only", priority: 2_130_706_440)
        {
            IntAnswer = static _ => null,
        };
        _ = allPassField.AddHexSprite(passOnly, hexNumber: 0);

        Assert.Null(allPassField.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit)));
    }

    [Fact]
    public void AskStopsOnTheFirstNonZeroValue()
    {
        MapField field = CreateField();
        List<string> walkOrder = [];

        BaseReceiverSprite first = new("first", priority: 2_130_706_440)
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("first");
                return null;
            },
        };
        BaseReceiverSprite second = new("second", priority: 2_130_706_436)
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("second");
                return 7;
            },
        };
        BaseReceiverSprite third = new("third", priority: 2_130_706_432)
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("third");
                return 99;
            },
        };
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(second, hexNumber: 0);
        _ = field.AddHexSprite(third, hexNumber: 0);

        int? answer = field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(7, answer);
        Assert.Equal(["first", "second"], walkOrder);
        Assert.Equal(0, third.WalkCalls);
    }

    [Fact]
    public void AskReferenceStopsAtFirstNonNullReferenceAnswer()
    {
        MapField field = CreateField();
        string expectedText = "city-result";
        List<string> walkOrder = [];

        BaseReceiverSprite first = new("first", priority: 2_130_706_440)
        {
            TextAnswer = _ =>
            {
                walkOrder.Add("first");
                return null;
            },
        };
        BaseReceiverSprite second = new("second", priority: 2_130_706_436)
        {
            TextAnswer = _ =>
            {
                walkOrder.Add("second");
                return expectedText;
            },
        };
        BaseReceiverSprite third = new("third", priority: 2_130_706_432)
        {
            TextAnswer = _ =>
            {
                walkOrder.Add("third");
                return "ignored";
            },
        };
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(second, hexNumber: 0);
        _ = field.AddHexSprite(third, hexNumber: 0);

        string? answer = field.AskReference<IWalkReceiver, string>(static (receiver, visit) => receiver.AnswerText(visit));

        Assert.Same(expectedText, answer);
        Assert.Equal(["first", "second"], walkOrder);
        Assert.Equal(0, third.WalkCalls);
    }

    [Fact]
    public void FoldCombinesSumLastWriteAndMixedQuery()
    {
        MapField field = CreateField();
        // Three sprites with distinct values: top (10), middle (20), bottom (30).
        (string Name, int Priority, int Value)[] specs =
        [
            ("top", 2_130_706_440, 10),
            ("mid", 2_130_706_436, 20),
            ("bottom", 2_130_706_432, 30),
        ];

        foreach ((string name, int priority, int value) in specs)
        {
            BaseReceiverSprite sprite = new(name, priority: priority)
            {
                IntAnswer = _ => value,
            };
            _ = field.AddHexSprite(sprite, hexNumber: 0);
        }

        // Sum shape (0x1108, 0x1151), last-write-wins shape (0x1101, 0x110E), and mixed
        // query shape (0x110C scanner icon) combined via Fold with static lambdas.
        int sum = field.Fold<BaseReceiverSprite, int>(0, fold: static (total, sprite, visit) => total + (sprite.AnswerInt(visit) ?? 0));
        int? lastWrite = field.Fold<BaseReceiverSprite, int?>(null, fold: static (current, sprite, visit) => sprite.AnswerInt(visit) ?? current);
        int mixedBits = field.Fold<BaseReceiverSprite, int>(0, fold: static (bits, sprite, visit) =>
        {
            int value = sprite.AnswerInt(visit)!.Value;
            return sprite.Name == "mid" ? bits + value : bits | value;
        });

        Assert.Equal(60, sum);
        Assert.Equal(30, lastWrite);
        Assert.Equal((10 + 20) | 30, mixedBits);
    }

    [Fact]
    public void FoldPreservesEarlierWriteWhenLowerReceiverDoesNotWrite()
    {
        // Opus 5: higher-index sprite writes (concealing, magic shield, road connection, and
        // last-write value 17), followed by a lower-index sprite that does not write.
        MapField field = CreateField();
        ConditionSprite writer = new(priority: 2_130_706_440, conceals: true, magicShield: true, connectsRoads: true, lastValue: 17);
        ConditionSprite silent = new(priority: 2_130_706_432, conceals: false, magicShield: false, connectsRoads: false, lastValue: null);
        _ = field.AddHexSprite(silent, hexNumber: 0);
        _ = field.AddHexSprite(writer, hexNumber: 0);

        bool conceals = field.Fold<IFieldConditionReceiver, bool>(false, fold: static (any, receiver, visit) => receiver.IsConcealing(visit) || any);
        bool magicShield = field.Fold<IFieldConditionReceiver, bool>(false, fold: static (any, receiver, visit) => receiver.IsMagicShieldActive(visit) || any);
        bool connectsRoads = field.Fold<IFieldConditionReceiver, bool>(false, fold: static (any, receiver, visit) => receiver.ConnectsRoads(visit) || any);
        int? lastValue = field.Fold<IFieldConditionReceiver, int?>(null, fold: static (last, receiver, visit) => receiver.LastValue(visit) ?? last);

        Assert.True(conceals);
        Assert.True(magicShield);
        Assert.True(connectsRoads);
        Assert.Equal(3, writer.BoolCalls);
        Assert.Equal(3, silent.BoolCalls);
        Assert.Equal(17, lastValue);
    }

    [Fact]
    public void AskWithMutableQueryCombinesMutationAndEarlyStop()
    {
        // Mirrors 0x1200 (AI target): receivers inspect and update the shared query, and a
        // receiver that returns a non-null stop flag ends the walk early.
        MapField field = CreateField();
        MutableQuery query = new();

        BaseReceiverSprite first = new("first", priority: 2_130_706_440)
        {
            IntAnswer = _ =>
            {
                query.BestPriority = 5;
                query.Winner = "first";
                return null;
            },
        };
        BaseReceiverSprite stopper = new("stopper", priority: 2_130_706_436)
        {
            IntAnswer = _ =>
            {
                if (query.BestPriority > 0)
                {
                    query.BestPriority = -1;
                    query.Winner = "stopper";
                    return 1;
                }

                return null;
            },
        };
        BaseReceiverSprite skipped = new("skipped", priority: 2_130_706_432)
        {
            IntAnswer = _ =>
            {
                query.BestPriority = 100;
                query.Winner = "skipped";
                return null;
            },
        };
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(stopper, hexNumber: 0);
        _ = field.AddHexSprite(skipped, hexNumber: 0);

        bool stopped = field.Ask<IWalkReceiver, bool>(static (receiver, visit) => receiver.AnswerInt(visit) is not null ? true : null) is true;

        Assert.True(stopped);
        Assert.Equal(-1, query.BestPriority);
        Assert.Equal("stopper", query.Winner);
        Assert.Equal(0, skipped.WalkCalls);
    }

    [Fact]
    public void MidWalkSelfAndMultiRemovalSkipsTheIndexPastTheCount()
    {
        // Top sprite removes both itself and the middle sprite, so Count drops past the next
        // loop index i and the walk skips that index before reaching the bottom sprite.
        MapField field = CreateField();
        List<string> log = [];
        BaseReceiverSprite? middle = null;
        BaseReceiverSprite? top = null;

        BaseReceiverSprite bottom = new("bottom", priority: 2_130_706_432)
        {
            OnVisit = _ => log.Add("bottom"),
        };
        middle = new BaseReceiverSprite("middle", priority: 2_130_706_436)
        {
            OnVisit = _ => log.Add("middle"),
        };
        top = new BaseReceiverSprite("top", priority: 2_130_706_440)
        {
            OnVisit = visit =>
            {
                log.Add("top");
                _ = field.RemoveHexSprite(top);
                _ = field.RemoveHexSprite(middle);
            },
        };

        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(middle, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));

        Assert.Equal(["top", "bottom"], log);
    }

    [Fact]
    public void MidWalkLowerIndexRemovalShiftsUpperSpritesDown()
    {
        // Removing a lower-index sprite shifts upper sprites down, as the original dispatch did.
        MapField field = CreateField();
        List<string> log = [];
        BaseReceiverSprite bottom = new("bottom", priority: 2_130_706_432)
        {
            OnVisit = _ => log.Add("bottom"),
        };
        BaseReceiverSprite middle = new("middle", priority: 2_130_706_436)
        {
            OnVisit = _ => log.Add("middle"),
        };
        bool removed = false;
        BaseReceiverSprite top = new("top", priority: 2_130_706_440)
        {
            OnVisit = visit =>
            {
                log.Add("top");
                if (!removed)
                {
                    removed = true;
                    _ = field.RemoveHexSprite(bottom);
                }
            },
        };

        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(middle, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        _ = field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(["top", "top", "middle"], log);
    }

    [Fact]
    public void MidWalkAdditionReadsInitialCountOnce()
    {
        MapField field = CreateField();
        List<string> log = [];
        BaseReceiverSprite added = new("added", priority: 2_130_706_450)
        {
            OnVisit = _ => log.Add("added"),
        };
        BaseReceiverSprite bottom = new("bottom", priority: 2_130_706_432)
        {
            OnVisit = _ => log.Add("bottom"),
        };
        BaseReceiverSprite top = new("top", priority: 2_130_706_440)
        {
            OnVisit = visit =>
            {
                log.Add("top");
                _ = field.AddHexSprite(added, hexNumber: 0);
            },
        };

        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));

        Assert.Equal(["top", "bottom"], log);
    }

    [Fact]
    public void ReentrantWalkRemovingUnvisitedSpriteSkipsItInTheOuterWalk()
    {
        // Wonder 3: outer walk visits top, which starts an inner walk on the same field.
        // During the inner walk, middle is removed before the outer walk reaches it.
        MapField field = CreateField();
        List<string> log = [];
        bool enteredInner = false;
        ReentrantSprite? middle = null;

        ReentrantSprite bottom = new(
            priority: 2_130_706_432,
            onOuter: _ => log.Add("outer:bottom"),
            onInner: visit =>
            {
                log.Add("inner:bottom");
                if (middle is not null)
                {
                    _ = field.RemoveHexSprite(middle);
                }

                return null;
            });
        middle = new ReentrantSprite(
            priority: 2_130_706_436,
            onOuter: _ => log.Add("outer:middle"),
            onInner: _ =>
            {
                log.Add("inner:middle");
                return null;
            });
        ReentrantSprite top = new(
            priority: 2_130_706_440,
            onOuter: visit =>
            {
                log.Add("outer:top");
                if (!enteredInner)
                {
                    enteredInner = true;
                    _ = field.Ask<IWalkReceiver, int>(static (receiver, innerVisit) => receiver.AnswerInt(innerVisit));
                }
            },
            onInner: _ =>
            {
                log.Add("inner:top");
                return null;
            });

        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(middle, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));

        Assert.Equal(["outer:top", "inner:top", "inner:middle", "inner:bottom", "outer:top", "outer:bottom"], log);
    }

    [Fact]
    public void NullDelegateThrowsArgumentNullException()
    {
        MapField field = CreateField();

        _ = Assert.Throws<ArgumentNullException>(() => field.Ask<IWalkReceiver, int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => field.AskReference<IWalkReceiver, string>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => field.Visit<IWalkReceiver>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => field.Fold<IWalkReceiver, int>(0, fold: null!));
    }
}
