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
                if (!(call.Expression is MemberAccessExpressionSyntax member)
                    || !(member.Expression is IdentifierNameSyntax owner) || owner.Identifier.ValueText != "Style")
                    continue;
                string method = member.MemberName.ValueText;
                StyleFeatures feature;
                switch (method)
                {
                    case "SetSymbolicGeometry": feature = StyleFeatures.Conditional; break;
                    case "SetSymbolGeometry": feature = StyleFeatures.Symbol; break;
                    case "SetInsulationSkeleton": feature = StyleFeatures.Insulation; break;
                    default: continue;
                }
                if (scope.Value.IsGlobalMember(member, "Style", method))
                    result |= feature;
            }
            return result;
        }
    }
}
