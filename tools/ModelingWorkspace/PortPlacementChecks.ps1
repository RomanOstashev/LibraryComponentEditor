function Test-PortPlacement($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Port placement"},"ports":[{"name":"Control","text":"Control","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]}],"styleParameters":[{"name":"Dimensions","text":"Dimensions","params":[{"name":"Width","text":"Width","type":"Length","default":800,"min":100,"max":1200}]}]}'
        $script = @'
-- Keep this comment
local block = CreateBlock(200, 200, 80)
local geometry = ModelGeometry()
geometry:AddSolid(block)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $palette = $editor.FindName('ModelingTools')
        $button = $palette.FindName('PlacePortButton')
        $card = $editor.FindName('ModelingDraft')
        $root = $editor.FindName('Constructions').FindName('TemplateRoot')
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $commit = $card.GetType().GetMethod('FinishInlineInput', $flags)
        Assert $button.IsEnabled 'An existing port cannot be placed from the 3D palette.'
        Assert-ActionIcon $button 'PortPlacementIcon' 22
        $block = $palette.FindName('CreateBlockButton')
        $origin = $block.TranslatePoint([Windows.Point]::new(0, 0), $palette)
        $portOrigin = $button.TranslatePoint([Windows.Point]::new(0, 0), $palette)
        Assert ($origin.X -eq $portOrigin.X -and $portOrigin.Y -gt $origin.Y) 'The port icon is not below the block.'

        Click-ModelingButton $button
        $editor.UpdateLayout()
        Assert ($card.IsVisible -and [Windows.Controls.Grid]::GetRow($card) -eq 2 -and
            $card.SelectedItem.Header -ceq 'Параметры порта' -and $null -eq $card.FindName('PortCaption')) 'The port card must be under the tree without the port name.'
        $labels = $card.FindName('Fields').Items.Label
        Assert ($labels[3] -ceq 'Подключение (Z): X' -and $labels[6] -ceq 'Ориентация (X): X') 'Port axis labels are unclear.'
        $scene = $editor.FindName('Scene')
        $viewport = $scene.FindName('Viewport')
        $camera = $viewport.Camera
        $originalPosition = $camera.Position
        $originalDirection = $camera.LookDirection
        $originalUp = $camera.UpDirection
        $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
        $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
        $pointButton = $card.FindName('PickPointButton')
        try {
            Assert ($picking.GetValue($scene)) 'The port tool did not immediately start point picking.'
            $bounds = $scene.FindName('AcceptedGeometry').Content.Bounds
            $bodyX = $bounds.X + $bounds.SizeX / 2
            $bodyY = $bounds.Y + $bounds.SizeY / 2
            $camera.Position = [Windows.Media.Media3D.Point3D]::new($bodyX, $bodyY, 1200)
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
            $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
            $editor.UpdateLayout()
            $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
            [void]$pick.Invoke($scene, [object[]]@($center, $false))
            Assert (-not $picking.GetValue($scene) -and
                [double](Get-ModelingField $editor $card 2).Text -eq ($bounds.Z + $bounds.SizeZ)) 'The click picked XY instead of the visible face of the solid.'
            Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Clicking a point saved the unfinished draft.'

            Click-ModelingButton $pointButton
            $camera.Position = [Windows.Media.Media3D.Point3D]::new(630, -160, 1200)
            [void]$pick.Invoke($scene, [object[]]@($center, $true))
            Assert ((Get-ModelingField $editor $card 0).Text -ceq '600' -and
                (Get-ModelingField $editor $card 1).Text -ceq '-200' -and
                (Get-ModelingField $editor $card 2).Text -ceq '0' -and
                (Get-ModelingField $editor $card 5).Text -ceq '1') 'XY snap did not update only the port origin.'
            Click-ModelingButton $pointButton
            Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
            Assert ($card.IsVisible -and -not $picking.GetValue($scene)) 'Escape closed the port draft instead of leaving point picking.'
        } finally {
            $camera.Position = $originalPosition
            $camera.LookDirection = $originalDirection
            $camera.UpDirection = $originalUp
        }

        $x = Get-ModelingField $editor $card 0
        Set-ModelingInput $x '=Dimensions.Width / 2'
        Assert ($x.GetValue([Windows.Documents.TextElement]::TextEffectsProperty).Count -eq 1) 'The port does not highlight its formula reference.'
        Assert ($commit.Invoke($card, $null)) 'Port X formula was not accepted by the field.'
        $z = Get-ModelingField $editor $card 2
        Set-ModelingInput $z '=500 / 2'
        Assert ($commit.Invoke($card, $null)) 'Port Z formula was not accepted by the field.'
        Set-ModelingInput (Get-ModelingField $editor $card 3) '1'
        Set-ModelingInput (Get-ModelingField $editor $card 5) '0'
        $apply = $card.FindName('ApplyButton')
        Click-ModelingButton $apply
        Assert ($card.IsVisible -and $card.FindName('DraftError').Text -and
            [IO.File]::ReadAllText($lua) -ceq $script) 'Invalid axes changed the script.'
        Set-ModelingInput (Get-ModelingField $editor $card 6) '0'
        Set-ModelingInput (Get-ModelingField $editor $card 8) '-1'
        Click-ModelingButton $apply

        $row = $root.Items | Where-Object Icon -eq 'Port'
        Assert ($row -and $row.Caption -ceq 'Порт' -and $row.Hint -ceq 'Control') 'Applying a port did not add it to the construction tree.'
        $field = $scene.GetType().GetField('_portPlacement', $flags)
        $values = $field.GetValue($scene)
        Assert ($values[0] -eq 400 -and $values[2] -eq 250 -and $values[3] -eq 1) 'The marker does not use the saved origin and local Z.'
        $saved = [IO.File]::ReadAllText($lua)
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters -and
            $saved.StartsWith($script)) 'Port placement modified JSON or removed the Lua comment.'

        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert (-not ($root.Items | Where-Object Icon -eq 'Port')) 'Undo left a port in the tree.'
        Click-ModelingButton ($editor.FindName('RedoModelingButton'))
        Assert ($root.Items | Where-Object Icon -eq 'Port') 'Redo did not restore the port row.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Redo did not restore the saved formula text.'
        Open-TestStyleTemplate $editor $folder
        $editor.UpdateLayout()
        $row = $root.Items | Where-Object Icon -eq 'Port'
        $item = $root.ItemContainerGenerator.ContainerFromItem($row)
        Assert ($null -ne $item) 'No port tree row after reopening the template.'
        $item.IsSelected = $true
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ($card.IsVisible -and $card.SelectedItem.Header -ceq 'Параметры порта') 'Selecting the port node did not reopen its card.'
        $reopened = Get-ModelingField $editor $card 0
        Assert ($reopened.DataContext.Text -ceq '=Dimensions.Width / 2' -and
            $reopened.Text -ceq $reopened.DataContext.Text) "The reopened formula differs: field '$($reopened.DataContext.Text)', input '$($reopened.Text)'."
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}
