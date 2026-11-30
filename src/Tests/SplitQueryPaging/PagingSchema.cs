public class PagingSchema :
    GraphQL.Types.Schema
{
    public PagingSchema(IServiceProvider provider) :
        base(provider)
    {
        foreach (var (type, graphType) in Types)
        {
            RegisterTypeMapping(type, graphType);
        }

        Query = provider.GetRequiredService<PagingQuery>();
        RegisterType(typeof(PagedDogGraph));
        RegisterType(typeof(PagedCatGraph));
    }

    public static IReadOnlyDictionary<Type, Type> Types { get; } = new Dictionary<Type, Type>
    {
        [typeof(PagedCategory)] = typeof(PagedCategoryGraph),
        [typeof(PagedCategoryItem)] = typeof(PagedCategoryItemGraph),
        [typeof(PagedSecondary)] = typeof(PagedSecondaryGraph),
        [typeof(PagedToy)] = typeof(PagedToyGraph),
        [typeof(PagedOwner)] = typeof(PagedOwnerGraph),
        [typeof(PagedFilteredInclude)] = typeof(PagedFilteredIncludeGraph),
        [typeof(PagedFilteredIncludeChild)] = typeof(PagedFilteredIncludeChildGraph),
        [typeof(PagedFilteredIncludeGrandchild)] = typeof(PagedFilteredIncludeGrandchildGraph),
        [typeof(PagedOwned)] = typeof(PagedOwnedGraph),
        [typeof(PagedOwnedReference)] = typeof(PagedOwnedReferenceGraph),
        [typeof(PagedAutoIncluded)] = typeof(PagedAutoIncludedGraph),
        [typeof(PagedAutoIncludedChild)] = typeof(PagedAutoIncludedChildGraph),
        [typeof(PagedEntity)] = typeof(PagedEntityGraph),
        [typeof(PagedChild)] = typeof(PagedChildGraph),
        [typeof(PagedGrandchild)] = typeof(PagedGrandchildGraph),
        [typeof(PagedTag)] = typeof(PagedTagGraph),
        [typeof(PagedComposite)] = typeof(PagedCompositeGraph),
        [typeof(PagedCompositeChild)] = typeof(PagedCompositeChildGraph),
        [typeof(PagedAnimal)] = typeof(PagedAnimalGraph),
        [typeof(PagedDog)] = typeof(PagedDogGraph),
        [typeof(PagedCat)] = typeof(PagedCatGraph),
        [typeof(PagedAnimalChild)] = typeof(PagedAnimalChildGraph),
        [typeof(PagedUnprojectable)] = typeof(PagedUnprojectableGraph),
        [typeof(PagedUnprojectableChild)] = typeof(PagedUnprojectableChildGraph),
        [typeof(PagedShadowKey)] = typeof(PagedShadowKeyGraph),
        [typeof(PagedShadowKeyChild)] = typeof(PagedShadowKeyChildGraph),
        [typeof(PagedDefaultOrdered)] = typeof(PagedDefaultOrderedGraph),
        [typeof(PagedDefaultOrderedChild)] = typeof(PagedDefaultOrderedChildGraph),
        [typeof(PagedDefaultOrderedByKey)] = typeof(PagedDefaultOrderedByKeyGraph),
        [typeof(PagedDefaultOrderedByKeyChild)] = typeof(PagedDefaultOrderedByKeyChildGraph)
    };
}

public class PagingQuery :
    QueryGraphType<PagingDbContext>
{
    public PagingQuery(IEfGraphQLService<PagingDbContext> service) :
        base(service)
    {
        AddLists();
        AddConnections();
        AddSubqueries();
        AddFirsts();
        AddSingles();
        AddApplyProjections();
        AddOtherEntities();
        AddSplits();
        AddUndetermined();
        AddSingleField(
            name: "secondary",
            resolve: _ => _.DbContext.Set<PagedSecondary>());
    }

    void AddLists()
    {
        AddQueryField(
            name: "entities",
            resolve: _ => _.DbContext.Entities);
        AddQueryField(
            name: "listTake",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(5));
        AddQueryField(
            name: "listSkipTake",
            resolve: _ => _.DbContext.Entities.OrderByDescending(_ => _.Rank).Skip(3).Take(5));
        AddQueryField(
            name: "listTakeThenWhere",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(5).Where(_ => _.Number >= 0));
        AddQueryField(
            name: "listTakeThenTake",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(20).OrderByDescending(_ => _.Rank).Take(5));
        AddQueryField(
            name: "listOrderThenWhere",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Where(_ => _.Number >= 0).AsNoTracking().Take(5));
        AddQueryField(
            name: "listOrderThenInclude",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Include(_ => _.Category).Take(5));
        AddQueryField(
            name: "listDistinct",
            resolve: _ => _.DbContext.Entities.Distinct().OrderBy(_ => _.Rank).Take(5));
        AddQueryField(
            name: "listThenBy",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).ThenByDescending(_ => _.Category.Name).Take(5));
        AddQueryField(
            name: "listNavigationOrder",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Category.Name).Take(5));
        AddQueryField(
            name: "listComputedOrder",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank * 2 + 1).Take(5));
        AddQueryField(
            name: "listUnorderedTake",
            resolve: _ => _.DbContext.Entities.Take(5));
        AddQueryField(
            name: "listKeyOrder",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Id).Take(5));
        AddQueryField(
            name: "listRankThenKeyOrder",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).ThenBy(_ => _.Id).Take(5));
        // The ordering is of another entity than the one selected
        AddQueryField(
            name: "listSelectNavigation",
            resolve: _ => _.DbContext.Children.OrderBy(_ => _.Rank).Take(5).Select(_ => _.Parent));
        AddQueryField(
            name: "listSelectNavigationThenTake",
            resolve: _ => _.DbContext.Children.OrderBy(_ => _.Rank).Select(_ => _.Parent).Take(5));
        // The ordering is of something that is not an entity
        AddQueryField(
            name: "listJoin",
            resolve: _ => _.DbContext.Entities
                .Join(
                    _.DbContext.Categories,
                    entity => entity.CategoryId,
                    category => category.Id,
                    (entity, category) => new
                    {
                        entity,
                        category
                    })
                .OrderBy(_ => _.category.Name)
                .Take(5)
                .Select(_ => _.entity));
        AddQueryField(
            name: "listJoinThenTake",
            resolve: _ => _.DbContext.Entities
                .Join(
                    _.DbContext.Categories,
                    entity => entity.CategoryId,
                    category => category.Id,
                    (entity, category) => new
                    {
                        entity,
                        category
                    })
                .OrderBy(_ => _.category.Name)
                .Select(_ => _.entity)
                .Take(5));
    }

    // The rows depend on a limit that is not on the chain of the query itself
    void AddSubqueries()
    {
        AddQueryField(
            name: "listUnion",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number < 20)
                .Union(_.DbContext.Entities.Where(_ => _.Number >= 20).OrderBy(_ => _.Rank).Take(5)));
        AddQueryField(
            name: "listContains",
            resolve: context =>
            {
                var ids = context.DbContext.Entities.OrderBy(_ => _.Rank).Take(5).Select(_ => _.Id);
                return context.DbContext.Entities.Where(_ => ids.Contains(_.Id));
            });
        AddQueryField(
            name: "listJoinInner",
            resolve: _ => _.DbContext.Entities
                .Join(
                    _.DbContext.Entities.OrderBy(_ => _.Rank).Take(5),
                    _ => _.Id,
                    _ => _.Id,
                    (outer, inner) => outer));
        AddQueryField(
            name: "listUnionOfTake",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number < 20).OrderBy(_ => _.Rank).Take(5)
                .Union(_.DbContext.Entities.Where(_ => _.Number >= 20)));
        AddQueryField(
            name: "listTakeThenDistinct",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(5).Distinct());
        AddQueryField(
            name: "listTakeThenJoin",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(5)
                .Join(
                    _.DbContext.Categories,
                    entity => entity.CategoryId,
                    category => category.Id,
                    (entity, category) => entity));
        AddQueryField(
            name: "listTakeThenSelectMany",
            resolve: _ => _.DbContext.Categories.OrderBy(_ => _.Name).Take(2).SelectMany(_ => _.Entities));
        AddQueryField(
            name: "listTakeThenGroup",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(10)
                .GroupBy(_ => _.CategoryId)
                .Select(_ => _.OrderBy(_ => _.Number).First()));
        AddQueryField(
            name: "listUnorderedUnionTake",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number < 20)
                .Union(_.DbContext.Entities.Where(_ => _.Number >= 20))
                .Take(5));
        AddQueryField(
            name: "listUnorderedJoinTake",
            resolve: _ => _.DbContext.Entities
                .Join(
                    _.DbContext.Categories,
                    entity => entity.CategoryId,
                    category => category.Id,
                    (entity, category) => new
                    {
                        entity,
                        category
                    })
                .Take(5)
                .Select(_ => _.entity));
        AddQueryField(
            name: "listOrderThenJoinTake",
            resolve: _ => _.DbContext.Entities
                .OrderBy(_ => _.Rank)
                .Join(
                    _.DbContext.Categories,
                    entity => entity.CategoryId,
                    category => category.Id,
                    (entity, category) => entity)
                .Take(5));
        AddQueryField(
            name: "listQuerySyntax",
            resolve: context =>
                (from entity in context.DbContext.Entities
                    join category in context.DbContext.Categories on entity.CategoryId equals category.Id
                    join secondary in context.DbContext.Set<PagedSecondary>() on entity.SecondaryId equals secondary.Id
                    orderby category.Name, secondary.Name
                    select entity).Take(5));
        AddQueryField(
            name: "listGroupOrderTake",
            resolve: _ => _.DbContext.Entities
                .GroupBy(_ => _.CategoryId)
                .OrderBy(_ => _.Count())
                .Take(2)
                .Select(_ => _.OrderBy(_ => _.Number).First()));
        AddQueryField(
            name: "listUnorderedSelectTake",
            resolve: _ => _.DbContext.Children.Select(_ => _.Parent).Take(5));
        AddQueryField(
            name: "listUnorderedPredicate",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Category.Entities.First().Number == _.Number));
        AddQueryField(
            name: "listCapturedPredicate",
            resolve: context =>
            {
                var categories = context.DbContext.Categories.OrderBy(_ => _.Name).Take(1);
                return context.DbContext.Entities.Where(_ => categories.Any(category => category.Id == _.CategoryId));
            });
        AddQueryField(
            name: "listMaxBy",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Category.Entities.MaxBy(_ => _.Rank)!.Number == _.Number));
        AddQueryField(
            name: "listMinBy",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Category.Entities.MinBy(_ => _.Rank)!.Number == _.Number));
        AddQueryField(
            name: "listQueryableMaxBy",
            resolve: context => context.DbContext.Entities
                .Where(_ => context.DbContext.Set<PagedCategory>().MaxBy(_ => _.Name)!.Id == _.CategoryId));
        AddQueryField(
            name: "listGroupMaxBy",
            resolve: _ => _.DbContext.Entities.GroupBy(_ => _.CategoryId).Select(_ => _.MaxBy(_ => _.Rank)!));
        AddQueryField(
            name: "defaultOrderedReverseTake",
            resolve: _ => _.DbContext.DefaultOrdereds.Reverse().Take(5));
        AddQueryField(
            name: "listDbSetPredicate",
            resolve: context => context.DbContext.Entities
                .Where(_ => context.DbContext.Set<PagedCategory>().OrderBy(_ => _.Name).First().Id == _.CategoryId));
        // The first of an in memory list is its first item, whatever its key
        AddQueryField(
            name: "listInMemory",
            resolve: context =>
            {
                var list = context.DbContext.Entities.Where(_ => _.Number == 13 || _.Number == 14).OrderByDescending(_ => _.Number).ToList();
                return context.DbContext.Entities.Where(_ => _.Number == list.First().Number);
            });
        AddQueryField(
            name: "listGroupUnorderedFirst",
            resolve: _ => _.DbContext.Entities.GroupBy(_ => _.CategoryId).Select(_ => _.First()));
        AddQueryField(
            name: "listSplitSecondSource",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number < 20)
                .Union(_.DbContext.Entities.Where(_ => _.Number >= 20).AsSplitQuery())
                .OrderBy(_ => _.Rank)
                .Take(5));
        AddQueryField(
            name: "listGroupFirst",
            resolve: _ => _.DbContext.Entities.GroupBy(_ => _.CategoryId).Select(_ => _.OrderBy(_ => _.Rank).First()));
        AddQueryField(
            name: "listSelectMany",
            resolve: _ => _.DbContext.Categories.SelectMany(_ => _.Entities.OrderBy(_ => _.Rank).Take(1)));
        AddQueryField(
            name: "listPredicate",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Category.Entities.OrderBy(_ => _.Rank).First().Number == _.Number));
        AddFirstField(
            name: "firstDistinct",
            resolve: _ => _.DbContext.Entities.Distinct().OrderBy(_ => _.Rank));
        AddFirstField(
            name: "firstSelectNavigation",
            resolve: _ => _.DbContext.Children.OrderBy(_ => _.Rank).Select(_ => _.Parent));
        AddFirstField(
            name: "firstUnion",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number < 20).Union(_.DbContext.Entities.Where(_ => _.Number >= 20)).OrderBy(_ => _.Rank));
        AddFirstField(
            name: "firstJoin",
            resolve: _ => _.DbContext.Entities
                .Join(
                    _.DbContext.Categories,
                    entity => entity.CategoryId,
                    category => category.Id,
                    (entity, category) => new
                    {
                        entity,
                        category
                    })
                .OrderBy(_ => _.category.Name)
                .Select(_ => _.entity));
        AddQueryConnectionField(
            name: "connectionDistinct",
            resolve: _ => _.DbContext.Entities.Distinct().OrderBy(_ => _.Rank));
        AddQueryConnectionField(
            name: "connectionUnion",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number < 20).Union(_.DbContext.Entities.Where(_ => _.Number >= 20)).OrderBy(_ => _.Rank));
    }

    void AddConnections()
    {
        AddQueryConnectionField(
            name: "connection",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank));
        AddQueryConnectionField(
            name: "connectionDescending",
            resolve: _ => _.DbContext.Entities.OrderByDescending(_ => _.Rank));
        AddQueryConnectionField(
            name: "connectionNavigationOrder",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Category.Name));
        AddQueryConnectionField(
            name: "connectionTake",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(20).OrderBy(_ => _.Rank));
    }

    void AddFirsts()
    {
        AddFirstField(
            name: "first",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank));
        AddFirstField(
            name: "firstDescending",
            resolve: _ => _.DbContext.Entities.OrderByDescending(_ => _.Rank));
        AddFirstField(
            name: "firstNavigationOrder",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Category.Name));
        AddFirstField(
            name: "firstUnordered",
            resolve: _ => _.DbContext.Entities);
        AddFirstField(
            name: "firstTake",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(5));
    }

    void AddSingles()
    {
        AddSingleField(
            name: "single",
            resolve: _ => _.DbContext.Entities.Where(_ => _.Number == 7));
        AddSingleField(
            name: "singleTake",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).Take(1));
        AddSingleField(
            name: "singleUnorderedTake",
            resolve: _ => _.DbContext.Entities.Take(1));
    }

    // Resolvers that build a query of their own, and page it after the projection was applied
    void AddApplyProjections()
    {
        Field<ListGraphType<PagedEntityGraph>>("applyProjectionTake")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.OrderBy(_ => _.Rank);
                return await GraphQlService.ApplyProjection(_, query).Take(5).ToListAsync();
            });
        Field<ListGraphType<PagedEntityGraph>>("applyProjectionSkipTake")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.OrderBy(_ => _.Rank);
                return await GraphQlService.ApplyProjection(_, query).Skip(3).Take(5).ToListAsync();
            });
        Field<ListGraphType<PagedEntityGraph>>("applyProjectionThenSplit")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.OrderBy(_ => _.Rank);
                return await GraphQlService.ApplyProjection(_, query).AsSplitQuery().Take(5).ToListAsync();
            });
        Field<PagedEntityGraph>("applyProjectionFirst")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.OrderBy(_ => _.Rank);
                return await GraphQlService.ApplyProjection(_, query).FirstAsync();
            });
        Field<PagedEntityGraph>("applyProjectionSyncFirst")
            .Resolve(_ =>
            {
                var query = ResolveDbContext(_).Entities.OrderBy(_ => _.Rank);
                return GraphQlService.ApplyProjection(_, query).First();
            });
        Field<PagedEntityGraph>("applyProjectionUnorderedFirst")
            .ResolveAsync(async _ => await GraphQlService.ApplyProjection(_, ResolveDbContext(_).Entities).FirstAsync());
        Field<PagedEntityGraph>("applyProjectionSingle")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.Where(_ => _.Number == 7);
                return await GraphQlService.ApplyProjection(_, query).SingleAsync();
            });
        // The resolver made it single. That is removed when the request selects no collection, and the
        // context then splits the collections the entity owns.
        Field<ListGraphType<PagedEntityGraph>>("applyProjectionSingleQuery")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.AsSingleQuery().OrderBy(_ => _.Rank);
                return await GraphQlService.ApplyProjection(_, query).Take(5).ToListAsync();
            });
        Field<ListGraphType<PagedOwnerGraph>>("applyProjectionSingleQueryOfOwners")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Owners.AsSingleQuery().OrderBy(_ => _.Rank);
                return await GraphQlService.ApplyProjection(_, query).Take(5).ToListAsync();
            });
        Field<ListGraphType<PagedEntityGraph>>("applyProjectionToTaken")
            .ResolveAsync(async _ =>
            {
                var query = ResolveDbContext(_).Entities.OrderBy(_ => _.Rank).Take(5);
                return await GraphQlService.ApplyProjection(_, query).ToListAsync();
            });
    }

    void AddOtherEntities()
    {
        AddQueryField(
            name: "composites",
            resolve: _ => _.DbContext.Composites);
        AddQueryConnectionField(
            name: "compositeConnection",
            resolve: _ => _.DbContext.Composites.OrderBy(_ => _.Rank));
        AddFirstField(
            name: "compositeFirst",
            resolve: _ => _.DbContext.Composites.OrderBy(_ => _.Rank));

        AddQueryField(
            name: "animals",
            resolve: _ => _.DbContext.Animals);
        AddQueryConnectionField(
            name: "animalConnection",
            resolve: _ => _.DbContext.Animals.OrderBy(_ => _.Rank));
        AddFirstField(
            name: "animalFirst",
            resolve: _ => _.DbContext.Animals.OrderBy(_ => _.Rank));
        AddQueryConnectionField(
            name: "dogConnection",
            resolve: _ => _.DbContext.Animals.OfType<PagedDog>().OrderBy(_ => _.Rank));

        AddQueryField(
            name: "unprojectables",
            resolve: _ => _.DbContext.Unprojectables);
        AddQueryConnectionField(
            name: "unprojectableConnection",
            resolve: _ => _.DbContext.Unprojectables.OrderBy(_ => _.Rank));
        AddFirstField(
            name: "unprojectableFirst",
            resolve: _ => _.DbContext.Unprojectables.OrderBy(_ => _.Rank));

        AddQueryField(
            name: "unprojectableResolverInclude",
            resolve: _ => _.DbContext.Unprojectables.OrderBy(_ => _.Rank).Include(_ => _.Children).Take(5));
        AddQueryField(
            name: "filteredInclude",
            resolve: _ => _.DbContext.FilteredIncludes
                .OrderBy(_ => _.Id)
                .Include(_ => _.Children.OrderBy(_ => _.Rank).Take(3))
                .ThenInclude(_ => _.Children));
        AddQueryConnectionField(
            name: "ownerConnection",
            resolve: _ => _.DbContext.Owners.OrderBy(_ => _.Rank));
        AddQueryConnectionField(
            name: "autoIncludedConnection",
            resolve: _ => _.DbContext.AutoIncludeds.OrderBy(_ => _.Rank));

        AddQueryField(
            name: "shadowKeys",
            resolve: _ => _.DbContext.ShadowKeys);
        AddQueryConnectionField(
            name: "shadowKeyConnection",
            resolve: _ => _.DbContext.ShadowKeys.OrderBy(_ => _.Rank));
        AddFirstField(
            name: "shadowKeyFirst",
            resolve: _ => _.DbContext.ShadowKeys.OrderBy(_ => _.Rank));

        AddQueryField(
            name: "defaultOrderedTake",
            resolve: _ => _.DbContext.DefaultOrdereds.Take(5));
        AddFirstField(
            name: "defaultOrderedFirst",
            resolve: _ => _.DbContext.DefaultOrdereds);
        AddSingleField(
            name: "defaultOrderedSingleTake",
            resolve: _ => _.DbContext.DefaultOrdereds.Take(1));
        Field<PagedDefaultOrderedGraph>("defaultOrderedApplyProjectionFirst")
            .ResolveAsync(async _ => await GraphQlService.ApplyProjection(_, ResolveDbContext(_).DefaultOrdereds).FirstAsync());
        Field<ListGraphType<PagedDefaultOrderedGraph>>("defaultOrderedApplyProjectionTake")
            .ResolveAsync(async _ => await GraphQlService.ApplyProjection(_, ResolveDbContext(_).DefaultOrdereds).Take(5).ToListAsync());

        AddQueryField(
            name: "defaultOrderedWhereTake",
            resolve: _ => _.DbContext.DefaultOrdereds.Where(_ => _.Number < 30).Take(5));
        AddQueryField(
            name: "defaultOrderedPredicate",
            resolve: context => context.DbContext.DefaultOrdereds
                .Where(_ => context.DbContext.Set<PagedDefaultOrdered>().Take(5).Contains(_)));
        AddQueryField(
            name: "defaultOrderedByKeyTake",
            resolve: _ => _.DbContext.DefaultOrderedByKeys.Take(5));

        AddQueryField(
            name: "defaultOrderedByKeys",
            resolve: _ => _.DbContext.DefaultOrderedByKeys);
        AddQueryConnectionField(
            name: "defaultOrderedByKeyConnection",
            resolve: _ => _.DbContext.DefaultOrderedByKeys.OrderByDescending(_ => _.Rank));
        AddFirstField(
            name: "defaultOrderedByKeyFirst",
            resolve: _ => _.DbContext.DefaultOrderedByKeys);
    }

    void AddSplits()
    {
        AddQueryConnectionField(
            name: "splitConnection",
            resolve: _ => _.DbContext.Entities.AsSplitQuery().OrderBy(_ => _.Rank));
        AddQueryField(
            name: "splitList",
            resolve: _ => _.DbContext.Entities.AsSplitQuery());
        AddFirstField(
            name: "splitFirst",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Rank).AsSplitQuery());
        AddQueryConnectionField(
            name: "singleQueryConnection",
            resolve: _ => _.DbContext.Entities.AsSingleQuery().OrderBy(_ => _.Rank));
    }

    // Limits that can not be ordered, since the ordering is random. It reads the row, since one that
    // does not is constant as far as the checks the context is given can tell.
    void AddUndetermined()
    {
        AddQueryField(
            name: "randomTake",
            resolve: _ => _.DbContext.Entities.OrderBy(_ => _.Number >= 0 ? Guid.NewGuid() : Guid.Empty).Take(5));
        AddQueryField(
            name: "unprojectableRandomTake",
            resolve: _ => _.DbContext.Unprojectables.OrderBy(_ => _.Number >= 0 ? Guid.NewGuid() : Guid.Empty).Take(5));
        AddQueryField(
            name: "unprojectableRandomIncludeTake",
            resolve: _ => _.DbContext.Unprojectables.OrderBy(_ => _.Number >= 0 ? Guid.NewGuid() : Guid.Empty).Include(_ => _.Children).Take(5));
        AddQueryField(
            name: "ownerRandomTake",
            resolve: _ => _.DbContext.Owners.OrderBy(_ => _.Number >= 0 ? Guid.NewGuid() : Guid.Empty).Take(5));
        AddQueryField(
            name: "autoIncludedRandomTake",
            resolve: _ => _.DbContext.AutoIncludeds.OrderBy(_ => _.Number >= 0 ? Guid.NewGuid() : Guid.Empty).Take(5));
    }
}

public class PagedCategoryGraph :
    EfObjectGraphType<PagingDbContext, PagedCategory>
{
    public PagedCategoryGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedSecondaryGraph :
    EfObjectGraphType<PagingDbContext, PagedSecondary>
{
    public PagedSecondaryGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service)
    {
        // Query fields below the root
        AddQueryField(
            name: "queryEntities",
            resolve: context => context.DbContext.Entities.Where(_ => _.SecondaryId == context.Source.Id));
        AddQueryConnectionField(
            name: "queryConnection",
            resolve: context => context.DbContext.Entities.Where(_ => _.SecondaryId == context.Source.Id).OrderBy(_ => _.Rank));
        AddFirstField(
            name: "queryFirst",
            resolve: context => context.DbContext.Entities.Where(_ => _.SecondaryId == context.Source.Id).OrderBy(_ => _.Rank));
        AutoMap();
    }
}

public class PagedToyGraph :
    EfObjectGraphType<PagingDbContext, PagedToy>
{
    public PagedToyGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedAutoIncludedGraph :
    EfObjectGraphType<PagingDbContext, PagedAutoIncluded>
{
    public PagedAutoIncludedGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedAutoIncludedChildGraph :
    EfObjectGraphType<PagingDbContext, PagedAutoIncludedChild>
{
    public PagedAutoIncludedChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedFilteredIncludeGraph :
    EfObjectGraphType<PagingDbContext, PagedFilteredInclude>
{
    public PagedFilteredIncludeGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedFilteredIncludeChildGraph :
    EfObjectGraphType<PagingDbContext, PagedFilteredIncludeChild>
{
    public PagedFilteredIncludeChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedFilteredIncludeGrandchildGraph :
    EfObjectGraphType<PagingDbContext, PagedFilteredIncludeGrandchild>
{
    public PagedFilteredIncludeGrandchildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedOwnerGraph :
    EfObjectGraphType<PagingDbContext, PagedOwner>
{
    public PagedOwnerGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service)
    {
        Field<ListGraphType<PagedOwnedGraph>>("owned");
        Field<PagedOwnedReferenceGraph>("reference");
        AutoMap(["Owned", "Reference"]);
    }
}

public class PagedOwnedGraph :
    ObjectGraphType<PagedOwned>
{
    public PagedOwnedGraph() =>
        Field(_ => _.Owner);
}

public class PagedOwnedReferenceGraph :
    ObjectGraphType<PagedOwnedReference>
{
    public PagedOwnedReferenceGraph()
    {
        Field(_ => _.Value);
        Field<ListGraphType<PagedOwnedGraph>>("items");
    }
}

public class PagedCategoryItemGraph :
    EfObjectGraphType<PagingDbContext, PagedCategoryItem>
{
    public PagedCategoryItemGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedEntityGraph :
    EfObjectGraphType<PagingDbContext, PagedEntity>
{
    public PagedEntityGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedChildGraph :
    EfObjectGraphType<PagingDbContext, PagedChild>
{
    public PagedChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedGrandchildGraph :
    EfObjectGraphType<PagingDbContext, PagedGrandchild>
{
    public PagedGrandchildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedTagGraph :
    EfObjectGraphType<PagingDbContext, PagedTag>
{
    public PagedTagGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedCompositeGraph :
    EfObjectGraphType<PagingDbContext, PagedComposite>
{
    public PagedCompositeGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedCompositeChildGraph :
    EfObjectGraphType<PagingDbContext, PagedCompositeChild>
{
    public PagedCompositeChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedAnimalGraph(IEfGraphQLService<PagingDbContext> service) :
    EfInterfaceGraphType<PagingDbContext, PagedAnimal>(service);

public class PagedDogGraph :
    EfObjectGraphType<PagingDbContext, PagedDog>
{
    public PagedDogGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service)
    {
        AutoMap();
        Interface<PagedAnimalGraph>();
        IsTypeOf = _ => _ is PagedDog;
    }
}

public class PagedCatGraph :
    EfObjectGraphType<PagingDbContext, PagedCat>
{
    public PagedCatGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service)
    {
        AutoMap();
        Interface<PagedAnimalGraph>();
        IsTypeOf = _ => _ is PagedCat;
    }
}

public class PagedAnimalChildGraph :
    EfObjectGraphType<PagingDbContext, PagedAnimalChild>
{
    public PagedAnimalChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedUnprojectableGraph :
    EfObjectGraphType<PagingDbContext, PagedUnprojectable>
{
    public PagedUnprojectableGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedUnprojectableChildGraph :
    EfObjectGraphType<PagingDbContext, PagedUnprojectableChild>
{
    public PagedUnprojectableChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedShadowKeyGraph :
    EfObjectGraphType<PagingDbContext, PagedShadowKey>
{
    public PagedShadowKeyGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedShadowKeyChildGraph :
    EfObjectGraphType<PagingDbContext, PagedShadowKeyChild>
{
    public PagedShadowKeyChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedDefaultOrderedGraph :
    EfObjectGraphType<PagingDbContext, PagedDefaultOrdered>
{
    public PagedDefaultOrderedGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedDefaultOrderedChildGraph :
    EfObjectGraphType<PagingDbContext, PagedDefaultOrderedChild>
{
    public PagedDefaultOrderedChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedDefaultOrderedByKeyGraph :
    EfObjectGraphType<PagingDbContext, PagedDefaultOrderedByKey>
{
    public PagedDefaultOrderedByKeyGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}

public class PagedDefaultOrderedByKeyChildGraph :
    EfObjectGraphType<PagingDbContext, PagedDefaultOrderedByKeyChild>
{
    public PagedDefaultOrderedByKeyChildGraph(IEfGraphQLService<PagingDbContext> service) :
        base(service) =>
        AutoMap();
}
