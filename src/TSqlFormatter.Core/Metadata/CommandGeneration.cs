using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Metadata;

public sealed partial class DatabaseCatalog
{
    internal static bool Accepts(CatalogObject target, SqlCommandKind kind) => kind switch
    {
        SqlCommandKind.Insert or SqlCommandKind.Update => target.Kind == "U",
        SqlCommandKind.Execute or SqlCommandKind.Procedure => target.Kind == "P",
        SqlCommandKind.View => target.Kind == "V",
        SqlCommandKind.Function => target.Kind is "FN" or "IF" or "TF",
        SqlCommandKind.Trigger => target.Kind == "TR",
        _ => false
    };

    internal ExpandedSnippet? Generate(CatalogObject target, SqlCommandKind kind, string? definition,
        bool comments, bool declareInputs, CancellationToken token)
    {
        if (!Accepts(target, kind) || !Schemas.TryGetValue(target.SchemaId, out string? schema)) return null;
        string name = SqlIdentifierText.Format(schema) + "." + SqlIdentifierText.Format(target.Name);
        if (target.Kind == "U") return WriteTable(target.Id, name, kind, comments);
        TSqlStatement? module = null;
        if (definition != null)
        {
            var parsed = new ScriptDomSqlParser().Parse(definition, SqlDialectVersion.Auto, token);
            if (parsed.ParseSucceeded && parsed.Root is TSqlScript script && script.Batches.Count == 1 &&
                script.Batches[0].Statements.Count == 1) module = script.Batches[0].Statements[0];
        }
        if (kind == SqlCommandKind.Execute)
            return WriteExec(target.Id, name, module as ProcedureStatementBody, comments, declareInputs);
        return module == null ? null : WriteAlter(module, definition!, target.Name, schema);
    }

    private static ExpandedSnippet? WriteAlter(TSqlStatement module, string definition, string name, string schema)
    {
        // sp_rename does not rewrite sys.sql_modules. Never offer ALTER for a stale target.
        var original = module switch
        {
            ProcedureStatementBody p => p.ProcedureReference.Name,
            ViewStatementBody v => v.SchemaObjectName,
            FunctionStatementBody f => f.Name,
            TriggerStatementBody t => t.Name,
            _ => null
        };
        if (original == null || original.BaseIdentifier.Value != name ||
            original.SchemaIdentifier is { } owner && owner.Value != schema) return null;
        if (original.SchemaIdentifier == null)
            definition = definition.Insert(original.StartOffset, Identifier.EncodeIdentifier(schema) + ".");
        var tokens = module.ScriptTokenStream;
        var first = tokens[module.FirstTokenIndex];
        int end = first.Offset + first.Text.Length;
        if (first.TokenType == TSqlTokenType.Create)
        {
            var header = tokens.Skip(module.FirstTokenIndex + 1).TakeWhile(t => t.Offset < original.StartOffset)
                .Where(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                .ToArray();
            if (header.Length == 3 && header[0].TokenType == TSqlTokenType.Or && header[1].TokenType == TSqlTokenType.Alter)
                end = header[1].Offset + header[1].Text.Length;
            else if (header.Length != 1) return null;
        }
        else if (first.TokenType != TSqlTokenType.Alter) return null;
        string text = definition.Remove(first.Offset, end - first.Offset).Insert(first.Offset, "ALTER");
        return new ExpandedSnippet(text, Array.Empty<SqlTextSpan>());
    }

    private ExpandedSnippet? WriteTable(int id, string name, SqlCommandKind kind, bool comments)
    {
        var all = byObject[id].OrderBy(c => c.Ordinal).ToArray();
        if (all.Length == 0 || all.Any(c => !Types.ContainsKey(c.TypeId))) return null;
        var writable = all.Where(c => !c.Hidden && !c.Generated && !c.Identity && !c.Computed &&
            Types[c.TypeId].SystemTypeId != 189).ToArray();
        var output = new CommandText(comments);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Variable(CatalogColumn column)
        {
            string candidate = "@" + column.Name;
            if (SqlIdentifierText.IsVariableName(candidate) && used.Add(candidate)) return candidate;
            candidate = "@value" + column.Ordinal;
            while (!used.Add(candidate)) candidate += "_";
            return candidate;
        }
        string Description(CatalogColumn c) => ColumnType(c) + (c.Nullable ? " NULL" : " NOT NULL") +
            (c.HasDefault ? " DEFAULT" : "");

        if (kind == SqlCommandKind.Insert)
        {
            output.Append("INSERT INTO " + name);
            if (writable.Length == 0) output.Append(" DEFAULT VALUES");
            else
            {
                output.Append(" (\r\n    " + string.Join(",\r\n    ", writable.Select(c => SqlIdentifierText.Format(c.Name))) +
                    "\r\n)\r\nVALUES (");
                for (int i = 0; i < writable.Length; i++)
                {
                    var c = writable[i];
                    output.Append("\r\n    ");
                    output.Field(c.HasDefault ? "DEFAULT" : Variable(c));
                    if (i + 1 < writable.Length) output.Append(",");
                    output.Comment(Description(c));
                }
                output.Append("\r\n)");
            }
            return output.Finish();
        }

        var pk = Indexes.SingleOrDefault(i => i.ObjectId == id && i.PrimaryKey && !i.Disabled);
        var keys = pk == null ? Array.Empty<CatalogIndexColumn>() :
            IndexColumns.Where(k => k.ObjectId == id && k.IndexId == pk.IndexId && k.KeyOrdinal > 0 && !k.Included)
                .OrderBy(k => k.KeyOrdinal).ToArray();
        var keyColumns = keys.Select(k => all.SingleOrDefault(c => c.Ordinal == k.ColumnId)).ToArray();
        if (keyColumns.Any(c => c == null || c.Hidden)) return null;
        var changes = writable.Except(keyColumns).ToArray();
        if (changes.Length == 0) return null;
        output.Append("UPDATE " + name);
        void Assignment(CatalogColumn column)
        {
            output.Append(SqlIdentifierText.Format(column.Name) + " = ");
            output.Field(Variable(column));
        }
        for (int i = 0; i < changes.Length; i++)
        {
            output.Append(i == 0 ? "\r\nSET " : "\r\n    ");
            Assignment(changes[i]);
            if (i + 1 < changes.Length) output.Append(",");
            output.Comment(Description(changes[i]));
        }
        output.Append("\r\nWHERE ");
        if (keyColumns.Length == 0) output.Append("1 = 0 /* TODO: specify a row filter */");
        for (int i = 0; i < keyColumns.Length; i++)
        {
            if (i > 0) output.Append("\r\n  AND ");
            Assignment(keyColumns[i]!);
        }
        return output.Finish();
    }

    private ExpandedSnippet? WriteExec(int id, string name, ProcedureStatementBody? procedure, bool comments, bool declareInputs)
    {
        var args = Parameters.Where(p => p.ObjectId == id && p.Ordinal > 0).OrderBy(p => p.Ordinal).ToArray();
        var optional = new HashSet<string>(procedure?.Parameters.Where(p => p.Value != null)
            .Select(p => p.VariableName.Value) ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        var output = new CommandText(comments);
        var values = new List<(string Value, string Type, bool Variable)>();
        foreach (var p in args)
        {
            if (!Types.TryGetValue(p.TypeId, out var type) || !SqlIdentifierText.IsVariableName(p.Name)) return null;
            if (type.UserDefined && !Schemas.ContainsKey(type.SchemaId)) return null;
            string sqlType = type.UserDefined
                ? Identifier.EncodeIdentifier(Schemas[type.SchemaId]) + "." + Identifier.EncodeIdentifier(type.Name)
                : TypeText(p.TypeId, p.MaxLength, p.Precision, p.Scale);
            bool useDefault = optional.Contains(p.Name) && !p.Output && !p.ReadOnly;
            bool variable = p.Output || p.ReadOnly || declareInputs && !useDefault;
            if (variable)
            {
                output.Append("DECLARE " + p.Name + " " + sqlType);
                if (!p.ReadOnly)
                {
                    output.Append(" = ");
                    output.Field("NULL");
                }
                output.Append(";\r\n");
            }
            values.Add((variable ? p.Name : useDefault ? "DEFAULT" : "NULL", sqlType, variable));
        }
        output.Append("EXEC " + name);
        for (int i = 0; i < args.Length; i++)
        {
            var p = args[i];
            var arg = values[i];
            output.Append("\r\n    " + p.Name + " = ");
            if (arg.Variable) output.Append(arg.Value);
            else output.Field(arg.Value);
            if (p.Output) output.Append(" OUTPUT");
            if (i + 1 < args.Length) output.Append(",");
            output.Comment(arg.Type + (p.ReadOnly ? " READONLY" : ""));
        }
        return output.Finish();
    }

    // Track spans while writing. Database identifiers and module bodies are never snippet templates.
    private sealed class CommandText
    {
        private readonly StringBuilder text = new();
        private readonly List<SqlTextSpan> fields = new();
        private readonly bool comments;

        internal CommandText(bool comments) => this.comments = comments;
        internal void Append(string value) => text.Append(value);
        internal void Field(string value)
        {
            fields.Add(new SqlTextSpan(text.Length, value.Length));
            text.Append(value);
        }

        internal void Comment(string detail)
        {
            // A block comment keeps a semicolon following the caret active.
            if (comments && detail.Length > 0)
                text.Append(" /* ").Append(detail.Replace("/*", "/ *").Replace("*/", "* /")).Append(" */");
        }

        internal ExpandedSnippet Finish() => new(text.ToString(), fields.AsReadOnly());
    }
}
