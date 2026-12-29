using System;
using System.Collections.Generic;
using System.Linq;
using EnvDTE;
using Microsoft.VisualStudio.Shell;
using TSqlFormatter.Configuration;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.Ssms;

/// <summary>Bind only edited SSMS commands. Leave the host's shortcuts intact on an unrelated settings save.</summary>
internal static class QuickSqlBindings
{
    internal static void Read(DTE? dte, Guid commandSet, Dictionary<string, string> result)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (dte == null) return;
        foreach (var item in QuickSqlKeys.Commands)
        {
            try
            {
                var command = dte.Commands.Item(commandSet.ToString("B"), item.Id);
                if (command?.Bindings is not object[] bindings) continue;
                if (bindings.Length == 0) { result[item.Code] = ""; continue; }
                if (bindings[0] is not string binding) continue;
                var key = Key(binding);
                if (key != null) result[item.Code] = key;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException)
            {
                // Older shells may expose the command only after its first status query.
            }
        }
    }

    private static string? Key(string binding)
    {
        int split = binding.IndexOf("::", StringComparison.Ordinal);
        string first = binding.Substring(split < 0 ? 0 : split + 2).Split(',')[0];
        try { return QuickSqlKeys.Normalize(first); }
        catch (ArgumentException) { return null; }
    }

    internal static void Apply(DTE? dte, Guid commandSet, Dictionary<string, string> original,
        Dictionary<string, string> edited, Action save)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        string Value(QuickSqlKeys item, Dictionary<string, string> map) =>
            map.TryGetValue(item.Code, out string? key) ? QuickSqlKeys.Normalize(key) : item.Default;
        var changes = QuickSqlKeys.Commands.Where(c => Value(c, original) != Value(c, edited)).ToArray();
        if (changes.Length == 0) { save(); return; }
        if (dte == null) throw new InvalidOperationException(SettingsAppearance.Text(
            "Служба команд редактора недоступна.", "Editor command service is unavailable."));

        var scope = "Text Editor";
        if (dte.Commands.Item("Edit.Copy", 0).Bindings is object[] copy)
        {
            var editor = copy.OfType<string>().FirstOrDefault(b => b.EndsWith("::Ctrl+C", StringComparison.OrdinalIgnoreCase));
            if (editor != null) scope = editor.Substring(0, editor.IndexOf("::", StringComparison.Ordinal));
        }

        var requested = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pending = new List<(EnvDTE.Command Command, object[] Before, object[] After)>();
        foreach (var item in changes)
        {
            var command = dte.Commands.Item(commandSet.ToString("B"), item.Id);
            var prior = command.Bindings as object[] ?? Array.Empty<object>();
            string normalized = Value(item, edited);
            if (normalized.Length > 0) requested.Add(normalized, item.Id);
            string? old = prior.OfType<string>().FirstOrDefault();
            int split = old?.IndexOf("::", StringComparison.Ordinal) ?? -1;
            var context = split < 0 ? scope : old!.Substring(0, split);
            var next = normalized.Length == 0 ? Array.Empty<object>() : new object[] { context + "::" + normalized };
            pending.Add((command, prior, next));
        }

        // Include global commands and the first key of existing keyboard chords.
        if (requested.Count > 0)
        {
            foreach (EnvDTE.Command other in dte.Commands)
            {
                if (other.Bindings is not object[] keys || keys.Length == 0) continue;
                if (Guid.TryParse(other.Guid, out var guid) && guid == commandSet)
                {
                    int id = other.ID;
                    if (changes.Any(c => c.Id == id)) continue;
                }
                foreach (string binding in keys.OfType<string>())
                {
                    if (Key(binding) is { } key && requested.ContainsKey(key))
                        throw new InvalidOperationException(SettingsAppearance.Text(
                            "Сочетание уже назначено другой команде. ", "Shortcut is already assigned. ") + key + " · " + other.Name);
                }
            }
        }

        var rollback = new Stack<(EnvDTE.Command Command, object[] Keys)>();
        try
        {
            foreach (var change in pending)
            {
                rollback.Push((change.Command, change.Before));
                change.Command.Bindings = Array.Empty<object>();
            }
            foreach (var change in pending)
                if (change.After.Length > 0) change.Command.Bindings = change.After;
            save();
        }
        catch
        {
            // A swap must release the new bindings before restoring the previous owners.
            foreach (var old in rollback)
            {
                try { old.Command.Bindings = Array.Empty<object>(); }
                catch (System.Runtime.InteropServices.COMException) { /* Best effort in a closing shell. */ }
            }
            foreach (var old in rollback)
            {
                try { old.Command.Bindings = old.Keys; }
                catch (System.Runtime.InteropServices.COMException) { /* Continue restoring the other bindings. */ }
            }
            throw;
        }
    }
}
