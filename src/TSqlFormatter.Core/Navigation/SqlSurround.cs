using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Navigation;

public static class SqlSurround
{
    public static string? Wrap(string selected, EditorCommand kind, string indent = "", string newline = "\r\n",
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(selected)) return null;
        switch (kind)
        {
            case EditorCommand.Parentheses: return "(" + selected + ")";
            case EditorCommand.Brackets: return "[" + selected.Replace("]", "]]") + "]";
            case EditorCommand.QuotedText: return "N'" + selected.Replace("'", "''") + "'";
        }
        var parser = new ScriptDomSqlParser();
        var parsed = parser.Parse(selected, SqlDialectVersion.Auto, token);
        if (!parsed.ParseSucceeded || parsed.Root is not TSqlScript script || script.Batches.Count != 1 ||
            script.ScriptTokenStream.Any(t => t.TokenType == TSqlTokenType.Go)) return null;
        var statements = script.Batches[0].Statements;
        if (statements.Count == 0) return null;
        string line = newline + indent;
        string result;
        if (kind is EditorCommand.TryCatch or EditorCommand.Transaction)
        {
            string body = selected.Trim();
            // Keep the text inside multiline literals and comments byte-for-byte intact.
            if (kind == EditorCommand.Transaction)
            {
                if (new SqlFragmentWalker().Walk(script, token).Any(n => n is BeginTransactionStatement or
                    CommitTransactionStatement or RollbackTransactionStatement or SaveTransactionStatement or
                    ReturnStatement or GoToStatement or BreakStatement or ContinueStatement)) return null;
                body = "BEGIN TRANSACTION;" + line + "    " + body + line + "    COMMIT TRANSACTION;";
            }
            result = "BEGIN TRY" + line + "    " + body + line + "END TRY" + line + "BEGIN CATCH" + line +
                (kind == EditorCommand.Transaction ? "    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;" + line : "") +
                "    THROW;" + line + "END CATCH;";
            if (kind == EditorCommand.Transaction)
                result = "IF @@TRANCOUNT = 0" + line + "BEGIN" + line + result + line + "END" + line +
                    "ELSE" + line + "    PRINT N'Existing transaction: block skipped';";
        }
        else
        {
            if (statements.Count != 1 || statements[0] is not SelectStatement select ||
                select.WithCtesAndXmlNamespaces != null || select.Into != null || select.OptimizerHints.Count != 0 ||
                select.QueryExpression.ForClause != null) return null;
            var query = select.QueryExpression;
            if (query.OrderByClause != null && query.OffsetClause == null &&
                query is not QuerySpecification { TopRowFilter: not null }) return null;
            // SQL Server requires named, distinct output columns for CTEs and derived tables.
            var projection = query;
            while (projection is BinaryQueryExpression union) projection = union.FirstQueryExpression;
            if (projection is not QuerySpecification list || list.SelectElements.Any(e => e is SelectSetVariable)) return null;
            var aliases = new List<string>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool rename = false;
            foreach (var item in list.SelectElements.OfType<SelectScalarExpression>())
            {
                var name = item.ColumnName?.Value;
                if (name == null && item.Expression is ColumnReferenceExpression column)
                    name = column.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value;
                if (string.IsNullOrEmpty(name) || !used.Add(name!))
                {
                    if (kind == EditorCommand.Exists) continue;
                    rename = true;
                    name = "Column" + (aliases.Count + 1);
                    while (!used.Add(name)) name += "_";
                }
                aliases.Add(SqlIdentifierText.Format(name!));
            }
            if (rename && aliases.Count != list.SelectElements.Count) return null;
            string names = rename ? " (" + string.Join(", ", aliases) + ")" : "";
            string cte = "cte";
            var tables = new SqlFragmentWalker().Walk(select, token).OfType<NamedTableReference>()
                .Select(t => t.SchemaObject.BaseIdentifier.Value).ToArray();
            while (tables.Contains(cte, StringComparer.OrdinalIgnoreCase)) cte += "_";
            var last = script.ScriptTokenStream[select.LastTokenIndex];
            string body = last.TokenType == TSqlTokenType.Semicolon ? selected.Remove(last.Offset, 1) : selected;
            string subquery = "(" + line + "    " + body.Trim() + line + ")";
            result = kind switch
            {
                EditorCommand.Cte => ";WITH " + cte + names + " AS " + subquery + line + "SELECT * FROM " + cte + ";",
                EditorCommand.Exists => "IF EXISTS " + subquery + line + "BEGIN" + line + "    SELECT 1;" + line + "END;",
                EditorCommand.DerivedTable => "SELECT *" + line + "FROM " + subquery + " AS t" + names + ";",
                _ => ""
            };
        }
        return result.Length != 0 && parser.Parse(result, SqlDialectVersion.Auto, token).ParseSucceeded ? result : null;
    }
}
