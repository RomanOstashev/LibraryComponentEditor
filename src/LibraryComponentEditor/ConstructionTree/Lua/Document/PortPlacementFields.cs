namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class PortPlacementFields
    {
        private static readonly string[] Axes = { "X", "Y", "Z" };

        internal static string Label(int index) => index < 3 ? $"Начало: {Axes[index]}"
            : $"Вектор {(index < 6 ? "Z" : "X")}: Соотношение {Axes[index % 3]}";
    }
}
