using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly Dictionary<string, List<LuaConstruction>> _mutableDeclarations =
            new Dictionary<string, List<LuaConstruction>>(StringComparer.Ordinal);
        private readonly HashSet<ConstructionOutput> _deferredMutableReads = new HashSet<ConstructionOutput>();
        private string _opaqueMutableReadDiagnostic;

        private void RegisterMutableDeclaration(LuaConstruction node)
        {
            if (!_mutableDeclarations.TryGetValue(node.SolidName, out var declarations))
            {
                declarations = new List<LuaConstruction>();
                _mutableDeclarations.Add(node.SolidName, declarations);
            }
            declarations.Add(node);
        }

        private ConstructionOutput? PotentialMutableRead(IdentifierNameSyntax name)
        {
            var output = KnownMutableRead(name);
            return output == ConstructionOutput.Solid && !CanEscapeOrMutateSolid(name) ? null : output;
        }

        private void WarnUnsupportedMutableRead(ConstructionOutput output, bool deferred)
        {
            string target = output == ConstructionOutput.Solid ? "Тело используется" : "Система координат используется";
            string fragment = deferred ? "в вызванном нераспознанном фрагменте Lua." : "в нераспознанном фрагменте Lua.";
            // A specific operation/publication diagnostic takes precedence over
            // this conservative fallback for an opaque object read.
            if (_opaqueMutableReadDiagnostic == null)
                _opaqueMutableReadDiagnostic = $"{target} {fragment}";
        }

        private ConstructionOutput? KnownMutableRead(IdentifierNameSyntax name)
        {
            // Retain accepted declaration identities after an unknown statement
            // clears current value bindings. Published geometry can still refer
            // to those objects, and a closure or an old alias can still use them.
            if (!_mutableDeclarations.TryGetValue(name.Identifier.ValueText, out var declarations))
                return null;
            var variable = _scope.Value.FindVariable(name);
            if (variable == null || !variable.ReadLocations.Any(read => read.Span == name.Span))
                return null;
            // A same-named local in another lexical scope is not this object.
            return declarations.FirstOrDefault(entry => variable.WriteLocations.Any(write =>
                write.Span.Start >= entry.DeclarationStart && write.Span.Start < entry.Start + entry.Length))?.Output;
        }

        private static bool CanEscapeOrMutateSolid(IdentifierNameSyntax name)
        {
            ExpressionSyntax expression = name;
            while (expression.Parent is ParenthesizedExpressionSyntax parentheses)
                expression = parentheses;
            if (expression.Parent is BinaryExpressionSyntax binary &&
                (binary.OperatorToken.Text == "==" || binary.OperatorToken.Text == "~="))
                return false;
            // Direct calls of the documented read-only methods neither mutate
            // nor expose the receiver; a copy is independent of the original.
            if (expression.Parent is MethodCallExpressionSyntax call && call.Expression == expression &&
                (call.Identifier.ValueText == LuaPrimitiveSignatures.CloneOperation ||
                    call.Identifier.ValueText == "GetAxisAlignedBoundingBox"))
                return false;
            return true;
        }

    }
}
