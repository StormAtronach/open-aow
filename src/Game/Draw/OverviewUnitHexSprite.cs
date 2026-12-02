#nullable disable warnings
// Translated from OverviewUnit.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Draw;

// Troop
public sealed class OverviewUnitHexSprite(CustomNode? owner) : UnitHexSprite(owner)
{
    private bool _holdsPreviewPin;
    private Troop? _troop;

    // OverviewUnit.pas:31
    public override void Dispose()
    {
        SetU(null);
        base.Dispose();
    }

    // OverviewUnit.pas:52
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface) => base.Show(pixelXSurface, pixelYSurface, lockedSurface);

    // OverviewUnit.pas:47
    public override void ShowShadow(int X, int Y, in LockedSurface lockedSurface) => base.ShowShadow(X, Y, lockedSurface);

    // OverviewUnit.pas:37
    public void SetU(Troop? U)
    {
        if (ReferenceEquals(_troop, U))
        {
            if (_troop is not null)
            {
                SetUnitGraphicsResourceIndex(_troop.UnitGraphicsResourceIndex);
            }

            return;
        }

        if (_troop is not null)
        {
            Troop outgoing = _troop;
            bool heldPin = _holdsPreviewPin;
            _holdsPreviewPin = false;
            _troop = null;
            if (outgoing.IsDisposed)
            {
                if (heldPin)
                {
                    outgoing.DropDisposedHolderPin();
                }
            }
            else if (!heldPin || !outgoing.ReleaseHolderPin())
            {
                _ = outgoing.Release();
            }
        }

        if (U is not null)
        {
            _ = U.AddRef();
            _troop = U;
            try
            {
                _holdsPreviewPin = U.AddHolderPin();
                SetUnitGraphicsResourceIndex(U.UnitGraphicsResourceIndex);
            }
            catch
            {
                bool heldPin = _holdsPreviewPin;
                _holdsPreviewPin = false;
                _troop = null;
                if (U.IsDisposed)
                {
                    if (heldPin)
                    {
                        U.DropDisposedHolderPin();
                    }
                }
                else if (!heldPin || !U.ReleaseHolderPin())
                {
                    _ = U.Release();
                }

                throw;
            }
        }
    }
}
