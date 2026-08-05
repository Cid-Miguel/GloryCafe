namespace GloryCafe.IntegrationTests.Infrastructure;

/// <summary>
/// Every integration test class belongs to this single collection. xUnit runs
/// collections in parallel but the tests inside one collection sequentially,
/// so this both shares the container and guarantees that no test truncates the
/// database while another is using it.
/// </summary>
[CollectionDefinition(Name)]
public sealed class IntegrationTestCollection : ICollectionFixture<PostgresTestDatabase>
{
    public const string Name = "PostgreSQL integration tests";
}
