using System;
using System.Linq;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private static StyleFeatures ReadPresentationFeatures(CompilationUnitSyntax root, Lazy<LuaLexicalScope> scope)
        {
            var result = StyleFeatures.None;
            foreach (var call in root.DescendantNodes().OfType<FunctionCallExpressionSyntax>())
            {
                var access = LuaLexicalScope.WithoutParentheses(call.Expression);
                var receiver = LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(access));
                if (!(receiver is IdentifierNameSyntax owner)
                    || owner.Identifier.ValueText != "Style")
                    continue;
                string method = LuaLexicalScope.StaticMemberName(access);
                StyleFeatures feature;
                switch (method)
                {
                    case "SetSymbolicGeometry": feature = StyleFeatures.Conditional; break;
                    case "SetSymbolGeometry": feature = StyleFeatures.Symbol; break;
                    case "SetInsulationSkeleton": feature = StyleFeatures.Insulation; break;
                    default: continue;
                }
                if (scope.Value.IsGlobalStaticMemberAt(owner, method))
                    result |= feature;
            }
            return result;
        }
    }
}
