local seed = CreateBlock(10, 20, 30) -- shared input
local left = seed:Clone()
local right = seed:Clone()
local geometry = ModelGeometry()
geometry:AddSolid(seed) -- keep publication
geometry:AddSolid(left)
geometry:AddSolid(right)
Style.SetDetailedGeometry(geometry)
