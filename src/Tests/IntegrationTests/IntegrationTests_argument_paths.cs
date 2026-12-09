public partial class IntegrationTests
{
    // Without the check, the parent comes back because of a child the filter hides
    [Test]
    public async Task Argument_path_into_filtered_collection_is_refused()
    {
        var query =
            """
            {
              parentEntitiesFiltered(where: { children: { any: { property: { equal: "Ignore" } } } }) {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_into_filtered_collection_through_variables_is_refused()
    {
        var query =
            """
            query ($where: FilterParentEntityWhere) {
              parentEntitiesFiltered(where: $where) {
                property
              }
            }
            """;
        var inputs = new Inputs(new Dictionary<string, object?>
        {
            ["where"] = new Dictionary<string, object?>
            {
                ["children"] = new Dictionary<string, object?>
                {
                    ["any"] = new Dictionary<string, object?>
                    {
                        ["property"] = new Dictionary<string, object?>
                        {
                            ["equal"] = "Ignore"
                        }
                    }
                }
            }
        });

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, inputs, ChildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_inside_or_is_refused()
    {
        var query =
            """
            {
              parentEntitiesFiltered(where: { or: [
                  { property: { equal: "Value2" } },
                  { children: { any: { property: { startsWith: "Ign" } } } }
                ] }) {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, ArgumentPathEntities());
    }

    // Matching by a key the caller already has only says whether that child is related
    [Test]
    public async Task Argument_path_to_key_of_filtered_collection_is_allowed()
    {
        var entities = ArgumentPathEntities();
        var child = (FilterChildEntity) entities[2];
        var query =
            $$"""
              {
                parentEntitiesFiltered(where: { children: { any: { id: { equal: "{{child.Id}}" } } } }) {
                  property
                }
              }
              """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, entities);
    }

    [Test]
    public async Task Argument_path_to_key_of_filtered_collection_with_in_is_allowed()
    {
        var entities = ArgumentPathEntities();
        var child = (FilterChildEntity) entities[2];
        var query =
            $$"""
              {
                parentEntitiesFiltered(where: { children: { any: { id: { in: ["{{child.Id}}"] } } } }) {
                  property
                }
              }
              """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, entities);
    }

    // Without the check, narrowing the range finds the key of the child the filter hides
    [Test]
    public async Task Argument_path_range_on_key_of_filtered_collection_is_refused()
    {
        var query =
            """
            {
              parentEntitiesFiltered(where: { children: { any: { id: { greaterThan: "00000000-0000-0000-0000-000000000000" } } } }) {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_into_filtered_reference_is_refused()
    {
        var query =
            """
            {
              filterChildEntities(where: { parent: { property: { equal: "Value1" } } }) {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, BuildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_order_by_filtered_reference_is_refused()
    {
        var query =
            """
            {
              filterChildEntities(orderBy: [{ parent: { property: ascending } }]) {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, BuildFilters(), false, ArgumentPathEntities());
    }

    // The nested where runs inside the root query, so it is refused before that query runs
    [Test]
    public async Task Argument_path_of_navigation_field_is_refused_before_the_query()
    {
        var query =
            """
            {
              parentEntitiesFiltered {
                property
                children(where: { parent: { property: { equal: "Value1" } } }) {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, BuildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_of_navigation_connection_is_refused_before_the_query()
    {
        var query =
            """
            {
              parentEntitiesFiltered {
                property
                childrenConnection(where: { parent: { property: { equal: "Value1" } } }) {
                  edges {
                    node {
                      property
                    }
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, BuildFilters(), false, ArgumentPathEntities());
    }

    // A parent loaded without the projection leaves the where to the navigation field's resolver,
    // which checks it there
    [Test]
    public async Task Argument_path_of_navigation_field_is_refused_by_its_resolver()
    {
        var query =
            """
            {
              parentEntitiesFilteredWithoutProjection {
                property
                children(where: { parent: { property: { equal: "Value1" } } }) {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, BuildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_of_navigation_connection_is_refused_by_its_resolver()
    {
        var query =
            """
            {
              parentEntitiesFilteredWithoutProjection {
                property
                childrenConnection(where: { parent: { property: { equal: "Value1" } } }) {
                  edges {
                    node {
                      property
                    }
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, BuildFilters(), false, ArgumentPathEntities());
    }

    // Allowed paths still reach the resolver's in memory pass
    [Test]
    public async Task Argument_path_of_navigation_field_allowed_by_its_resolver()
    {
        var query =
            """
            {
              parentEntitiesFilteredWithoutProjection {
                property
                children(where: { property: { equal: "Value3" } }) {
                  property
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_on_the_returned_entity_is_allowed()
    {
        var query =
            """
            {
              parentEntitiesFiltered(where: { property: { equal: "Value1" } }, orderBy: [{ property: descending }]) {
                property
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, ChildFilters(), false, ArgumentPathEntities());
    }

    [Test]
    public async Task Argument_path_check_can_allow_every_path()
    {
        var query =
            """
            {
              parentEntitiesFiltered(where: { children: { any: { property: { equal: "Ignore" } } } }) {
                property
              }
            }
            """;
        var filters = ChildFilters();
        filters.CheckArgumentPaths((_, _) => null);

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, filters, false, ArgumentPathEntities());
    }

    // A rule of the caller's runs without any filter, and gets the navigation field's own context
    [Test]
    public async Task Argument_path_check_gets_the_fields_own_context()
    {
        var query =
            """
            {
              parentEntitiesFiltered {
                property
                children(where: { property: { equal: "Value3" } }) {
                  property
                }
              }
            }
            """;
        var filters = new Filters<IntegrationDbContext>();
        filters.CheckArgumentPaths((context, path) =>
        {
            if (path.Entity != typeof(FilterChildEntity))
            {
                return null;
            }

            return $"{context.FieldDefinition.Name} can not use {path.Kind} {path}.";
        });

        await using var database = await sqlInstance.Build();
        await RunQuery(database, query, null, filters, false, ArgumentPathEntities());
    }

    static Filters<IntegrationDbContext> ChildFilters()
    {
        var filters = new Filters<IntegrationDbContext>();
        filters.For<FilterChildEntity>().Add(
            projection: _ => _.Property,
            filter: (_, _, _, property) => property != "Ignore");
        return filters;
    }

    // Value1 has a child the filters hide, Ignore, and one they show, Value3
    static object[] ArgumentPathEntities()
    {
        var parent1 = new FilterParentEntity
        {
            Property = "Value1"
        };
        var hidden = new FilterChildEntity
        {
            Property = "Ignore",
            Parent = parent1
        };
        var shown = new FilterChildEntity
        {
            Property = "Value3",
            Parent = parent1
        };
        parent1.Children.Add(hidden);
        parent1.Children.Add(shown);
        var parent2 = new FilterParentEntity
        {
            Property = "Value2"
        };
        return [parent1, hidden, shown, parent2];
    }
}
