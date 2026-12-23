-- keep source
local width = Style.GetParameterValues()["Dimensions"]["Width"]
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100, Placement3D(Point3D(width-160, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local geometry = ModelGeometry()
geometry:AddSolid(a)
geometry:AddSolid(b)
Style.SetDetailedGeometry(geometry)
