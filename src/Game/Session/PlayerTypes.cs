// Translated from AoWE.pas.
namespace Aow.Game.Session;

/// <summary>A set of <see cref="PlayerType"/> values: bit n is the member of ordinal n, as in the stored Delphi set.</summary>
[Flags, FlagsOf(typeof(PlayerType))]
public enum PlayerTypes : byte
{
    None = 0,
    Human = 1 << 0,
    Cpu1 = 1 << 1,
    Cpu2 = 1 << 2,
    Cpu3 = 1 << 3,
    Independent = 1 << 4,
    Free = 1 << 5,
    Cpu4 = 1 << 6,
    Cpu5 = 1 << 7,
}

/// <summary>The conversions between a single <see cref="PlayerType"/> and its flag in <see cref="PlayerTypes"/>.</summary>
public static class PlayerTypeConversions
{
    extension(PlayerType playerType)
    {
        /// <summary>The flag of the player type. A value outside the members' ordinals has no flag, as it is in no Delphi set.</summary>
        public PlayerTypes ToFlag() => (int)playerType is >= 0 and <= 7 ? (PlayerTypes)(1U << (int)playerType) : PlayerTypes.None;
    }

    extension(PlayerTypes playerTypes)
    {
        /// <summary>The member of a value that holds exactly one member.</summary>
        public PlayerType ToPlayerType() => System.Numerics.BitOperations.IsPow2((uint)playerTypes)
            ? (PlayerType)System.Numerics.BitOperations.TrailingZeroCount((uint)playerTypes)
            : throw new ArgumentOutOfRangeException(paramName: nameof(playerTypes), message: "The value does not hold exactly one member.");
    }
}
