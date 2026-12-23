using Aow.Engine;
using Aow.Formats.Tree;

namespace Aow.Game.World;

public partial class MapObject
{
    private int _unlinkedResourceId;

    public int ResourceId => ResourceLinked ? _resource.ResourceId : _unlinkedResourceId;

    public virtual bool LinkToResource(GameEngine engine)
    {
        if (!ResourceLinked)
        {
            MapObjectResource? resource = GetResourceList(engine).FindResource<MapObjectResource>(_unlinkedResourceId);
            if (resource is not null)
            {
                _resource = resource;
                ResourceLinked = true;
            }
        }
        return ResourceLinked;
    }

    public override void PersistFields(IPersister persister)
    {
        // The original stores nothing in a text stream, the translate stream's included.
        if (persister.Translating())
        {
            return;
        }

        if (persister.Loading)
        {
            ResourceLinked = false;
            _unlinkedResourceId = persister.Int32("ResourceId", value: _unlinkedResourceId);
            // The link below sets it again, or the load fails.
            _resource = null!;
            _ = LinkToResource(persister.Engine());
            if (!ResourceLinked)
            {
                throw new MapObjectResourceMissingException($"Resource Missing {GetType().Name} {_unlinkedResourceId}");
            }
        }
        else
        {
            int id = ResourceId;
            _ = persister.Int32("ResourceId", value: id);
        }
    }
}
