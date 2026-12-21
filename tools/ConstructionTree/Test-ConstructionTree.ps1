# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
function Assert-ConstructionRejected([Reflection.ConstructorInfo]$constructor, [array]$nodes, [string]$message) {
    try {
        [void]$constructor.Invoke((, $nodes))
    } catch {
        $reason = $_.Exception.GetBaseException()
        Assert ($reason -is [ArgumentException] -and $reason.Message.Contains($message)) "Unexpected rejection: $reason"
        return
    }
    throw "Invalid construction model was accepted: $message"
}

function Test-ConstructionTree($editor) {
    $assembly = $editor.GetType().Assembly
    $ns = 'LibraryComponentEditor.ConstructionTree.'
    $nodeType = $assembly.GetType($ns + 'ConstructionNode', $true)
    $modelType = $assembly.GetType($ns + 'ConstructionModel', $true)
    $inputType = $assembly.GetType($ns + 'ConstructionInput', $true)
    $outputType = $assembly.GetType($ns + 'ConstructionOutput', $true)
    $spanType = $assembly.GetType($ns + 'LuaSourceRange', $true)
    $modelConstructor = $modelType.GetConstructors()[0]
    $nodeConstructor = $nodeType.GetConstructors()[0]
    $inputConstructor = $inputType.GetConstructors()[0]
    $span = $spanType.GetConstructors()[0].Invoke(@([int]17, [int]23))
    $solid = [Enum]::Parse($outputType, 'Solid')
    $auxiliary = [Enum]::Parse($outputType, 'Auxiliary')

    function New-TestInput([Guid]$id, [bool]$consumesSolid) {
        return $inputConstructor.Invoke(@($id, $consumesSolid))
    }

    function New-TestNode([Guid]$id, [string]$name, $output, [object[]]$inputs = @()) {
        $typedInputs = [Array]::CreateInstance($inputType, $inputs.Length)
        for ($i = 0; $i -lt $inputs.Length; $i++) { $typedInputs.SetValue($inputs[$i], $i) }
        return $nodeConstructor.Invoke(@($id, $name, $output, $span, $typedInputs))
    }

    function ConvertTo-TestNodes([object[]]$nodes) {
        $typedNodes = [Array]::CreateInstance($nodeType, $nodes.Length)
        for ($i = 0; $i -lt $nodes.Length; $i++) { $typedNodes.SetValue($nodes[$i], $i) }
        return ,$typedNodes
    }

    $bodyId = [Guid]::NewGuid()
    $toolId = [Guid]::NewGuid()
    $planeId = [Guid]::NewGuid()
    $resultId = [Guid]::NewGuid()
    $body = New-TestNode $bodyId 'Корпус' $solid
    $tool = New-TestNode $toolId 'Резец' $solid
    $result = New-TestNode $resultId 'Вычитание' $solid @(
        (New-TestInput $bodyId $true), (New-TestInput $toolId $true)
    )
    # Using a solid as a reference for a plane must not remove it from the final geometry.
    $plane = New-TestNode $planeId 'Плоскость' $auxiliary @((New-TestInput $resultId $false))
    $nodes = ConvertTo-TestNodes @($plane, $result, $body, $tool)
    $model = $modelConstructor.Invoke((, $nodes))
    $nodes.SetValue($tool, 2)
    Assert ($model.Nodes[2].Id -eq $bodyId) 'The construction model did not snapshot its input.'
    Assert (($model.EvaluationOrder.Name -join '|') -ceq 'Корпус|Резец|Вычитание|Плоскость') 'Dependencies were not ordered before consumers.'
    Assert ($model.ResultSolids.Count -eq 1 -and $model.ResultSolids[0].Id -eq $resultId) 'Only the subtraction result should be exported.'
    Assert ($model.GetRole($bodyId).ToString() -eq 'Operand' -and $model.GetRole($planeId).ToString() -eq 'Auxiliary') 'Wrong construction roles.'
    Assert ($model.GetNode($resultId).Source.Start -eq 17 -and $model.GetNode($resultId).Source.Length -eq 23) 'The Lua range was lost.'
    # A non-consuming reference must not block restoration, but a second consuming operation must.
    $reference = New-TestNode $planeId 'Reference' $auxiliary @((New-TestInput $bodyId $false))
    $otherId = [Guid]::NewGuid()
    $other = New-TestNode $otherId 'Other' $solid @(
        (New-TestInput $toolId $true), (New-TestInput $toolId $true)
    )
    $shared = $modelConstructor.Invoke((, (ConvertTo-TestNodes @($reference, $other, $result, $body, $tool))))
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $dependents = $modelType.GetMethod('GetDependents', $flags)
    $consumed = $modelType.GetMethod('HasOtherSolidConsumer', $flags)
    Assert ((@($dependents.Invoke($shared, @($toolId))).Name -join '|') -ceq 'Other|Вычитание') 'Repeated edges duplicated a dependent or changed its order.'
    Assert (-not $consumed.Invoke($shared, @($bodyId, $resultId)) -and
        $consumed.Invoke($shared, @($toolId, $resultId))) 'A non-consuming reference or a second consuming operation was treated incorrectly.'

    $independent = $modelConstructor.Invoke((, (ConvertTo-TestNodes @($tool, $body))))
    Assert (($independent.ResultSolids.Name -join '|') -ceq 'Резец|Корпус') 'Independent solids lost their input order or export role.'

    Assert-ConstructionRejected $modelConstructor (ConvertTo-TestNodes @($result, $body)) 'Не найден вход'
    Assert-ConstructionRejected $modelConstructor (ConvertTo-TestNodes @($body, $body)) 'Повторяется идентификатор'
    $self = New-TestNode $bodyId 'Цикл' $solid @((New-TestInput $bodyId $true))
    Assert-ConstructionRejected $modelConstructor (ConvertTo-TestNodes @($self)) 'содержат цикл'
    $first = New-TestNode $bodyId 'Первый' $solid @((New-TestInput $toolId $true))
    $second = New-TestNode $toolId 'Второй' $solid @((New-TestInput $bodyId $true))
    Assert-ConstructionRejected $modelConstructor (ConvertTo-TestNodes @($first, $second)) 'содержат цикл'
    $invalidOperand = New-TestNode $bodyId 'Некорректный операнд' $solid @((New-TestInput $planeId $true))
    $freePlane = New-TestNode $planeId 'Свободная плоскость' $auxiliary
    Assert-ConstructionRejected $modelConstructor (ConvertTo-TestNodes @($freePlane, $invalidOperand)) 'должен связывать два тела'

    $view = $editor.FindName('Constructions')
    $root = $view.FindName('TemplateRoot')
    $showModel = $view.GetType().GetMethod('ShowModel', [Reflection.BindingFlags]'Instance, NonPublic')
    $viewArguments = [object[]]::new(2)
    $viewArguments[0] = $model
    $viewArguments[1] = [Array]::CreateInstance($view.GetType().Assembly.GetType('LibraryComponentEditor.ConstructionTree.ConstructionRow'), 0)
    [void]$showModel.Invoke($view, $viewArguments)
    $editor.UpdateLayout()
    Assert (($root.Items.Node.Name -join '|') -ceq 'Плоскость|Вычитание|Корпус|Резец') 'The tree did not show source order independently of evaluation order.'
    Assert ($root.Items[1].Caption -eq 'Вычитание · Результат') 'Missing result row.'
    $operation = $root.ItemContainerGenerator.ContainerFromIndex(1)
    Assert ($operation -and $operation.HasItems) 'The WPF operation row has no input children.'
    $operation.IsExpanded = $true
    $editor.UpdateLayout()
    Assert ($operation.Items.Count -eq 2 -and
        ($operation.Items.Caption -join '|') -ceq 'Корпус · Операнд|Резец · Операнд') 'The tree lost the ordered input branches.'
    Assert ($operation.ItemContainerGenerator.ContainerFromIndex(0).IsVisible -and
        $operation.ItemContainerGenerator.ContainerFromIndex(1).IsVisible) 'The input branches are not visible when expanded.'

    $viewArguments[0] = $modelConstructor.Invoke((, (ConvertTo-TestNodes @())))
    [void]$showModel.Invoke($view, $viewArguments)
    Assert ($root.IsVisible -and $root.Items.Count -eq 0) 'Replacing the template retained the previous constructions.'
}
