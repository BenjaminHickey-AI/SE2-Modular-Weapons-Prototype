# Called per module by check-content.ps1 -Modules with the installed content cache open.
param($Plugin, $Module, $Record)
$ErrorActionPreference = 'Stop'
$method = $Plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Build',40)
$faces = $method.Invoke($null,@($Module.Id))
$bounds = $Record.Occupancy.Bounds
$component=[ModularShipWeapons.Core.Adapter.ComponentCatalog]::Current.ById[$Module.Id]
$compound = $component.Native.Mounts -eq 'ExposedCells'
if($compound){
    $foundation=$Plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Geometry',40).Invoke($null,@($Module.Id))
    $bounds=$foundation.Bounds
}
if($Module.Part.Type -eq 'Magazine'){
    $foundation = $Plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Magazine',40).Invoke($null,@())
    $bounds = $foundation.Bounds
}
if($component.Stage -eq 'Spine'){
    if($bounds.Min -ne $Record.Occupancy.Bounds.Min){throw 'Primary pivot'}
}elseif($component.Turret){
    $foundation = $Plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Foundation',40).Invoke($null,@())
    $bounds = $foundation.Bounds
    $center = [Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridCoords]::GridToLocal($bounds).Center
    if($center.X -ne 0.125 -or $center.Y -ne 0.125 -or $center.Z -ne 0.125){throw 'Unexpected ring pivot'}
    "PASS T100 stationary reservation center $center"
}else{
$center=[Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridCoords]::GridToLocal($bounds).Center
$data=$Plugin.GetType('ModularShipWeapons.Game.WeaponClient',$true).GetMethod('EmbeddedModule',40).Invoke($null,@($Module))
$preview=[ModularShipWeapons.Mswm]::ForPreview($data,[System.Numerics.Vector3]::new($center.X,$center.Y,$center.Z))
foreach($axis in 'X','Y','Z'){
    if($preview.Min.$axis -ne ($bounds.Min.$axis * 0.25 - 0.125) -or $preview.Max.$axis -ne ($bounds.Max.$axis * 0.25 + 0.125)){throw "Preview mismatch $($Module.Name) $axis"}
}
"PASS $($Module.Name) preview center $center"
}
if ($component.Absorber) {
    if ($faces.Count -ne 4 -or ($faces.Keys | Where-Object { $_ -in "Left","Right" })) { throw "Expected four long faces" }
} elseif ($faces.Count -ne 6) { throw "Incomplete mount directions for $($Module.Name)" }
if(!$compound){
foreach ($direction in $faces.Keys) {
    $normal = [Keen.VRage.Library.Mathematics.Base6Directions]::GetIntVector($direction)
    if ($faces[$direction].Count -ne 1) { throw "Expected one rectangular face for $direction" }
    $box = $faces[$direction][0].GroupBoundingBox
    foreach ($axis in 'X','Y','Z') {
        $lo = if ($normal.$axis -gt 0) { $bounds.Max.$axis } else { $bounds.Min.$axis }
        $hi = if ($normal.$axis -lt 0) { $bounds.Min.$axis } else { $bounds.Max.$axis }
        if ($box.Min.$axis -ne $lo -or $box.Max.$axis -ne $hi) {
            throw "$($Module.Name) $direction $axis does not cover the native face"
        }
    }
}
"PASS $($Module.Name) six complete native mount rectangles"
}else{
    $cells=@{}
    foreach($b in $foundation.CellGroups){
        foreach($x in $b.Min.X..$b.Max.X){foreach($y in $b.Min.Y..$b.Max.Y){foreach($z in $b.Min.Z..$b.Max.Z){
            $pt=[Keen.VRage.Library.Mathematics.Vector3I]::new($x,$y,$z)
            $cells.Add($pt,$true)
        }}}
    }
    if($cells.Count -ne $Module.Part.Cells.Length){throw 'Wrong volume'}
    foreach($dir in $faces.Keys){
        $n=[Keen.VRage.Library.Mathematics.Base6Directions]::GetIntVector($dir)
        $surface=@{}
        foreach($face in $faces[$dir]){$surface.Add($face.GroupBoundingBox.Min,$true)}
        foreach($pt in $cells.Keys){
            if($surface.ContainsKey($pt) -eq $cells.ContainsKey($pt+$n)){throw "Incorrect mount $pt $dir"}
        }
    }
    if($component.Loader -and $Record.MountPointSurfels[[Keen.VRage.Library.Mathematics.Base6Directions+Direction]::Up].Count){throw 'Bed200 changed'}
}
$ct=[Keen.Game2.Simulation.WorldObjects.CubeBlocks.CubeBlockDefinition]
$cube=[Activator]::CreateInstance($ct,$true)
if($compound -or $component.Turret -or $Module.Part.Type -eq 'Magazine'){
    $ct.GetMethod('SetOccupancy',62).Invoke($cube,@($foundation))
    if(!$foundation.IsValid() -or ![object]::Equals($cube.BoundingBox,$bounds) -or
       $cube.OccupiedGridCellsGroups.Length -ne $foundation.CellGroups.Length){
        throw 'Native custom occupancy did not round-trip'
    }
    $regions=[Keen.Game2.Simulation.GameSystems.BlockCatalogs.BlockPhysicsProvider]::GetBlockBounds($cube)
    if($regions.Length -ne $foundation.CellGroups.Length){throw 'Lost physics regions'}
    'PASS native occupancy and physics region count'
    $count=0
    foreach($r in [ModularShipWeapons.Core.Rotation]::All){
        $front=$r.Apply([ModularShipWeapons.Core.Cell]::new(0,0,-1))
        $up=$r.Apply([ModularShipWeapons.Core.Cell]::Y)
        $q=[Keen.VRage.Library.Mathematics.Quaternion]::CreateFromForwardUp(
            [Keen.VRage.Library.Mathematics.Vector3]::new($front.A,$front.B,$front.C),
            [Keen.VRage.Library.Mathematics.Vector3]::new($up.A,$up.B,$up.C))
        $tr=[Keen.VRage.Core.RelativeTransform]::new([Keen.VRage.Library.Mathematics.Vector3]::new(-5,-6,-7),$q)
        $actual=@{}
        foreach($b in $cube.GetTransformedOccupiedCellGroups($tr)){
            foreach($x in $b.Min.X..$b.Max.X){foreach($y in $b.Min.Y..$b.Max.Y){foreach($z in $b.Min.Z..$b.Max.Z){
                $actual.Add("$x,$y,$z",$true)
            }}}
        }
        $turn=if($Module.Name -eq 'Primary'){[ModularShipWeapons.Core.Rotation]::Identity}else{$Module.Basis}
        $far=$turn.Apply([ModularShipWeapons.Core.Cell]::new($Module.Size.A-1,$Module.Size.B-1,$Module.Size.C-1))
        $offset=[ModularShipWeapons.Core.Cell]::new(($bounds.Min.X-[Math]::Min(0,$far.A)),($bounds.Min.Y-[Math]::Min(0,$far.B)),($bounds.Min.Z-[Math]::Min(0,$far.C)))
        foreach($local in $Module.Part.Cells){
            $pt=$r.Apply($offset+$turn.Apply($local))
            $key="$($pt.A-20),$($pt.B-24),$($pt.C-28)"
            if(!$actual.ContainsKey($key)){throw "Native rotation mismatch $($Module.Name) $key"}
        }
        if($actual.Count -ne $Module.Part.Cells.Length){throw 'Native volume mismatch'}
        $count++
    }
    if($count -ne 24){throw 'Rotation coverage'}
    "PASS $($Module.Name) native occupied groups in 24 rotations"
}
$set=$ct.GetMethod('SetMountPoints',62)
$reader=[Activator]::CreateInstance($set.GetParameters()[0].ParameterType, (,$faces))
$set.Invoke($cube,(,$reader))
$check=$ct.GetMethod('IsMountPointAvailable',62)
foreach ($dir in $faces.Keys) {
    foreach($entry in $faces[$dir]){
    $rect = $entry.GroupBoundingBox
    for ($x=$rect.Min.X; $x -le $rect.Max.X; $x++) {
        for ($y=$rect.Min.Y; $y -le $rect.Max.Y; $y++) {
            for ($z=$rect.Min.Z; $z -le $rect.Max.Z; $z++) {
                $pt = [Keen.VRage.Library.Mathematics.Vector3I]::new($x,$y,$z)
                $found = $check.Invoke($cube,@($pt,$dir,[Keen.VRage.Core.RelativeTransform]::Identity))
                if ($null -eq $found) { throw "Native query failed for $dir at $pt" }
            }
        }
    }
}
}
"PASS $($Module.Name) native availability at every declared mount cell"
