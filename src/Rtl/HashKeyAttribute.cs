namespace Aow.Rtl;

/// <summary>
/// Marks a type parameter that a hashed collection or a hash call uses as its key (issue 417).
/// The AOW0004 analyzer then checks each type argument given for it, in place of the generic
/// code, so a key whose hash reaches an identity hash is reported where the type is used.
/// </summary>
[AttributeUsage(AttributeTargets.GenericParameter)]
public sealed class HashKeyAttribute : Attribute;
