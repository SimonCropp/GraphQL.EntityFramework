public class Query :
    QueryGraphType<IntegrationDbContext>
{
    public Query(IEfGraphQLService<IntegrationDbContext> efGraphQlService)
        :
        base(efGraphQlService)
    {
        AddQueryField(
            name: "customType",
            resolve: _ => _.DbContext.CustomTypeEntities);

        AddQueryField(
            name: "skipLevel",
            resolve: _ => _.DbContext.Level1Entities,
            graphType: typeof(SkipLevelGraph));

        AddQueryField(
            name: "queryFieldWithInclude",
            resolve: context =>
            {
                var dataContext = context.DbContext;
                return dataContext
                    .IncludeNonQueryableBs.AsQueryable()
                    .Select(_ => _.IncludeNonQueryableA);
            });

        AddQueryField(
            name: "manyChildren",
            resolve: _ => _.DbContext.WithManyChildrenEntities);

        AddQueryField(
            name: "withItems",
            resolve: _ => _.DbContext.WithItemsEntities);

        AddQueryField(
            name: "level1Entities",
            resolve: _ => _.DbContext.Level1Entities);

        AddQueryField(
            name: "withNullableEntities",
            resolve: _ => _.DbContext.WithNullableEntities);

        AddQueryField(
            name: "namedEntities",
            resolve: _ => _.DbContext.NamedEntities);

        AddQueryField(
            name: "misNamed",
            resolve: _ => _.DbContext.WithMisNamedQueryParentEntities);

        AddQueryField(
            name: "parentEntities",
            resolve: _ => _.DbContext.ParentEntities);

        AddQueryField(
            name: "orderedParentEntities",
            resolve: _ => _.DbContext.ParentEntities.OrderByDescending(_ => _.Property));

        AddQueryField(
            name: "childEntities",
            resolve: _ => _.DbContext.ChildEntities);

        AddQueryField(
            name: "dateEntities",
            resolve: _ => _.DbContext.DateEntities);

        AddQueryField(
            name: "enumEntities",
            resolve: _ => _.DbContext.EnumEntities);

        AddQueryField(
            name: "stringEntities",
            resolve: _ => _.DbContext.StringEntities);

        AddQueryField(
            name: "timeEntities",
            resolve: _ => _.DbContext.TimeEntities);

        efGraphQlService
            .AddQueryConnectionField<ParentGraphType, ParentEntity>(
                this,
                name: "parentEntitiesConnection",
                resolve: _ => _.DbContext.ParentEntities.OrderBy(_ => _.Property))
            .PageSize(10);

        // Split for the children a request might select. With none selected the split does nothing.
        efGraphQlService
            .AddQueryConnectionField<ParentGraphType, ParentEntity>(
                this,
                name: "splitParentEntitiesConnection",
                resolve: _ => _.DbContext.ParentEntities.AsSplitQuery().OrderBy(_ => _.Property))
            .PageSize(10);

        efGraphQlService.AddQueryConnectionField<ChildGraphType, ChildEntity>(
            this,
            name: "childEntitiesConnection",
            resolve: _ => _.DbContext.ChildEntities.OrderBy(_ => _.Parent));

        efGraphQlService.AddQueryConnectionField<ChildGraphType, ChildEntity>(
            this,
            name: "childEntitiesConnectionOmitQueryArguments",
            resolve: _ => _.DbContext.ChildEntities.OrderBy(_ => _.Property),
            omitQueryArguments: true);

        // Connection with entity that has read-only properties.
        // Projection bails on read-only properties, falling back to AddIncludes.
        // Include() strips IOrderedQueryable, testing that the ordering check
        // handles this correctly.
        efGraphQlService.AddQueryConnectionField<ReadOnlyEntityGraphType, ReadOnlyEntity>(
            this,
            name: "readOnlyEntitiesConnection",
            resolve: _ => _.DbContext.ReadOnlyEntities.OrderBy(_ => _.FirstName));

        AddQueryField(
            name: "parentEntitiesFiltered",
            resolve: _ => _.DbContext.FilterParentEntities);

        efGraphQlService
            .AddQueryConnectionField<FilterParentGraphType, FilterParentEntity>(
                this,
                name: "parentEntitiesConnectionFiltered",
                resolve: _ => _.DbContext.FilterParentEntities.OrderBy(_ => _.Property))
            .PageSize(10);

        // Loads the parents without the projection, so the arguments of a navigation field are
        // applied, and checked, by that field's own resolver
        Field<ListGraphType<FilterParentGraphType>>("parentEntitiesFilteredWithoutProjection")
            .ResolveAsync(async _ =>
                await ResolveDbContext(_).FilterParentEntities
                    .Include(_ => _.Children)
                    .OrderBy(_ => _.Property)
                    .ToListAsync());

        AddQueryField(
            name: "simpleTypeFilterEntities",
            resolve: _ => _.DbContext.SimpleTypeFilterEntities);

        AddSingleField(
            name: "parentEntity",
            resolve: _ => _.DbContext.ParentEntities);
        AddFirstField(
            name: "parentEntityFirst",
            resolve: _ => _.DbContext.ParentEntities);

        AddSingleField(
            name: "parentEntityWithNoArgs",
            resolve: _ => _.DbContext.ParentEntities
                .Where(_ => _.Id == new Guid("00000000-0000-0000-0000-000000000001")),
            omitQueryArguments: true);

        AddFirstField(
            name: "parentEntityWithNoArgsFirst",
            resolve: _ => _
                .DbContext.ParentEntities
                .Where(_ => _.Id == new Guid("00000000-0000-0000-0000-000000000001")),
            omitQueryArguments: true);

        AddSingleField(
            name: "parentEntityIdOnly",
            resolve: _ => _.DbContext.ParentEntities,
            idOnly: true);

        AddFirstField(
            name: "parentEntityIdOnlyFirst",
            resolve: _ => _.DbContext.ParentEntities,
            idOnly: true);

        AddSingleField(
            name: "parentEntityNullable",
            resolve: _ => _.DbContext.ParentEntities,
            nullable: true);

        AddFirstField(
            name: "parentEntityNullableFirst",
            resolve: _ => _.DbContext.ParentEntities,
            nullable: true);

        efGraphQlService.AddQueryConnectionField<BaseEntity>(
            this,
            itemGraphType: typeof(BaseGraphType),
            name: "interfaceGraphConnection",
            resolve: _ => _.DbContext.BaseEntities.OrderBy(_ => _.Property));

        // Split for the children a request might select, over a type with derived types
        efGraphQlService.AddQueryConnectionField<BaseEntity>(
            this,
            itemGraphType: typeof(BaseGraphType),
            name: "splitInterfaceGraphConnection",
            resolve: _ => _.DbContext.BaseEntities.AsSplitQuery().OrderBy(_ => _.Property));

        AddQueryField(
            name: "baseEntities",
            graphType: typeof(BaseGraphType),
            resolve: _ => _.DbContext.BaseEntities);

        AddQueryField(
            name: "derivedEntities",
            resolve: _ => _.DbContext.BaseEntities.OfType<DerivedEntity>());

        AddSingleField(
            name: "derivedEntity",
            resolve: _ => _.DbContext.BaseEntities.OfType<DerivedEntity>());

        AddQueryField(
            name: "derivedChildEntities",
            resolve: _ => _.DbContext.DerivedChildEntities);

        AddQueryField(
            name: "readOnlyEntities",
            graphType: typeof(ReadOnlyEntityGraphType),
            resolve: _ => _.DbContext.ReadOnlyEntities);

        AddQueryField(
            name: "readOnlyParentEntities",
            resolve: _ => _.DbContext.ReadOnlyParentEntities);

        AddSingleField(
            name: "readOnlyParentEntity",
            resolve: _ => _.DbContext.ReadOnlyParentEntities);

        AddQueryField(
            name: "manyToManyLeftEntities",
            resolve: _ => _.DbContext.ManyToManyLeftEntities);

        AddQueryField(
            name: "manyToManyRightEntities",
            resolve: _ => _.DbContext.ManyToManyRightEntities);

        AddQueryField(
            name: "parentEntityViews",
            resolve: _ => _.DbContext.ParentEntityView);

        efGraphQlService.AddQueryConnectionField<ParentEntityViewGraphType, ParentEntityView>(
            this,
            name: "parentEntitiesViewConnection",
            resolve: _ => _.DbContext.ParentEntityView.OrderBy(_ => _.Property));

        AddSingleField(
            name: "parentEntityView",
            resolve: _ => _.DbContext.ParentEntityView);
        AddFirstField(
            name: "parentEntityViewFirst",
            resolve: _ => _.DbContext.ParentEntityView);

        AddSingleField(
            name: "parentEntityViewNullable",
            resolve: _ => _.DbContext.ParentEntityView,
            nullable: true);
        AddFirstField(
            name: "parentEntityViewNullableFirst",
            resolve: _ => _.DbContext.ParentEntityView,
            nullable: true);

        AddSingleField(
            name: "ownedParent",
            resolve: _ => _.DbContext.OwnedParents,
            nullable: true);
        AddFirstField(
            name: "ownedParentFirst",
            resolve: _ => _.DbContext.OwnedParents,
            nullable: true);

        AddSingleField(
            name: "iQueryableSingle",
            resolve: IQueryable<ParentEntity>? (_) =>
            {
                List<ParentEntity> items = [
                    new()
                    {
                        Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                        Property = "Foo"
                    }];
                return items.AsQueryable();
            },
            nullable: true);

        AddFirstField(
            name: "iQueryableFirst",
            resolve: IQueryable<ParentEntity>? (_) =>
            {
                List<ParentEntity> items = [
                    new()
                    {
                        Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                        Property = "Foo"
                    }];
                return items.AsQueryable();
            },
            nullable: true);

        AddQueryField(
            name: "iQueryable",
            resolve: IQueryable<ParentEntity>? (_) =>
            {
                List<ParentEntity> items = [
                    new()
                    {
                        Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                        Property = "Foo"
                    }];
                return items.AsQueryable();
            });

        AddSingleField(
            name: "nullQueryableSingle",
            resolve: IQueryable<ParentEntity>? (_) => null,
            nullable: true);

        AddFirstField(
            name: "nullQueryableFirst",
            resolve: IQueryable<ParentEntity>? (_) => null,
            nullable: true);

        AddSingleField(
            name: "nullTaskQueryableSingle",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => null,
            nullable: true);

        AddSingleField(
            name: "nullTaskInnerQueryableSingle",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => Task.FromResult<IQueryable<ParentEntity>?>(null),
            nullable: true);

        AddFirstField(
            name: "nullTaskQueryableFirst",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => null,
            nullable: true);

        AddFirstField(
            name: "nullTaskInnerQueryableFirst",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => Task.FromResult<IQueryable<ParentEntity>?>(null),
            nullable: true);

        AddSingleField(
            name: "nullQueryableSingleDisallowNull",
            resolve: IQueryable<ParentEntity>? (_) => null);

        AddFirstField(
            name: "nullQueryableFirstDisallowNull",
            resolve: IQueryable<ParentEntity>? (_) => null);

        AddSingleField(
            name: "nullTaskQueryableSingleDisallowNull",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => null);

        AddSingleField(
            name: "nullTaskInnerQueryableSingleDisallowNull",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => Task.FromResult<IQueryable<ParentEntity>?>(null));

        AddFirstField(
            name: "nullTaskQueryableFirstDisallowNull",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => null);

        AddFirstField(
            name: "nullTaskInnerQueryableFirstDisallowNull",
            resolve: Task<IQueryable<ParentEntity>?>? (_) => Task.FromResult<IQueryable<ParentEntity>?>(null));

        efGraphQlService
            .AddQueryConnectionField<ParentGraphType, ParentEntity>(
                this,
                name: "nullQueryConnection",
                resolve: IOrderedQueryable<ParentEntity>? (_) => null)
            .PageSize(10);

        efGraphQlService
            .AddQueryConnectionField<ParentGraphType, ParentEntity>(
                this,
                name: "nullTaskQueryConnection",
                resolve: Task<IOrderedQueryable<ParentEntity>?>? (_) => null)
            .PageSize(10);

        efGraphQlService
            .AddQueryConnectionField<ParentGraphType, ParentEntity>(
                this,
                name: "nullTaskInnerQueryConnection",
                resolve: Task<IOrderedQueryable<ParentEntity>?>? (_) => Task.FromResult<IOrderedQueryable<ParentEntity>?>(null))
            .PageSize(10);

        AddQueryField(
            name: "fieldBuilderProjectionEntities",
            resolve: _ => _.DbContext.FieldBuilderProjectionEntities);

        AddQueryField(
            name: "fieldBuilderProjectionParents",
            resolve: _ => _.DbContext.FieldBuilderProjectionParentEntities);

        AddQueryField(
            name: "departments",
            resolve: _ => _.DbContext.Departments);

        AddQueryField(
            name: "employees",
            resolve: _ => _.DbContext.Employees);

        AddQueryField(
            name: "filterChildEntities",
            resolve: _ => _.DbContext.FilterChildEntities);

        AddSingleField(
            name: "filterChildEntity",
            resolve: _ => _.DbContext.FilterChildEntities);

        AddQueryField(
            name: "filterReferenceEntities",
            resolve: _ => _.DbContext.FilterReferenceEntities);

        AddSingleField(
            name: "filterReferenceEntity",
            resolve: _ => _.DbContext.FilterReferenceEntities);

        AddSingleField(
            name: "filterReferenceEntityNullable",
            resolve: _ => _.DbContext.FilterReferenceEntities,
            nullable: true);

        AddQueryField(
            name: "discriminatorDerivedAEntities",
            resolve: _ => _.DbContext.DiscriminatorDerivedAEntities);

        AddSingleField(
            name: "discriminatorDerivedAEntity",
            resolve: _ => _.DbContext.DiscriminatorDerivedAEntities);

        AddQueryField(
            name: "discriminatorDerivedBEntities",
            resolve: _ => _.DbContext.DiscriminatorDerivedBEntities);

        AddSingleField(
            name: "discriminatorDerivedBEntity",
            resolve: _ => _.DbContext.DiscriminatorDerivedBEntities);

        AddQueryField(
            name: "tphMiddleEntities",
            graphType: typeof(TphMiddleGraphType),
            resolve: _ => _.DbContext.TphMiddleEntities);

        AddSingleField(
            name: "tphMiddleEntity",
            graphType: typeof(TphMiddleGraphType),
            resolve: _ => _.DbContext.TphMiddleEntities);

        AddQueryField(
            name: "guardedKeyEntities",
            graphType: typeof(GuardedKeyEntityGraphType),
            resolve: _ => _.DbContext.GuardedKeyEntities);

        AddSingleField(
            name: "guardedKeyEntity",
            graphType: typeof(GuardedKeyEntityGraphType),
            resolve: _ => _.DbContext.GuardedKeyEntities);

        AddQueryField(
            name: "concreteTphEntities",
            graphType: typeof(ConcreteTphInterfaceGraphType),
            resolve: _ => _.DbContext.ConcreteTphEntities);

        AddSingleField(
            name: "concreteTphEntity",
            graphType: typeof(ConcreteTphInterfaceGraphType),
            resolve: _ => _.DbContext.ConcreteTphEntities);

        AddQueryField(
            name: "tphDerivedNavEntities",
            graphType: typeof(TphDerivedNavBaseGraphType),
            resolve: _ => _.DbContext.TphDerivedNavBaseEntities);

        AddSingleField(
            name: "tphDerivedNavEntity",
            graphType: typeof(TphDerivedNavBaseGraphType),
            resolve: _ => _.DbContext.TphDerivedNavBaseEntities);

        AddQueryField(
            name: "tphDerivedNavOwners",
            resolve: _ => _.DbContext.TphDerivedNavOwners);
    }
}
