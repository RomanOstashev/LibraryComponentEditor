# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
function Test-LuaConstructionSync($editor, [string]$lua) {
    $pane = $editor.FindName('SourcesPane')
    $code = $pane.FindName('LuaSource').FindName('Code')
    $root = $editor.FindName('Constructions').FindName('TemplateRoot')
    $status = $editor.FindName('ConstructionSourceStatus')
    $sync = $pane.GetType().GetMethod('SynchronizeLua', [Reflection.BindingFlags]'Instance, NonPublic')
    $edit = $pane.GetType().GetMethod('TryEditLuaNumber', [Reflection.BindingFlags]'Instance, NonPublic')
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
    $block = $root.Items | Where-Object { $_.Node.Name -eq 'solid' }
    $fragment = $root.Items | Where-Object { $_.Node.Name -eq 'Фрагмент Lua' }
    $result = $root.Items | Where-Object { $_.Node.Name -eq 'result' }
    $outside = $root.Items | Where-Object { $_.Node.Name -eq 'extra' }
    Assert ($root.Items.Count -eq 6 -and $block.Inputs[0].Node.Name -eq 'width' -and
        $result.Inputs.Count -eq 2 -and $result.Caption -ceq 'result · Результат' -and
        $outside.Caption -ceq 'extra · Вне геометрии' -and $block.Caption -ceq 'Параллелепипед' -and
        $result.Inputs[0].Caption -ceq 'Параллелепипед') 'The Lua program was not represented in the tree.'
    Assert ($source.Substring($fragment.Node.Source.Start, $fragment.Node.Source.Length) -ceq 'local function keep(x) return x + 1 end') 'The Lua fragment lost its original text range.'
    Assert ($status.Text -match 'фрагменты Lua') 'Unsupported Lua is not indicated.'
    $id = $block.Node.Id
    Assert (-not $edit.Invoke($pane, @($source, $id, [int]0, [double]1000))) 'A shared local reference accepted a direct dimension edit.'
    Assert ($edit.Invoke($pane, @($source, $id, [int]1, [double]410))) 'The literal dimension was not editable.'
    $edited = $source.Replace('width, 300,', 'width, 410,')
    Assert ($code.Text -ceq $edited -and [IO.File]::ReadAllText($lua) -eq '') 'Applying a dimension changed other code or saved before confirmation.'

    $code.Text = $edited.Replace('410', '420')
    Assert (-not $edit.Invoke($pane, @($edited, $id, [int]1, [double]510))) 'A stale edit overwrote concurrent Lua input.'
    [void]$sync.Invoke($pane, $null)
    $current = $root.Items | Where-Object { $_.Node.Name -eq 'solid' }
    Assert ($current.Node.Id -eq $id) 'The construction changed identity after manual Lua input.'
    $literalSource = $code.Text
    Assert ($edit.Invoke($pane, @($literalSource, $id, [int]1, [double]440))) 'The updated source range could not be edited.'
    Assert ($code.Text -ceq $literalSource.Replace('420', '440')) 'The edit after reparse replaced the wrong token.'

    $code.Text = 'local broken = )'
    [void]$sync.Invoke($pane, $null)
    Assert ($status.Text -match 'последнее корректное' -and $root.Items.Count -eq 6) 'Invalid Lua removed the last valid result.'
    Assert (-not $edit.Invoke($pane, @($code.Text, $id, [int]1, [double]1000))) 'Invalid Lua accepted a tree edit.'
    $code.Text = ''
    [void]$sync.Invoke($pane, $null)
    Assert ($root.Items.Count -eq 0 -and $status.Visibility -eq 'Collapsed') 'Empty Lua did not clear the tree and warning.'

    $code.Text = "local CreateBlock = function() return nil end`nlocal shadow = CreateBlock(1, 2, 3)"
    [void]$sync.Invoke($pane, $null)
    Assert ($root.Items.Count -eq 2 -and @($root.Items | Where-Object { $_.Node.Name -eq 'Фрагмент Lua' }).Count -eq 2) 'A shadowed STDL name was misidentified.'
    $code.Text = ''
    [void]$sync.Invoke($pane, $null)
}
