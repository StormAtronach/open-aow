using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 349 pass P1: pins MapField.Ask, AskReference, Visit and Fold against
// SendMapFieldMessage for visiting order, preset-based stop behavior, type filtering,
// family interface virtual/override dispatch, mid-walk list changes, re-entrancy and
// every combine shape the message census lists.
[Collection("Engine")]
[EngineState]
public sealed class MapFieldWalkTests
{
    private delegate void MessageAction(ref MapFieldMessage message);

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
        public int MessageCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public override void MapFieldMessageProc(ref MapFieldMessage message) => MessageCalls++;
    }

    private class BaseReceiverSprite(string name, int priority = 2_130_706_432, MessageAction? onMessage = null) : HexSprite(null!), IWalkReceiver
    {
        public string Name { get; } = name;
        public int WalkCalls { get; protected set; }
        public int MessageCalls { get; private set; }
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

        public override void MapFieldMessageProc(ref MapFieldMessage message)
        {
            MessageCalls++;
            onMessage?.Invoke(ref message);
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

        public override void MapFieldMessageProc(ref MapFieldMessage message)
        {
            MapFieldMessageParameters param = message.Param;
            if (conceals)
            {
                param[0] = 1;
            }

            if (magicShield)
            {
                param[1] = 1;
            }

            if (connectsRoads)
            {
                param[2] = 1;
            }

            if (lastValue is int value)
            {
                param[3] = value;
            }

            message.Param = param;
        }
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
        MessageAction onMessage,
        Action<MapFieldVisit> onOuter,
        Func<MapFieldVisit, int?> onInner) : HexSprite(null!), IWalkReceiver
    {
        public string Name => "";

        public override int GetShowPriority() => priority;

        public void Notify(MapFieldVisit visit) => onOuter(visit);

        public int? AnswerInt(MapFieldVisit visit) => onInner(visit);

        public override void MapFieldMessageProc(ref MapFieldMessage message) => onMessage(ref message);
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

        MapFieldMessage message = default;
        field.SendMapFieldMessage(ref message);

        Assert.Equal(0, visited);
        Assert.Same(field, message.MapField);
    }

    [Fact]
    public void VisitingOrderMatchesSendMapFieldMessageAcrossPrioritiesAndTies()
    {
        MapField field = CreateField();
        List<string> messageLog = [];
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
            BaseReceiverSprite sprite = new(name, priority: priority, onMessage: (ref m) =>
            {
                Assert.Same(field, m.MapField);
                messageLog.Add($"{name}:{m.HexNumber}");
            })
            {
                OnVisit = visit =>
                {
                    Assert.Same(field, visit.Field);
                    walkLog.Add($"{name}:{visit.HexNumber}");
                },
            };
            _ = field.AddHexSprite(sprite, hexNumber: hex);
        }

        MapFieldMessage message = default;
        field.SendMapFieldMessage(ref message);
        field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));

        string[] expected = ["high-first:3", "high-second:5", "mid:4", "low-first:1", "low-second:2"];
        Assert.Equal(expected, messageLog);
        Assert.Equal(expected, walkLog);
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
        Assert.Equal(0, plain.MessageCalls);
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

    [Theory]
    [InlineData(0x1100)]
    [InlineData(0x11)]
    [InlineData(0x1125)]
    public void AskWithMinusOnePresetContinuesOnPresetAndStopsOnRealValueMatchingSendMapFieldMessage(int messageId)
    {
        MapField field = CreateField();
        List<string> messageOrder = [];
        List<string> walkOrder = [];

        // Top sprite writes the sender preset (-1) so both SendMapFieldMessage and Ask continue.
        // Second sprite writes 0 (a valid value distinct from -1) so both stop immediately.
        BaseReceiverSprite first = new("first", priority: 2_130_706_440, onMessage: (ref m) =>
        {
            messageOrder.Add("first");
            m.Result = -1;
        })
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("first");
                return null;
            },
        };
        BaseReceiverSprite second = new("second", priority: 2_130_706_436, onMessage: (ref m) =>
        {
            messageOrder.Add("second");
            m.Result = 0;
        })
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("second");
                return 0;
            },
        };
        BaseReceiverSprite third = new("third", priority: 2_130_706_432, onMessage: (ref m) =>
        {
            messageOrder.Add("third");
            m.Result = 42;
        })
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

        MapFieldMessage message = default;
        message.MessageId = messageId;
        message.Result = -1;
        field.SendMapFieldMessage(ref message);
        int? answer = field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(0, message.Result.Int);
        Assert.Equal(0, answer);
        Assert.Equal(["first", "second"], messageOrder);
        Assert.Equal(["first", "second"], walkOrder);
        Assert.Equal(0, third.WalkCalls);
        Assert.Equal(0, third.MessageCalls);

        // When every receiver writes the preset (-1), both walks reach the end and yield no answer.
        MapField allPresetField = CreateField();
        BaseReceiverSprite presetOnly = new("preset-only", priority: 2_130_706_440, onMessage: (ref m) => m.Result = -1)
        {
            IntAnswer = static _ => null,
        };
        _ = allPresetField.AddHexSprite(presetOnly, hexNumber: 0);

        MapFieldMessage presetMessage = default;
        presetMessage.MessageId = messageId;
        presetMessage.Result = -1;
        allPresetField.SendMapFieldMessage(ref presetMessage);
        int? presetAnswer = allPresetField.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(-1, presetMessage.Result.Int);
        Assert.Null(presetAnswer);
    }

    [Theory]
    [InlineData(0x1126)]
    [InlineData(0x1202)]
    public void AskWithZeroPresetContinuesOnPresetAndStopsOnNonZeroValueMatchingSendMapFieldMessage(int messageId)
    {
        MapField field = CreateField();
        List<string> messageOrder = [];
        List<string> walkOrder = [];

        // Top sprite writes the sender preset (0) so both SendMapFieldMessage and Ask continue.
        // Second sprite writes a non-zero value so both stop immediately.
        BaseReceiverSprite first = new("first", priority: 2_130_706_440, onMessage: (ref m) =>
        {
            messageOrder.Add("first");
            m.Result = 0;
        })
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("first");
                return null;
            },
        };
        BaseReceiverSprite second = new("second", priority: 2_130_706_436, onMessage: (ref m) =>
        {
            messageOrder.Add("second");
            m.Result = 7;
        })
        {
            IntAnswer = _ =>
            {
                walkOrder.Add("second");
                return 7;
            },
        };
        BaseReceiverSprite third = new("third", priority: 2_130_706_432, onMessage: (ref m) =>
        {
            messageOrder.Add("third");
            m.Result = 99;
        })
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

        MapFieldMessage message = default;
        message.MessageId = messageId;
        message.Result = 0;
        field.SendMapFieldMessage(ref message);
        int? answer = field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(7, message.Result.Int);
        Assert.Equal(7, answer);
        Assert.Equal(["first", "second"], messageOrder);
        Assert.Equal(["first", "second"], walkOrder);
        Assert.Equal(0, third.WalkCalls);
        Assert.Equal(0, third.MessageCalls);

        // When every receiver writes 0, both walks finish with no non-preset answer.
        MapField allZeroField = CreateField();
        BaseReceiverSprite zeroOnly = new("zero-only", priority: 2_130_706_440, onMessage: (ref m) => m.Result = 0)
        {
            IntAnswer = static _ => null,
        };
        _ = allZeroField.AddHexSprite(zeroOnly, hexNumber: 0);

        MapFieldMessage zeroMessage = default;
        zeroMessage.MessageId = messageId;
        zeroMessage.Result = 0;
        allZeroField.SendMapFieldMessage(ref zeroMessage);
        int? zeroAnswer = allZeroField.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));

        Assert.Equal(0, zeroMessage.Result.Int);
        Assert.Null(zeroAnswer);
    }

    [Fact]
    public void AskReferenceStopsAtFirstNonNullReferenceAnswerMatchingSendMapFieldMessage()
    {
        MapField field = CreateField();
        string expectedText = "city-result";
        List<string> messageOrder = [];
        List<string> walkOrder = [];

        BaseReceiverSprite first = new("first", priority: 2_130_706_440, onMessage: (ref _) => messageOrder.Add("first"))
        {
            TextAnswer = _ =>
            {
                walkOrder.Add("first");
                return null;
            },
        };
        BaseReceiverSprite second = new("second", priority: 2_130_706_436, onMessage: (ref m) =>
        {
            messageOrder.Add("second");
            m.Result = expectedText;
        })
        {
            TextAnswer = _ =>
            {
                walkOrder.Add("second");
                return expectedText;
            },
        };
        BaseReceiverSprite third = new("third", priority: 2_130_706_432, onMessage: (ref m) =>
        {
            messageOrder.Add("third");
            m.Result = "ignored";
        })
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

        MapFieldMessage message = default;
        field.SendMapFieldMessage(ref message);
        string? answer = field.AskReference<IWalkReceiver, string>(static (receiver, visit) => receiver.AnswerText(visit));

        Assert.Same(expectedText, message.Result.As<string>());
        Assert.Same(expectedText, answer);
        Assert.Equal(messageOrder, walkOrder);
        Assert.Equal(["first", "second"], walkOrder);
        Assert.Equal(0, third.WalkCalls);
    }

    [Fact]
    public void FoldCombinesSumLastWriteAndMixedQueryMatchingSendMapFieldMessage()
    {
        MapField field = CreateField();
        // Three sprites with distinct values: top (10), middle (20), bottom (30).
        (string Name, int Priority, int Value, bool BitwiseOr)[] specs =
        [
            ("top", 2_130_706_440, 10, true),
            ("mid", 2_130_706_436, 20, false),
            ("bottom", 2_130_706_432, 30, true),
        ];

        foreach ((string name, int priority, int value, bool bitwiseOr) in specs)
        {
            BaseReceiverSprite sprite = new(name, priority: priority, onMessage: (ref m) =>
            {
                MapFieldMessageParameters param = m.Param;
                param[0] = param[0].Int + value;
                param[1] = value;
                param[2] = bitwiseOr ? param[2].Int | value : param[2].Int + value;
                m.Param = param;
            })
            {
                IntAnswer = _ => value,
            };
            _ = field.AddHexSprite(sprite, hexNumber: 0);
        }

        MapFieldMessage message = default;
        field.SendMapFieldMessage(ref message);

        // Sum shape (0x1108, 0x1151), last-write-wins shape (0x1101, 0x110E), and mixed
        // query shape (0x110C scanner icon) combined via Fold with static lambdas.
        int sum = field.Fold<BaseReceiverSprite, int>(0, fold: static (total, sprite, visit) => total + (sprite.AnswerInt(visit) ?? 0));
        int? lastWrite = field.Fold<BaseReceiverSprite, int?>(null, fold: static (current, sprite, visit) => sprite.AnswerInt(visit) ?? current);
        int mixedBits = field.Fold<BaseReceiverSprite, int>(0, fold: static (bits, sprite, visit) =>
        {
            int value = sprite.AnswerInt(visit)!.Value;
            return sprite.Name == "mid" ? bits + value : bits | value;
        });

        Assert.Equal(message.Param[0].Int, sum);
        Assert.Equal(60, sum);
        Assert.Equal(message.Param[1].Int, lastWrite);
        Assert.Equal(30, lastWrite);
        Assert.Equal(message.Param[2].Int, mixedBits);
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

        MapFieldMessage message = default;
        field.SendMapFieldMessage(ref message);

        bool conceals = field.Fold<IFieldConditionReceiver, bool>(false, fold: static (any, receiver, visit) => receiver.IsConcealing(visit) || any);
        bool magicShield = field.Fold<IFieldConditionReceiver, bool>(false, fold: static (any, receiver, visit) => receiver.IsMagicShieldActive(visit) || any);
        bool connectsRoads = field.Fold<IFieldConditionReceiver, bool>(false, fold: static (any, receiver, visit) => receiver.ConnectsRoads(visit) || any);
        int? lastValue = field.Fold<IFieldConditionReceiver, int?>(null, fold: static (last, receiver, visit) => receiver.LastValue(visit) ?? last);

        Assert.True(message.Param[0].Int != 0);
        Assert.True(conceals);
        Assert.True(message.Param[1].Int != 0);
        Assert.True(magicShield);
        Assert.True(message.Param[2].Int != 0);
        Assert.True(connectsRoads);
        Assert.Equal(3, writer.BoolCalls);
        Assert.Equal(3, silent.BoolCalls);
        Assert.Equal(17, message.Param[3].Int);
        Assert.Equal(17, lastValue);
    }

    [Fact]
    public void AskWithMutableQueryCombinesMutationAndEarlyStopMatchingSendMapFieldMessage()
    {
        // Mirrors 0x1200 (AI target): receivers inspect and update the shared query, and a
        // receiver that returns a non-null stop flag ends the walk early.
        MapField field = CreateField();
        MutableQuery messageQuery = new();
        MutableQuery walkQuery = new();

        BaseReceiverSprite first = new("first", priority: 2_130_706_440, onMessage: (ref m) =>
        {
            MutableQuery target = m.Param[0].As<MutableQuery>()!;
            target.BestPriority = 5;
            target.Winner = "first";
        })
        {
            IntAnswer = _ =>
            {
                walkQuery.BestPriority = 5;
                walkQuery.Winner = "first";
                return null;
            },
        };
        BaseReceiverSprite stopper = new("stopper", priority: 2_130_706_436, onMessage: (ref m) =>
        {
            MutableQuery target = m.Param[0].As<MutableQuery>()!;
            if (target.BestPriority > 0)
            {
                target.BestPriority = -1;
                target.Winner = "stopper";
                m.Result = 1;
            }
        })
        {
            IntAnswer = _ =>
            {
                if (walkQuery.BestPriority > 0)
                {
                    walkQuery.BestPriority = -1;
                    walkQuery.Winner = "stopper";
                    return 1;
                }

                return null;
            },
        };
        BaseReceiverSprite skipped = new("skipped", priority: 2_130_706_432, onMessage: (ref m) =>
        {
            MutableQuery target = m.Param[0].As<MutableQuery>()!;
            target.BestPriority = 100;
            target.Winner = "skipped";
        })
        {
            IntAnswer = _ =>
            {
                walkQuery.BestPriority = 100;
                walkQuery.Winner = "skipped";
                return null;
            },
        };
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(stopper, hexNumber: 0);
        _ = field.AddHexSprite(skipped, hexNumber: 0);

        MapFieldMessage message = default;
        MapFieldMessageParameters param = message.Param;
        param[0] = messageQuery;
        message.Param = param;
        field.SendMapFieldMessage(ref message);

        bool stopped = field.Ask<IWalkReceiver, bool>(static (receiver, visit) => receiver.AnswerInt(visit) is not null ? true : null) is true;

        Assert.True(stopped);
        Assert.Equal(1, message.Result.Int);
        Assert.Equal(messageQuery.BestPriority, walkQuery.BestPriority);
        Assert.Equal(messageQuery.Winner, walkQuery.Winner);
        Assert.Equal("stopper", walkQuery.Winner);
        Assert.Equal(0, skipped.WalkCalls);
        Assert.Equal(0, skipped.MessageCalls);
    }

    [Fact]
    public void MidWalkSelfAndMultiRemovalMatchSendMapFieldMessage()
    {
        // Top sprite removes both itself and the middle sprite, so Count drops past the next
        // loop index i and the walk skips that index before reaching the bottom sprite.
        static List<string> Run(bool useWalk)
        {
            MapField field = CreateField();
            List<string> log = [];
            BaseReceiverSprite? middle = null;
            BaseReceiverSprite? top = null;

            BaseReceiverSprite bottom = new("bottom", priority: 2_130_706_432, onMessage: (ref _) => log.Add("bottom"))
            {
                OnVisit = _ => log.Add("bottom"),
            };
            middle = new BaseReceiverSprite("middle", priority: 2_130_706_436, onMessage: (ref _) => log.Add("middle"))
            {
                OnVisit = _ => log.Add("middle"),
            };
            top = new BaseReceiverSprite("top", priority: 2_130_706_440, onMessage: (ref m) =>
            {
                log.Add("top");
                _ = field.RemoveHexSprite(top);
                _ = field.RemoveHexSprite(middle);
            })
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

            if (useWalk)
            {
                field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));
            }
            else
            {
                MapFieldMessage message = default;
                field.SendMapFieldMessage(ref message);
            }

            return log;
        }

        List<string> messageLog = Run(useWalk: false);
        List<string> walkLog = Run(useWalk: true);

        Assert.Equal(["top", "bottom"], messageLog);
        Assert.Equal(messageLog, walkLog);
    }

    [Fact]
    public void MidWalkLowerIndexRemovalMatchesSendMapFieldMessage()
    {
        // Removing a lower-index sprite shifts upper sprites down, matching SendMapFieldMessage.
        static List<string> Run(bool useWalk)
        {
            MapField field = CreateField();
            List<string> log = [];
            BaseReceiverSprite bottom = new("bottom", priority: 2_130_706_432, onMessage: (ref _) => log.Add("bottom"))
            {
                OnVisit = _ => log.Add("bottom"),
            };
            BaseReceiverSprite middle = new("middle", priority: 2_130_706_436, onMessage: (ref _) => log.Add("middle"))
            {
                OnVisit = _ => log.Add("middle"),
            };
            bool removed = false;
            BaseReceiverSprite top = new("top", priority: 2_130_706_440, onMessage: (ref m) =>
            {
                log.Add("top");
                if (!removed)
                {
                    removed = true;
                    _ = field.RemoveHexSprite(bottom);
                }
            })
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

            if (useWalk)
            {
                _ = field.Ask<IWalkReceiver, int>(static (receiver, visit) => receiver.AnswerInt(visit));
            }
            else
            {
                MapFieldMessage message = default;
                field.SendMapFieldMessage(ref message);
            }

            return log;
        }

        List<string> messageLog = Run(useWalk: false);
        List<string> walkLog = Run(useWalk: true);

        Assert.Equal(["top", "top", "middle"], messageLog);
        Assert.Equal(messageLog, walkLog);
    }

    [Fact]
    public void MidWalkAdditionReadsInitialCountOnceMatchingSendMapFieldMessage()
    {
        static List<string> Run(bool useWalk)
        {
            MapField field = CreateField();
            List<string> log = [];
            BaseReceiverSprite added = new("added", priority: 2_130_706_450, onMessage: (ref _) => log.Add("added"))
            {
                OnVisit = _ => log.Add("added"),
            };
            BaseReceiverSprite bottom = new("bottom", priority: 2_130_706_432, onMessage: (ref _) => log.Add("bottom"))
            {
                OnVisit = _ => log.Add("bottom"),
            };
            BaseReceiverSprite top = new("top", priority: 2_130_706_440, onMessage: (ref m) =>
            {
                log.Add("top");
                _ = field.AddHexSprite(added, hexNumber: 0);
            })
            {
                OnVisit = visit =>
                {
                    log.Add("top");
                    _ = field.AddHexSprite(added, hexNumber: 0);
                },
            };

            _ = field.AddHexSprite(bottom, hexNumber: 0);
            _ = field.AddHexSprite(top, hexNumber: 0);

            if (useWalk)
            {
                field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));
            }
            else
            {
                MapFieldMessage message = default;
                field.SendMapFieldMessage(ref message);
            }

            return log;
        }

        List<string> messageLog = Run(useWalk: false);
        List<string> walkLog = Run(useWalk: true);

        Assert.Equal(["top", "bottom"], messageLog);
        Assert.Equal(messageLog, walkLog);
    }

    [Fact]
    public void ReentrantWalkRemovingUnvisitedSpriteMatchesSendMapFieldMessage()
    {
        // Wonder 3: outer walk visits top, which starts an inner walk on the same field.
        // During the inner walk, middle is removed before the outer walk reaches it.
        static List<string> Run(bool useWalk)
        {
            MapField field = CreateField();
            List<string> log = [];
            bool enteredInner = false;
            ReentrantSprite? middle = null;

            ReentrantSprite bottom = new(
                priority: 2_130_706_432,
                onMessage: (ref m) =>
                {
                    log.Add(m.MessageId == 2 ? "inner:bottom" : "outer:bottom");
                    if (m.MessageId == 2 && middle is not null)
                    {
                        _ = field.RemoveHexSprite(middle);
                    }
                },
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
                onMessage: (ref m) => log.Add(m.MessageId == 2 ? "inner:middle" : "outer:middle"),
                onOuter: _ => log.Add("outer:middle"),
                onInner: _ =>
                {
                    log.Add("inner:middle");
                    return null;
                });
            ReentrantSprite top = new(
                priority: 2_130_706_440,
                onMessage: (ref m) =>
                {
                    log.Add(m.MessageId == 2 ? "inner:top" : "outer:top");
                    if (!enteredInner)
                    {
                        enteredInner = true;
                        MapFieldMessage inner = default;
                        inner.MessageId = 2;
                        field.SendMapFieldMessage(ref inner);
                    }
                },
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

            if (useWalk)
            {
                field.Visit<IWalkReceiver>(static (receiver, visit) => receiver.Notify(visit));
            }
            else
            {
                MapFieldMessage outer = default;
                outer.MessageId = 1;
                field.SendMapFieldMessage(ref outer);
            }

            return log;
        }

        List<string> messageLog = Run(useWalk: false);
        List<string> walkLog = Run(useWalk: true);

        Assert.Equal(["outer:top", "inner:top", "inner:middle", "inner:bottom", "outer:top", "outer:bottom"], messageLog);
        Assert.Equal(messageLog, walkLog);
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
