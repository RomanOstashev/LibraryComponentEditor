using System;

namespace LibraryComponentEditor.Hosting
{
    // All reads and writes of the window are confined to its editor dispatcher.
    internal sealed class EditorWindowSession
    {
        private EditorWindow _window;

        internal void Open(IntPtr hostWindow)
        {
            if (_window != null)
            {
                _window.BringToFront();
                return;
            }

            var window = new EditorWindow();
            window.Closed += (sender, args) => _window = null;
            _window = window;
            try
            {
                window.ShowOnHostMonitor(hostWindow);
            }
            catch
            {
                window.Close();
                throw;
            }
        }

        internal void CloseFromHost() => _window?.CloseFromHost();
    }
}
