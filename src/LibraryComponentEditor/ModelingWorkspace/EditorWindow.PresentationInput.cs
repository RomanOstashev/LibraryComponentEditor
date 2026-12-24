using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private UIElement _scenePresentationInput;
        private ConstructionDraft _scenePresentationDraft;
        private int _scenePresentationVersion;
        private bool _treePresentationInput;

        private void BeginScenePresentationInput(bool tree = false)
        {
            FinishScenePresentationInput(restoreFocus: false);
            if (Keyboard.FocusedElement is UIElement input && IsInPane(ModelingDraft, input))
            {
                _scenePresentationInput = input;
                _treePresentationInput = tree;
                _scenePresentationDraft = ModelingDraft.Draft;
                DraftInputGuard.SetActive(ModelingDraft, true);
            }
        }

        private void EndScenePresentationInput()
        {
            if (_scenePresentationInput == null)
                return;
            int version = ++_scenePresentationVersion;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (version == _scenePresentationVersion)
                    FinishScenePresentationInput(restoreFocus: true);
            }));
        }

        private void FinishScenePresentationInput(bool restoreFocus)
        {
            ++_scenePresentationVersion;
            var input = _scenePresentationInput;
            var draft = _scenePresentationDraft;
            bool tree = _treePresentationInput;
            _treePresentationInput = false;
            _scenePresentationInput = null;
            _scenePresentationDraft = null;
            try
            {
                // Restore editing only if the presentation pane/popup still holds focus; never steal focus from another pane.
                var focus = Keyboard.FocusedElement as Visual;
                if (restoreFocus && input != null && input.IsVisible && input.IsEnabled && !_closing && !_closed
                    && ReferenceEquals(draft, ModelingDraft.Draft)
                    && (focus == null || IsInPane(tree ? (Visual)Constructions : Scene, focus) || !IsAncestorOf(focus)))
                    Keyboard.Focus(input);
            }
            finally { DraftInputGuard.SetActive(ModelingDraft, false); }
        }

    }
}
