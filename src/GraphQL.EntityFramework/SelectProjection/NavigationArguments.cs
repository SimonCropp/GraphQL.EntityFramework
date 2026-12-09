/// <summary>
/// The arguments of a navigation list or connection field that are applied inside the collection
/// subquery, so the database evaluates them: ids, where and orderBy. Skip, take and the connection
/// paging stay with the field's resolver, which applies them to the loaded collection.
/// </summary>
/// <param name="Context">
/// A context of the field's own, which its where and orderBy paths are checked with before the
/// query runs.
/// </param>
record NavigationArguments(
    GraphQLField Field,
    IReadOnlyCollection<WhereExpression> Wheres,
    IReadOnlyCollection<OrderBy> OrderBys,
    string[]? Ids,
    IResolveFieldContext Context);
