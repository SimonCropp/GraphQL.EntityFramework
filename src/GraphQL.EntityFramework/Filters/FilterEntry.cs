class FilterEntry<TDbContext, TEntity, TProjection> : IFilterEntry<TDbContext>
    where TDbContext : DbContext
    where TEntity : class
{
    Func<object, TDbContext, ClaimsPrincipal?, TProjection, Task<bool>> filter;
    Func<object, TProjection>? compiledProjection;
    IReadOnlySet<string> requiredPropertyNames;

    public FilterEntry(
        Func<object, TDbContext, ClaimsPrincipal?, TProjection, Task<bool>> filter,
        Expression<Func<TEntity, TProjection>>? projection)
    {
        this.filter = filter;
        if (projection is null)
        {
            compiledProjection = null;
            requiredPropertyNames = new HashSet<string>();
        }
        else
        {
            var compiled = projection.Compile();
            compiledProjection = entity => compiled((TEntity)entity);
            requiredPropertyNames = ProjectionAnalyzer.ExtractPropertyPaths(projection);
        }
    }

    public FieldProjectionInfo AddRequirements(
        FieldProjectionInfo projection,
        IReadOnlyDictionary<string, Navigation>? navigationProperties)
    {
        if (requiredPropertyNames.Count == 0)
        {
            return projection;
        }

        // Most filters ask for fields the query already selected, so the copies are deferred
        // until a field is actually added. Otherwise every filter copied the projection per request.
        HashSet<string>? mergedScalars = null;
        Dictionary<string, HashSet<string>>? navRequirements = null;
        HashSet<string>? wholeNavigations = null;
        HashSet<string>? argumentNavigations = null;

        foreach (var field in requiredPropertyNames)
        {
            var dotIndex = field.IndexOf('.');

            var rootName = dotIndex < 0 ? field : field[..dotIndex];
            if (HasArguments(projection, rootName))
            {
                argumentNavigations ??= [with(StringComparer.OrdinalIgnoreCase)];
                argumentNavigations.Add(rootName);
            }

            if (dotIndex < 0)
            {
                if (FindNavigation(navigationProperties, field) != null)
                {
                    // A navigation read as a whole, unless a property of it is read too, in
                    // which case the analyzer recorded both and only the property is needed.
                    // It was skipped outright, so the filter saw a navigation with only its keys.
                    if (!IsWhole(projection, field) &&
                        !requiredPropertyNames.Any(_ => _.Length > field.Length && _[field.Length] == '.' && _.StartsWith(field, StringComparison.OrdinalIgnoreCase)))
                    {
                        wholeNavigations ??= [with(StringComparer.OrdinalIgnoreCase)];
                        wholeNavigations.Add(field);
                    }

                    continue;
                }

                if (!projection.ScalarFields.Contains(field))
                {
                    mergedScalars ??= [with(projection.ScalarFields, StringComparer.OrdinalIgnoreCase)];
                    mergedScalars.Add(field);
                }

                continue;
            }

            var navProperty = field[(dotIndex + 1)..];

            // Only handle single-level navigation paths
            if (navProperty.Contains('.'))
            {
                continue;
            }

            var navName = field[..dotIndex];
            if (projection.Navigations is not null &&
                projection.Navigations.TryGetValue(navName, out var existing) &&
                existing.Projection.ScalarFields.Contains(navProperty))
            {
                continue;
            }

            navRequirements ??= new(StringComparer.OrdinalIgnoreCase);
            if (!navRequirements.TryGetValue(navName, out var props))
            {
                props = [with(StringComparer.OrdinalIgnoreCase)];
                navRequirements[navName] = props;
            }

            props.Add(navProperty);
        }

        if (mergedScalars is null && navRequirements is null && wholeNavigations is null && argumentNavigations is null)
        {
            return projection;
        }

        // Merge navigation requirements
        var mergedNavigations = projection.Navigations;
        if (wholeNavigations is not null)
        {
            mergedNavigations = mergedNavigations is null ? [] : new(mergedNavigations);
            foreach (var navName in wholeNavigations)
            {
                var navMetadata = FindNavigation(navigationProperties, navName)!;
                mergedNavigations[navName] = mergedNavigations.TryGetValue(navName, out var existingNav)
                    ? existingNav with { IsWhole = true }
                    : new(navMetadata.Type, navMetadata.IsCollection, new([], null, null, null), true, IsRequired: navMetadata.IsRequired);
            }
        }

        if (navRequirements is not null)
        {
            mergedNavigations = mergedNavigations is null ? [] : new(mergedNavigations);
            foreach (var (navName, requiredProps) in navRequirements)
            {
                var navMetadata = FindNavigation(navigationProperties, navName);
                if (navMetadata == null)
                {
                    continue;
                }

                if (mergedNavigations.TryGetValue(navName, out var existingNav))
                {
                    var updatedScalars = new HashSet<string>(existingNav.Projection.ScalarFields, StringComparer.OrdinalIgnoreCase);
                    updatedScalars.UnionWith(requiredProps);
                    mergedNavigations[navName] = existingNav with
                    {
                        Projection = existingNav.Projection with { ScalarFields = updatedScalars }
                    };
                }
                else
                {
                    mergedNavigations[navName] = new(navMetadata.Type, navMetadata.IsCollection, new(requiredProps, null, null, null), IsRequired: navMetadata.IsRequired);
                }
            }
        }

        var derivedNavigations = projection.DerivedNavigations;
        if (argumentNavigations is not null)
        {
            mergedNavigations = WithoutArguments(mergedNavigations, argumentNavigations);
            derivedNavigations = WithoutArguments(derivedNavigations, argumentNavigations);
        }

        return projection with
        {
            ScalarFields = mergedScalars ?? projection.ScalarFields,
            Navigations = mergedNavigations,
            DerivedNavigations = derivedNavigations
        };
    }

    // The ids and where of a navigation field run inside the collection subquery, before the
    // filters. A filter reading that collection then saw only the rows the client's arguments
    // kept, so a client could empty the collection a filter inspects and make it admit an entity
    // it withholds. Such a navigation loses its arguments, as one selected twice with different
    // arguments does, so the filter sees every row and the field's resolver applies them in
    // memory. It is also loaded whole, so a where or orderBy on a column the query did not
    // select still has that column to read.
    static bool HasArguments(FieldProjectionInfo projection, string navName)
    {
        if (projection.Navigations is not null &&
            projection.Navigations.TryGetValue(navName, out var navigation) &&
            navigation.Arguments is not null)
        {
            return true;
        }

        if (projection.DerivedNavigations is null)
        {
            return false;
        }

        foreach (var (type, navigations) in projection.DerivedNavigations)
        {
            if (IsRelated(type) &&
                navigations.TryGetValue(navName, out var derived) &&
                derived.Arguments is not null)
            {
                return true;
            }
        }

        return false;
    }

    static bool IsRelated(Type type) =>
        type.IsAssignableTo(typeof(TEntity)) ||
        typeof(TEntity).IsAssignableTo(type);

    static Dictionary<string, NavigationProjectionInfo>? WithoutArguments(
        Dictionary<string, NavigationProjectionInfo>? navigations,
        HashSet<string> names)
    {
        if (navigations is null)
        {
            return null;
        }

        Dictionary<string, NavigationProjectionInfo>? copy = null;
        foreach (var name in names)
        {
            if (navigations.TryGetValue(name, out var navigation) &&
                navigation.Arguments is not null)
            {
                copy ??= new(navigations);
                copy[name] = navigation with
                {
                    Arguments = null,
                    IsWhole = true
                };
            }
        }

        return copy ?? navigations;
    }

    static Dictionary<Type, Dictionary<string, NavigationProjectionInfo>>? WithoutArguments(
        Dictionary<Type, Dictionary<string, NavigationProjectionInfo>>? derivedNavigations,
        HashSet<string> names)
    {
        if (derivedNavigations is null)
        {
            return null;
        }

        Dictionary<Type, Dictionary<string, NavigationProjectionInfo>>? copy = null;
        foreach (var (type, navigations) in derivedNavigations)
        {
            if (!IsRelated(type))
            {
                continue;
            }

            var updated = WithoutArguments(navigations, names);
            if (!ReferenceEquals(updated, navigations))
            {
                copy ??= new(derivedNavigations);
                copy[type] = updated!;
            }
        }

        return copy ?? derivedNavigations;
    }

    static bool IsWhole(FieldProjectionInfo projection, string navName) =>
        projection.Navigations is not null &&
        projection.Navigations.TryGetValue(navName, out var existing) &&
        existing.IsWhole;

    // The navigation dictionaries are built with a case insensitive comparer, so a lookup
    // is enough. This was a linear scan comparing every key.
    static Navigation? FindNavigation(IReadOnlyDictionary<string, Navigation>? properties, string name)
    {
        if (properties is not null &&
            properties.TryGetValue(name, out var navigation))
        {
            return navigation;
        }

        return null;
    }

    public Task<bool> ShouldIncludeWithProjection(
        object userContext,
        TDbContext data,
        ClaimsPrincipal? userPrincipal,
        object entity)
    {
        var projectedData = compiledProjection is not null
            ? compiledProjection(entity)
            : default!;
        return filter(userContext, data, userPrincipal, projectedData);
    }
}
