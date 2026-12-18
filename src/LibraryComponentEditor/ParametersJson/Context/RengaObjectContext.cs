using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ParametersJson
{
    internal sealed class RengaObjectType
    {
        private const StyleFeatures Route = StyleFeatures.Conditional | StyleFeatures.Symbol | StyleFeatures.Insulation;
        private RengaObjectType(string id, string title, StyleFeatures features)
        {
            Id = id;
            Title = title;
            Features = features;
        }

        public string Id { get; }
        public string Title { get; }
        internal StyleFeatures Features { get; }
        internal static RengaObjectType Default => All[0];

        // Renga STDL 4.4: engineering object presentations and accessory port roles.
        internal static IReadOnlyList<RengaObjectType> All { get; } = Array.AsReadOnly(new[]
        {
            new RengaObjectType("Equipment", "Оборудование", StyleFeatures.Conditional),
            new RengaObjectType("PlumbingFixture", "Санитарно-техническое оборудование", StyleFeatures.Symbol),
            new RengaObjectType("PipeAccessory", "Аксессуар трубопровода", Route | StyleFeatures.TransitPort),
            new RengaObjectType("PipeFitting", "Деталь трубопровода", Route),
            new RengaObjectType("MechanicalEquipment", "Вентиляционное оборудование", StyleFeatures.Conditional),
            new RengaObjectType("DuctAccessory", "Аксессуар воздуховода", Route | StyleFeatures.TransitPort),
            new RengaObjectType("DuctFitting", "Деталь воздуховода", Route),
            new RengaObjectType("LightingFixture", "Осветительный прибор", StyleFeatures.Symbol),
            new RengaObjectType("WiringAccessory", "Электроустановочное изделие", StyleFeatures.Symbol),
            new RengaObjectType("ElectricDistributionBoard", "Электрический распределительный щит", StyleFeatures.Symbol)
        });

        internal static IEnumerable<string> Describe(StyleFeatures features)
        {
            if (features.HasFlag(StyleFeatures.Conditional)) yield return "условное отображение";
            if (features.HasFlag(StyleFeatures.Symbol)) yield return "символьное отображение";
            if (features.HasFlag(StyleFeatures.Insulation)) yield return "остов изоляции";
            if (features.HasFlag(StyleFeatures.TransitPort)) yield return "явно заданный транзитный порт";
        }
    }

    internal static class RengaObjectContext
    {
        private static string PathFor(string parametersPath) =>
            Path.Combine(Path.GetDirectoryName(parametersPath), ".lce-context");

        internal static RengaObjectType Load(string parametersPath)
        {
            string id;
            try { id = File.ReadAllText(PathFor(parametersPath)).Trim(); }
            catch (FileNotFoundException) { return RengaObjectType.Default; }
            return RengaObjectType.All.FirstOrDefault(type => type.Id == id)
                ?? throw new IOException("Неизвестный тип объекта в файле .lce-context.");
        }

        internal static void Save(string parametersPath, RengaObjectType type)
        {
            string path = PathFor(parametersPath);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, type.Id);
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        internal static StyleFeatures ReadPortFeatures(string parameters)
        {
            var json = ParametersDocument.ReadSource(parameters);
            return json.Element("ports")?.Elements("item")
                .Any(port => (string)port.Element("portRole") == "TransitPort") == true
                ? StyleFeatures.TransitPort : StyleFeatures.None;
        }
    }
}
