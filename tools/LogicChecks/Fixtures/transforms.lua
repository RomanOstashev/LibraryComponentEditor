-- Do not rewrite these comments or unrelated declarations.
local seed = CreateBlock(10, 20, 30) -- keep seed
local unrelated = 17
local geometry = ModelGeometry()
geometry:AddSolid(seed) -- keep publication
Style.SetDetailedGeometry(geometry)
