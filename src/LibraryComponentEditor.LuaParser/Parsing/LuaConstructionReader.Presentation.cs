using System;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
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
                string method = ReadStaticMemberName(access);
                StyleFeatures feature;
                switch (method)
                {
                    case "SetSymbolicGeometry": feature = StyleFeatures.Conditional; break;
                    case "SetSymbolGeometry": feature = StyleFeatures.Symbol; break;
                    case "SetInsulationSkeleton": feature = StyleFeatures.Insulation; break;
                    default: continue;
                }
                if (scope.Value.IsUnmodifiedGlobal(owner))
                    result |= feature;
            }
            return result;
        }

        private static string ReadStaticMemberName(ExpressionSyntax access)
        {
            if (access is MemberAccessExpressionSyntax member)
                return member.MemberName.ValueText;
            if (access is ElementAccessExpressionSyntax element
                && LuaLexicalScope.WithoutParentheses(element.KeyExpression) is LiteralExpressionSyntax key
                && key.Kind() == SyntaxKind.StringLiteralExpression)
                return key.Token.ValueText;
            return null;
        }
    }
}
