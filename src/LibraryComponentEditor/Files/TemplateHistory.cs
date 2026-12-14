using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.Files
{
    internal enum TemplateFile
    {
        Script,
        Parameters
    }

    internal enum TemplateSelectionKind
    {
        Construction,
        Parameters,
        Port
    }

    internal readonly struct TemplateSelection
    {
        internal TemplateSelection(TemplateSelectionKind kind, string name, string group = null)
        {
            Kind = kind;
            Name = name;
            Group = group;
        }

        internal TemplateSelectionKind Kind { get; }
        internal string Name { get; }
        internal string Group { get; }
    }

    internal sealed class TemplateHistory
    {
        private const int MaxSteps = 100;
        private const long MaxBytes = 64L * 1024 * 1024;
        private const int StepOverheadBytes = 128;
        private const int StringOverheadBytes = 32;

        private readonly LinkedList<Step> _steps = new LinkedList<Step>();
        private readonly LinkedList<Step> _redo = new LinkedList<Step>();
        private readonly Dictionary<TemplateFile, string> _current = new Dictionary<TemplateFile, string>();

        internal TemplateFile? LastFile => _steps.Last?.Value.File;
        internal TemplateFile? NextFile => _redo.Last?.Value.File;

        internal bool CanUndo(TemplateFile file, string current) => LastFile == file && current == _current[file];
        internal bool CanRedo(TemplateFile file, string current) => NextFile == file && current == _current[file];

        internal void Record(TemplateFile file, string before, string after,
            TemplateSelection? undoSelection, TemplateSelection? redoSelection)
        {
            RecordStep(file, before, after, undoSelection, redoSelection, null);
        }

        internal void RecordLinked(string before, string after, TemplateSelection? undoSelection,
            TemplateSelection? redoSelection, TemplateScriptEdit script) =>
            RecordStep(TemplateFile.Parameters, before, after, undoSelection, redoSelection, script);

        private void RecordStep(TemplateFile file, string before, string after,
            TemplateSelection? undoSelection, TemplateSelection? redoSelection, TemplateScriptEdit script)
        {
            if (before == after)
                return;
            DiscardRedo();
            if (_current.TryGetValue(file, out string expected) && before != expected)
                Forget(file);

            if (script != null)
            {
                if (_current.TryGetValue(TemplateFile.Script, out string expectedScript) && script.Before != expectedScript)
                    Forget(TemplateFile.Script);
                _current[TemplateFile.Script] = script.After;
            }
            _steps.AddLast(new Step(file, before, undoSelection, redoSelection, script?.Before));
            _current[file] = after;

            // Each intermediate state belongs to one entry. Only the latest state of each file is kept separately.
            long bytes = _steps.Sum(step => step.Size) + _current.Values.Sum(SizeOfString);
            while (_steps.Count > MaxSteps || bytes > MaxBytes)
            {
                var oldest = _steps.First.Value;
                bytes -= oldest.Size;
                _steps.RemoveFirst();
                foreach (var expired in _current.Keys.Where(fileKey => !HasChanges(fileKey)).ToArray())
                {
                    bytes -= SizeOfString(_current[expired]);
                    _current.Remove(expired);
                }
            }
        }

        internal (TemplateFile File, string Text, TemplateSelection? Selection) GetChange(bool redo)
        {
            var step = (redo ? _redo : _steps).Last.Value;
            return (step.File, step.Text, redo ? step.RedoSelection : step.UndoSelection);
        }

        internal string GetLinkedScript(bool redo) => (redo ? _redo : _steps).Last?.Value.ScriptText;

        internal bool CanMoveLinkedScript(string current) => _current.TryGetValue(TemplateFile.Script, out string expected)
            && expected == current;

        internal void MoveChange(bool redo)
        {
            var from = redo ? _redo : _steps;
            var to = redo ? _steps : _redo;
            var entry = from.Last;
            var step = entry.Value;
            // Swap the current snapshot with the step and move its node, retaining the same byte budget.
            string script = step.ScriptText == null ? null : _current[TemplateFile.Script];
            entry.Value = new Step(step.File, _current[step.File], step.UndoSelection, step.RedoSelection, script);
            _current[step.File] = step.Text;
            if (script != null)
                _current[TemplateFile.Script] = step.ScriptText;
            from.Remove(entry);
            to.AddLast(entry);
        }

        internal void DiscardRedo()
        {
            if (_redo.Count == 0)
                return;
            _redo.Clear();
            foreach (var file in _current.Keys.Where(file => !HasChanges(file)).ToArray())
                _current.Remove(file);
        }

        internal void Clear()
        {
            _steps.Clear();
            _redo.Clear();
            _current.Clear();
        }

        private bool HasChanges(TemplateFile file) => _steps.Any(change =>
            change.File == file || (file == TemplateFile.Script && change.ScriptText != null));

        private void Forget(TemplateFile file)
        {
            // Both timelines depend on the linked snapshot. An external change can invalidate their common base.
            if (_steps.Any(step => step.ScriptText != null))
            {
                Clear();
                return;
            }
            for (var entry = _steps.First; entry != null;)
            {
                var next = entry.Next;
                if (entry.Value.File == file)
                    _steps.Remove(entry);
                entry = next;
            }
            _current.Remove(file);
        }

        private static long SizeOfString(string text) =>
            text == null ? 0 : StringOverheadBytes + (long)text.Length * sizeof(char);

        private readonly struct Step
        {
            internal Step(TemplateFile file, string text, TemplateSelection? undoSelection, TemplateSelection? redoSelection,
                string scriptText)
            {
                File = file;
                Text = text;
                ScriptText = scriptText;
                UndoSelection = undoSelection;
                RedoSelection = redoSelection;
            }

            internal TemplateFile File { get; }
            internal string Text { get; }
            internal string ScriptText { get; }
            internal TemplateSelection? UndoSelection { get; }
            internal TemplateSelection? RedoSelection { get; }
            internal long Size => StepOverheadBytes + SizeOfString(Text) + SizeOfString(ScriptText)
                + SizeOfString(UndoSelection?.Name) + SizeOfString(UndoSelection?.Group)
                + SizeOfString(RedoSelection?.Name) + SizeOfString(RedoSelection?.Group);
        }
    }
}
