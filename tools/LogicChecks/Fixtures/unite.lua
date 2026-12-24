-- keep source
local w = Style.GetParameterValues()["Dimensions"]["Width"]
local housing = CreateBlock(100, 100, 100)
local support_a = CreateBlock(100, 100, 100, Placement3D(Point3D(40, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local support_b = CreateBlock(w, 100, 100, Placement3D(Point3D(80, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local other = CreateBlock(20, 20, 20, Placement3D(Point3D(600, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local geometry = ModelGeometry()
geometry:AddSolid(housing) -- housing publication
geometry:AddSolid(support_a) -- support a publication
geometry:AddSolid(support_b) -- support b publication
geometry:AddSolid(other) -- unrelated publication
Style.SetDetailedGeometry(geometry)
