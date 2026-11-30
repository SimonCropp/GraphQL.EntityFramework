using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;

/// <summary>
/// Every statement of a split query has to select the same rows. The cases are each a place where
/// a row limit can have an ordering with ties, and <see cref="TieScrambler"/> has the database
/// break the ties differently in each statement. Every case fails without the part of the fix it
/// is for, other than those in <see cref="UnaffectedCases"/>.
/// </summary>
public class SplitQueryPagingTests
{
    // Enough that a case where the statements happen to agree once still fails without the fix
    const int runs = 4;

    const string item = "number category { name } secondary { name } children { owner }";
    const string oneReference = "number category { name } children { owner }";
    const string nested = "number category { name } children { owner grandchildren { owner } }";
    const string sideBySide = "number category { name } children { owner } tags { owner }";
    const string underReference = "number category { name items { id } } children { owner }";
    const string unprojectable = "number display category { name } children { owner }";

    static SqlInstance<PagingDbContext> sqlInstance = new(
        constructInstance: _ => new(_.Options),
        buildTemplate: async data =>
        {
            await data.Database.EnsureCreatedAsync();
            await PagingDbContext.Seed(data);
        });

    static SqlDatabase<PagingDbContext> database = null!;

    [Before(Class)]
    public static async Task BuildDatabase() =>
        database = await sqlInstance.Build();

    [After(Class)]
    public static async Task DisposeDatabase() =>
        await database.DisposeAsync();

    /// <summary>
    /// The limits on the chain of the query itself, which <see cref="PagedOrdering"/> orders. These
    /// stay, and have to pass, when it is removed for the fix in EF.
    /// </summary>
    public static IEnumerable<Func<Case>> PagedCases()
    {
        // The skip and take arguments of a list
        yield return () => new("List_take", $"entities(orderBy: {{rank: ascending}}, take: 5) {{ {item} }}");
        yield return () => new("List_skip", $"entities(orderBy: {{rank: ascending}}, skip: 30) {{ {item} }}");
        yield return () => new("List_skip_take", $"entities(orderBy: {{rank: ascending}}, skip: 3, take: 5) {{ {item} }}");
        yield return () => new("List_descending", $"entities(orderBy: {{rank: descending}}, take: 5) {{ {item} }}");
        yield return () => new("List_two_orderings", $"entities(orderBy: [{{rank: ascending}}, {{category: {{name: descending}}}}], take: 5) {{ {item} }}");
        yield return () => new("List_navigation_ordering", $"entities(orderBy: {{category: {{name: ascending}}}}, take: 5) {{ {item} }}");
        yield return () => new("List_where", $"entities(where: {{number: {{greaterThanOrEqual: 0}}}}, orderBy: {{rank: ascending}}, take: 5) {{ {item} }}");

        // What is selected
        yield return () => new("Select_required_reference", $"entities(orderBy: {{rank: ascending}}, take: 5) {{ {oneReference} }}");
        yield return () => new("Select_optional_reference", "entities(orderBy: {rank: ascending}, take: 5) { number secondary { name } children { owner } }");
        yield return () => new("Select_nested_collections", $"entities(orderBy: {{rank: ascending}}, take: 5) {{ {nested} }}");
        yield return () => new("Select_side_by_side_collections", $"entities(orderBy: {{rank: ascending}}, take: 5) {{ {sideBySide} }}");
        yield return () => new("Select_collection_under_reference", $"entities(orderBy: {{rank: ascending}}, take: 5) {{ {underReference} }}");

        // The page of a connection
        yield return () => new("Connection_first", $"connection(first: 5) {{ items {{ {item} }} }}");
        yield return () => new("Connection_first_after", $"connection(first: 5, after: \"9\") {{ items {{ {item} }} }}");
        yield return () => new("Connection_last", $"connection(last: 5) {{ items {{ {item} }} }}");
        yield return () => new("Connection_last_before", $"connection(last: 5, before: \"20\") {{ items {{ {item} }} }}");
        yield return () => new("Connection_totalCount", $"connection(first: 5) {{ totalCount items {{ {item} }} }}");
        yield return () => new("Connection_edges", $"connection(first: 5) {{ edges {{ node {{ {item} }} }} }}");
        yield return () => new("Connection_orderBy", $"connection(first: 5, orderBy: {{category: {{name: ascending}}}}) {{ items {{ {item} }} }}");
        yield return () => new("Connection_nested_collections", $"connection(first: 5) {{ items {{ {nested} }} }}");
        yield return () => new("Connection_descending", $"connectionDescending(first: 5) {{ items {{ {item} }} }}");
        yield return () => new("Connection_navigation_ordering", $"connectionNavigationOrder(first: 5) {{ items {{ {item} }} }}");
        yield return () => new("Connection_of_take", $"connectionTake(first: 5) {{ items {{ {item} }} }}");
        yield return () => new("Connection_of_distinct", $"connectionDistinct(first: 5) {{ items {{ {item} }} }}");
        yield return () => new("Connection_of_union", $"connectionUnion(first: 5) {{ items {{ {item} }} }}");

        // A resolver that limits its own query
        yield return () => new("Resolver_take", $"listTake {{ {item} }}");
        yield return () => new("Resolver_skip_take", $"listSkipTake {{ {item} }}");
        yield return () => new("Resolver_take_where", $"listTakeThenWhere {{ {item} }}");
        yield return () => new("Resolver_take_take", $"listTakeThenTake {{ {item} }}");
        yield return () => new("Resolver_order_where_take", $"listOrderThenWhere {{ {item} }}");
        yield return () => new("Resolver_order_include_take", $"listOrderThenInclude {{ {item} }}");
        yield return () => new("Resolver_distinct_take", $"listDistinct {{ {item} }}");
        yield return () => new("Resolver_thenBy_take", $"listThenBy {{ {item} }}");
        yield return () => new("Resolver_navigation_ordering", $"listNavigationOrder {{ {item} }}");
        yield return () => new("Resolver_computed_ordering", $"listComputedOrder {{ {item} }}");
        yield return () => new("Resolver_take_select_navigation", $"listSelectNavigation {{ {item} }}");
        yield return () => new("Resolver_select_navigation_take", $"listSelectNavigationThenTake {{ {item} }}");
        yield return () => new("Resolver_join_take_select", $"listJoin {{ {item} }}");
        yield return () => new("Resolver_join_select_take", $"listJoinThenTake {{ {item} }}");
        yield return () => new("Resolver_order_join_take", $"listOrderThenJoinTake {{ {item} }}");
        yield return () => new("Resolver_query_syntax", $"listQuerySyntax {{ {item} }}");
        yield return () => new("Resolver_group_order_take", $"listGroupOrderTake {{ {item} }}");

        // A resolver that limits a query it did not order
        yield return () => new("Unordered_take", $"listUnorderedTake {{ {item} }}");
        yield return () => new("Unordered_select_take", $"listUnorderedSelectTake {{ {item} }}");
        yield return () => new("Unordered_union_take", $"listUnorderedUnionTake {{ {item} }}");
        yield return () => new("Unordered_join_take", $"listUnorderedJoinTake {{ {item} }}");
        yield return () => new("Unordered_single_take", $"singleUnorderedTake {{ {item} }}");

        // First and single, of a query the resolver limited
        yield return () => new("First_of_take", $"firstTake {{ {item} }}");
        yield return () => new("Single_of_take", $"singleTake {{ {item} }}");

        // A resolver that applies the projection, and then limits the query
        yield return () => new("ApplyProjection_take", $"applyProjectionTake {{ {item} }}");
        yield return () => new("ApplyProjection_skip_take", $"applyProjectionSkipTake {{ {item} }}");
        yield return () => new("ApplyProjection_of_take", $"applyProjectionToTaken {{ {item} }}");
        // AsSingleQuery is removed when the request selects no collection, so the context splits the
        // collections the entity owns, and the key is still added
        yield return () => new("ApplyProjection_single_query_unselected_owned", "applyProjectionSingleQueryOfOwners { number display category { name } }");

        // Query fields below the root
        yield return () => new("Nested_list", $"secondary {{ queryEntities(orderBy: {{rank: ascending}}, take: 5) {{ {item} }} }}");
        yield return () => new("Nested_connection", $"secondary {{ queryConnection(first: 5) {{ items {{ {item} }} }} }}");

        // Keys other than a single property
        yield return () => new("Composite_key_list", $"composites(orderBy: {{rank: ascending}}, take: 5) {{ {oneReference} }}");
        yield return () => new("Composite_key_connection", $"compositeConnection(first: 5) {{ items {{ {oneReference} }} }}");
        yield return () => new("Shadow_key_list", $"shadowKeys(orderBy: {{rank: ascending}}, take: 5) {{ {oneReference} }}");
        yield return () => new("Shadow_key_connection", $"shadowKeyConnection(first: 5) {{ items {{ {oneReference} }} }}");

        // Inheritance
        yield return () => new("Abstract_list", $"animals(orderBy: {{rank: ascending}}, take: 5) {{ {oneReference} }}");
        yield return () => new("Abstract_connection", $"animalConnection(first: 5) {{ items {{ {oneReference} }} }}");
        yield return () => new("Derived_connection", $"dogConnection(first: 5) {{ items {{ {oneReference} }} }}");
        yield return () => new("Derived_collection_list", "animals(orderBy: {rank: ascending}, take: 10) { number category { name } ... on PagedDogGraph { toys { owner } } }");
        yield return () => new("Derived_collection_connection", "animalConnection(first: 10) { items { number category { name } ... on PagedDogGraph { toys { owner } } } }");

        // An entity that is loaded through includes
        yield return () => new("Include_list", $"unprojectables(orderBy: {{rank: ascending}}, take: 5) {{ {unprojectable} }}");
        yield return () => new("Include_connection", $"unprojectableConnection(first: 5) {{ items {{ {unprojectable} }} }}");

        // Collections that are loaded without the request selecting a collection
        yield return () => new("Unselected_resolver_include", "unprojectableResolverInclude { number display category { name } }");
        yield return () => new("Unselected_owned", "ownerConnection(first: 5) { items { number display category { name } } }");
        yield return () => new("Unselected_auto_include", "autoIncludedConnection(first: 5) { items { number display category { name } } }");
        yield return () => new("Owned_collection", "ownerConnection(first: 5) { items { number category { name } owned { owner } } }");

        // The rows are still those the default ordering of EfOrderBy selects, which orders by the
        // highest rank, and so the highest numbers
        yield return () => new("EfOrderBy_take", $"defaultOrderedTake {{ {oneReference} }}", _ => _ >= 30);
        // EfOrderBy does not order a query that ends in Single, so any row can be the one taken
        yield return () => new("EfOrderBy_single_take", $"defaultOrderedSingleTake {{ {oneReference} }}");
        yield return () => new("EfOrderBy_where_take", $"defaultOrderedWhereTake {{ {oneReference} }}", _ => _ is >= 20 and < 30);

        // Reversed, so the lowest rank
        yield return () => new("EfOrderBy_reverse_take", $"defaultOrderedReverseTake {{ {oneReference} }}", _ => _ < 10);

        // EfOrderBy rejects an ordering that repeats its default, which adding the key here does
        yield return () => new("EfOrderBy_key_list", $"defaultOrderedByKeys(orderBy: {{rank: descending}}, take: 5) {{ {oneReference} }}", _ => _ >= 30);
        yield return () => new("EfOrderBy_key_connection", $"defaultOrderedByKeyConnection(first: 5) {{ items {{ {oneReference} }} }}", _ => _ >= 30);

        // What splits the query
        yield return () => new("Split_list", $"splitList(orderBy: {{rank: ascending}}, take: 5) {{ {item} }}", Split: Split.Resolver);
        yield return () => new("Split_connection", $"splitConnection(first: 5) {{ items {{ {item} }} }}", Split: Split.Resolver);
        yield return () => new("Split_second_source", $"listSplitSecondSource {{ {item} }}", Split: Split.Resolver);
        yield return () => new("Split_after_applyProjection", $"applyProjectionThenSplit {{ {item} }}", Split: Split.Resolver);
        yield return () => new("Split_side_by_side_list", $"entities(orderBy: {{rank: ascending}}, take: 5) {{ {sideBySide} }}", Split: Split.SideBySide);
        yield return () => new("Split_side_by_side_connection", $"connection(first: 5) {{ items {{ {sideBySide} }} }}", Split: Split.SideBySide);
    }

    [Test]
    [MethodDataSource(nameof(PagedCases))]
    public Task Paged(Case @case) =>
        AssertConsistent(@case);

    /// <summary>
    /// The limits that are not on the chain of the query itself, which <see cref="SubqueryOrdering"/>
    /// orders. The fix in EF does not cover these, other than the first source of a join and the
    /// source of a SelectMany.
    /// </summary>
    public static IEnumerable<Func<Case>> SubqueryCases()
    {
        yield return () => new("Union_second_source", $"listUnion {{ {item} }}");
        yield return () => new("Union_first_source", $"listUnionOfTake {{ {item} }}");
        yield return () => new("Join_first_source", $"listTakeThenJoin {{ {item} }}");
        yield return () => new("Join_second_source", $"listJoinInner {{ {item} }}");
        yield return () => new("Distinct", $"listTakeThenDistinct {{ {item} }}");
        yield return () => new("SelectMany_source", $"listTakeThenSelectMany {{ {item} }}");
        yield return () => new("SelectMany_collection", $"listSelectMany {{ {item} }}");
        yield return () => new("GroupBy_source", $"listTakeThenGroup {{ {item} }}");
        yield return () => new("GroupBy_first", $"listGroupFirst {{ {item} }}");
        yield return () => new("Captured_contains", $"listContains {{ {item} }}");
        yield return () => new("Captured_any", $"listCapturedPredicate {{ {item} }}");
        yield return () => new("Predicate_navigation", $"listPredicate {{ {item} }}");
        yield return () => new("Predicate_unordered_navigation", $"listUnorderedPredicate {{ {item} }}");
        yield return () => new("Predicate_query", $"listDbSetPredicate {{ {item} }}");
        yield return () => new("MaxBy", $"listMaxBy {{ {item} }}");
        yield return () => new("MinBy", $"listMinBy {{ {item} }}");
        yield return () => new("MaxBy_query", $"listQueryableMaxBy {{ {item} }}");
        yield return () => new("MaxBy_group", $"listGroupMaxBy {{ {item} }}");
        yield return () => new("Filtered_include", "filteredInclude { display children { number children { owner } } }");
        yield return () => new("EfOrderBy_predicate", $"defaultOrderedPredicate {{ {oneReference} }}", _ => _ >= 30);
    }

    [Test]
    [MethodDataSource(nameof(SubqueryCases))]
    public Task Subquery(Case @case) =>
        AssertConsistent(@case);

    /// <summary>
    /// Limits that EF handles, or that have nothing to tie. These pass without the fix.
    /// </summary>
    public static IEnumerable<Func<Case>> UnaffectedCases()
    {
        yield return () => new("No_limit", $"entities(orderBy: {{rank: ascending}}) {{ {item} }}");
        yield return () => new("No_limit_nested_collections", $"entities(orderBy: {{rank: ascending}}) {{ {nested} }}");
        yield return () => new("No_limit_nested_collection_ordering", "entities { number category { name } children(orderBy: {rank: ascending}) { owner grandchildren { owner } } }");
        yield return () => new("No_limit_connection", $"connection {{ items {{ {item} }} }}");
        yield return () => new("No_reference", "entities(orderBy: {rank: ascending}, take: 5) { number children { owner } }");
        yield return () => new("No_reference_connection", "connection(first: 5) { items { number children { owner } } }");
        yield return () => new("No_collection", "ownerConnection(first: 5) { items { number category { name } } }");
        yield return () => new("Key_ordering", $"listKeyOrder {{ {item} }}");
        yield return () => new("Key_thenBy", $"listRankThenKeyOrder {{ {item} }}");
        yield return () => new("Key_EfOrderBy", $"defaultOrderedByKeyTake {{ {oneReference} }}", _ => _ >= 30);
        yield return () => new("First", $"first {{ {item} }}");
        yield return () => new("First_nested_collections", $"first {{ {nested} }}");
        yield return () => new("First_descending", $"firstDescending {{ {item} }}");
        yield return () => new("First_navigation_ordering", $"firstNavigationOrder {{ {item} }}");
        yield return () => new("First_unordered", $"firstUnordered {{ {item} }}");
        yield return () => new("First_distinct", $"firstDistinct {{ {item} }}");
        yield return () => new("First_union", $"firstUnion {{ {item} }}");
        yield return () => new("First_join", $"firstJoin {{ {item} }}");
        yield return () => new("First_select_navigation", $"firstSelectNavigation {{ {item} }}");
        yield return () => new("First_composite_key", $"compositeFirst {{ {oneReference} }}");
        yield return () => new("First_shadow_key", $"shadowKeyFirst {{ {oneReference} }}");
        yield return () => new("First_abstract", $"animalFirst {{ {oneReference} }}");
        yield return () => new("First_include", $"unprojectableFirst {{ {unprojectable} }}");
        yield return () => new("First_nested", $"secondary {{ queryFirst {{ {item} }} }}");
        yield return () => new("First_EfOrderBy", $"defaultOrderedFirst {{ {oneReference} }}", _ => _ >= 30);
        yield return () => new("First_EfOrderBy_key", $"defaultOrderedByKeyFirst {{ {oneReference} }}", _ => _ >= 30);
        yield return () => new("First_split", $"splitFirst {{ {item} }}", Split: Split.Resolver);
        yield return () => new("Single", $"single {{ {item} }}", _ => _ == 7);
        yield return () => new("ApplyProjection_first", $"applyProjectionFirst {{ {item} }}");
        yield return () => new("ApplyProjection_sync_first", $"applyProjectionSyncFirst {{ {item} }}");
        yield return () => new("ApplyProjection_unordered_first", $"applyProjectionUnorderedFirst {{ {item} }}");
        yield return () => new("ApplyProjection_EfOrderBy_first", $"defaultOrderedApplyProjectionFirst {{ {oneReference} }}", _ => _ >= 30);
        yield return () => new("ApplyProjection_single", $"applyProjectionSingle {{ {item} }}", _ => _ == 7);
        // AsSingleQuery stays when the request selects a collection, so there is the one statement
        yield return () => new("ApplyProjection_single_query", $"applyProjectionSingleQuery {{ {item} }}");
        yield return () => new("Group_unordered_first", $"listGroupUnorderedFirst {{ {item} }}");
        yield return () => new("Single_query", $"singleQueryConnection(first: 5) {{ items {{ {item} }} }}");
        // The first of an in memory list is its first item, so it is not ordered by its key
        yield return () => new("In_memory_list", $"listInMemory {{ {item} }}", _ => _ == 14);
    }

    [Test]
    [MethodDataSource(nameof(UnaffectedCases))]
    public Task Unaffected(Case @case) =>
        AssertConsistent(@case);

    /// <summary>
    /// A limit that can not be ordered, here since its ordering is random. The query is made single
    /// where it can load a collection. One that can not has the one statement as it is, and an
    /// AsSingleQuery on it does nothing, which the checks the context is given throw for.
    /// </summary>
    public static IEnumerable<Func<Case>> UndeterminedCases()
    {
        // The request selects a collection
        yield return () => new("Random_collection", $"randomTake {{ {item} }}");
        // It selects none, and the select projection loads only what it selects
        yield return () => new("Random_no_collection", "randomTake { number category { name } }");
        yield return () => new("Random_owner_projected", "ownerRandomTake { number category { name } }");
        yield return () => new("Random_auto_included_projected", "autoIncludedRandomTake { number category { name } }");
        // The entity is loaded whole, and brings no collection with it
        yield return () => new("Random_whole", "unprojectableRandomTake { number display }");
        // The entity is loaded whole, and brings the collections it owns, auto includes, or was told
        // to by the resolver
        yield return () => new("Random_whole_owner", "ownerRandomTake { number display category { name } }");
        yield return () => new("Random_whole_auto_included", "autoIncludedRandomTake { number display category { name } }");
        yield return () => new("Random_whole_resolver_include", "unprojectableRandomIncludeTake { number display category { name } }");
        yield return () => new("Random_resolver_include_projected", "unprojectableRandomIncludeTake { number category { name } }");    }

    [Test]
    [MethodDataSource(nameof(UndeterminedCases))]
    public Task Undetermined(Case @case) =>
        AssertConsistent(@case);

    /// <summary>
    /// A query that has no ties returns the same rows, in the same order, as it does without the fix.
    /// </summary>
    public static IEnumerable<Func<(string Name, Func<PagingDbContext, IQueryable<PagedEntity>> Query)>> OrderedQueries()
    {
        yield return () => ("OrderBy", _ => _.Entities.OrderBy(_ => _.Number).Take(5));
        yield return () => ("OrderByDescending", _ => _.Entities.OrderByDescending(_ => _.Number).Take(5));
        yield return () => ("OrderBy_key", _ => _.Entities.OrderBy(_ => _.Id).Take(5));
        yield return () => ("OrderByDescending_key", _ => _.Entities.OrderByDescending(_ => _.Id).Take(5));
        yield return () => ("OrderBy_thenBy", _ => _.Entities.OrderBy(_ => _.Number % 10).ThenBy(_ => _.Number).Skip(1).Take(5));
        yield return () => ("OrderBy_thenByDescending", _ => _.Entities.OrderBy(_ => _.Rank).ThenByDescending(_ => _.Number).Take(5));
        yield return () => ("OrderBy_navigation_key", _ => _.Entities.OrderBy(_ => _.Category.Id).ThenBy(_ => _.Number).Take(5));
        yield return () => ("OrderBy_reverse", _ => _.Entities.OrderBy(_ => _.Number).Reverse().Take(5));
        yield return () => ("OrderBy_take_orderBy", _ => _.Entities.OrderBy(_ => _.Number).Take(20).OrderByDescending(_ => _.Number).Take(5));
        yield return () => ("OrderBy_where", _ => _.Entities.OrderBy(_ => _.Number).Where(_ => _.Number > 5).Take(5));
        yield return () => ("OrderBy_ofType", _ => _.Entities.OrderBy(_ => _.Number).OfType<PagedEntity>().Take(5));
        // Order and OrderDescending order an entity by its key
        yield return () => ("Order", _ => _.Entities.Order().Take(5));
        yield return () => ("OrderDescending", _ => _.Entities.OrderDescending().Take(5));
        yield return () => ("OrderDescending_where", _ => _.Entities.OrderDescending().Where(_ => _.Number > 5).Take(5));
        yield return () => ("OrderDescending_thenBy", _ => _.Entities.OrderDescending().ThenBy(_ => _.Number).Take(5));
        yield return () => ("OrderDescending_reverse", _ => _.Entities.OrderDescending().Reverse().Take(5));
        yield return () => ("OrderDescending_in_union", _ => _.Entities.Where(_ => _.Number < 3).Union(_.Entities.OrderDescending().Take(5)));
        yield return () => ("OrderDescending_in_predicate", data => data.Entities.Where(_ => data.Entities.OrderDescending().Take(5).Contains(_)));
        yield return () => ("OrderBy_in_predicate", data => data.Entities.Where(_ => data.Entities.OrderByDescending(_ => _.Number).Take(5).Contains(_)));
        yield return () => ("First_in_predicate", data => data.Entities.Where(_ => data.Entities.OrderByDescending(_ => _.Number).First() == _));
        yield return () => ("Last_in_predicate", data => data.Entities.Where(_ => data.Entities.OrderBy(_ => _.Number).Last() == _));
        yield return () => ("ElementAt_in_predicate", data => data.Entities.Where(_ => data.Entities.OrderBy(_ => _.Number).ElementAt(3) == _));
        yield return () => ("MaxBy_in_predicate", data => data.Entities.Where(_ => data.Entities.MaxBy(_ => _.Number) == _));
        yield return () => ("MinBy_in_predicate", data => data.Entities.Where(_ => data.Entities.MinBy(_ => _.Number) == _));
        yield return () => ("MaxBy_replaces_ordering", data => data.Entities.Where(_ => data.Entities.OrderBy(_ => _.Number).MaxBy(_ => _.Number) == _));
        yield return () => ("MaxBy_group", _ => _.Entities.GroupBy(_ => _.CategoryId).Select(_ => _.MaxBy(_ => _.Number)!));
        // EF 12 changes what a null does here. The fix writes MaxBy and MinBy out the way EF 11 does, so
        // when this fails after an update of EF, TotalOrdering.OrderMinMaxBy has to follow what EF then does.
        yield return () => ("MaxBy_null", data => data.Entities.Where(_ => data.Entities.Where(_ => _.Number < 12 && (_.Number % 2 == 0 || _.Number == 3)).MaxBy(_ => _.Optional) == _));
        yield return () => ("MinBy_null", data => data.Entities.Where(_ => data.Entities.Where(_ => _.Number < 12 && (_.Number % 2 == 0 || _.Number == 3)).MinBy(_ => _.Optional) == _));
    }

    [Test]
    [MethodDataSource(nameof(OrderedQueries))]
    public async Task Rows_are_unchanged((string Name, Func<PagingDbContext, IQueryable<PagedEntity>> Query) ordered)
    {
        await using var data = NewContext(null, QuerySplittingBehavior.SplitQuery);
        var query = ordered.Query(data);
        var applied = SplitQueryOrdering.Apply(query, data.Model, () => data, limitFollows: false, callerComposes: false, loadsCollection: () => true);

        var expected = await query.Select(_ => _.Number).ToListAsync();
        var actual = await applied.Select(_ => _.Number).ToListAsync();

        await Assert.That(expected).IsNotEmpty();
        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>
    /// The ordering EfOrderBy applies is read from the context. A context of the same type that does
    /// not use it, and has been queried first, does not decide it for one that does.
    /// </summary>
    [Test]
    public async Task EfOrderBy_is_read_for_each_context()
    {
        await using var without = NewCustom(_ => { });
        await using var with = NewCustom(_ => _.UseDefaultOrderBy());

        var first = Apply(without);
        var second = Apply(with);

        await Assert.That(first).Contains("ORDER BY [d0].[Id]");
        await Assert.That(second).Contains("ORDER BY [d0].[Rank] DESC, [d0].[Id]");
        return;

        // In a predicate, since the part of the fix that orders that stays
        static string Apply(CustomDbContext data)
        {
            var query = data.DefaultOrdereds.Where(_ => data.DefaultOrdereds.Take(5).Contains(_));
            return SplitQueryOrdering.Apply(query, data.Model, () => data, false, false, () => true).ToQueryString();
        }
    }

    static CustomDbContext NewCustom(Action<DbContextOptionsBuilder> configure)
    {
        var builder = new DbContextOptionsBuilder<CustomDbContext>();
        builder.UseSqlServer("Server=unused", _ => _.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
        configure(builder);
        return new(builder.Options);
    }

    class CustomDbContext(DbContextOptions options) :
        DbContext(options)
    {
        public DbSet<PagedDefaultOrdered> DefaultOrdereds { get; set; } = null!;
    }

    /// <summary>
    /// Whether the caller splits the query is not known, other than when it can not be.
    /// </summary>
    [Test]
    public async Task ApplyProjection_leaves_a_single_query_as_it_is()
    {
        var service = new EfGraphQLService<PagingDbContext>(sqlInstance.Model, (_, _) => throw new("Should not be resolved"));
        await using var data = NewContext(new(), QuerySplittingBehavior.SplitQuery);
        var query = data.Entities.AsSingleQuery().OrderBy(_ => _.Rank).Take(5);

        var applied = service.ApplyProjection(new ResolveFieldContext(), query);

        await Assert.That(applied.Expression).IsSameReferenceAs(query.Expression);
    }

    [Test]
    public async Task ApplyProjection_leaves_a_query_of_a_provider_that_is_not_relational_as_it_is()
    {
        var builder = new DbContextOptionsBuilder<CustomDbContext>();
        builder.UseInMemoryDatabase("SplitQueryPagingTests");
        await using var data = new CustomDbContext(builder.Options);
        var service = new EfGraphQLService<CustomDbContext>(data.Model, (_, _) => throw new("Should not be resolved"));
        var query = data.DefaultOrdereds.OrderBy(_ => _.Rank).Take(5);

        var applied = service.ApplyProjection(new ResolveFieldContext(), query);

        await Assert.That(applied.Expression).IsSameReferenceAs(query.Expression);
    }

    /// <summary>
    /// The paging bug, in a query that does not involve GraphQL.EntityFramework.
    /// </summary>
    [Test]
    public async Task Split_query_paging_bug_is_still_in_EF()
    {
        await using var data = NewContext(new(), QuerySplittingBehavior.SplitQuery);
        var query = data.Entities
            .OrderBy(_ => _.Rank)
            .Skip(0)
            .Take(5)
            .Select(_ => new
            {
                _.Number,
                Category = _.Category.Name,
                Children = _.Children.Select(_ => _.Owner).ToList()
            });

        for (var run = 0; run < runs; run++)
        {
            try
            {
                await query.ToListAsync();
            }
            catch (DbQueryConcurrencyException)
            {
                return;
            }
        }

        throw new(
            """
            EF now orders the page of a split query by the key, so PagedOrdering is no longer needed.
            The TODO on it lists what to remove with it. The other tests here stay, and should pass.

            https://github.com/dotnet/efcore/issues/39206
            https://github.com/dotnet/efcore/pull/39687
            https://github.com/dotnet/efcore/commit/69af7468a80d592c78bed3af0130148ccdee9c9a
            """);
    }

    /// <summary>
    /// A resolver that limits the result of ApplyProjection has to order the query itself. One that
    /// ends it with a Single does not want it ordered, and which it does is not known. Goes with
    /// PagedOrdering, since the fix in EF covers this.
    /// </summary>
    [Test]
    public async Task ApplyProjection_does_not_order_an_unordered_query()
    {
        var @case = new Case("ApplyProjection_unordered_take", $"defaultOrderedApplyProjectionTake {{ {oneReference} }}");
        var exception = await Assert.ThrowsAsync<DbQueryConcurrencyException>(() => AssertConsistent(@case));
        await Assert.That(exception!.Message).StartsWith("The results of a split query could not be correlated");
    }

    /// <summary>
    /// A resolver can apply the projection in a field context it built, that a DbContext can not be
    /// resolved from.
    /// </summary>
    [Test]
    public async Task ApplyProjection_does_not_resolve_the_DbContext()
    {
        var service = new EfGraphQLService<PagingDbContext>(
            sqlInstance.Model,
            (_, _) => throw new("Should not be resolved"));
        await using var data = NewContext(new(), QuerySplittingBehavior.SingleQuery);
        // With a collection, since the checks the context is given reject splitting a query that loads none
        var query = data.Entities.AsSplitQuery().Include(_ => _.Children).Where(_ => _.Number == 7);

        var entity = await service.ApplyProjection(new ResolveFieldContext(), query).SingleAsync();

        await Assert.That(entity.Number).IsEqualTo(7);
    }

    /// <summary>
    /// The default ordering of EfOrderBy is read from the DbContext. Where one can not be resolved, a
    /// limit of an entity that has no ordering is left for EfOrderBy to order, and the query is not split.
    /// </summary>
    [Test]
    public async Task ApplyProjection_does_not_split_an_unordered_limit_when_the_DbContext_can_not_be_resolved()
    {
        var service = new EfGraphQLService<PagingDbContext>(
            sqlInstance.Model,
            (_, _) => throw new("Can not be resolved"));
        await using var data = NewContext(new(), QuerySplittingBehavior.SplitQuery);
        var query = data.DefaultOrdereds.Take(5);

        var applied = service.ApplyProjection(new ResolveFieldContext(), query);

        await Assert.That(applied.Expression is MethodCallExpression {Method.Name: "AsSingleQuery"}).IsTrue();
        var rows = await applied
            .Select(_ => new
            {
                _.Number,
                Category = _.Category.Name,
                Children = _.Children.Select(_ => _.Owner).ToList()
            })
            .ToListAsync();
        await Assert.That(rows.Count).IsEqualTo(5);
        foreach (var row in rows)
        {
            await Assert.That(row.Children).IsEquivalentTo([row.Number, row.Number]);
        }
    }

    /// <summary>
    /// A limit that is ordered has no need of the default ordering, and neither do rows that are
    /// not an entity, so a DbContext is not resolved for either.
    /// </summary>
    [Test]
    public async Task ApplyProjection_does_not_resolve_the_DbContext_for_a_limit_that_has_no_default_ordering()
    {
        var service = new EfGraphQLService<PagingDbContext>(
            sqlInstance.Model,
            (_, _) => throw new("Should not be resolved"));
        await using var data = NewContext(new(), QuerySplittingBehavior.SplitQuery);
        var ordered = data.DefaultOrdereds.OrderBy(_ => _.Number).Take(5);
        var values = data.Entities.Where(_ => data.Entities.Select(_ => _.Number).Distinct().Take(5).Contains(_.Number));

        var appliedOrdered = service.ApplyProjection(new ResolveFieldContext(), ordered);
        var appliedValues = service.ApplyProjection(new ResolveFieldContext(), values);

        await Assert.That(appliedOrdered.Expression is MethodCallExpression {Method.Name: "AsSingleQuery"}).IsFalse();
        await Assert.That(appliedValues.Expression is MethodCallExpression {Method.Name: "AsSingleQuery"}).IsFalse();
        await Assert.That(appliedOrdered.ToQueryString()).Contains("ORDER BY [d].[Number], [d].[Id]");
        await Assert.That(appliedValues.ToQueryString()).Contains("ORDER BY [e1].[Number]");
        await Assert.That(await appliedOrdered.CountAsync()).IsEqualTo(5);
        await Assert.That(await appliedValues.CountAsync()).IsEqualTo(5);
    }

    /// <summary>
    /// The key is in the ordering that selects the page, in both of the statements.
    /// </summary>
    [Test]
    public async Task Paged_sql()
    {
        var scrambler = new TieScrambler();
        await Execute(new("Paged_sql", "connection(first: 5) { items { number category { name } children { owner } } }"), scrambler);
        await Verify(scrambler.Commands);
    }

    /// <summary>
    /// A single query has only the one statement, so its SQL is left as it is.
    /// </summary>
    [Test]
    public async Task Single_query_sql()
    {
        var scrambler = new TieScrambler();
        await Execute(new("Single_query_sql", "connection(first: 5) { items { number category { name } children { owner } } }", Split: Split.Resolver), scrambler);
        await Verify(scrambler.Commands);
    }

    /// <summary>
    /// The default ordering of EfOrderBy, then the key.
    /// </summary>
    [Test]
    public async Task EfOrderBy_sql()
    {
        var scrambler = new TieScrambler();
        await Execute(new("EfOrderBy_sql", $"defaultOrderedTake {{ {oneReference} }}"), scrambler);
        await Verify(scrambler.Commands);
    }

    [Test]
    public async Task Scrambler_adds_to_every_ordering()
    {
        var sql = TieScrambler.Scramble(
            """
            select * from (
              select top(5) a, row_number() over(partition by a order by b) as row
              from t
              order by a desc, b
            ) as s
            inner join (select top(1) c from u) as v on v.c = s.a
            order by s.a
            offset 1 rows fetch next 2 rows only
            """);
        await Verify(sql)
            .Snapshot(
                """
                select * from (
                  select top(5) a, row_number() over(partition by a order by b, NEWID()) as row
                  from t
                  order by a desc, b, NEWID()
                ) as s
                inner join (select top(1) c from u ORDER BY NEWID()) as v on v.c = s.a
                order by s.a, NEWID()
                offset 1 rows fetch next 2 rows only
                """);
    }

    public enum Split
    {
        Context,
        Resolver,
        SideBySide
    }

    /// <param name="Expected">What the number of every row returned has to satisfy.</param>
    /// <param name="Split">What splits the query, so that the others do not.</param>
    public record Case(
        string Name,
        string Query,
        Func<int, bool>? Expected = null,
        Split Split = Split.Context)
    {
        public override string ToString() => Name;
    }

    static async Task AssertConsistent(Case @case)
    {
        for (var run = 0; run < runs; run++)
        {
            var data = await Execute(@case, new());
            var count = 0;
            AssertRows(data, @case, ref count);
            if (count == 0)
            {
                throw new($"Expected rows: {data}");
            }
        }
    }

    static PagingDbContext NewContext(TieScrambler? scrambler, QuerySplittingBehavior behavior)
    {
        var builder = new DbContextOptionsBuilder<PagingDbContext>();
        builder.UseSqlServer(database.ConnectionString, _ => _.UseQuerySplittingBehavior(behavior));
        if (scrambler is not null)
        {
            builder.AddInterceptors(scrambler);
        }

        // The fix must not add an ordering that does nothing, such as beneath a Single, or an
        // AsSingleQuery that does nothing, which is one on a query that loads no collection
        builder.ThrowOnAntiPatterns(_ =>
        {
            _.ThrowOnDiscardedOrderBy = true;
            _.ThrowOnConstantOrdering = true;
            _.ThrowOnIgnoredQuerySplitting = true;
        });
        return new(builder.Options);
    }

    static ServiceProvider provider = BuildProvider(false);
    static ServiceProvider sideBySideProvider = BuildProvider(true);

    static ServiceProvider BuildProvider(bool splitSideBySideCollections)
    {
        var services = new ServiceCollection();
        services.AddGraphQL(null);
        services.AddSingleton<PagingQuery>();
        services.AddSingleton<PagingSchema>();
        foreach (var type in PagingSchema.Types.Values)
        {
            services.TryAddSingleton(type);
        }

        EfGraphQLConventions.RegisterInContainer(
            services,
            (_, requestServices) => requestServices!.GetRequiredService<PagingDbContext>(),
            sqlInstance.Model,
            splitSideBySideCollections: splitSideBySideCollections);
        return services.BuildServiceProvider();
    }

    static async Task<JsonElement> Execute(Case @case, TieScrambler scrambler)
    {
        var behavior = QuerySplittingBehavior.SingleQuery;
        if (@case.Split == Split.Context)
        {
            behavior = QuerySplittingBehavior.SplitQuery;
        }

        var services = provider;
        if (@case.Split == Split.SideBySide)
        {
            services = sideBySideProvider;
        }

        await using var data = NewContext(scrambler, behavior);
        await using var requestServices = new ServiceCollection()
            .AddSingleton(data)
            .BuildServiceProvider();
        var result = await new EfDocumentExecuter().ExecuteWithErrorCheck(
            new()
            {
                Schema = services.GetRequiredService<PagingSchema>(),
                Query = $"{{ {@case.Query} }}",
                RequestServices = requestServices
            });

        using var document = JsonDocument.Parse(new GraphQLSerializer().Serialize(result));
        return document.RootElement.GetProperty("data").Clone();
    }

    // A row has a number, and everything in its collections has that number as its owner
    static void AssertRows(JsonElement element, Case @case, ref int count)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                AssertRows(child, @case, ref count);
            }

            return;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (!element.TryGetProperty("number", out var numberElement))
        {
            foreach (var property in element.EnumerateObject())
            {
                AssertRows(property.Value, @case, ref count);
            }

            return;
        }

        count++;
        var number = numberElement.GetInt32();
        if (@case.Expected is not null &&
            !@case.Expected(number))
        {
            throw new($"Row {number} was not expected");
        }

        AssertOwned(element, number);
        if (element.TryGetProperty("category", out var category) &&
            category.TryGetProperty("items", out var items) &&
            items.GetArrayLength() != 2)
        {
            throw new($"Row {number} has the wrong category items: {items}");
        }
    }

    static void AssertOwned(JsonElement element, int number)
    {
        foreach (var name in new[] {"children", "grandchildren", "tags", "toys", "owned"})
        {
            if (!element.TryGetProperty(name, out var items))
            {
                continue;
            }

            var owners = items.EnumerateArray()
                .Select(_ => _.GetProperty("owner").GetInt32())
                .ToList();
            if (!owners.SequenceEqual([number, number]))
            {
                throw new($"Row {number} has the wrong {name}, they belong to: {string.Join(", ", owners)}");
            }

            foreach (var item in items.EnumerateArray())
            {
                AssertOwned(item, number);
            }
        }
    }
}
