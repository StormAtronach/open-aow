// Translated from HSEngine.pas.
using Aow.Engine;

using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Game.World.Map;

// FWidth, FHeight, FLevelCount, FMap, FEngine. The levels of a map (the children, TMapLevel)
public partial class MapContainer(CustomNode? owner) : OwningNode(owner), IChildList<MapLevel>, IOwned<GameMap>, IOwnedSink<GameMap>, IEngineAttachment
{
    // The level in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a level, so the cast never fails.
    public MapLevel this[int index] => GetChild<MapLevel>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is MapLevel;

    int IChildSink<MapLevel>.AddChild(MapLevel child) => AddChild(child);

    // The map the container belongs to. AcceptsOwner admits only a map, so the cast never fails.
    public new GameMap Owner => GetOwner<GameMap>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is GameMap;

    void IOwnedSink<GameMap>.SetOwner(GameMap owner) => SetOwner(owner);

    // HSEngine.pas:3208
    public new const int ClassId = 65_795;
    private GameEngine? _engine;

    // HSEngine.pas:3167
    public override void SetOwner(CustomNode? owner)
    {
        base.SetOwner(owner);
        Map = Owner;
    }

    // HSEngine.pas:3203. Before the activation message or a load the map reaches the engine as any node does.
    public override GameEngine GetEngine() => _engine ?? base.GetEngine();

    // HSEngine.pas:3173
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        if (persister.Loading)
        {
            Map = Owner;
            _engine = persister.Engine();
            Map.MapContainer = this;
        }

        int w = Width.TruncateToByte();
        w = persister.Byte("Width", value: w.TruncateToByte());
        Width = w;
        int h = Height.TruncateToByte();
        h = persister.Byte("Height", value: h.TruncateToByte());
        Height = h;
        int l = LevelCount.TruncateToByte();
        l = persister.Byte("LevelCount", value: l.TruncateToByte());
        LevelCount = l;
    }

    // HSEngine.pas:3197
    // A preview reads the container's own members and leaves its stored levels unread, as the
    // original main visit does, so the load skips them.
    public override void MainPersist(IPersister persister)
    {
        if (!Owner.Status.Contains(HexSpriteMapStatuses.PreviewMode))
        {
            base.MainPersist(persister);
        }
        else
        {
            PersistFields(persister);
            persister.Skip("Children");
        }
    }

    // HSEngine.pas:3241
    public override void Clear()
    {
        base.Clear();
        Width = 0;
        Height = 0;
        LevelCount = 0;
    }

    // HSEngine.pas:3213. The container takes its engine before its levels and updates its
    // terrain after them.
    public virtual NodeWalk AttachToEngineBeforeChildren(GameEngine engine)
    {
        _engine = engine;
        return NodeWalk.Continue;
    }

    // HSEngine.pas:3213
    public virtual void AttachToEngineAfterChildren(GameEngine engine)
    {
        UpdateTerrain();
        Activate();
    }

    // HSEngine.pas:3249
    public virtual void RemoveLevel(int index)
    {
        if (index >= 0 && index < Count)
        {
            this[index].DestroyHexSprite();
            this[index].Dispose();
            LevelCount -= 1;
        }
    }

    // HSEngine.pas:3259
    public virtual bool AddLevel(int classId)
    {
        // The container takes its engine before the map adds a level.
        EngineClass? levelClass = _engine!.GetEngineClass(classId);
        if (levelClass is not null)
        {
            MapLevel level = levelClass.Create<MapLevel>(this, holder: CreationHolder());
            level.HexLevel = LevelCount;
            _engine.ActivateEngineObject(level);
            level.CreateMapFieldList(Width, Height);
            LevelCount += 1;
            return true;
        }
        else
        {
            return false;
        }
    }

    // HSEngine.pas:3277
    public virtual void New(NewHexSpriteMapSettings settings)
    {
        Clear();
        try
        {
            // The container takes its engine before the map creates its levels, and the class of the levels is registered.
            EngineClass levelClass = _engine!.GetEngineClass(settings.MapLevelClassId)!;
            for (int i = 0, last = settings.Levels - 1; i <= last; i++)
            {
                MapLevel level = levelClass.Create<MapLevel>(this, holder: CreationHolder());
                level.HexLevel = i;
                _engine.ActivateEngineObject(level);
                level.New(settings);
            }

            Width = settings.Width;
            Height = settings.Height;
            LevelCount = settings.Levels;
        }
        catch
        {
            Clear();
            throw;
        }
    }

    // HSEngine.pas:3323
    public virtual void UpdateTerrain()
    {
        for (int i = 0, last = LevelCount - 1; i <= last; i++)
        {
            this[i].UpdateTerrain();
        }
    }

    // HSEngine.pas:3224
    public MapLevel GetMapLevel(int index) => this[index];

    // HSEngine.pas:3331
    public void Loaded()
    {
        for (int i = 0, last = LevelCount - 1; i <= last; i++)
        {
            this[i].Loaded();
        }
    }

    // HSEngine.pas:3339
    public void Activate()
    {
        for (int i = 0, last = LevelCount - 1; i <= last; i++)
        {
            this[i].Activate();
        }
    }

    public int Width { get; internal set; }
    public int Height { get; internal set; }
    public int LevelCount { get; internal set; }
    // Set when the container takes its owner.
    public GameMap Map { get; internal set; } = null!;

    public sealed class MapLevelsAccessor(MapContainer target)
    {
        public MapLevel this[int index] => target.GetMapLevel(index);
    }

    public MapLevelsAccessor MapLevels => new(this);

}
