local width = Style.GetParameterValues()["Dimensions"]["Width"]
local body = CreateBlock(1000 / (width - 100), 20, 30) -- keep
local spare = CreateBlock(40, 50, 60)
local unrelated = 17
local geometry = ModelGeometry()
geometry:AddSolid(body)
Style.SetDetailedGeometry(geometry)
