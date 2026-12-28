using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private string CommitCylinderBase(string operation)
        {
            if (SourcesPane.TrialActive || SourcesPane.HasUnsavedLua)
                return "Завершите проверку типоразмера и сохраните Lua перед изменением основания.";
            if (!ModelingDraft.FinishInlineInput())
                return "Завершите редактирование текущего поля.";
            var draft = ModelingDraft.Draft;
            if (draft == null || !LuaPrimitiveSignatures.IsCylinder(draft.Operation))
                return "Карточка цилиндра изменилась. Откройте её заново.";
            if (!draft.TargetId.HasValue)
            {
                ModelingDraft.ChangeNewCylinderBase(operation);
                return null;
            }
            if (draft.HasChanges)
                return "Сначала примените или отмените изменения размеров.";
            if (!SourcesPane.TryChangeCylinderBase(draft.SourceText, draft.TargetId.Value, operation, out var id, out var error,
                draft.PlacementId.HasValue ? draft.ModelParameterSnapshot : null))
                return error;
            // PublishLuaModel can already refresh the open card; reload only if
            // the normal source-change notification did not do so.
            if (ModelingDraft.Draft?.Operation != operation)
                ReloadBoundDraft(draft, id.Value, -1);
            return null;
        }
    }
}
