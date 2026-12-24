// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Session;

using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities;

// SpherePicksMax. Spheres
public class Leader(CustomNode? owner) : Hero(owner)
{

    public new const int ClassId = 131_634;

    public int SpherePicksMax { get; private set; } = 5;

    private readonly List<byte> _spheres = [];

    // The stored default of _spheres, 0 from the constructor.
    private byte _spheresDefault;

    // Hero.PAS:2766
    public override void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        // The original tested the global map. This tests the map of the engine the leader reaches, and a
        // leader that reaches no engine takes the original's branch for no map.
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && strategicMap.Players.FindPlayer(Player) is not null && this == strategicMap.Players.GetPlayers(Player).Leader)
        {
            strategicMap.Players.GetPlayers(Player).SetLeader(null);
        }

        base.Dispose();
    }

    // Hero.PAS:2891
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        SpherePicksMax = CountDomain.RequireLoaded(
            persister,
            field: "SpherePicksMax",
            value: persister.Byte("SpherePicksMax", value: SpherePicksMax.TruncateToByte(), fallback: 5),
            minimum: CountDomain.ByteMinimum,
            maximum: CountDomain.ByteMaximum,
            objectName: "Leader");
        _spheresDefault = persister.ByteList(name: "Spheres", list: _spheres, defaultValue: _spheresDefault);
    }

    // Hero.PAS:2845. A leader takes the sphere picks of the new map, keeps its player's race or
    // takes the hero resource of it, and goes when its player is gone.
    public override void PlayersChangedAfterChildren()
    {
        base.PlayersChangedAfterChildren();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        SetSpherePicksMax(strategicMap.SphereCount);
        if (strategicMap.Players.GetCount() > PlayerIdExtensions.ToOriginal(Player))
        {
            // { reload FPlayer }
            if (strategicMap.Players.GetPlayers((sbyte)(byte)PlayerIdExtensions.ToOriginal(Player)).PlayerRace != Race)
            {
                Player player = strategicMap.Players.GetPlayers(Player);
                SetHeroResourceIndex(GetEngine().GamePack.HeroResources.Find(player.PlayerRace, heroType: HeroType.HeroLeader));
                Changed();
            }
        }
        else
        {
            Dispose();
        }
    }

    // Hero.PAS:2960
    public override void EditDrop(EditorDrop drop)
    {
        MapContainer map = drop.Map;
        int mapLevel = drop.Level;
        HexGeometry.PixelToHex(drop.PixelX, vertical: drop.PixelY, out int x, out int y);
        bool isPlaced = x >= 0 && y >= 0 && x < map.Width && y < map.Height && Place(x, y, L: mapLevel, Player, mode: UnitPlaceModes.None) is not null;

        drop.IsPlaced = isPlaced;
    }

    // Hero.PAS:2774
    public override void Changed()
    {
        base.Changed();
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && !strategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            strategicMap.OnLeaderChanged(this);
        }
    }

    // Hero.PAS:2975
    public override int GetUpkeep() => 0;

    // Hero.PAS:2886
    public override int GetPowerGeneration() => GetAbilityEnabled(AbilityId.SpellCasting) ? (GetAbilityLevel(AbilityId.SpellCasting) * 5) + 5 : 0;

    // Hero.PAS:2908
    public override void SetPlayer(PlayerId? player)
    {
        ThrowIfDisposed();
        if (player != Player)
        {
            if (Player != PlayerId.Independent)
            {
                SetOwner(null);
                Changed();
            }
            else
            {
                base.SetPlayer(player);
            }
        }
    }

    // Hero.PAS:2784
    public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 90;

    // Hero.PAS:2921
    public override bool CanActivate()
    {
        bool result = base.CanActivate();
        if (result)
        {
            Leader? leader = GetEngine().StrategicMap.Players.GetPlayers(Player).Leader;
            if (leader is not null && !CompatibleHero(leader))
            {
                return false;
            }
        }

        return result;
    }

    // Hero.PAS:2932
    public override void Activate()
    {
        ThrowIfDisposed();
        ThrowIfRetired();
        LibraryId = -1;
        if (Player == PlayerId.Independent)
        {
            Player = PlayerId.FromOriginal((sbyte)GetEngine().StrategicMap.Players.RaceToPlayer(Race));
        }

        base.Activate();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.FindPlayer(Player) is not null)
        {
            Leader? leader = strategicMap.Players.GetPlayers(Player).Leader;
            if (leader != this)
            {
                if (leader is not null && leader.Owner is not null)
                {
                    try
                    {
                        throw new InvalidOperationException("Double leader used");
                    }
                    catch (Exception error)
                    {
                        HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                    }
                }

                // { Original silently swallows this duplicate-leader exception. }
                GetEngine().StrategicMap.Players.GetPlayers(Player).SetLeader(this);
                Changed();
            }
            else
            {
                Changed();
            }
        }
        else
        {
            using (PinOperation())
            {
                // The hold covers the detach and the unregister. Retire runs before this hold
                // is released, so a leader whose only remaining holder is this hold does not
                // dispose before Retire. Release no longer ends the troop. The catch retires a
                // leader with no live holder, and the last open pin disposes it. Every other
                // throw leaves the leader where it stands. After Retire the hold no longer counts.
                _ = AddRef();
                try
                {
                    SetOwner(null);
                    strategicMap.HeroControl.UnregisterHero(this);
                }
                catch
                {
                    if (!IsRetired && !IsDisposed)
                    {
                        _ = Release();
                        if (Registered && strategicMap.HeroControl is { } control)
                        {
                            try
                            {
                                control.UnregisterHero(this);
                            }
                            catch
                            {
                                Registered = false;
                            }
                        }

                        if (!HeroList.HasLiveHolder(this, listBeingCleared: null))
                        {
                            RetireForLeavePlay();
                        }
                    }

                    throw;
                }

                if (CanRetire)
                {
                    Retire();
                }
                else
                {
                    _ = Release();
                }
            }
        }
    }

    // Hero.PAS:2957
    public override void Deactivate() => base.Deactivate();

    // Hero.PAS:2972
    public override (bool Allowed, string Reason) CanDisband() => (false, "");

    // Hero.PAS:2915
    public override void Killed()
    {
        ThrowIfDisposed();
        if (UnitStatus.Contains(UnitStatuses.Activated) && GetEngine().StrategicMap.Combat is null)
        {
            GetEngine().StrategicMap.GameOver(Player, status: GameOverStatus.Lost);
        }

        base.Killed();
    }

    // Hero.PAS:2787
    public override string GetNickname()
    {
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        return strategicMap is not null ? strategicMap.GameType != GameType.Campaign ? "" : Nickname : "";
    }

    // Hero.PAS:2795
    public override void SetNickname(string value)
    {
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && strategicMap.GameType == GameType.Campaign)
        {
            base.SetNickname(value);
        }
    }

    // Hero.PAS:2901
    public override void SetHeroResourceIndex(int value)
    {
        base.SetHeroResourceIndex(value);
        if (HeroResourceOrNull is not null && FindEngine()?.StrategicMapOrNull is not null && GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            HeroName = HeroResource.Name;
        }
    }

    // Hero.PAS:2800
    public int GetSpherePicks(MagicSphere sphere)
    {
        int result;
        if (sphere != MagicSphere.Cosmos)
        {
            result = 0;
            for (int i = _spheres.Count - 1; i >= 0; i--)
            {
                if (_spheres[i] == (byte)sphere)
                {
                    result = CountDomain.FitByte(result + 1);
                }
            }
        }
        else
        {
            return 4;
        }

        return result;
    }

    // Hero.PAS:2812
    public MagicSphere GetSpheres(int index) => (MagicSphere)_spheres[index];

    // Hero.PAS:2815
    public int SphereCount => _spheres.Count;

    // Hero.PAS:2818
    public void SetSpherePicksMax(int maximum)
    {
        SpherePicksMax = CountDomain.FitByte(maximum);
        while (_spheres.Count > SpherePicksMax)
        {
            _spheres.RemoveAt(_spheres.Count - 1);
        }
    }

    // Hero.PAS:2824
    public bool CanAddSphere(MagicSphere sphere) => _spheres.Count < SpherePicksMax && sphere != MagicSphere.Cosmos && (!GetEngine().Demo || GetSpherePicks(sphere) < 2) && GetSpherePicks(sphere) != 4 && (sphere != MagicSphere.Fire || GetSpherePicks(MagicSphere.Water) == 0) && (sphere != MagicSphere.Water || GetSpherePicks(MagicSphere.Fire) == 0) && (sphere != MagicSphere.Life || GetSpherePicks(MagicSphere.Death) == 0) && (sphere != MagicSphere.Death || GetSpherePicks(MagicSphere.Life) == 0) && (sphere != MagicSphere.Earth || GetSpherePicks(MagicSphere.Air) == 0) && (sphere != MagicSphere.Air || GetSpherePicks(MagicSphere.Earth) == 0);

    // Hero.PAS:2842
    public bool AddSphere(MagicSphere sphere)
    {
        bool result = CanAddSphere(sphere);
        if (result)
        {
            _spheres.Add((byte)sphere);
        }

        return result;
    }

    // Hero.PAS:2863
    public bool DeleteSphereIndex(int index)
    {
        if (index >= 0 && index < _spheres.Count)
        {
            _spheres.RemoveAt(index);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:2870
    public bool DeleteSphere(MagicSphere sphere)
    {
        int index = _spheres.FindLastIndex(sphere, match: static (sought, stored) => stored == (byte)sought);
        if (index >= 0)
        {
            _spheres.RemoveAt(index);
            return true;
        }

        return false;
    }

    // Hero.PAS:2883
    public void ClearSpheres() => _spheres.Clear();

}
