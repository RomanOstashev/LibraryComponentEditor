using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void HistoryStorage()
        {
            var history = new TemplateHistory();
            const TemplateFile script = TemplateFile.Script;
            const TemplateFile parameters = TemplateFile.Parameters;
            string current = "Lua 0";
            for (int step = 1; step <= 101; step++)
            {
                string next = $"Lua {step}";
                history.Record(script, current, next, null, null);
                current = next;
            }

            for (int step = 101; step > 1; step--)
            {
                Check(history.CanMove(false, script, current), $"History lost undo step {step}.");
                var change = history.GetChange(false);
                Check(change.File == script && change.Text == $"Lua {step - 1}", "Undo did not retain the most recent steps in order.");
                history.MoveChange(false);
                current = change.Text;
            }
            Check(!history.CanMove(false, script, current), "History retained more than 100 steps.");
            for (int step = 2; step <= 101; step++)
            {
                Check(history.CanMove(true, script, current), $"History lost redo step {step}.");
                var change = history.GetChange(true);
                Check(change.Text == $"Lua {step}", "Redo replayed steps out of order.");
                history.MoveChange(true);
                current = change.Text;
            }
            Check(!history.CanMove(true, script, current), "History retained a step beyond the latest change.");

            const int MiB = 1024 * 1024;
            // Each UTF-16 string occupies 24 MiB. Three states cannot share the 64 MiB budget.
            string first = new string('a', 12 * MiB);
            string second = new string('b', 12 * MiB);
            string third = new string('c', 12 * MiB);
            history.Record(script, first, second, null, null);
            history.Record(script, second, third, null, null);
            Check(history.CanMove(false, script, third) && ReferenceEquals(history.GetChange(false).Text, second),
                "Memory pruning discarded the latest undoable step.");
            history.MoveChange(false);
            Check(!history.CanMove(false, script, second), "History retained the oldest step above 64 MiB.");

            history.Record(script, first, second, null, null);
            history.Record(parameters, second, third, null, null);
            Check(history.CanMove(false, parameters, third), "The latest parameters edit did not fit the joint budget.");
            history.MoveChange(false);
            Check(!history.CanMove(false, script, second), "Lua and JSON used separate memory budgets.");

            string tooLarge = new string('d', 21 * MiB);
            history.Record(script, third, tooLarge, null, null);
            Check(!history.CanMove(false, script, tooLarge), "A single step exceeded the 64 MiB history budget.");

            history.Clear();
            history.RecordLinked("JSON before", "JSON after", null, null,
                new TemplateScriptEdit("script.lua", "Lua before", "Lua after"));
            Check(history.CanMove(false, parameters, "JSON after") && history.GetLinkedScript(false) == "Lua before"
                && history.CanMoveLinkedScript("Lua after") && !history.CanMoveLinkedScript("External Lua"),
                "Linked history did not retain its paired Lua state and reject an external edit.");
            history.MoveChange(false);
            Check(history.CanMove(true, parameters, "JSON before") && history.GetLinkedScript(true) == "Lua after"
                && history.CanMoveLinkedScript("Lua before"), "Linked redo did not retain the original Lua and JSON pair.");
        }
    }
}
