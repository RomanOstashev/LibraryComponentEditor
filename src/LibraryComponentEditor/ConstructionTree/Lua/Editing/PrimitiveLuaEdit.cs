using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static partial class PrimitiveLuaEdit
    {
        internal static string Create(string text, LuaPublication publication, IEnumerable<string> results,
            IEnumerable<string> identifiers, int ordinal, string operation, int dimensionCount, double[] values, string[] references, out string name, bool forcePlacement = false, string placementExpression = null)
        {
            name = null;
            if (publication == null)
                return null;

            var occupied = new HashSet<string>(identifiers, StringComparer.Ordinal);
            name = LuaTextEdits.GetIndexedName(occupied, PrimitivePrefix(operation), ordinal);
            string dimensions = operation == LuaPrimitiveSignatures.PrismOperation
                ? PrismTable(dimensionCount, i => Argument(values[i], references[i])) + ", " + Argument(values[0], references[0])
                : string.Join(", ", Enumerable.Range(0, dimensionCount).Select(i => Argument(values[i], references[i])));
            string placement = placementExpression == null ? Placement(operation, dimensionCount, values, references, forcePlacement) : ", " + placementExpression;
            string solid = $"local {name} = {operation}({dimensions}{placement})";
            return Publish(text, publication, results, occupied, solid, name);
        }

        private static string PrimitivePrefix(string operation)
        {
            switch (operation)
            {
                case LuaPrimitiveSignatures.BlockOperation: return "block_";
                case LuaPrimitiveSignatures.SphereOperation: return "sphere_";
                case LuaPrimitiveSignatures.CylinderOperation:
                case LuaPrimitiveSignatures.EllipticalCylinderOperation: return "cylinder_";
                case LuaPrimitiveSignatures.ConeOperation: return "cone_";
                case LuaPrimitiveSignatures.PyramidOperation: return "pyramid_";
                case LuaPrimitiveSignatures.PrismOperation: return "prism_";
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        internal static string Publish(string text, LuaPublication publication, IEnumerable<string> results,
            HashSet<string> occupied, string solid, string name)
        {
            string geometry = publication.GeometryName;
            if (geometry != null)
            {
                string add = LuaTextEdits.AddSolid(geometry, name);
                if (publication.SolidOffset == publication.Offset)
                    return LuaTextEdits.InsertLines(text, publication.Offset, new[] { solid, add });

                // Apply the later insertion first so the declaration offset still refers to the original text.
                var withSolid = LuaTextEdits.InsertLines(text, publication.Offset, new[] { add });
                return LuaTextEdits.InsertLines(withSolid, publication.SolidOffset, new[] { solid });
            }

            var available = new HashSet<string>(publication.AvailableSolids, StringComparer.Ordinal);
            if (results.Any(node => !available.Remove(node)))
                return null;
            geometry = occupied.Add("detailedGeometry") ? "detailedGeometry" : LuaTextEdits.GetIndexedName(occupied, "detailedGeometry", 2);
            var lines = new List<string> { solid, $"local {geometry} = ModelGeometry()" };
            lines.AddRange(results.Select(node => LuaTextEdits.AddSolid(geometry, node)));
            lines.Add(LuaTextEdits.AddSolid(geometry, name));
            lines.Add($"Style.SetDetailedGeometry({geometry})");
            return LuaTextEdits.InsertLines(text, publication.Offset, lines);
        }

        internal static string Edit(string text, LuaConstruction entry, int dimensionCount, double[] previous, double[] values,
            string[] references, bool forcePlacement = false, bool[] literalOverrides = null, string placementOverride = null)
        {
            var edits = new List<(int Start, int Length, string Text)>();
            int editCount = placementOverride == null ? entry.Numbers.Length : entry.DimensionCount;
            for (int i = 0; i < editCount; i++)
            {
                var before = entry.Numbers[i];
                if (!TryArgumentReplacement(before, previous[i], values[i], references[i], literalOverrides?[i] == true, out string replacement))
                    return null;
                if (replacement != null)
                    edits.Add((before.Start, before.Length, replacement));
            }

            if (!AddPlacementEdit(text, entry, dimensionCount, values, references, forcePlacement, placementOverride, edits))
                return null;
            return LuaTextEdits.Apply(text, edits);
        }

        internal static string ChangeCylinderBase(string text, LuaConstruction entry, string operation)
        {
            int call = entry.PrimitiveCallOffset;
            var radius = entry.Numbers[0];
            if (call < 0 || call + entry.Operation.Length > text.Length ||
                text.Substring(call, entry.Operation.Length) != entry.Operation || radius.Length <= 0)
                return null;
            int end = radius.Start + radius.Length;
            var edits = new List<(int Start, int Length, string Text)> { (call, entry.Operation.Length, operation) };
            if (operation == LuaPrimitiveSignatures.EllipticalCylinderOperation)
                // Duplicate the original expression, not its evaluated number.
                edits.Add((end, 0, ", " + text.Substring(radius.Start, radius.Length)));
            else
            {
                var radiusY = entry.Numbers[1];
                if (radiusY.Length <= 0 || radiusY.Start < end ||
                    text.Substring(end, radiusY.Start - end).Trim() != ",")
                    return null; // Never discard embedded comments or other source.
                edits.Add((end, radiusY.Start + radiusY.Length - end, ""));
            }
            return LuaTextEdits.Apply(text, edits);
        }

        // Null replacement means the existing source expression is unchanged.
        // Explicit literal conversion still replaces an equal evaluated value.
        private static bool TryArgumentReplacement(LuaNumber before, double previous, double value,
            string reference, bool replaceLiteral, out string replacement)
        {
            replacement = null;
            if (reference == null && !replaceLiteral && previous == value)
                return true;
            if (before.Length == 0 || reference == null && !replaceLiteral && !before.CanEditLiteral)
                return false;
            replacement = Argument(value, reference);
            return true;
        }

        internal static string Argument(double value, string reference) => reference ?? LuaTextEdits.FormatNumber(value);

        internal static string ActionMethod(string operation, double[] values, string[] references, string placementName = null)
        {
            if (operation == LuaPrimitiveSignatures.TransformOperation)
                return $":Transform({placementName}:GetMatrix())";
            if (operation == LuaPrimitiveSignatures.TangentEdgesOperation)
                return $":{operation}({LuaPrimitiveSignatures.TangentVisibilityLiteral(values[0])})";
            var args = values.Select((value, i) => Argument(value, references[i])).ToArray();
            if (operation == LuaPrimitiveSignatures.ShiftOperation)
                return $":Shift({string.Join(", ", args)})";
            if (operation == LuaPrimitiveSignatures.RotateOperation)
                return $":Rotate(Axis3D(Point3D({string.Join(", ", args.Take(3))}), "
                    + $"Vector3D({string.Join(", ", args.Skip(3).Take(3))})), math.rad({args[6]}))";
            if (operation == LuaPrimitiveSignatures.ScaleOperation)
                return $":Scale(Point3D({string.Join(", ", args.Take(3))}), {string.Join(", ", args.Skip(3))})";
            return ":Clone()";
        }

        private static bool AddPlacementEdit(string text, LuaConstruction entry, int dimensions, double[] values,
            string[] references, bool forcePlacement, string placementOverride, List<(int Start, int Length, string Text)> edits)
        {
            if (placementOverride != null)
            {
                if (entry.PlacementArgumentLength > 0)
                {
                    if (text.Substring(entry.PlacementArgumentOffset, entry.PlacementArgumentLength).Contains("--"))
                        return false;
                    edits.Add((entry.PlacementArgumentOffset, entry.PlacementArgumentLength, placementOverride));
                }
                else if (entry.PlacementOffset >= 0)
                    edits.Add((entry.PlacementOffset, 0, ", " + placementOverride));
                else
                    return false;
            }
            else if (entry.PlacementOffset >= 0)
            {
                string placement = Placement(entry.Operation, dimensions, values, references, forcePlacement);
                if (placement.Length != 0)
                    edits.Add((entry.PlacementOffset, 0, placement));
            }
            return true;
        }

        private static string Placement(string operation, int dimensionCount, double[] values, string[] references, bool forcePlacement)
        {
            if (!forcePlacement && Enumerable.Range(dimensionCount, 3).All(i => values[i] == 0 && references[i] == null))
                return "";
            return ", " + PlacementExpression(operation, dimensionCount, values, references);
        }

        internal static string PlacementExpression(string operation, int dimensionCount, double[] values, string[] references)
        {
            string origin = string.Join(", ", Enumerable.Range(dimensionCount, 3).Select(i => Argument(values[i], references[i])));
            return LuaPrimitiveSignatures.UsesCenterPoint(operation) ? $"Point3D({origin})"
                : $"Placement3D(Point3D({origin}), Vector3D(0, 0, 1), Vector3D(1, 0, 0))";
        }
    }
}
