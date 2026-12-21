namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionValues
    {
        internal bool HasValidPipeDiameter(LuaNumber diameter)
        {
            var value = Resolve(diameter);
            return value.Value.HasValue && NumericValue.IsFinite(value.Value.Value) && value.Value.Value > 0
                && (value.Unit == Unit.Number || value.Unit == Unit.Millimeters);
        }
    }
}
