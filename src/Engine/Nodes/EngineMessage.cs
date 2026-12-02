// Translated from Engine.pas.
using Aow.Engine.Buffers;

using Aow.Rtl;

namespace Aow.Engine.Nodes;

public struct EngineMessage
{
    public int MessageId { get; set; }
    public EngineObject Sender { get; set; }

    public EngineMessageParameters Param { get; set; }

    public MsgArg Payload { get; set; }

    public Array4<int> Data { get; set; }

    public int Result { get; set; }

    internal static void InitializeMessage(out EngineMessage message, int messageId, EngineObject sender)
    {
        message = default;
        message.MessageId = messageId;
        message.Sender = sender;
        message.Result = -1;
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("EngineMessage does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("EngineMessage does not support identity hashing on the game thread (issue 417).");
}
