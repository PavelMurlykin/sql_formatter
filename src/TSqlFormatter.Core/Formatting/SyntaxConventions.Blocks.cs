using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal sealed partial class SyntaxConventions
{
    private void CollectBlocks(IReadOnlyList<TSqlFragment> nodes, FormattingOptions options, CancellationToken ct)
    {
        bool modules = On("wrapModuleBodies"), branches = On("wrapIfBranches"), loops = On("wrapWhileBodies");
        bool flatten = On("flattenElseIf"), separate = On("separateThrow");
        if (!(modules || branches || loops || flatten || separate)) return;
        var closingBlocks = new HashSet<int>();
        string newline = options.General.Newline;
        string end = newline + Word("END") + (NativeRules.Get(options, "syntax.addSemicolons").Boolean ? ";" : "");

        foreach (var node in nodes)
        {
            ct.ThrowIfCancellationRequested();
            switch (node)
            {
                case ProcedureStatementBody procedure when modules:
                    Module(procedure, procedure.StatementList);
                    break;
                case TriggerStatementBody trigger when modules:
                    Module(trigger, trigger.StatementList);
                    break;
                case IfStatement conditional:
                    if (branches)
                    {
                        Branch(conditional, conditional.ThenStatement);
                        if (conditional.ElseStatement is { } alternative and not IfStatement)
                            Branch(conditional, alternative);
                    }
                    if (flatten && conditional.ElseStatement is BeginEndBlockStatement wrapper)
                        UnwrapElse(conditional, wrapper, closingBlocks.Contains(wrapper.LastTokenIndex));
                    break;
                case WhileStatement loop when loops:
                    Branch(loop, loop.Statement);
                    break;
                case BeginEndBlockStatement block when separate:
                    SeparateFirstThrow(block.StatementList, "BEGIN");
                    break;
                case TryCatchStatement handler when separate:
                    SeparateFirstThrow(handler.TryStatements, "TRY");
                    SeparateFirstThrow(handler.CatchStatements, "CATCH");
                    break;
                case StatementList list when separate:
                    SeparateThrows(list.Statements);
                    break;
                case TSqlBatch batch when separate:
                    if (batch.Statements.FirstOrDefault() is ThrowStatement first && Allowed(first))
                    {
                        int prior = Prev(first.FirstTokenIndex);
                        if (prior < 0 || tokens[prior].TokenType == TSqlTokenType.Go)
                            Insert(first.StartOffset, ";");
                    }
                    SeparateThrows(batch.Statements);
                    break;
            }
        }

        void Module(TSqlStatement owner, StatementList? body)
        {
            if (body?.Statements is not { Count: > 0 } statements || statements[0] is BeginEndBlockStatement) return;
            Wrap(owner, statements[0], statements[statements.Count - 1]);
        }

        void Branch(TSqlStatement owner, TSqlStatement statement)
        {
            if (statement is not (BeginEndBlockStatement or LabelStatement))
                Wrap(owner, statement, statement);
        }

        void Wrap(TSqlStatement owner, TSqlStatement first, TSqlStatement last)
        {
            if (!Selected(owner) || first.FirstTokenIndex < 0 || last.LastTokenIndex < 0) return;
            int start = first.StartOffset, finish = End(last.LastTokenIndex);
            // Keep a trailing comment attached to its statement. Never insert
            // END inside a line comment, a directive or a protected interval.
            for (int i = last.LastTokenIndex + 1; i < tokens.Count && tokens[i].Line == tokens[last.LastTokenIndex].Line; i++)
            {
                if (Space(i)) continue;
                if (!Comment(i)) break;
                if (tokens[i].Text.IndexOf("SQL Prompt formatting", StringComparison.OrdinalIgnoreCase) >= 0) break;
                finish = End(i);
            }
            if (!Allowed(start, start + 1) || !Allowed(finish - 1, finish)) return;
            string begin = Word("BEGIN") + (separate && first is ThrowStatement ? ";" : "");
            // A standalone module body may already be indented relative to AS.
            // Reuse that indentation for its first statement, not for BEGIN.
            if (owner is ProcedureStatementBody or TriggerStatementBody)
            {
                int line = start;
                while (line > owner.StartOffset && parsed.Source[line - 1] is ' ' or '\t') line--;
                if (line > owner.StartOffset && parsed.Source[line - 1] is '\r' or '\n' && Allowed(line, start + 1))
                    start = line;
            }
            Insert(start, begin + newline);
            Insert(finish, end);
            closingBlocks.Add(last.LastTokenIndex);
        }
    }

    private bool Selected(TSqlStatement owner) => selection == null
        || owner.StartOffset >= selection.Value.StartOffset && owner.StartOffset + owner.FragmentLength <= selection.Value.EndOffset;

    private void Insert(int offset, string value) =>
        edits.Add(new TextEdit(new SqlTextSpan(offset, 0), value));

    // A block header is an established boundary. IF <predicate>, ELSE and
    // WHILE <predicate> must never be separated from their bodies by a ';'.
    private void SeparateFirstThrow(StatementList? body, string header)
    {
        if (body?.Statements.FirstOrDefault() is not ThrowStatement first) return;
        int previous = Prev(first.FirstTokenIndex);
        if (Is(previous, header) && Allowed(tokens[previous].Offset, first.StartOffset + first.FragmentLength))
            Insert(End(previous), ";");
    }

    private void SeparateThrows(IList<TSqlStatement> statements)
    {
        for (int i = 1; i < statements.Count; i++)
        {
            if (statements[i] is not ThrowStatement current || statements[i - 1] is LabelStatement) continue;
            var previous = statements[i - 1];
            if (previous.LastTokenIndex < 0 || Prev(current.FirstTokenIndex) != previous.LastTokenIndex
                || Is(previous.LastTokenIndex, ";") || !Allowed(previous.StartOffset, current.StartOffset + current.FragmentLength))
                continue;
            Insert(End(previous.LastTokenIndex), ";");
        }
    }

    private void UnwrapElse(IfStatement owner, BeginEndBlockStatement wrapper, bool closesOuterBlock)
    {
        if (wrapper is BeginEndAtomicBlockStatement || wrapper.StatementList.Statements.Count != 1
            || wrapper.StatementList.Statements[0] is not IfStatement inner
            || !Selected(owner) || !Allowed(wrapper) || !Is(wrapper.FirstTokenIndex, "BEGIN")) return;
        int close = wrapper.LastTokenIndex;
        if (Is(close, ";"))
        {
            close = Prev(close);
            for (int i = close + 1; i < wrapper.LastTokenIndex; i++)
                if (Comment(i)) return;
        }
        if (!Is(close, "END") || Next(wrapper.FirstTokenIndex) != inner.FirstTokenIndex
            || Prev(close) != inner.LastTokenIndex) return;
        // A following ELSE can bind to the nested IF. Require a closing
        // block at this exact boundary, then recheck the complete tree.
        if (!closesOuterBlock && inner.ElseStatement == null && Is(Next(wrapper.LastTokenIndex), "ELSE")) return;
        int from = wrapper.StartOffset, to = End(wrapper.LastTokenIndex);
        int start = End(inner.LastTokenIndex), stop = inner.StartOffset;
        for (int i = wrapper.FirstTokenIndex + 1; i < inner.FirstTokenIndex; i++)
            if (Comment(i)) stop = End(wrapper.FirstTokenIndex);
        for (int i = inner.LastTokenIndex + 1; i < close; i++)
            if (Comment(i)) start = tokens[close].Offset;
        edits.Add(new TextEdit(new SqlTextSpan(from, stop - from), ""));
        var terminator = Is(wrapper.LastTokenIndex, ";") && !Is(inner.LastTokenIndex, ";") ? ";" : "";
        edits.Add(new TextEdit(new SqlTextSpan(start, to - start), terminator));
    }
}
