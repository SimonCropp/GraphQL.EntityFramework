using System.Data.Common;
using Microsoft.SqlServer.TransactSql.ScriptDom;

/// <summary>
/// Adds NEWID() to the end of every ORDER BY, so rows that tie come back in a random order. SQL
/// Server may return them in any order, and may choose a different one for each statement of a
/// split query, but which it does depends on the plan it picks. This makes it happen every time.
/// A query that does not depend on how ties are broken returns the same rows either way.
/// </summary>
class TieScrambler :
    DbCommandInterceptor
{
    /// <summary>The statements that select a page of rows, as EF generated them.</summary>
    public List<string> Commands { get; } = [];

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Scramble(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        Cancel cancel = default)
    {
        Scramble(command);
        return new(result);
    }

    void Scramble(DbCommand command)
    {
        Commands.Add(command.CommandText);
        command.CommandText = Scramble(command.CommandText);
    }

    public static string Scramble(string sql)
    {
        var parser = new TSql160Parser(true);
        var fragment = parser.Parse(new StringReader(sql), out var errors);
        if (errors.Count > 0)
        {
            throw new($"Could not parse: {errors[0].Message}{Environment.NewLine}{sql}");
        }

        var visitor = new Visitor();
        fragment.Accept(visitor);
        // Last first, so inserting does not move the positions that are still to come
        foreach (var (position, text) in visitor.Insertions.OrderByDescending(_ => _.Position))
        {
            sql = sql.Insert(position, text);
        }

        return sql;
    }

    class Visitor :
        TSqlFragmentVisitor
    {
        public List<(int Position, string Text)> Insertions { get; } = [];

        public override void Visit(OrderByClause node)
        {
            // Can only be in it the once
            var isRandom = node.OrderByElements.Any(_ => _.Expression is FunctionCall {FunctionName.Value: "NEWID"});
            if (!isRandom)
            {
                Insertions.Add((node.StartOffset + node.FragmentLength, ", NEWID()"));
            }
        }

        // A TOP with no ORDER BY is all ties
        public override void Visit(QuerySpecification node)
        {
            if (node.TopRowFilter is not null &&
                node.OrderByClause is null)
            {
                Insertions.Add((node.StartOffset + node.FragmentLength, " ORDER BY NEWID()"));
            }
        }
    }
}
