public partial class IntegrationTests
{
    // A filter reads a collection that the query also selects through a navigation field carrying
    // client arguments. Those arguments ran inside the collection subquery, before the filter, so
    // the filter saw only the rows they kept and a client could make it admit a withheld entity.
    // The filter must see every row, and the client must still get the rows its arguments ask for.

    static Filters<IntegrationDbContext> RestrictedChildFilter()
    {
        var filters = new Filters<IntegrationDbContext>();
        filters.For<ParentEntity>().Add(
            projection: _ => _.Children,
            filter: (_, _, _, children) => !children.Any(_ => _.Property == "Restricted"));
        return filters;
    }

    static object[] RestrictedChildEntities()
    {
        var restrictedParent = new ParentEntity
        {
            Property = "RestrictedParent"
        };
        var restrictedChild = new ChildEntity
        {
            Id = new("00000000-0000-0000-0000-000000000001"),
            Property = "Restricted",
            Nullable = 3,
            Parent = restrictedParent
        };
        var publicParent = new ParentEntity
        {
            Property = "PublicParent"
        };
        var expiredChild = new ChildEntity
        {
            Id = new("00000000-0000-0000-0000-000000000002"),
            Property = "Expired",
            Nullable = 1,
            Parent = publicParent
        };
        var otherChild = new ChildEntity
        {
            Id = new("00000000-0000-0000-0000-000000000003"),
            Property = "Other",
            Nullable = 2,
            Parent = publicParent
        };
        return [restrictedParent, restrictedChild, publicParent, expiredChild, otherChild];
    }

    [Test]
    public async Task Filter_reading_navigation_with_selected_navigation()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                children
                {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedChildFilter(), false, RestrictedChildEntities());
    }

    [Test]
    public async Task Filter_reading_navigation_ignores_navigation_where()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                children(where: {property: {equal: "Expired"}})
                {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedChildFilter(), false, RestrictedChildEntities());
    }

    [Test]
    public async Task Filter_reading_navigation_ignores_navigation_where_on_unselected_property()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                children(where: {nullable: {lessThan: 3}}, orderBy: {nullable: descending})
                {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedChildFilter(), false, RestrictedChildEntities());
    }

    [Test]
    public async Task Filter_reading_navigation_ignores_navigation_ids()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                children(ids: ["00000000-0000-0000-0000-000000000002"])
                {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedChildFilter(), false, RestrictedChildEntities());
    }

    [Test]
    public async Task Filter_reading_navigation_ignores_navigation_connection_where()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                childrenConnection(where: {property: {equal: "Expired"}})
                {
                  items
                  {
                    property
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedChildFilter(), false, RestrictedChildEntities());
    }

    [Test]
    public async Task Filter_reading_navigation_properties_ignores_navigation_where()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                children(where: {property: {equal: "Expired"}})
                {
                  property
                }
              }
            }
            """;

        var filters = new Filters<IntegrationDbContext>();
        filters.For<ParentEntity>().Add(
            projection: _ => _.Children.Any(child => child.Property == "Restricted"),
            filter: (_, _, _, restricted) => !restricted);

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, filters, false, RestrictedChildEntities());
    }

    [Test]
    public async Task Batch_filter_reading_navigation_ignores_navigation_where()
    {
        var query =
            """
            {
              parentEntities
              {
                property
                children(where: {property: {equal: "Expired"}})
                {
                  property
                }
              }
            }
            """;

        var filters = new Filters<IntegrationDbContext>();
        filters.For<ParentEntity>().AddBatch(
            projection: _ => _.Children.Any(child => child.Property == "Restricted"),
            filter: (_, _, _, inputs) => Task.FromResult<IReadOnlySet<bool>>(inputs.Where(_ => !_).ToHashSet()));

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, filters, false, RestrictedChildEntities());
    }

    [Test]
    public async Task Filter_reading_nested_navigation_ignores_navigation_where()
    {
        var query =
            """
            {
              childEntities
              {
                property
                parent
                {
                  property
                  children(where: {property: {notEqual: "Restricted"}})
                  {
                    property
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedChildFilter(), false, RestrictedChildEntities());
    }

    static Filters<IntegrationDbContext> RestrictedDerivedChildFilter()
    {
        var filters = new Filters<IntegrationDbContext>();
        filters.For<DerivedWithNavigationEntity>().Add(
            projection: _ => _.Children,
            filter: (_, _, _, children) => !children.Any(_ => _.Property == "Restricted"));
        return filters;
    }

    static object[] RestrictedDerivedChildEntities()
    {
        var restrictedParent = new DerivedWithNavigationEntity
        {
            Id = new("00000000-0000-0000-0000-000000000001"),
            Property = "RestrictedParent"
        };
        restrictedParent.Children.Add(
            new()
            {
                Id = new("00000000-0000-0000-0000-000000000011"),
                Property = "Restricted",
                TypedParent = restrictedParent
            });
        var publicParent = new DerivedWithNavigationEntity
        {
            Id = new("00000000-0000-0000-0000-000000000002"),
            Property = "PublicParent"
        };
        publicParent.Children.Add(
            new()
            {
                Id = new("00000000-0000-0000-0000-000000000012"),
                Property = "Expired",
                TypedParent = publicParent
            });
        publicParent.Children.Add(
            new()
            {
                Id = new("00000000-0000-0000-0000-000000000013"),
                Property = "Other",
                TypedParent = publicParent
            });
        return [restrictedParent, publicParent];
    }

    [Test]
    public async Task Filter_reading_derived_navigation_ignores_navigation_where()
    {
        var query =
            """
            {
              baseEntities
              {
                property
                ... on DerivedWithNavigation
                {
                  childrenFromDerived(where: {property: {equal: "Expired"}})
                  {
                    items
                    {
                      property
                    }
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedDerivedChildFilter(), false, RestrictedDerivedChildEntities());
    }

    [Test]
    public async Task Filter_reading_derived_navigation_without_selecting_it()
    {
        var query =
            """
            {
              baseEntities
              {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, RestrictedDerivedChildFilter(), false, RestrictedDerivedChildEntities());
    }
}
