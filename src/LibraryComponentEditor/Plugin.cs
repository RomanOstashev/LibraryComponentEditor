using System;
using System.IO;
using System.Reflection;
using LibraryComponentEditor.Hosting;
using Renga;

namespace LibraryComponentEditor
{
    public sealed class Plugin : IPlugin
    {
        private readonly object _editorGate = new object();
        private EditorStaDispatcher _editorDispatcher;
        private bool _stopping;
        private IApplication _application;
        private ActionEventSource _actionEvents;
        private EditorWindow _window;

        public bool Initialize(string pluginFolder)
        {
            lock (_editorGate)
                _stopping = false;
            // Load WPF dependencies from the plugin directory in Renga's AppDomain.
            foreach (var assembly in new[] { "Renga.WPF.Styles.dll", "HelixToolkit.Wpf.dll" })
                Assembly.LoadFrom(Path.Combine(pluginFolder, assembly));
            _application = new Renga.Application();
            var ui = _application.UI;
            var action = ui.CreateAction();
            action.DisplayName = "Library Component Editor";
            action.ToolTip = "Открыть Library Component Editor";
            action.Icon = CreatePluginIcon(ui);

            var panel = ui.CreateUIPanelExtension();
            panel.AddToolButton(action);
            _actionEvents = new ActionEventSource(action);
            _actionEvents.Triggered += OnOpenEditor;
            try
            {
                ui.AddExtensionToPrimaryPanel(panel);
                return true;
            }
            catch
            {
                Stop();
                throw;
            }
        }

        private static IImage CreatePluginIcon(IUI ui)
        {
            var icon = ui.CreateImage();
            using (var logo = PluginLogo.Open())
            using (var stream = new MemoryStream())
            {
                logo.CopyTo(stream);
                icon.LoadFromData(stream.ToArray(), Renga.ImageFormat.ImageFormat_PNG);
            }
            return icon;
        }

        private void OnOpenEditor(object sender, EventArgs args)
        {
            try
            {
                var application = _application;
                if (application != null)
                    OpenHostedEditor(new IntPtr(application.GetMainWindowHandle()));
            }
            catch (Exception error)
            {
                _application?.UI.ShowMessageBox(MessageIcon.MessageIcon_Error,
                    "Library Component Editor", error.GetBaseException().Message);
            }
        }

        private void OpenHostedEditor(IntPtr hostWindow)
        {
            EditorStaDispatcher dispatcher;
            lock (_editorGate)
            {
                if (_stopping)
                    return;
                dispatcher = _editorDispatcher ?? (_editorDispatcher = new EditorStaDispatcher());
            }
            dispatcher.Invoke(() => OpenEditor(hostWindow));
        }

        private void OpenEditor(IntPtr hostWindow)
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

        public void Stop()
        {
            EditorStaDispatcher dispatcher;
            lock (_editorGate)
            {
                if (_stopping && _editorDispatcher != null)
                    return;
                _stopping = true;
                dispatcher = _editorDispatcher;
            }

            try
            {
                if (_actionEvents != null)
                {
                    _actionEvents.Triggered -= OnOpenEditor;
                    _actionEvents.Dispose();
                    _actionEvents = null;
                }
            }
            finally
            {
                try
                {
                    if (dispatcher != null)
                        dispatcher.Stop(() => _window?.CloseFromHost());
                    else
                        _window?.CloseFromHost();
                }
                finally
                {
                    lock (_editorGate)
                        _editorDispatcher = null;
                    _application = null;
                }
            }
        }
    }
}
