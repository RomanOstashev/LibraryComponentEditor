using System.Collections.Generic;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class ModelingHistory
    {
        private const int MaxSteps = 100;
        private const long MaxBytes = 64L * 1024 * 1024;
        private const int StepOverheadBytes = 64;
        private const int StringOverheadBytes = 32;

        private readonly LinkedList<(string Before, string Selection)> _steps =
            new LinkedList<(string, string)>();
        private string _current;
        private long _stepBytes;

        internal (string Before, string Selection) LastChange => _steps.Last.Value;

        internal bool CanUndo(string current) => _steps.Count != 0 && current == _current;

        internal void Record(string before, string after, string selection)
        {
            if (before == after)
                return;
            if (before != _current)
                Clear();

            var change = (Before: before, Selection: selection);
            _steps.AddLast(change);
            _stepBytes += SizeOfStep(change);
            _current = after;

            // Each intermediate Lua state belongs to one entry. Only the newest state is kept separately.
            long currentBytes = SizeOfString(after);
            while (_steps.Count != 0 && (_steps.Count > MaxSteps || _stepBytes + currentBytes > MaxBytes))
            {
                _stepBytes -= SizeOfStep(_steps.First.Value);
                _steps.RemoveFirst();
            }
            if (_steps.Count == 0)
                _current = null;
        }

        internal void RemoveLast()
        {
            var change = LastChange;
            _stepBytes -= SizeOfStep(change);
            _steps.RemoveLast();
            _current = _steps.Count == 0 ? null : change.Before;
        }

        internal void Clear()
        {
            _steps.Clear();
            _current = null;
            _stepBytes = 0;
        }

        private static long SizeOfStep((string Before, string Selection) change) =>
            StepOverheadBytes + SizeOfString(change.Before) + SizeOfString(change.Selection);

        private static long SizeOfString(string text) =>
            text == null ? 0 : StringOverheadBytes + (long)text.Length * sizeof(char);
    }
}
