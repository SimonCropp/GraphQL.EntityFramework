# Filters

Sometimes, in the context of constructing an EF query, it is not possible to know if any given item should be returned in the results. For example when performing authorization where the rules are pulled from a different system, and that information does not exist in the database.

`Filters` allows a custom function to be executed after the EF query execution and determine if any given node should be included in the result.

Notes:

 * When evaluated on nodes of a collection, excluded nodes will be removed from collection.
 * When evaluated on a property node, the value will be replaced with null.
 * When doing paging or counts, there is currently no smarts that adjust counts or pages sizes when items are excluded. If this is required submit a PR that adds this feature, or don't mix filters with paging.
 * The filter is passed the current [User Context](https://graphql-dotnet.github.io/docs/getting-started/user-context) and the node item instance.
 * Filters will not be executed on null item instance.
 * A [Type.IsAssignableFrom](https://docs.microsoft.com/en-us/dotnet/api/system.type.isassignablefrom) check will be performed to determine if an item instance should be filtered based on the `<TItem>`.


### Signature:

snippet: FiltersSignature


## Adding Filters

All filters are added using the `For<TEntity>()` fluent API, which automatically infers the projection type. This provides a consistent interface regardless of whether filtering on a single field, multiple fields with anonymous types, or using named projection classes.


### Basic Syntax:

```csharp
var filters = new Filters<MyDbContext>();

filters.For<EntityType>().Add(
    projection: entity => /* projection expression */,
    filter: (userContext, dbContext, userPrincipal, projected) => /* filter logic */);
```

### How It Works:

1. Call `For<TEntity>()` to specify the entity type
2. Call `Add()` with a projection expression and filter function
3. The compiler automatically infers the projection type from the expression
4. Filter projection expression is analyzed to extract accessed property names
5. GraphQL query executes and loads entities (including properties needed by the filter)
6. For each loaded entity, the projection expression is compiled and executed in-memory
7. The projected data is passed to the filter function
8. Entities that fail the filter are excluded from results

**Note**: The projection is executed in-memory on entities that have already been loaded from the database by the GraphQL query. It is not a separate database query.


## Single Field Filters

For filtering based on a single property value, project directly to that property:

snippet: value-type-projections


## Multi-Field Filters with Anonymous Types

For filtering based on multiple fields, use anonymous types without needing to define projection classes:

snippet: filter-all-fields

Anonymous types provide a concise way to combine multiple fields for filtering logic.


## Named Projection Types

For reusable filter logic or complex projections, define a named projection class:

snippet: projection-filter

Named types are useful when:

* The same projection is used in multiple filters
* The projection includes nested objects or computed properties
* A descriptive type name aids code documentation


## Nullable Types

Filters fully support nullable types for both value types and reference types:

snippet: nullable-value-type-projections

Common nullable patterns:

* **Has value check**: `quantity.HasValue && quantity.Value > 0`
* **Null check**: `?quantity.HasValue`
* **Exact match**: `isApproved == true` (not null or false)


## Async Filters

Filters can be asynchronous when they need to perform database lookups or other async operations:

snippet: async-filter


## Batch Filters

An async filter runs once per item, so a filter that queries the database makes one query for every item a response returns. A batch filter decides for many items in one call:

snippet: batch-filter

The filter is passed the distinct projections of the items, and returns the projections to include. An item whose projection is not returned is excluded.

Items are batched across the response, not only within one list. A field whose items have a batch filter resolves to a deferred result, and GraphQL.NET completes deferred results after the other fields at the same depth. So the items at one depth of the query share one call per batch filter, whichever row or field returned them. For example, the children of every parent in a list are filtered in one call, rather than one call per parent.

Notes:

 * Per item filters on the same type run first, and only the items they include are passed to the batch filter.
 * Batching across rows needs an execution to share, which every query run through `EfDocumentExecuter` has. A resolve context built outside an execution filters the items of each field in a separate call.


## Navigation Properties

Filters can project through navigation properties to access related entity data:

snippet: navigation-property-filter

A filter that reads a collection sees every row of it, even when the query also selects that collection through a navigation field with `ids`, `where`, or `orderBy`. Those arguments are otherwise applied in the query that loads the collection, which would leave the filter only the rows they kept, so a client could hide the rows that make the filter exclude an entity. When a filter reads the collection, it is loaded whole, with every column, and the field applies its arguments in memory.


## Where and OrderBy Paths

Filters run after the rows are loaded. They remove the rows a user can not read, but a `where` or `orderBy` argument is applied in the query, before them, so it can reach rows the filters would remove. Whether a row comes back then answers a question about those rows. For example, with a filter that hides some children, the following lists the parents that have a hidden child whose name starts with "A", and can be narrowed one letter at a time:

```graphql
{
  parents(where: { children: { any: { name: { startsWith: "A" } } } }) {
    id
  }
}
```

So the paths of a field's `where` and `orderBy` are checked before they are applied:

 * A path on the entity the field returns is allowed, since its own rows are filtered afterwards.
 * Once a path reaches, through a navigation, an entity a filter applies to (a filter on the entity, a base type or a derived type), a `where` can only compare that entity's key, with `equal`, `notEqual` or `in`, and an `orderBy` can not use it.

A connection's `totalCount`, and the rows `skip`, `take` and paging count past, are counted in the query, before the filters run. So even a path on the entity the field returns can tell a caller how many hidden rows match it, such as through a `totalCount` that is higher than the rows they can see.

A refused path fails the query with an error naming the path. Values given inline and through variables are checked the same way, and so are the arguments of a navigation field, before the query that applies them runs.

The check is made by the fields the library adds. A custom resolver that calls `ApplyGraphQlArguments` applies the arguments without it.

Matching by key lets a query find the rows related to an entity whose key the caller already has, and only tells them whether that entity is the one related. A range or string comparison on the key, such as `greaterThan` or `startsWith`, would find keys the caller does not have, so it is refused. An entity with a composite key can not be matched by one part of it, since that part matches every entity that shares it. A quantifier on a filtered collection still tells them whether related rows exist. Where keys can be guessed, such as sequential integers, a caller can still try them one at a time, or many at once with `in`; a custom rule can refuse those.


### Custom Rule

`CheckArgumentPaths` replaces the default rule. It is passed the field's context and each path, and returns null to allow the path or the message of the error that refuses it:

snippet: argument-path-check

A `where` gives one path per comparison: the path of a comparison inside a collection quantifier starts with the collection, and a quantifier with nothing inside it, or an `isNull`, ends at the navigation. `ArgumentPath.Comparison` is the comparison the path ends in, null for an `orderBy` and for a quantifier with nothing inside it. Each `ArgumentPathStep` has the type the member is on, its type, and whether it is a navigation, a collection or the key (one property of a composite key is not the key). The rule runs for every path of a field with a `where` or `orderBy`, whether or not any filters are registered.

The arguments of a navigation field are usually applied inside the query that loads its parent, and then the rule runs once, before that query, rather than once per parent. Its context is then built for the field, with the field's definition, arguments, user, user context and request services, but no `Source`, `Parent`, `Path` or `ExecutionContext`.

To allow every path, as before this check, pass `(_, _) => null`.


## Boolean Expression Shorthand

For boolean properties, a simplified syntax is available where only the filter expression is needed:

snippet: boolean-expression-filter

This shorthand is useful when:

* Filtering on a single boolean property
* The filter condition checks if the property is true
* A concise syntax is preferred

The expression `filter: _ => _.IsActive` is automatically expanded to use the boolean property as both the projection and the filter condition.


## Filters Without Projection

For filters that don't need entity data (such as authorization checks based only on user context), a projection-less syntax is available:

snippet: filter-without-projection

This overload is useful when:

* Checking user permissions or claims
* Applying access control based on user context
* No entity data is needed for the filter decision

The filter receives `userContext`, `dbContext`, and `userPrincipal` but does not receive any entity data.


## Async Filters Without Projection

Filters without projection can also be asynchronous for operations that require database lookups:

snippet: async-filter-without-projection

This is useful when:

* User permissions are stored in the database
* Filter logic requires async operations
* Complex checks involve multiple data sources


## Simplified Filter API

For filters that only need to access **primary key** or **foreign key** properties, a simplified API is available that eliminates the need to specify a projection:

snippet: simplified-filter-api

### When to Use the Simplified API

Use `filters.For<TEntity>().Add(filter: (_, _, _, e) => ...)` when the filter **only** accesses:

* **Primary keys**: `Id`, `EntityId`, `CompanyId` (matching the entity type name)
* **Foreign keys**: Properties ending with `Id` like `ParentId`, `CategoryId`, `LocationId`

The simplified API uses identity projection (`_ => _`) internally, which in EF projections only guarantees that key properties are loaded.

### Key Property Detection Rules

A property is considered a **primary key** if it is:

* Named `Id`
* Named `{TypeName}Id` (e.g., `CompanyId` for `Company` entity)
* Named `{TypeName}Id` where TypeName has suffix removed: `Entity`, `Model`, `Dto`
  * Example: `CompanyId` in `CompanyEntity` class

A property is considered a **foreign key** if:

* Name ends with `Id` (but is not solely `Id`)
* Not identified as a primary key
* Type is `int`, `long`, `short`, or `Guid` (nullable or non-nullable)

### Restrictions

**IMPORTANT**: Do not access scalar properties (like `Name`, `City`, `Capacity`) or navigation properties (like `Parent`, `Category`) with the simplified API. These properties are not loaded by identity projection and will cause runtime errors.

For non-key properties, use the full API with explicit projection:

```csharp
// INVALID - Will cause runtime error
filters.For<Accommodation>().Add(
    filter: (_, _, _, a) => a.City == "London");  // City is NOT a key

// VALID - Explicit projection for scalar properties
filters.For<Accommodation>().Add(
    projection: a => a.City,
    filter: (_, _, _, city) => city == "London");
```

### Comparison with Full API

The simplified API is syntactic sugar for the identity projection pattern:

```csharp
// Simplified API
filters.For<Accommodation>().Add(
    filter: (_, _, _, a) => a.Id ?= Guid.Empty);

// Equivalent full API
filters.For<Accommodation>().Add(
    projection: _ => _,  // Identity projection
    filter: (_, _, _, a) => a.Id ?= Guid.Empty);
```

### Analyzer Support

Three analyzer diagnostics help ensure correct usage:

* **GQLEF004** (Info): Suggests using the simplified API when identity projection only accesses keys
* **GQLEF005** (Error): Prevents accessing non-key properties with simplified API
* **GQLEF006** (Error): Prevents accessing non-key properties with identity projection

### Migration Guide

Existing code using identity projection with filters that only access keys can be migrated to the simplified API:

**Before:**
```csharp
filters.For<Product>().Add(
    projection: _ => _,
    filter: (_, _, _, p) => p.CategoryId == allowedCategoryId);
```

**After:**
```csharp
filters.For<Product>().Add(
    filter: (_, _, _, p) => p.CategoryId == allowedCategoryId);
```

The simplified API makes intent clearer and reduces boilerplate while maintaining the same runtime behavior

## Abstract Type Navigations

When working with filters that access properties through abstract navigation properties, special care must be taken to avoid performance issues.

### The Problem

Abstract types cannot be instantiated in SQL projections. When EF Core encounters an abstract navigation in a projection, it falls back to using `Include()` which loads **all columns** from the navigation table, even when only one or two fields are required.

### Example

```csharp
// Given:
public abstract class BaseRequest  // Abstract class with many fields
{
    public Guid Id { get; set; }
    public Guid GroupOwnerId { get; set; }
    public RequestStatus HighestStatusAchieved { get; set; }
    // ... 30+ more columns ...
}

public class Accommodation
{
    public Guid Id { get; set; }
    public Guid TravelRequestId { get; set; }
    public BaseRequest? TravelRequest { get; set; }  // Navigation to abstract type
}

// ❌ INEFFICIENT - Loads all 34 columns from BaseRequest:
filters.For<Accommodation>().Add(
    projection: _ => _,  // Identity projection
    filter: (_, _, _, a) => a.TravelRequest?.GroupOwnerId == groupId);

// ✅ EFFICIENT - Only loads Id, GroupOwnerId, HighestStatusAchieved:
filters.For<Accommodation>().Add(
    projection: a => new {
        a.Id,
        RequestOwnerId = a.TravelRequest?.GroupOwnerId,
        RequestStatus = a.TravelRequest?.HighestStatusAchieved
    },
    filter: (_, _, _, proj) => proj.RequestOwnerId == groupId);
```

### Detection and Prevention

The library provides both compile-time and runtime detection:

**Compile-Time (Analyzer GQLEF007)**

The analyzer detects when filters use identity projections with abstract navigation access:

```csharp
// This will show GQLEF007 error in the IDE:
filters.For<Child>().Add(
    projection: _ => _,
    filter: (_, _, _, c) => c.AbstractParent?.Property == "value");
```

The code fixer can automatically convert this to an explicit projection.

**Runtime (Exception)**

If the analyzer is bypassed, runtime validation will throw an exception when the filter is registered:

```csharp
// Throws InvalidOperationException:
// "Filter for 'Child' uses identity projection '_ => _' to access properties
//  of abstract navigation 'Parent' (BaseEntity). This forces Include() to load
//  all columns from BaseEntity. Extract only the required properties..."
```

### Best Practices

1. **Always use explicit projections** when accessing abstract navigations
2. **Extract only required properties** from the abstract navigation
3. **Flatten navigation properties** in the projection (e.g., `ParentProperty` instead of nested access)
4. **Update the filter** to use the flattened property names

### Concrete Navigations

This issue only affects **abstract** navigation types. Concrete navigation types work fine with identity projections:

```csharp
// ✅ WORKS - ConcreteParent is not abstract:
filters.For<Child>().Add(
    projection: _ => _,
    filter: (_, _, _, c) => c.ConcreteParent?.Property == "value");
```

### See Also

* [GQLEF007 Diagnostic Documentation](/docs/analyzers/GQLEF007.md)
* [Identity Projection Filters](#simplified-filter-api)
