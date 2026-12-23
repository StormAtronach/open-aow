
namespace Aow.Game.Tests;

[CollectionDefinition("Engine", DisableParallelization = true)]
public sealed class EngineCollection : ICollectionFixture<EngineFixture>, ICollectionFixture<PersistCorpusWatch>
{
}
