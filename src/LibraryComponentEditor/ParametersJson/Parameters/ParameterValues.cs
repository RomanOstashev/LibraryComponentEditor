using System.Collections.Generic;
using System.Globalization;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    internal static class ParameterValues
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        internal static readonly Dictionary<string, string[]> CoreEnums = new Dictionary<string, string[]>
        {
            { "PipeConnectorType", new[] { "Weld", "Flange", "Compressed", "Socket", "Thread", "QuickConnection", "Glue", "FusionWelding", "Grooved" } },
            { "DuctConnectorType", new[] { "Drawband", "SlipOn", "DriveSlip", "Weld", "Flange" } },
            { "PipeThreadSize", new[] { "D0_25", "D0_375", "D0_50", "D0_75", "D1_0", "D1_25", "D1_50", "D2_0", "D2_5", "D3_0", "D3_5", "D4_0", "D5_0", "D6_0" } },
            { "CoordinateSystem2D", new[] { "Cartesian", "Polar" } },
            { "CoordinateSystem3D", new[] { "Cartesian", "Cylindrical", "Spherical" } }
        };

        internal static bool IsNumeric(string type)
        {
            return type == "Integer" || type == "Real" || type == "Length" || type == "Angle";
        }

        internal static string Unit(string type) => type == "Length" ? "мм" : type == "Angle" ? "°" : "";

        internal static string UnitSuffix(string type)
        {
            string unit = Unit(type);
            return unit.Length == 0 ? "" : " " + unit;
        }

        // Accept a decimal comma in the editor and write invariant JSON numbers.
        internal static string Number(string type, string text)
        {
            if (type == "Integer")
                return long.TryParse(text, NumberStyles.Integer, Invariant, out var integer)
                    ? integer.ToString(Invariant) : null;
            if (!NumberInput.TryReadReal(text, out var real))
                return null;

            string number = real.ToString("R", Invariant);
            if (type == "Real" && !number.Contains("."))
            {
                int exponent = number.IndexOf('E');
                return exponent < 0 ? number + ".0" : number.Insert(exponent, ".0");
            }
            return number;
        }

        internal static bool Greater(string type, string first, string second)
        {
            if (first == null || second == null)
                return false;
            return type == "Integer" ? long.Parse(first, Invariant) > long.Parse(second, Invariant)
                : double.Parse(first, Invariant) > double.Parse(second, Invariant);
        }
    }
}
