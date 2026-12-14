namespace LibraryComponentEditor.Files
{
    internal sealed class TemplateScriptEdit
    {
        internal TemplateScriptEdit(string path, string before, string after)
        {
            Path = path;
            Before = before;
            After = after;
        }

        internal string Path { get; }
        internal string Before { get; }
        internal string After { get; }
        internal bool HasChanges => Before != After;
    }
}
