-- LCE: RengaObjectType=Equipment
local width = Style.GetParameterValues()["Dimensions"]["Width"]
local depth = Style.GetParameterValues()["Dimensions"]["Depth"]
local height = Style.GetParameterValues()["Dimensions"]["Height"]
local diameter = Style.GetParameterValues()["Dimensions"]["Diameter"]

local housing = CreateBlock(width, depth, height)
local nozzle = CreateRightCircularCylinder(diameter / 2, 100, Placement3D(Point3D(-width / 4, 0, height), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(housing)
detailedGeometry:AddSolid(nozzle)
Style.SetDetailedGeometry(detailedGeometry)

Style.GetPort("Control"):SetPlacement(Placement3D(Point3D(width / 2, 0, height / 2), Vector3D(1, 0, 0), Vector3D(0, 1, 0)))
Style.GetPort("Pipe"):SetPlacement(Placement3D(Point3D(-width / 4, 0, height + 100), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
Style.GetPort("Pipe"):SetPipeParameters(PipeConnectorType.Flange, diameter)
