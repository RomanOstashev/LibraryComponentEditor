-- Keep this template comment.
local bodyWidth = Style.GetParameterValues()["Dimensions"]["Width"]
local body = CreateBlock(bodyWidth, 300, 500)
local geometry = ModelGeometry()
geometry:AddSolid(body)
Style.SetDetailedGeometry(geometry)
