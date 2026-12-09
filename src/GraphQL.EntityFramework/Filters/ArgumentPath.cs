namespace GraphQL.EntityFramework;

/// <summary>
/// The argument an <see cref="ArgumentPath"/> was read from.
/// </summary>
public enum ArgumentKind
{
    Where,
    OrderBy
}

/// <summary>
/// One member of an <see cref="ArgumentPath"/>.
/// </summary>
/// <param name="Declaring">The type the member is on.</param>
/// <param name="Name">The member's name.</param>
/// <param name="Type">
/// The target type of a navigation or complex property, the item type of a collection, and the
/// underlying type of a scalar, nullable removed.
/// </param>
/// <param name="IsNavigation">Whether the member is a reference navigation, complex property or collection, rather than a scalar.</param>
/// <param name="IsCollection">Whether the member is a collection navigation.</param>
/// <param name="IsKey">Whether the member is the key of <paramref name="Declaring"/>.</param>
public record ArgumentPathStep(
    Type Declaring,
    string Name,
    Type Type,
    bool IsNavigation,
    bool IsCollection,
    bool IsKey);

/// <summary>
/// A path a where or orderBy argument follows from the entity a field returns, such as
/// <c>Children.Property</c>, given to an <see cref="ArgumentPathCheck"/> before the argument is
/// applied. A where gives one path per comparison: the path of a comparison inside a collection
/// quantifier starts with the collection, and a quantifier with nothing inside it, or an
/// <c>isNull</c>, ends at the navigation.
/// </summary>
public class ArgumentPath(ArgumentKind kind, Type entity, IReadOnlyList<ArgumentPathStep> steps)
{
    public ArgumentKind Kind { get; } = kind;

    /// <summary>
    /// The entity type the field returns, which the path starts from.
    /// </summary>
    public Type Entity { get; } = entity;

    /// <summary>
    /// The members followed, in order. Empty for an <c>isNull</c> at the root.
    /// </summary>
    public IReadOnlyList<ArgumentPathStep> Steps { get; } = steps;

    public override string ToString() =>
        string.Join('.', Steps.Select(_ => _.Name));
}

/// <summary>
/// Decides whether a where or orderBy argument may follow <paramref name="path"/>. Returns null to
/// allow it, or the message of the error that refuses the query.
/// </summary>
public delegate string? ArgumentPathCheck(IResolveFieldContext context, ArgumentPath path);
