using System.Collections.Generic;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly Dictionary<int, int> _physicalRoots = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _currentBodies = new Dictionary<int, int>();
        private readonly HashSet<int> _publishedPhysicalRoots = new HashSet<int>();
        private readonly Dictionary<int, int> _booleanVersions = new Dictionary<int, int>();
        private string _visualizationDiagnostic;

        private void WarnUnsupportedSolid(string message)
        {
            if (_visualizationDiagnostic == null)
                _visualizationDiagnostic = message;
        }

        // STDL Shift/Rotate mutate the same object; Clone starts a new object.
        // Recognize only the current binding. A Boolean result is independent,
        // so an already consumed body can still be transformed for publication.
        // But editing/removal cannot safely manage two consumed versions of it.
        private void RegisterSolid(int index)
        {
            var node = _nodes[index];
            int root = index;
            if (LuaPrimitiveSignatures.IsTransform(node.Operation))
            {
                root = _physicalRoots[node.Inputs[0]];
                if (_publishedPhysicalRoots.Contains(root))
                    WarnUnsupportedSolid($"Преобразование «{node.Name}» изменяет тело после AddSolid. Перенесите AddSolid после преобразования.");
            }
            else if (LuaPrimitiveSignatures.IsBoolean(node.Operation))
            {
                foreach (int input in node.Inputs)
                {
                    int inputRoot = _physicalRoots[input];
                    if (_booleanVersions.TryGetValue(inputRoot, out int used) && used != input)
                        WarnUnsupportedSolid($"Операция «{node.Name}» использует другую версию тела, уже использованного в булевой операции. Для независимого тела используйте Clone.");
                    else
                        _booleanVersions[inputRoot] = input;
                }
            }

            _physicalRoots.Add(index, root);
            _currentBodies[root] = index;
        }

        private bool IsCurrentPhysicalBody(int index) =>
            _physicalRoots.TryGetValue(index, out int root) && _currentBodies[root] == index;
    }
}
