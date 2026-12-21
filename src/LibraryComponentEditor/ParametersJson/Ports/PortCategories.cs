using System.Collections.Generic;
using System.ComponentModel;

namespace LibraryComponentEditor
{
    internal sealed class PortCategory
    {
        internal const string Pipe = "Трубопроводные системы";
        private const string Duct = "Воздуховодные системы";
        private const string Electric = "Электрические системы";

        internal PortCategory(string id, string text, string family)
        {
            Id = id;
            Text = text;
            Family = family;
        }

        public string Id { get; }
        public string Text { get; }
        public string Family { get; }

        // Category identifiers and labels from the Renga STDL system category tables.
        internal static readonly IReadOnlyList<PortCategory> All = new[]
        {
            new PortCategory("DomesticColdWater", "Бытовое холодное водоснабжение", Pipe),
            new PortCategory("DomesticHotWater", "Бытовое горячее водоснабжение", Pipe),
            new PortCategory("DomesticSewage", "Бытовая канализация", Pipe),
            new PortCategory("Gas", "Бытовое газоснабжение", Pipe),
            new PortCategory("Firewater", "Водяное пожаротушение", Pipe),
            new PortCategory("Heating", "Водяное теплоснабжение", Pipe),
            new PortCategory("GaseousFireSuppression", "Газовое пожаротушение", Pipe),
            new PortCategory("Rainwater", "Дождевая канализация", Pipe),
            new PortCategory("IndustrialColdWater", "Производственное холодное водоснабжение", Pipe),
            new PortCategory("IndustrialHotWater", "Производственное горячее водоснабжение", Pipe),
            new PortCategory("IndustrialSewage", "Производственная канализация", Pipe),
            new PortCategory("OtherPipeSystem", "Прочие трубопроводные системы", Pipe),
            new PortCategory("Ventilation", "Приточная вентиляция", Duct),
            new PortCategory("Exhaust", "Вытяжная вентиляция", Duct),
            new PortCategory("Pressurization", "Приточное дымоудаление", Duct),
            new PortCategory("SmokeExhaust", "Вытяжное дымоудаление", Duct),
            new PortCategory("Vacuum", "Пылеудаление", Duct),
            new PortCategory("OtherDuctSystem", "Прочие воздуховодные системы", Duct),
            new PortCategory("LightingCircuit", "Осветительная сеть", Electric),
            new PortCategory("PowerCircuit", "Силовая сеть", Electric),
            new PortCategory("OtherElectricalSystem", "Прочие электрические системы", Electric)
        };
    }

    internal sealed class PortCategoryRow : INotifyPropertyChanged
    {
        private PortCategory _category;
        private bool _duplicate;

        public PortCategory Category
        {
            get => _category;
            set
            {
                if (_category == value)
                    return;
                _category = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Category)));
            }
        }

        public bool Duplicate
        {
            get => _duplicate;
            internal set
            {
                if (_duplicate == value)
                    return;
                _duplicate = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Duplicate)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
