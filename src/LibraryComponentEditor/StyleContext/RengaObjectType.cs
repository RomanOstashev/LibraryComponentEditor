using System;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.StyleContext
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
            new RengaObjectType("PipeAccessory", "Аксессуар трубопровода", Route | StyleFeatures.ExplicitPortRole),
            new RengaObjectType("PipeFitting", "Деталь трубопровода", Route),
            new RengaObjectType("MechanicalEquipment", "Вентиляционное оборудование", StyleFeatures.Conditional),
            new RengaObjectType("DuctAccessory", "Аксессуар воздуховода", Route | StyleFeatures.ExplicitPortRole),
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
            if (features.HasFlag(StyleFeatures.ExplicitPortRole)) yield return "явно заданная роль порта (portRole)";
        }
    }
}
