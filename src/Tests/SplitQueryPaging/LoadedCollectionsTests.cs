using CollectionQuery = System.Func<PagingDbContext, System.Linq.IQueryable>;

/// <summary>
/// A limit that can not be ordered only matters in a query that loads a collection, since one that
/// loads none has the one statement however it is executed.
/// </summary>
public class LoadedCollectionsTests
{
    // An entity that is loaded whole brings what it owns, and what it auto includes
    [Test]
    [Arguments(typeof(PagedOwner), true)]
    [Arguments(typeof(PagedOwnedReference), true)]
    [Arguments(typeof(PagedAutoIncluded), true)]
    // A navigation that has to be asked for
    [Arguments(typeof(PagedEntity), false)]
    [Arguments(typeof(PagedAnimal), false)]
    [Arguments(typeof(PagedDog), false)]
    // A document is a column of the row
    [Arguments(typeof(PagedDocument), false)]
    [Arguments(typeof(PagedKeyless), false)]
    // Not an entity
    [Arguments(typeof(int), false)]
    [Arguments(typeof(string), false)]
    public async Task Brought_by_an_entity(Type type, bool expected)
    {
        await using var data = NewContext();
        var collections = new LoadedCollections(data.Model);

        await Assert.That(collections.AnyBroughtBy(type)).IsEqualTo(expected);
    }

    public static IEnumerable<Func<(string Name, CollectionQuery Query, bool Expected)>> Queries()
    {
        yield return () => ("Root", _ => _.Entities, false);
        yield return () => ("Filtered_ordered_limited", _ => _.Entities.Where(_ => _.Number > 1).OrderBy(_ => _.Rank).Take(5), false);
        yield return () => ("Reference_include", _ => _.Entities.Include(_ => _.Category), false);
        yield return () => ("Reference_projected", _ => _.Entities.Select(_ => new {_.Number, _.Category.Name}), false);
        // The row itself, of which only what the request selects is loaded
        yield return () => ("Row_of_owner", _ => _.Owners.OrderBy(_ => _.Rank), false);
        yield return () => ("Collection_include", _ => _.Entities.Include(_ => _.Children), true);
        yield return () => ("Collection_then_include", _ => _.Entities.Include(_ => _.Category).ThenInclude(_ => _.Items), true);
        yield return () => ("Collection_projected", _ => _.Entities.Select(_ => new {_.Number, Owners = _.Children.Select(_ => _.Owner).ToList()}), true);
        // An entity that is projected whole brings what it owns
        yield return () => ("Owner_projected_whole", _ => _.Owners.Select(_ => new {_.Number, _.Reference}), true);
        // Not resolved, so it is taken to be of a collection
        yield return () => ("String_include", _ => _.Entities.Include("Category"), true);
        // Not loaded, but taken to be, the same as the check for an AsSingleQuery that does nothing has it
        yield return () => ("Collection_in_filter", _ => _.Entities.Where(_ => _.Children.Any()), true);
        yield return () => ("Second_source", _ => _.Entities.Where(_ => _.Number < 3).Union(_.Entities.Where(_ => _.Number > 30)), true);
    }

    [Test]
    [MethodDataSource(nameof(Queries))]
    public async Task In_a_query((string Name, CollectionQuery Query, bool Expected) query)
    {
        await using var data = NewContext();
        var collections = new LoadedCollections(data.Model);

        await Assert.That(collections.AnyIn(query.Query(data).Expression)).IsEqualTo(query.Expected);
    }

    static PagingDbContext NewContext()
    {
        var builder = new DbContextOptionsBuilder<PagingDbContext>();
        builder.UseSqlServer("Server=unused");
        return new(builder.Options);
    }
}
