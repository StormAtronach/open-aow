namespace Aow.Engine.Nodes;

/// <summary>
/// An object whose <c>Release</c> lowers a count that starts at 1 and frees the object at 0.
/// A type whose <c>Release</c> throws <see cref="NotSupportedException"/> does not implement this.
/// </summary>
public interface IRefCounted
{
    int Release();
}
