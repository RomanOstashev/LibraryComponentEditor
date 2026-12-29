using System;
using System.Collections.Generic;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        // A possibly executed write to a tracked global STDL function invalidates its STDL
        // signature even after otherwise independent bodies are declared.
        private readonly HashSet<string> _shadowedStdlGlobals = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _deferredStdlGlobals = new HashSet<string>(StringComparer.Ordinal);

        private static bool TracksGlobal(string operation) =>
            LuaPrimitiveSignatures.IsBoolean(operation) || GuardsPrimitiveGlobal(operation) || operation == "rawset"
            || operation == "Point2D" || operation == "Point3D" || operation == "Vector3D"
            || operation == "Axis3D" || operation == LuaPrimitiveSignatures.PlacementOperation
            || operation == "ModelGeometry" || operation == "Style" || operation == "math";

        private static bool IsTrackedTableMember(string table, string member) =>
            table == "Style" ? member == "SetDetailedGeometry" || member == "GetParameter"
                || member == "GetParameterValues" || member == "GetParameterGroup" || member == "GetPort"
            : table == "math" && (member == "min" || member == "max" || member == "rad" || member == "pi");

        private static void RecordTableMemberWrite(string table, string member, HashSet<string> writes)
        {
            if (member == null)
                writes.Add(table);
            else if (IsTrackedTableMember(table, member))
                writes.Add(table + "." + member);
        }

        private string GlobalTrackedTable(ExpressionSyntax expression) =>
            _scope.Value.IsGlobalTableObject(expression, "Style") ? "Style"
            : _scope.Value.IsGlobalTableObject(expression, "math") ? "math" : null;

        private bool IsShadowedTableMember(string table, string member) =>
            IsShadowedStdlGlobal(table) || IsShadowedStdlGlobal(table + "." + member);

        private bool CheckKnownTableCall(string table, string member)
        {
            if (!IsShadowedTableMember(table, member))
                return true;
            WarnUnsupportedSolid($"Вызов {table}.{member} может ссылаться на переопределённую функцию или значение Lua.");
            return false;
        }

        private static bool GuardsPrimitiveGlobal(string operation) =>
            LuaPrimitiveSignatures.HasEditablePlacement(operation);

        private bool IsShadowedStdlGlobal(string operation) =>
            _locals.Contains("_ENV") || _shadowedStdlGlobals.Contains("_ENV") || _shadowedStdlGlobals.Contains(operation);

        private bool IsGlobalEnvironmentBinding(SyntaxNode binding, string name) =>
            (name == "_G" || name == "_ENV") && !_locals.Contains(name) && _scope.Value.IsGlobalBinding(binding);

        private bool IsGlobalEnvironmentReceiver(ExpressionSyntax receiver) =>
            LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax environment &&
                IsGlobalEnvironmentBinding(environment, environment.Identifier.ValueText);

        private void RecordGlobalStdlWrite(SyntaxNode binding, string operation, HashSet<string> writes)
        {
            if ((TracksGlobal(operation) || operation == "_ENV") && _scope.Value.IsGlobalBinding(binding))
                writes.Add(operation);
        }

        private void RecordGlobalStdlMemberWrite(SyntaxNode binding, string environment, string operation, HashSet<string> writes)
        {
            if (IsGlobalEnvironmentBinding(binding, environment))
                RecordEnvironmentMemberWrite(operation, writes);
        }

        private void RecordEnvironmentMemberWrite(string operation, HashSet<string> writes)
        {
            // An unresolvable key could replace any built-in. Keep the source
            // saveable but stop pretending subsequent calls are known STDL.
            if (operation == null || operation == "_ENV")
                writes.Add("_ENV");
            else if (TracksGlobal(operation))
                writes.Add(operation);
        }

        private bool TryRawSetEnvironment(FunctionCallExpressionSyntax call, out ExpressionListFunctionArgumentSyntax arguments)
        {
            arguments = call.Argument as ExpressionListFunctionArgumentSyntax;
            return LuaLexicalScope.WithoutParentheses(call.Expression) is IdentifierNameSyntax name
                && name.Identifier.ValueText == "rawset" && _scope.Value.IsGlobalBinding(name)
                && !_locals.Contains("rawset") && !IsShadowedStdlGlobal("rawset")
                && arguments?.Expressions.Count == 3 && IsGlobalEnvironmentReceiver(arguments.Expressions[0]);
        }

        private bool RecordRawSet(FunctionCallExpressionSyntax call, HashSet<string> writes)
        {
            if (TryRawSetEnvironment(call, out var arguments))
            {
                RecordEnvironmentMemberWrite(LuaLexicalScope.StaticStringValue(arguments.Expressions[1]), writes);
                return true;
            }
            if (TryRawSetTrackedTable(call, out string table, out arguments))
            {
                RecordTableMemberWrite(table, LuaLexicalScope.StaticStringValue(arguments.Expressions[1]), writes);
                return true;
            }
            return false;
        }

        private bool TryRawSetTrackedTable(FunctionCallExpressionSyntax call, out string table, out ExpressionListFunctionArgumentSyntax arguments)
        {
            table = null;
            arguments = call.Argument as ExpressionListFunctionArgumentSyntax;
            if (!(LuaLexicalScope.WithoutParentheses(call.Expression) is IdentifierNameSyntax name)
                || name.Identifier.ValueText != "rawset" || !_scope.Value.IsGlobalBinding(name)
                || _locals.Contains("rawset") || IsShadowedStdlGlobal("rawset")
                || arguments?.Expressions.Count != 3)
                return false;
            table = GlobalTrackedTable(arguments.Expressions[0]);
            return table != null;
        }

        private void RecordEnvironmentEscape(IdentifierNameSyntax name, HashSet<string> writes)
        {
            if (!IsGlobalEnvironmentBinding(name, name.Identifier.ValueText))
                return;
            ExpressionSyntax receiver = name;
            while (receiver.Parent is ParenthesizedExpressionSyntax parentheses)
                receiver = parentheses;
            if (receiver.Parent is ExpressionSyntax access && LuaLexicalScope.ReceiverOf(access) == receiver)
                return; // A member access is handled at the assignment, if any.
            if (receiver.Parent is ExpressionListFunctionArgumentSyntax args &&
                args.Parent is FunctionCallExpressionSyntax call &&
                TryRawSetEnvironment(call, out _) && args.Expressions[0] == receiver)
                return; // The direct built-in rawset write is classified separately.
            // Passing or aliasing the global environment itself means later writes
            // are no longer provably directed at a known member. Do not execute Lua.
            writes.Add("_ENV");
        }

        private void RecordTrackedTableEscape(ExpressionSyntax expression, HashSet<string> writes)
        {
            string table = GlobalTrackedTable(expression);
            if (table == null)
                return;
            var receiver = LuaLexicalScope.OutermostParentheses(expression);
            if (receiver.Parent is ExpressionSyntax access && LuaLexicalScope.ReceiverOf(access) == receiver
                && LuaLexicalScope.StaticMemberName(access) != null)
                return;
            if (receiver.Parent is ExpressionListFunctionArgumentSyntax args && args.Parent is FunctionCallExpressionSyntax call
                && TryRawSetTrackedTable(call, out _, out _) && args.Expressions[0] == receiver)
                return;
            writes.Add(table);
        }

        private void RecordStdlAssignment(AssignmentStatementSyntax assignment, HashSet<string> writes)
        {
            foreach (var target in assignment.Variables)
            {
                if (target is IdentifierNameSyntax name)
                    RecordGlobalStdlWrite(name, name.Identifier.ValueText, writes);
                else
                {
                    var receiver = LuaLexicalScope.ReceiverOf(target);
                    string tracked = GlobalTrackedTable(receiver);
                    if (tracked != null)
                        RecordTableMemberWrite(tracked, LuaLexicalScope.StaticMemberName(target), writes);
                    else if (LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax table)
                        RecordGlobalStdlMemberWrite(table, table.Identifier.ValueText, LuaLexicalScope.StaticMemberName(target), writes);
                }
            }
        }

        private void RecordStdlFunctionDeclaration(FunctionDeclarationStatementSyntax declaration, HashSet<string> writes)
        {
            if (declaration.Name is SimpleFunctionNameSyntax name)
                RecordGlobalStdlWrite(name, name.Name.ValueText, writes);
            else if (declaration.Name is MemberFunctionNameSyntax member)
                RecordNamedMemberWrite(member.BaseName, member.Name.ValueText, writes);
            else if (declaration.Name is MethodFunctionNameSyntax method)
                RecordNamedMemberWrite(method.BaseName, method.Name.ValueText, writes);
        }

        private void RecordNamedMemberWrite(FunctionNameSyntax owner, string member, HashSet<string> writes)
        {
            if (owner is SimpleFunctionNameSyntax table)
            {
                if ((table.Name.ValueText == "Style" || table.Name.ValueText == "math") && _scope.Value.IsGlobalBinding(table))
                    RecordTableMemberWrite(table.Name.ValueText, member, writes);
                else
                    RecordGlobalStdlMemberWrite(table, table.Name.ValueText, member, writes);
            }
            else if (owner is MemberFunctionNameSyntax access && (access.Name.ValueText == "Style" || access.Name.ValueText == "math")
                && access.BaseName is SimpleFunctionNameSyntax environment
                && IsGlobalEnvironmentBinding(environment, environment.Name.ValueText))
                RecordTableMemberWrite(access.Name.ValueText, member, writes);
        }

        // Shared write classification for executed and potentially executed code.
        // True means a call could execute user code rather than a known rawset.
        private bool ObserveStdlWrite(SyntaxNode node, HashSet<string> writes)
        {
            if (node is AssignmentStatementSyntax assignment)
                RecordStdlAssignment(assignment, writes);
            else if (node is FunctionDeclarationStatementSyntax declaration)
                RecordStdlFunctionDeclaration(declaration, writes);
            else if (node is FunctionCallExpressionSyntax call)
                return !RecordRawSet(call, writes);
            else if (node is MethodCallExpressionSyntax)
                return true;
            else if (node is ExpressionSyntax expression)
            {
                RecordTrackedTableEscape(expression, writes);
                if (expression is IdentifierNameSyntax name)
                    RecordEnvironmentEscape(name, writes);
            }
            return false;
        }

    }
}
