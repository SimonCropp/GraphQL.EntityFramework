using LimitQuery = System.Func<PagingDbContext, System.Linq.IQueryable<PagedEntity>>;
using DocumentQuery = System.Func<PagingDbContext, System.Linq.IQueryable<PagedDocument>>;
// ReSharper disable ReplaceWithSingleCallToFirst

/// <summary>
/// The limits a resolver can compose, over each kind of row one can be over. Where the row has an
/// identity the limit is ordered by it, and where it has none the query is not split.
/// </summary>
public class SplitQueryLimitTests
{
    const int runs = 4;

    static SqlInstance<PagingDbContext> sqlInstance = new(
        constructInstance: _ => new(_.Options),
        buildTemplate: async data =>
        {
            await data.Database.EnsureCreatedAsync();
            await PagingDbContext.Seed(data);
        },
        storage: Storage.FromSuffix<PagingDbContext>("Limits"));

    static SqlDatabase<PagingDbContext> database = null!;

    [Before(Class)]
    public static async Task BuildDatabase() =>
        database = await sqlInstance.Build();

    [After(Class)]
    public static async Task DisposeDatabase() =>
        await database.DisposeAsync();

    /// <summary>
    /// The limits that can be ordered, so the query is still split.
    /// </summary>
    public static IEnumerable<Func<(string Name, LimitQuery Query)>> OrderedLimits()
    {
        // The projection has the key of the row it was made from
        yield return () => ("Anonymous", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Id, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Anonymous_select", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Id, _.Rank}).OrderBy(_ => _.Rank).Take(5).Select(_ => _.Id).Contains(_.Id)));
        yield return () => ("Anonymous_where", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Id, _.Rank}).OrderBy(_ => _.Rank).Where(_ => _.Rank >= 0).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Anonymous_renamed", data => data.Entities.Where(_ => data.Entities.Select(_ => new {Key = _.Id, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Key == _.Id)));
        yield return () => ("Anonymous_of_anonymous", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Id, _.Rank}).Select(_ => new {Key = _.Id, Order = _.Rank}).OrderBy(_ => _.Order).Take(5).Any(x => x.Key == _.Id)));
        yield return () => ("Anonymous_row", data => data.Entities.Where(_ => data.Entities.Select(_ => new {Row = _, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Row.Id == _.Id)));
        yield return () => ("Anonymous_first", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Id, _.Rank}).OrderBy(_ => _.Rank).First().Id == _.Id));
        yield return () => ("Anonymous_maxBy", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Id, _.Rank}).MaxBy(_ => _.Rank)!.Id == _.Id));
        yield return () => ("Anonymous_composite", data => data.Entities.Where(_ => data.Set<PagedComposite>().Select(_ => new {_.Group, _.Number, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Anonymous_shadow", data => data.Entities.Where(_ => data.Set<PagedShadowKey>().Select(_ => new {Key = EF.Property<int>(_, "ShadowId"), _.Number, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Dto", data => data.Entities.Where(_ => data.Entities.Select(_ => new Dto {Id = _.Id, Rank = _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Id == _.Id)));
        // An entity that a lambda constructed has the key only when the lambda gave it one
        yield return () => ("Entity_constructed", data => data.Entities.Where(_ => data.Entities.Select(_ => new PagedEntity {Id = _.Id, Rank = _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Entity_constructed_where", data => data.Entities.Where(_ => data.Entities.Select(_ => new PagedEntity {Id = _.Id, Rank = _.Rank}).OrderBy(_ => _.Rank).Where(_ => _.Rank >= 0).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Entity_constructed_distinct", data => data.Entities.Where(_ => data.Entities.Select(_ => new PagedEntity {Id = _.Id, Number = _.Number}).Distinct().Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Entity_constructed_join", data => data.Entities.Where(_ => data.Entities.Join(data.Categories, _ => _.CategoryId, _ => _.Id, (row, category) => new PagedEntity {Id = row.Id, CategoryId = category.Id, Rank = row.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Unordered_entity_constructed", data => data.Entities.Where(_ => data.Entities.Select(_ => new PagedEntity {Number = _.Number}).Take(5).Any(x => x.Number == _.Number)));
        // The ordering is put beneath what the projection lost the key to
        yield return () => ("Unordered_anonymous", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Number}).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Unordered_anonymous_where", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Number}).Where(_ => _.Number >= 0).Take(5).Any(x => x.Number == _.Number)));
        // A value is what it is identified by, and so are those that Distinct and Union leave one of
        yield return () => ("Value", data => data.Entities.Where(_ => data.Entities.Select(_ => _.Number).OrderBy(_ => _ % 2).Take(5).Contains(_.Number)));
        yield return () => ("Value_distinct", data => data.Entities.Where(_ => data.Entities.Select(_ => _.Number).Distinct().Take(5).Contains(_.Number)));
        yield return () => ("Value_union", data => data.Entities.Where(_ => data.Entities.Select(_ => _.Number).Union(data.Children.Select(_ => _.Owner)).Take(5).Contains(_.Number)));
        yield return () => ("Value_selectMany", data => data.Entities.Where(_ => data.Categories.SelectMany(_ => _.Entities.Select(_ => _.Number)).Take(5).Contains(_.Number)));
        yield return () => ("Anonymous_distinct", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Number, _.Rank}).Distinct().OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Anonymous_union", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Number, _.Rank}).Union(data.Children.Select(_ => new {Number = _.Owner, _.Rank})).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        // A group is identified by its key
        yield return () => ("Group_composite", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => new {_.CategoryId, _.Rank}).OrderBy(_ => _.Count()).Take(3).Select(_ => _.Key.CategoryId).Contains(_.CategoryId)));
        yield return () => ("Group_composite_unordered", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => new {_.CategoryId, _.Rank}).Select(_ => _.Key.CategoryId).Take(3).Contains(_.CategoryId)));
        yield return () => ("Group_aggregate", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => _.CategoryId).Select(_ => new {_.Key, Count = _.Count()}).OrderBy(_ => _.Count).Take(3).Any(x => x.Key == _.CategoryId)));
        yield return () => ("Group_composite_aggregate", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => new {_.CategoryId, _.Rank}).Select(_ => new {_.Key, Count = _.Count()}).OrderBy(_ => _.Count).Take(3).Any(x => x.Key.CategoryId == _.CategoryId)));
        yield return () => ("Group_result", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => _.CategoryId, (key, rows) => new {Key = key, Count = rows.Count()}).OrderBy(_ => _.Count).Take(3).Any(x => x.Key == _.CategoryId)));
        yield return () => ("Group_element", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => _.CategoryId, _ => _.Number).Select(_ => _.First()).Contains(_.Number)));
        // The rows of both
        yield return () => ("SelectMany_rows", data => data.Entities.Where(_ => data.Categories.SelectMany(_ => _.Entities, (category, row) => new {category, row}).OrderBy(_ => _.category.Name).Take(5).Any(x => x.row.Id == _.Id)));
        yield return () => ("SelectMany_keys", data => data.Entities.Where(_ => data.Categories.SelectMany(_ => _.Entities, (category, row) => new {CategoryId = category.Id, category.Name, row.Id}).OrderBy(_ => _.Name).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("Join_keys", data => data.Entities.Where(_ => data.Entities.Join(data.Categories, _ => _.CategoryId, _ => _.Id, (row, category) => new {row.Id, CategoryId = category.Id, category.Name}).OrderBy(_ => _.Name).Take(5).Any(x => x.Id == _.Id)));
        yield return () => ("LeftJoin_rows", data => data.Entities.LeftJoin(data.Categories, _ => _.CategoryId, _ => _.Id, (row, category) => new {row, category}).OrderBy(_ => _.category!.Name).Take(5).Select(_ => _.row));
        yield return () => ("GroupJoin_collection", data => data.Entities.Where(_ => data.Categories.GroupJoin(data.Entities, _ => _.Id, _ => _.CategoryId, (category, rows) => new {category, rows}).SelectMany(_ => _.rows.OrderBy(_ => _.Rank).Take(1)).Contains(_)));
        yield return () => ("Order_join_to_one", data => data.Entities.Where(_ => data.Entities.OrderBy(_ => _.Rank).Join(data.Categories, _ => _.CategoryId, _ => _.Id, (row, category) => row).Take(5).Contains(_)));
        // A navigation of the row another limit selected
        yield return () => ("Navigation_of_first", data => data.Entities.Where(_ => data.Entities.OrderBy(_ => _.Number).First().Children.OrderBy(_ => _.Rank).First().Owner <= _.Number));
        yield return () => ("Navigation_of_first_of_set", data => data.Entities.Where(_ => data.Set<PagedEntity>().OrderBy(_ => _.Number).First().Children.OrderBy(_ => _.Rank).First().Owner <= _.Number));
        yield return () => ("Sql", data => data.Entities.FromSqlRaw("select * from Entities").OrderBy(_ => _.Rank).Take(5));
        // In a lambda FromSql is a call that is given the DbSet, so the ordering goes after it
        yield return () => ("Sql_in_predicate", data => data.Entities.Where(_ => data.Entities.FromSqlRaw("select * from Entities").Take(5).Contains(_)));
        yield return () => ("Sql_in_predicate_first", data => data.Entities.Where(_ => data.Entities.FromSqlRaw("select * from Entities").First() == _));
        yield return () => ("Sql_in_predicate_select", data => data.Entities.Where(_ => data.Entities.FromSqlRaw("select * from Entities").Select(_ => _.Number).Take(5).Contains(_.Number)));
        yield return () => ("Sql_in_predicate_untracked", data => data.Entities.Where(_ => data.Entities.FromSqlRaw("select * from Entities").AsNoTracking().Take(5).Contains(_)));
        yield return () => ("Sql_in_predicate_ordered", data => data.Entities.Where(_ => data.Entities.FromSqlRaw("select * from Entities").OrderBy(_ => _.Rank).Take(5).Contains(_)));
        yield return () => ("Sql_interpolated_in_predicate", data => data.Entities.Where(_ => data.Entities.FromSql($"select * from Entities").Take(5).Contains(_)));
    }

    [Test]
    [MethodDataSource(nameof(OrderedLimits))]
    public async Task Ordered((string Name, LimitQuery Query) limit) =>
        await Assert.That(await AssertConsistent(limit.Query)).IsFalse();

    /// <summary>
    /// The limits that can not be ordered, so the query is not split.
    /// </summary>
    public static IEnumerable<Func<(string Name, LimitQuery Query)>> UndeterminedLimits()
    {
        yield return () => ("Anonymous_no_key", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Number, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Anonymous_part_of_key", data => data.Entities.Where(_ => data.Set<PagedComposite>().Select(_ => new {_.Group, _.Number, _.Rank}).Select(_ => new {_.Number, _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Anonymous_maxBy", data => data.Entities.Where(_ => data.Entities.Select(_ => new {_.Number, _.Rank}).MaxBy(_ => _.Rank)!.Number == _.Number));
        yield return () => ("Dto_no_key", data => data.Entities.Where(_ => data.Entities.Select(_ => new Dto {Number = _.Number, Rank = _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Entity_constructed_no_key", data => data.Entities.Where(_ => data.Entities.Select(_ => new PagedEntity {Number = _.Number, Rank = _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Entity_constructed_shadow_key", data => data.Entities.Where(_ => data.Set<PagedShadowKey>().Select(_ => new PagedShadowKey {Number = _.Number, Rank = _.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Entity_constructed_join_one_key", data => data.Entities.Where(_ => data.Categories.Join(data.Entities, _ => _.Id, _ => _.CategoryId, (category, row) => new PagedEntity {CategoryId = category.Id, Number = row.Number, Rank = row.Rank}).OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("SelectMany_one_key", data => data.Entities.Where(_ => data.Categories.SelectMany(_ => _.Entities, (category, row) => new {category.Id, row.Number}).OrderBy(_ => 1 + _.Number / 100).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("SelectMany_anonymous", data => data.Entities.Where(_ => data.Categories.SelectMany(_ => _.Entities.Select(_ => new {_.Id, _.Number})).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Join_one_key", data => data.Entities.Where(_ => data.Categories.Join(data.Entities, _ => _.Id, _ => _.CategoryId, (category, row) => new {category.Id, category.Name, row.Number}).OrderBy(_ => _.Name).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Group_anonymous_element", data => data.Entities.Where(_ => data.Entities.GroupBy(_ => _.CategoryId, _ => new {_.Number, _.Rank}).Select(_ => _.OrderBy(_ => _.Rank).First().Number).Contains(_.Number)));
        yield return () => ("Keyless", data => data.Entities.Where(_ => data.Set<PagedKeyless>().OrderBy(_ => _.Rank).Take(5).Any(x => x.Number == _.Number)));
        yield return () => ("Keyless_unordered", data => data.Entities.Where(_ => data.Set<PagedKeyless>().Take(5).Any(x => x.Number == _.Number)));
        // What a method returns is not known to be a query of the database until it is called
        yield return () => ("Query_method", data =>
        {
            var source = new QuerySource(data);
            return data.Entities.Where(_ => source.Entities().OrderBy(_ => _.Rank).Take(5).Contains(_));
        });
        // Each row that is ordered results in more than one
        yield return () => ("Order_selectMany", data => data.Entities.Where(_ => data.Categories.OrderBy(_ => _.Name).SelectMany(_ => _.Entities).Take(5).Contains(_)));
        yield return () => ("Order_selectMany_first", data => data.Entities.Where(_ => data.Categories.OrderBy(_ => _.Name).SelectMany(_ => _.Entities).First() == _));
        yield return () => ("Order_join", data => data.Entities.Where(_ => data.Categories.OrderBy(_ => _.Name).Join(data.Entities, _ => _.Id, _ => _.CategoryId, (category, row) => row).Take(5).Contains(_)));
        // TODO: Remove with PagedOrdering, since it is then split, and EF orders it.
        //       https://github.com/dotnet/efcore/issues/39206
        //       https://github.com/dotnet/efcore/pull/39687
        //       https://github.com/dotnet/efcore/commit/69af7468a80d592c78bed3af0130148ccdee9c9a
        yield return () => ("Order_join_paged", data => data.Categories.OrderBy(_ => _.Name).Join(data.Entities, _ => _.Id, _ => _.CategoryId, (category, row) => row).Take(5));
        yield return () => ("Take_selectMany", data => data.Entities.Where(_ => data.Categories.OrderBy(_ => _.Name).Take(5).SelectMany(_ => _.Entities).Take(5).Contains(_)));
        yield return () => ("Value_of_anonymous", data => data.Entities.Where(_ => data.Categories.Select(_ => new {Numbers = _.Entities.Select(_ => _.Number)}).Select(_ => _.Numbers.First()).Contains(_.Number)));
        // There is nothing an ordering could do
        yield return () => ("Random_ordering", data => data.Entities.OrderBy(_ => Guid.NewGuid()).Take(5));
        yield return () => ("Random_ordering_in_predicate", data => data.Entities.Where(_ => data.Entities.OrderBy(_ => Guid.NewGuid()).Take(5).Contains(_)));
        // The resolver split it
        yield return () => ("AsSplitQuery", data => data.Entities.Where(_ => data.Set<PagedKeyless>().AsSplitQuery().Take(5).Any(x => x.Number == _.Number)).AsSplitQuery());
    }

    [Test]
    [MethodDataSource(nameof(UndeterminedLimits))]
    public async Task Undetermined((string Name, LimitQuery Query) limit) =>
        await Assert.That(await AssertConsistent(limit.Query)).IsTrue();

    /// <summary>
    /// The limits of a collection that has an order of its own. The rows are the same as without the fix.
    /// </summary>
    public static IEnumerable<Func<(string Name, DocumentQuery Query)>> PositionalLimits()
    {
        yield return () => ("Json_first", _ => _.Documents.Where(_ => _.Json.First().Value == _.Number + 3));
        yield return () => ("Json_elementAt", _ => _.Documents.Where(_ => _.Json.ElementAt(1).Value == _.Number + 1));
        yield return () => ("Json_index", _ => _.Documents.Where(_ => _.Json[1].Value == _.Number + 1));
        yield return () => ("Json_skip", _ => _.Documents.Where(_ => _.Json.Skip(1).Any(x => x.Value == _.Number + 1)));
        yield return () => ("Json_take", _ => _.Documents.Where(_ => _.Json.Take(1).Any(x => x.Value == _.Number + 3)));
        yield return () => ("Json_where_first", _ => _.Documents.Where(_ => _.Json.Where(_ => _.Value > 0).First().Value == _.Number + 3));
        yield return () => ("Json_select_first", _ => _.Documents.Where(_ => _.Json.Select(_ => _.Value).First() == _.Number + 3));
        yield return () => ("Complex_first", _ => _.Documents.Where(_ => _.Complex.First().Value == _.Number + 3));
        yield return () => ("Complex_elementAt", _ => _.Documents.Where(_ => _.Complex.ElementAt(1).Value == _.Number + 1));
        yield return () => ("Primitive_first", _ => _.Documents.Where(_ => _.Primitives.First() == _.Number + 3));
        yield return () => ("Primitive_elementAt", _ => _.Documents.Where(_ => _.Primitives.ElementAt(1) == _.Number + 1));
        yield return () => ("Primitive_skip", _ => _.Documents.Where(_ => _.Primitives.Skip(2).Contains(_.Number + 2)));
        yield return () => ("Primitive_order", _ => _.Documents.Where(_ => _.Primitives.OrderBy(_ => _).First() == _.Number + 1));
        yield return () => ("Primitive_maxBy", _ => _.Documents.Where(_ => _.Primitives.MaxBy(_ => _) == _.Number + 3));
        yield return () => ("Primitive_queryable", _ => _.Documents.Where(_ => _.Primitives.AsQueryable().Skip(1).First() == _.Number + 1));
    }

    [Test]
    [MethodDataSource(nameof(PositionalLimits))]
    public async Task Positional((string Name, DocumentQuery Query) limit)
    {
        await using var data = NewContext();
        var query = limit.Query(data);

        var applied = Apply(data, query);

        await Assert.That(applied.Expression).IsSameReferenceAs(query.Expression);
        await Assert.That(await applied.CountAsync()).IsEqualTo(PagingDbContext.Count);
    }

    /// <summary>
    /// The limits of a string, whose characters are in the order they are in, whatever it was made from.
    /// </summary>
    public static IEnumerable<Func<(string Name, Func<PagingDbContext, IQueryable<PagedCategory>> Query)>> StringLimits()
    {
        yield return () => ("String_first", _ => _.Categories.Where(_ => _.Name.FirstOrDefault() == 'C'));
        yield return () => ("String_last", _ => _.Categories.Where(_ => _.Name.LastOrDefault() == 'y'));
        yield return () => ("String_method_first", _ => _.Categories.Where(_ => _.Name.ToLower().FirstOrDefault() == 'c'));
        yield return () => ("String_method_last", _ => _.Categories.Where(_ => _.Name.Trim().LastOrDefault() == 'y'));
        yield return () => ("String_substring_first", _ => _.Categories.Where(_ => _.Name.Substring(1).FirstOrDefault() == 'a'));
        yield return () => ("String_concat_first", _ => _.Categories.Where(_ => (_.Name + "x").FirstOrDefault() == 'C'));
        yield return () => ("String_concat_method_last", _ => _.Categories.Where(_ => string.Concat(_.Name, "x").LastOrDefault() == 'x'));
    }

    [Test]
    [MethodDataSource(nameof(StringLimits))]
    public async Task Positional_string((string Name, Func<PagingDbContext, IQueryable<PagedCategory>> Query) limit)
    {
        await using var data = NewContext();
        var query = limit.Query(data);

        var applied = Apply(data, query);

        await Assert.That(applied.Expression).IsSameReferenceAs(query.Expression);
        await Assert.That(await applied.CountAsync()).IsEqualTo(20);
    }

    // Two elements of the document can tie, and there is no key to add to the ordering of them
    [Test]
    public async Task Positional_ordered()
    {
        await using var data = NewContext();
        var query = data.Documents.Where(_ => _.Json.OrderBy(_ => _.Value).First().Value == _.Number + 1);

        var applied = Apply(data, query);

        await Assert.That(IsSingle(applied)).IsTrue();
        await Assert.That(await applied.CountAsync()).IsEqualTo(PagingDbContext.Count);
    }

    static List<int> numbers = [7, 3, 5];

    static IQueryable<int> NumbersMethod() =>
        numbers.AsQueryable();

    static List<PagedEntity> entities = [new() {Number = 7}, new() {Number = 3}];

    static IQueryable<PagedEntity> EntitiesMethod() =>
        entities.AsQueryable();

    class EntitySource
    {
        List<PagedEntity> held = entities;

        public IQueryable<PagedEntity> Entities() =>
            held.AsQueryable();
    }

    class QuerySource(PagingDbContext data)
    {
        public IQueryable<PagedEntity> Entities() =>
            data.Entities;
    }

    /// <summary>
    /// The limits of something that is not in the database, which is in the order it is in, whatever its
    /// values.
    /// </summary>
    public static IEnumerable<Func<(string Name, LimitQuery Query)>> MemoryLimits()
    {
        var list = numbers;
        var queryable = numbers.AsQueryable();
        var rows = new List<PagedEntity> {new() {Number = 7}, new() {Number = 3}};
        var source = new EntitySource();
        yield return () => ("List", data => data.Entities.Where(_ => list.First() == _.Number));
        yield return () => ("List_where", data => data.Entities.Where(_ => list.Where(_ => _ > 5).First() == _.Number));
        yield return () => ("List_asQueryable", data => data.Entities.Where(_ => list.AsQueryable().First() == _.Number));
        yield return () => ("Queryable", data => data.Entities.Where(_ => queryable.First() == _.Number));
        yield return () => ("Queryable_skip", data => data.Entities.Where(_ => queryable.Skip(1).First() != _.Number && _.Number == 7));
        yield return () => ("Queryable_static", data => data.Entities.Where(_ => numbers.AsQueryable().First() == _.Number));
        yield return () => ("Queryable_method", data => data.Entities.Where(_ => NumbersMethod().First() == _.Number));
        yield return () => ("Rows", data => data.Entities.Where(_ => rows.First().Number == _.Number));
        // What a method returns is not known to be a list until it is called, which is left to EF
        yield return () => ("Rows_method", data => data.Entities.Where(_ => EntitiesMethod().First().Number == _.Number));
        yield return () => ("Rows_instance_method", data => data.Entities.Where(_ => source.Entities().First().Number == _.Number));    }

    [Test]
    [MethodDataSource(nameof(MemoryLimits))]
    public async Task Memory((string Name, LimitQuery Query) limit)
    {
        await using var data = NewContext();

        var query = limit.Query(data);
        var applied = Apply(data, query);

        var expected = await query.Select(_ => _.Number).ToListAsync();
        await Assert.That(expected).IsNotEmpty();
        await Assert.That(await applied.Select(_ => _.Number).ToListAsync()).IsEquivalentTo(expected);
    }

    // The page of a connection is a limit that follows
    // TODO: Remove with PagedOrdering, since it is then split, and EF orders it.
    //       https://github.com/dotnet/efcore/issues/39206
    //       https://github.com/dotnet/efcore/pull/39687
    //       https://github.com/dotnet/efcore/commit/69af7468a80d592c78bed3af0130148ccdee9c9a
    [Test]
    public async Task Connection_of_keyless()
    {
        await using var data = NewContext();

        var applied = SplitQueryOrdering.Apply(data.Set<PagedKeyless>().OrderBy(_ => _.Rank), data.Model, () => data, limitFollows: true, callerComposes: false, loadsCollection: () => true);

        await Assert.That(IsSingle(applied)).IsTrue();
    }

    // A query that loads no collection has the one statement, so AsSingleQuery would do nothing to it
    [Test]
    public async Task Undetermined_with_no_collection()
    {
        await using var data = NewContext();
        var query = data.Set<PagedKeyless>().OrderBy(_ => _.Rank).Take(5);

        var applied = SplitQueryOrdering.Apply(query, data.Model, () => data, limitFollows: false, callerComposes: false, loadsCollection: () => false);

        await Assert.That(applied.Expression).IsSameReferenceAs(query.Expression);
    }

    // The caller might not limit it, or split it, so there is nothing to change
    [Test]
    public async Task ApplyProjection_of_keyless()
    {
        await using var data = NewContext();
        var query = data.Set<PagedKeyless>().OrderBy(_ => _.Rank);

        var applied = SplitQueryOrdering.Apply(query, data.Model, () => data, limitFollows: false, callerComposes: true, loadsCollection: () => true);

        await Assert.That(applied.Expression).IsSameReferenceAs(query.Expression);
    }

    // Not a limit, but each statement would filter by a value of its own
    [Test]
    public async Task Random_predicate()
    {
        await using var data = NewContext();
        var query = data.Entities.Where(_ => EF.Functions.Random() < 0.5);

        var applied = Apply(data, query);

        await Assert.That(IsSingle(applied)).IsTrue();
    }

    [Test]
    public async Task Random_predicate_of_captured()
    {
        await using var data = NewContext();
        var entities = data.Entities.Where(_ => EF.Functions.Random() < 0.5);
        var query = data.Entities.Where(_ => entities.Contains(_));

        var applied = Apply(data, query);

        await Assert.That(IsSingle(applied)).IsTrue();
    }

    // A query with no limit is split, whatever its rows
    [Test]
    public async Task No_limit_of_keyless()
    {
        await using var data = NewContext();
        var query = data.Entities.Where(_ => data.Set<PagedKeyless>().Any(x => x.Number == _.Number));

        var applied = Apply(data, query);

        await Assert.That(IsSingle(applied)).IsFalse();
    }

    /// <summary>
    /// EF can send a list to the database, and it is then no longer in the order it was in.
    /// </summary>
    public static IEnumerable<Func<(string Name, LimitQuery Query)>> ReorderedMemoryLimits()
    {
        var list = numbers;
        var queryable = numbers.AsQueryable();
        yield return () => ("List_order", data => data.Entities.Where(_ => list.OrderBy(_ => _ % 1).First() == _.Number));
        yield return () => ("List_distinct", data => data.Entities.Where(_ => list.Distinct().Take(2).Contains(_.Number)));
        yield return () => ("List_union", data => data.Entities.Where(_ => list.Union(data.Children.Select(_ => _.Owner)).Take(2).Contains(_.Number)));
        yield return () => ("List_maxBy", data => data.Entities.Where(_ => list.MaxBy(_ => _ % 1) == _.Number));
        yield return () => ("Queryable_order", data => data.Entities.Where(_ => queryable.OrderBy(_ => _ % 1).First() == _.Number));
        yield return () => ("Queryable_maxBy", data => data.Entities.Where(_ => queryable.MaxBy(_ => _ % 1) == _.Number));
    }

    [Test]
    [MethodDataSource(nameof(ReorderedMemoryLimits))]
    public async Task Memory_reordered((string Name, LimitQuery Query) limit) =>
        await Assert.That(await AssertConsistent(limit.Query)).IsTrue();

    // A collection loses the order it has of its own the same as a query does
    [Test]
    public async Task Positional_distinct()
    {
        await using var data = NewContext();
        var query = data.Documents.Where(_ => _.Primitives.Distinct().Take(3).Contains(_.Number + 2));

        var applied = Apply(data, query);

        await Assert.That(IsSingle(applied)).IsFalse();
        await Assert.That(applied.ToQueryString()).Contains("ORDER BY");
        await Assert.That(await applied.CountAsync()).IsEqualTo(PagingDbContext.Count);
    }

    [Test]
    public async Task Positional_distinct_document()
    {
        await using var data = NewContext();
        var query = data.Documents.Where(_ => _.Json.Select(_ => new {_.Value}).Distinct().Take(2).Any(x => x.Value == _.Number + 1));

        var applied = Apply(data, query);

        await Assert.That(IsSingle(applied)).IsFalse();
        await Assert.That(applied.ToQueryString()).Contains("ORDER BY");
        await Assert.That(await applied.CountAsync()).IsEqualTo(PagingDbContext.Count);
    }

    static IQueryable<T> Apply<T>(PagingDbContext data, IQueryable<T> query)
        where T : class =>
        SplitQueryOrdering.Apply(query, data.Model, () => data, limitFollows: false, callerComposes: false, loadsCollection: () => true);

    static bool IsSingle(IQueryable query) =>
        query.Expression is MethodCallExpression {Method.Name: "AsSingleQuery"};

    static async Task<bool> AssertConsistent(LimitQuery query)
    {
        var isSingle = false;
        for (var run = 0; run < runs; run++)
        {
            await using var data = NewContext(new());
            var applied = Apply(data, query(data));
            isSingle = IsSingle(applied);
            var rows = await applied
                .Select(_ => new
                {
                    _.Number,
                    Category = _.Category.Name,
                    Children = _.Children.Select(_ => _.Owner).ToList()
                })
                .ToListAsync();

            await Assert.That(rows).IsNotEmpty();
            foreach (var row in rows)
            {
                await Assert.That(row.Children).IsEquivalentTo([row.Number, row.Number]);
            }
        }

        return isSingle;
    }

    static PagingDbContext NewContext(TieScrambler? scrambler = null)
    {
        var builder = new DbContextOptionsBuilder<PagingDbContext>();
        builder.UseSqlServer(database.ConnectionString, _ => _.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
        if (scrambler is not null)
        {
            builder.AddInterceptors(scrambler);
        }

        builder.ThrowOnAntiPatterns(_ => _.ThrowOnDiscardedOrderBy = true);
        return new(builder.Options);
    }

    class Dto
    {
        public Guid Id { get; set; }
        public int Number { get; set; }
        public int Rank { get; set; }
    }
}
