using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace LibraryComponentEditor.ParametersJson
{
    internal static class StyleEntryNames
    {
        internal const string InvalidNameMessage =
            "Начните имя с латинской буквы. Затем можно использовать латинские буквы, цифры и подчёркивание.";
        private const string Identifier = @"[A-Za-z][A-Za-z0-9_]*";
        private const string LegacyCopyNumber = @"\([1-9][0-9]*\)";

        internal static bool IsValidPortName(string name)
        {
            return name != null && Regex.IsMatch(name, @"\A" + Identifier + "(?:" + LegacyCopyNumber + @")?\z");
        }

        internal static bool IsValidIdentifier(string name)
        {
            return name != null && Regex.IsMatch(name, @"\A" + Identifier + @"\z");
        }

        internal static void AssignCopyName(StyleEntry entry, StyleEntryKind kind, HashSet<string> used)
        {
            if (string.IsNullOrEmpty(entry.Name))
                throw new IOException("В parameters.json найдена запись без имени.");
            bool ports = kind == StyleEntryKind.Ports;
            // Older templates may contain numbered copies with parentheses.
            Match previous = Regex.Match(entry.Name, ports ? @" ?" + LegacyCopyNumber + @"\z"
                : @"(?: ?\([1-9][0-9]*\)|_[1-9][0-9]*)\z");
            string stem = previous.Success ? entry.Name.Substring(0, previous.Index) : entry.Name;
            string label = entry.Text ?? "";
            string previousLabelSuffix = previous.Value.StartsWith("_", StringComparison.Ordinal)
                ? previous.Value : " " + previous.Value.TrimStart();
            if (previous.Success && label.EndsWith(previousLabelSuffix, StringComparison.Ordinal))
                label = label.Substring(0, label.Length - previousLabelSuffix.Length);

            for (int n = 1; ; n++)
            {
                string number = n.ToString(CultureInfo.InvariantCulture);
                string suffix = ports ? "(" + number + ")" : "_" + number;
                if (used.Add(stem + suffix))
                {
                    ParametersDocument.SetField(entry.Json, "name", stem + suffix);
                    ParametersDocument.SetField(entry.Json, "text", label + (ports ? " " : "") + suffix);
                    return;
                }
            }
        }
    }
}
