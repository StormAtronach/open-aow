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
    public override void ShowShadow(int x, int y, in LockedSurface lockedSurface) => base.ShowShadow(x, y, lockedSurface);

    // OverviewUnit.pas:37
    public void SetU(Troop? troop)
    {
        if (ReferenceEquals(_troop, troop))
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
            bool hadPin = _holdsPreviewPin;
            _holdsPreviewPin = false;
            _troop = null;
            if (outgoing.IsDisposed)
            {
                if (hadPin)
                {
                    outgoing.DropDisposedHolderPin();
                }
            }
            else if (!hadPin || !outgoing.ReleaseHolderPin())
            {
                _ = outgoing.Release();
            }
        }

        if (troop is not null)
        {
            _ = troop.AddRef();
            _troop = troop;
            try
            {
                _holdsPreviewPin = troop.AddHolderPin();
                SetUnitGraphicsResourceIndex(troop.UnitGraphicsResourceIndex);
            }
            catch
            {
                bool hadPin = _holdsPreviewPin;
                _holdsPreviewPin = false;
                _troop = null;
                if (troop.IsDisposed)
                {
                    if (hadPin)
                    {
                        troop.DropDisposedHolderPin();
                    }
                }
                else if (!hadPin || !troop.ReleaseHolderPin())
                {
                    _ = troop.Release();
                }

                throw;
            }
        }
    }
}
