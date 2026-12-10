using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.Files
{
    internal enum TemplateFile
    {
        Script,
        Parameters
    }

    internal sealed class TemplateHistory
    {
        private const int MaxSteps = 100;
        private const long MaxBytes = 64L * 1024 * 1024;
        private const int StepOverheadBytes = 64;
        private const int StringOverheadBytes = 32;

        private readonly LinkedList<(TemplateFile File, string Before, string Selection)> _steps =
            new LinkedList<(TemplateFile, string, string)>();
        private readonly Dictionary<TemplateFile, string> _current = new Dictionary<TemplateFile, string>();

        internal (TemplateFile File, string Before, string Selection) LastChange => _steps.Last.Value;
        internal TemplateFile? LastFile => _steps.Last?.Value.File;

        internal bool CanUndo(TemplateFile file, string current) => LastFile == file && current == _current[file];

        internal void Record(TemplateFile file, string before, string after, string selection = null)
        {
            if (before == after)
                return;
            if (_current.TryGetValue(file, out string expected) && before != expected)
                Forget(file);

            _steps.AddLast((file, before, selection));
            _current[file] = after;

            // Each intermediate state belongs to one entry. Only the latest state of each file is kept separately.
            long bytes = _steps.Sum(SizeOfStep) + _current.Values.Sum(SizeOfString);
            while (_steps.Count > MaxSteps || bytes > MaxBytes)
            {
                var oldest = _steps.First.Value;
                bytes -= SizeOfStep(oldest);
                _steps.RemoveFirst();
                if (!HasChanges(oldest.File))
                {
                    bytes -= SizeOfString(_current[oldest.File]);
                    _current.Remove(oldest.File);
                }
            }
        }

        internal void RemoveLast()
        {
            var change = LastChange;
            _steps.RemoveLast();
            if (HasChanges(change.File))
                _current[change.File] = change.Before;
            else
                _current.Remove(change.File);
        }

        internal void Clear()
        {
            _steps.Clear();
            _current.Clear();
        }

        private bool HasChanges(TemplateFile file) => _steps.Any(change => change.File == file);

        private void Forget(TemplateFile file)
        {
            for (var entry = _steps.First; entry != null;)
            {
                var next = entry.Next;
                if (entry.Value.File == file)
                    _steps.Remove(entry);
                entry = next;
            }
            _current.Remove(file);
        }

        private static long SizeOfStep((TemplateFile File, string Before, string Selection) change) =>
            StepOverheadBytes + SizeOfString(change.Before) + SizeOfString(change.Selection);

        private static long SizeOfString(string text) =>
            text == null ? 0 : StringOverheadBytes + (long)text.Length * sizeof(char);
    }
}
