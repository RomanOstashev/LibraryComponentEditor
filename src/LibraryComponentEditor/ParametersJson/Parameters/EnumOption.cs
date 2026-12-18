using System.ComponentModel;
using System.Xml.Linq;

namespace LibraryComponentEditor.ParametersJson
{
    internal sealed class EnumOption : INotifyPropertyChanged
    {
        private readonly XElement _original;
        private string _key;
        private string _text;
        private bool _isKeyInvalid;

        internal EnumOption(string key, string text, XElement original = null)
        {
            _key = key;
            _text = text;
            _original = original;
        }

        public string Key
        {
            get => _key;
            set { _key = value; Notify(nameof(Key)); }
        }

        public string Text
        {
            get => _text;
            set { _text = value; Notify(nameof(Text)); }
        }

        public bool IsKeyInvalid
        {
            get => _isKeyInvalid;
            internal set
            {
                if (_isKeyInvalid == value) return;
                _isKeyInvalid = value;
                Notify(nameof(IsKeyInvalid));
            }
        }

        internal XElement ToJson()
        {
            var item = _original == null ? new XElement("item", new XAttribute("type", "object")) : new XElement(_original);
            ParametersDocument.SetField(item, "key", Key.Trim());
            ParametersDocument.SetField(item, "text", Text.Trim());
            return item;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
