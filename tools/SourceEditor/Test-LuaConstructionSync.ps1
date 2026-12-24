# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
function Test-LuaConstructionSync($editor, [string]$lua) {
    $pane = $editor.FindName('SourcesPane')
    $code = $pane.FindName('LuaSource').FindName('Code')
    $root = $editor.FindName('Constructions')
    $status = $editor.FindName('ConstructionSourceStatus')
    $sync = $pane.GetType().GetMethod('SynchronizeLua', [Reflection.BindingFlags]'Instance, NonPublic')
    $edit = $pane.GetType().GetMethod('TryEditLuaNumber', [Reflection.BindingFlags]'Instance, NonPublic')
    $initialLua = [IO.File]::ReadAllText($lua)
    $source = (@(
        'local width = 800',
        'local solid = CreateBlock(width, 300, 500) -- keep the comment',
        'local function keep(x) return x + 1 end',
        'local extra = CreateSphere(2)',
        'local cutting = CreateRightCircularCylinder(40, 100)',
        'local result = Subtract(solid, cutting)',
        'local out = ModelGeometry()',
        'out:AddSolid(result)',
        'Style.SetDetailedGeometry(out)'
    ) -join "`r`n") + "`r`n"

    $code.Text = $source
    [void]$sync.Invoke($pane, $null)
    $fragment = $root.Items | Where-Object { $_.Node.Name -eq 'Фрагмент Lua' }
    $result = $root.Items | Where-Object { $_.Node.Name -eq 'result' }
    $block = $result.Inputs[0]
    $outside = $root.Items | Where-Object { $_.Node.Name -eq 'extra' }
    Assert ($root.Items.Count -eq 4 -and $block.Inputs[0].Caption -eq 'Назначение параметров' -and $block.Inputs[0].Inputs[0].Caption -eq 'xSize' -and
        $block.Inputs[0].Inputs[0].Inputs[0].Node.Name -eq 'width' -and
        $result.Inputs.Count -eq 2 -and $result.Caption -ceq 'Вычитание' -and
        $outside.Caption -ceq 'Сфера · Вне геометрии' -and $block.Caption -ceq 'Параллелепипед · Исходное тело' -and
        $block.Node.Name -ceq 'solid' -and $result.Inputs[1].Node.Name -ceq 'cutting' -and
        -not ($root.Items | Where-Object { $_.Node.Name -in @('solid', 'cutting') })) 'The Lua program was not represented in the tree.'
    Assert ($source.Substring($fragment.Node.Source.Start, $fragment.Node.Source.Length) -ceq 'local function keep(x) return x + 1 end') 'The Lua fragment lost its original text range.'
    Assert ($status.Text -match 'фрагменты Lua') 'Unsupported Lua is not indicated.'
    $id = $block.Node.Id
    Assert (-not $edit.Invoke($pane, @($source, $id, [int]0, [double]1000))) 'A shared local reference accepted a direct dimension edit.'
    Assert ($edit.Invoke($pane, @($source, $id, [int]1, [double]410))) 'The literal dimension was not editable.'
    $edited = $source.Replace('width, 300,', 'width, 410,')
    Assert ($code.Text -ceq $edited -and [IO.File]::ReadAllText($lua) -ceq $initialLua) 'Applying a dimension changed other code or saved before confirmation.'

    $code.Text = $edited.Replace('410', '420')
    Assert (-not $edit.Invoke($pane, @($edited, $id, [int]1, [double]510))) 'A stale edit overwrote concurrent Lua input.'
    [void]$sync.Invoke($pane, $null)
    $current = ($root.Items | Where-Object { $_.Node.Name -eq 'result' }).Inputs[0]
    Assert ($current.Node.Id -eq $id) 'The construction changed identity after manual Lua input.'
    $literalSource = $code.Text
    Assert ($edit.Invoke($pane, @($literalSource, $id, [int]1, [double]440))) 'The updated source range could not be edited.'
    Assert ($code.Text -ceq $literalSource.Replace('420', '440')) 'The edit after reparse replaced the wrong token.'

    $code.Text = 'local broken = )'
    [void]$sync.Invoke($pane, $null)
    Assert ($status.Text -match 'последний корректный' -and $root.Items.Count -eq 4) 'Invalid Lua removed the last valid result.'
    Assert (-not $edit.Invoke($pane, @($code.Text, $id, [int]1, [double]1000))) 'Invalid Lua accepted a tree edit.'
    $code.Text = ''
    [void]$sync.Invoke($pane, $null)
    Assert ($root.Items.Count -eq 0 -and $status.Visibility -eq 'Collapsed') 'Empty Lua did not clear the tree and warning.'

    $code.Text = "local CreateBlock = function() return nil end`nlocal shadow = CreateBlock(1, 2, 3)"
    [void]$sync.Invoke($pane, $null)
    Assert ($root.Items.Count -eq 2 -and @($root.Items | Where-Object { $_.Node.Name -eq 'Фрагмент Lua' }).Count -eq 2) 'A shadowed STDL name was misidentified.'
    $parameters = $pane.FindName('ParametersSource')
    $jsonCode = $parameters.FindName('Code')
    $originalJson = $jsonCode.Text
    $fixture = $originalJson | ConvertFrom-Json
    $fixture | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; params = @(
        @{ name = 'Width'; type = 'Length'; default = 100 },
        @{ name = 'Height'; type = 'Length'; default = 150 },
        @{ name = 'Depth'; type = 'Length'; default = 200 },
        @{ name = 'Turn'; type = 'Angle'; default = 45 }
    ) }) -Force
    try {
        $jsonCode.Text = $fixture | ConvertTo-Json -Depth 8
        Save-Source $parameters
        Test-ConstructionArgumentLabels $editor $pane $code $root $sync
    } finally {
        $code.Text = $initialLua
        [void]$sync.Invoke($pane, $null)
        $jsonCode.Text = $originalJson
        Save-Source $parameters
    }
}

function Assert-ConstructionTreeDrawing($parent, $row, [string]$key) {
    $container = $parent.ItemContainerGenerator.ContainerFromItem($row)
    Assert ($null -ne $container) "Missing tree container for $($row.Caption)."
    $icon = Find-ModelingVisual $container {
        param($element)
        $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
    }
    Assert ($icon.IsVisible -and [object]::ReferenceEquals($icon.Source, $icon.TryFindResource($key))) "Wrong drawing for $($row.Caption)."
    return $container
}

function Test-ConstructionArgumentLabels($editor, $pane, $code, $root, $sync) {
    $code.Text = @'
local parameter_1 = Style.GetParameterValues()["Dimensions"]["Width"]
local parameter_2 = Style.GetParameterValues()["Dimensions"]["Height"]
local shape = CreateBlock(parameter_1, Style.GetParameter("Dimensions", "Depth"):GetValue(), parameter_1 + parameter_2,
    Placement3D(Point3D(parameter_1, 25, parameter_1), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local sphere = CreateSphere(parameter_1)
local cylinder = CreateRightCircularCylinder(parameter_1, parameter_1)
local radians = math.rad(Style.GetParameter("Dimensions", "Turn"):GetValue())
local function preserved() return 42 end
'@
    [void]$sync.Invoke($pane, $null)
    $editor.UpdateLayout()
    $declarations = $root.Items | Where-Object Caption -ceq 'Объявление параметра'
    $body = $root.Items | Where-Object { $_.Node.Name -ceq 'shape' }
    $sphere = $root.Items | Where-Object { $_.Node.Name -ceq 'sphere' }
    $cylinder = $root.Items | Where-Object { $_.Node.Name -ceq 'cylinder' }
    $radians = $root.Items | Where-Object { $_.Node.Name -ceq 'radians' }
    $fragment = $root.Items | Where-Object { $_.Node.Name -ceq 'Фрагмент Lua' }
    $assignments = $body.Inputs[0]
    Assert ($assignments.Caption -ceq 'Назначение параметров') 'The primitive is missing its parameter assignment group.'
    Assert ($root.Items[0] -eq $declarations -and ($declarations.Inputs.Caption -join '|') -ceq 'parameter_1|parameter_2' -and
        ($assignments.Inputs.Caption -join '|') -ceq 'xSize|ySize|zSize|Система координат' -and
        ($assignments.Inputs[2].Inputs.Caption -join '|') -ceq 'parameter_1|parameter_2' -and
        $assignments.Inputs[1].Inputs[0].Caption -ceq 'Dimensions.Depth' -and
        $sphere.Inputs[0].Caption -ceq 'Назначение параметров' -and $sphere.Inputs[0].Inputs[0].Caption -ceq 'radius' -and
        $sphere.Inputs[0].Inputs[0].Inputs[0].Caption -ceq 'parameter_1' -and
        ($cylinder.Inputs[0].Inputs.Caption -join '|') -ceq 'radius|height' -and
        $radians.Inputs[0].Caption -ceq 'angle' -and $radians.Inputs[0].Inputs[0].Caption -ceq 'Dimensions.Turn' -and
        $body.Node.Inputs.Count -eq 2) 'A declaration or STDL argument is missing its dependencies.'
    $coordinates = $assignments.Inputs[3]
    Assert ($coordinates.Hint -like 'oPlacement*' -and ($coordinates.Inputs.Caption -join '|') -ceq 'point.x|point.z' -and
        $coordinates.Inputs[0].Inputs[0].Caption -ceq 'parameter_1') 'Placement3D inputs are not grouped by coordinate.'

    $declarationsContainer = Assert-ConstructionTreeDrawing $root $declarations 'ConstructionParameterDeclarationIcon'
    $declarationsContainer.IsExpanded = $true
    $editor.UpdateLayout()
    [void](Assert-ConstructionTreeDrawing $declarationsContainer $declarations.Inputs[0] 'ConstructionParameterDeclarationIcon')
    [void](Assert-ConstructionTreeDrawing $root $fragment 'ConstructionCodeIcon')
    [void](Assert-ConstructionTreeDrawing $root $sphere 'SphereActionIcon')
    $bodyContainer = Assert-ConstructionTreeDrawing $root $body 'BlockActionIcon'
    $bodyContainer.IsExpanded = $true
    $editor.UpdateLayout()
    $assignmentContainer = $bodyContainer.ItemContainerGenerator.ContainerFromItem($assignments)
    $assignmentContainer.IsExpanded = $true
    $editor.UpdateLayout()
    $zSize = $assignmentContainer.ItemContainerGenerator.ContainerFromItem($assignments.Inputs[2])
    $zSize.IsExpanded = $true
    $editor.UpdateLayout()
    [void](Assert-ConstructionTreeDrawing $zSize $assignments.Inputs[2].Inputs[0] 'ConstructionParameterUseIcon')
    [void](Assert-ConstructionTreeDrawing $zSize $assignments.Inputs[2].Inputs[1] 'ConstructionParameterUseIcon')
    [void](Assert-ConstructionTreeDrawing $assignmentContainer $coordinates 'ConstructionPlacementIcon')
}
