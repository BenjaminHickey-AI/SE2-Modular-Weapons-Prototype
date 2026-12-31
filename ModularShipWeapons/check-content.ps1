# PowerShell 7.5+, fresh process only. Never run inside SE2.
[CmdletBinding()]
param([ValidateSet('Debug','Release','Deploy')][string]$Configuration='Debug',[switch]$Spine,[switch]$Modules,[switch]$Turret,[switch]$Inventory,[switch]$Ammo,[switch]$NativePanel)
$ErrorActionPreference='Stop'
$line = & (Join-Path $PSScriptRoot 'tools\find-game.ps1') | Select-Object -First 1
if ($line -notmatch '^Steam\|([^|]+)\|4\.1\.1\.97$') { throw 'Recheck the installed retail version before using this experiment.' }
$game = $Matches[1]
$dll = Join-Path $PSScriptRoot "bin\$Configuration\ModularShipWeapons.dll"
$plugin = [Reflection.Assembly]::LoadFrom($dll)
$recipe = $plugin.GetType('ModularShipWeapons.Game.BlockRecipe',$true)
if($NativePanel){ $Turret=$true }
if($Turret -or $Inventory){$Modules=$true}
$Spine=$true
$build=if($Turret){"BuildTurret"}elseif($Modules){"BuildModules"}else{"BuildWithSpine"}
$null=[Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $dll) 'MSW.Core.dll'))
$catalog=[ModularShipWeapons.Core.Adapter.ComponentCatalog]::Current
$stage=if($Turret){3}elseif($Modules){2}else{1}
$parts=@($catalog.All | Where-Object { [int]$_.Stage -le $stage })
$visible=@($parts | Where-Object { [int]$_.View.Section -gt 0 })
$total=0
foreach($part in $parts){$total+=$part.Identity.DefinitionSlots.Length}
# Block group and kind are the two non-Copy entries per recipe.
$expectedCopies=$total-2*$parts.Count
if($Turret){$total+=22}
$ammoCount=0
$items = $recipe.GetMethod($build,[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,@($game))
# Use the partial composition before the panel replaces it with a complete builder.
$server=[guid]'2d2d91a9-249e-4669-9e68-09fa23710560'
$partialServer=$items[$server].Bytes
$loaderSlots=@($catalog.All | Where-Object Loader | ForEach-Object { $_.Identity.DefinitionSlots })
if($NativePanel){
    $changed=$plugin.GetType("ModularShipWeapons.Game.LoaderInventory",$true).GetMethod("PreparePanel",40).Invoke($null,@($game,$items,[bool]$Inventory))
    if($changed -ne $visible.Count){throw "Expected $($visible.Count) native MSW definitions, got $changed"}
}elseif($Inventory){
    $plugin.GetType('ModularShipWeapons.Game.LoaderInventory',$true).GetMethod('Prepare',40).Invoke($null,@($game,$items))
}
if($Ammo){
    $ammoId=[guid]'7f245d06-1468-4144-a7c3-859fd3acdaba'
    $plugin.GetType('ModularShipWeapons.Game.AmmoDefinition',$true).GetMethod('Append',40).Invoke($null,@($game,$items))
    $ammoType=$plugin.GetType('ModularShipWeapons.Game.AmmoDefinition',$true)
    foreach($field in 'Ids','LoadedIds'){$ammoCount+=$ammoType.GetField($field,40).GetValue($null).Length}
    $total+=$ammoCount
}
$menuCount=if($visible.Count){1+@($visible | ForEach-Object {$_.View.Section} | Sort-Object -Unique).Count}else{0}
$plugin.GetType('ModularShipWeapons.Game.MenuCategories',$true).GetMethod('Append',40).Invoke($null,@($game,$items))
$total+=$menuCount
if ($items.Count -ne $total) { throw 'Unexpected package size' }

function Read-MenuValue([guid]$id){
    ([Text.Encoding]::UTF8.GetString($items[$id].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
}
$menuRoot='73096dca-67f8-40b4-9f69-29e61e600ba'
$menuNames='MSW','Weapons','Weapon Spines','Ammunition Systems','Cooling','Upgrades'
if($Spine){
    $imageType=$plugin.GetType('ModularShipWeapons.Game.MenuIcons',$true)
    $hashes=[Collections.Generic.HashSet[string]]::new()
    function Test-MenuImage([string]$part){
        $stream=$plugin.GetManifestResourceStream("MSW.Icons.$part.png")
        if(!$stream){throw "Missing embedded image $part"}
        try {
            $header=[byte[]]::new(26)
            $stream.ReadExactly($header,0,26)
            if([Convert]::ToHexString($header) -ne '89504E470D0A1A0A0000000D4948445200000100000001000806'){throw "Expected RGBA8 256 px PNG for $part"}
            if(!$hashes.Add([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)))){throw "Duplicate image $part"}
        } finally {$stream.Dispose()}
    }
    Test-MenuImage Category
    $blockNames=[Collections.Generic.HashSet[string]]::new()
    $icons=[Collections.Generic.HashSet[string]]::new()
    $descriptions=[Collections.Generic.HashSet[string]]::new()
    foreach($item in $items.Values){
        $value=([Text.Encoding]::UTF8.GetString($item.Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
        if(!$value.UIData){continue}
        $icon=$value.UIData.Icon
        $part=$recipe.GetMethod('ModelKey',40).Invoke($null,@([guid]$value.Guid))
        Test-MenuImage $part
        if($icon -cne $imageType.GetMethod('Handle',40).Invoke($null,@($part)) -or
            $value.UIData.Name -cnotlike 'MSW *' -or !$blockNames.Add($value.UIData.Name)){
            throw "Incorrect icon or display name for $part"
        }
        $kind=([Text.Encoding]::UTF8.GetString($items[[guid]$value.BlockKind].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
        $group=Read-MenuValue $kind.BlockGroups[0].Value
        $section=[int]$catalog.ById[[guid]$value.Guid].View.Section
        $sub=Read-MenuValue "$menuRoot$section"
        if($kind.BlockGroups.Count -ne 1 -or $kind.Name -cne $value.UIData.Name -or $group.Name -cne $kind.Name -or
           $group.Subcategories.Count -ne 1 -or $group.Subcategories[0].Value -ne $sub.Guid -or
           $sub.Categories.Count -ne 1 -or $sub.Categories[0].Value -ne "${menuRoot}0" -or $sub.Name -cne "MSW.Menu.$section.Name"){
            throw "Incorrect menu membership for $part"
        }
        if($icon -notmatch '^\{G\}[a-f0-9-]{36}$' -or $icon -eq '{G}0f1aa220-23e6-4d41-8346-6f574f0adb27' -or
           !$icons.Add($icon) -or $kind.Description -notlike 'MSW *' -or !$descriptions.Add($kind.Description)){
            throw "Missing or duplicate MSW menu data for $($value.UIData.Name)"
        }
    }
    if($icons.Count -ne $visible.Count){throw 'Missing MSW menu icons'}
    "PASS $($icons.Count) distinct module icon references and descriptions"
}
$names='VRage.Library','VRage.DCS','VRage.Core','VRage.Core.Game','VRage.Input','VRage.Physics',
       'VRage.Render','VRage.Game','VRage.Multiplayer','Game2.Simulation','VRage.Audio','VRage.Game.Client','Game2.Client'
$assemblies=[Reflection.Assembly[]]@($names | ForEach-Object { [Reflection.Assembly]::LoadFrom("$game\$_.dll") })
$manager=[Keen.VRage.Library.Utils.Singleton[Keen.VRage.Library.Reflection.MetadataManager]]::Instance
$context=$manager.PushContext($assemblies)
try {
    [Keen.VRage.Library.Memory.BumpAllocator]::Instance.Initialize()
    $localization=$plugin.GetType('ModularShipWeapons.Game.DefinitionTexts',$true)
    $texts=$localization.GetMethod("Prepare",40).Invoke($null,@($items))
    for($i=0;$i -lt $menuNames.Count;$i++){
        if($items.ContainsKey([guid]"$menuRoot$i") -and $texts["MSW.Menu.$i.Name"] -cne $menuNames[$i]){throw "Bad category label $i"}
    }
    $nativeTexts=[Keen.VRage.Library.Localization.LocalizationPackage]::new()
    $localization.GetMethod("LoadBase",40).Invoke($null,@($nativeTexts))
    $localization.GetMethod("LoadLocalized",40).Invoke($null,@($nativeTexts,$true))
    $expectedTexts=$parts.Count+$visible.Count+2*$ammoCount+2*$menuCount
    if($texts.Count -ne $expectedTexts){throw "Expected $expectedTexts localization entries, got $($texts.Count)"}
    foreach($key in $texts.Keys){
        $sid=[Keen.VRage.Library.Utils.StringId]::Get($key)
        if(!$nativeTexts.HasText($sid) -or $nativeTexts.GetText($sid) -cne $texts[$key]){throw "Missing localization $key"}
    }
    "PASS $($texts.Count) MSW keys in native localization package"
    $stream=[IO.File]::OpenRead((Resolve-Path "$game\..\GameData\Vanilla\Content\definitionsets.vrb"))
    $sc=[Keen.VRage.Library.Serialization.SerializationContext]::new($stream,[Keen.VRage.Library.Serialization.CustomSerializationContext[]]@())
    $parser=[Keen.VRage.Library.Serialization.Binary.Archive.BinaryArchiveParser]::new($sc)
    $header=$parser.ReadHeader()
    $sc.Bundles=[Activator]::CreateInstance($sc.GetType().GetProperty('Bundles').PropertyType)
    $parser.ReadBundleTable([ref]$header,$sc.Bundles)
    $model=$parser.ReadTypeModel([ref]$header)
    $sets=$parser.DeserializeMainChunk[Keen.VRage.Library.Definitions.DefinitionSetCollection]($model,[ref]$header)
    $world=$sets.DefinitionSets['World']
    $baseIndex=$world.Definitions
    $source=[Keen.VRage.Library.Definitions.DefinitionListLocator]::new($world)
    $wrapper=$plugin.GetType('ModularShipWeapons.Game.ContentRegistration+Locator',$true)
    $locator=[Activator]::CreateInstance($wrapper,[object[]]@($source,$items))
    $snapshot=@{}
    foreach($id in $baseIndex.Keys){$snapshot[$id]=$baseIndex[$id]}
    $merged=$locator.GetDefinitionsAsync().GetAwaiter().GetResult()
    if ($merged.Count -ne ($baseIndex.Count+$total)) { throw 'Unexpected index size' }
    # Compare the original index against its snapshot. Only private parent rows
    # in the wrapper may append the new Copy children.
    $copies=0
    $edges=@{}
    foreach($id in $items.Keys){
        $template=$items[$id].Template
        $before=$baseIndex[$template]
        $after=$merged[$id]
        if($after.Guid -ne $id -or $before.PartialKind -ne $after.PartialKind -or
           $before.BaseGuid -ne $after.BaseGuid -or $before.Flags -ne $after.Flags -or $after.ShouldSkipValidation){
            throw "Changed loading semantics for $id"
        }
        if($before.IsPartial){
            if($before.PartialKind -ne 'Copy'){throw "Unexpected inheritance $id"}
            $copies++
            $edges[$before.BaseGuid]+= @($id)
        }
    }
    if($copies -ne $expectedCopies){throw 'Unexpected Copy count'}
    foreach($id in $snapshot.Keys){
        $old=$snapshot[$id]
        if(!$old.Equals($baseIndex[$id]) -or !$merged.ContainsKey($id)){throw "Source changed $id"}
        $new=$merged[$id]
        if($edges.ContainsKey($id)){
            $children=$old.PartialDefinitions
            foreach($child in $edges[$id]){ $children=$children.Add($child) }
            if(($children -join ',') -ne ($new.PartialDefinitions -join ',')){throw "Bad child links $id"}
            $new=[Keen.VRage.Library.Definitions.DefinitionLoadingData]::new($new.Guid,$new.Type,$new.PriorityOverrides,$old.PartialDefinitions,$new.PartialKind,$new.BaseGuid,$new.Flags)
        }
        if(!$old.Equals($new)){throw "Unexpected index change $id"}
    }

    $blocks=0
    foreach ($id in $items.Keys) {
        foreach ($set in $sets.DefinitionSets.Values) {
            if ($set.Definitions.ContainsKey($id)) { throw "Duplicate ID $id" }
        }
        $item=$items[$id]
        if ($baseIndex[$item.Template].Type -ne $merged[$id].Type) { throw 'Template type mismatch' }
        $memory=[IO.MemoryStream]::new($item.Bytes,$false)
        try {
            $info=[Keen.VRage.Library.Definitions.DefinitionHelper]::ReadObjectBuilderInfo($memory,'MSW_Content.def')
            $builder=[Keen.VRage.Library.Definitions.DefinitionHelper]::CreateObjectBuilder($info.Item1,$id)
            if ($info.Item2 -ne $id -or $builder.Guid -ne $id) { throw 'Builder ID mismatch' }
            if ($info.Item1.Name -in 'CubeBlockDefinitionObjectBuilder','FunctionalBlockDefinitionObjectBuilder') { $blocks++ }
        } finally { $memory.Dispose() }
    }
    if ($blocks -ne $parts.Count) { throw 'Unexpected block count' }
    # Use the engine's standalone reference resolver. These checks exercise real
    # JSON deltas and content nullability, not world-level reference linking.
    $services=[Keen.VRage.Library.Utils.ServiceLocatorContext+Builder]::new().Add([Keen.VRage.Library.Definitions.DefinitionSerializationContext],[Keen.VRage.Library.Definitions.Internal.DummyDefinitionSerializationContext]::new())
    $files=@{}
    Get-ChildItem "$game\..\GameData\Vanilla\Content\Templates" -Recurse -Filter '*.def' | ForEach-Object {
        $text=[IO.File]::ReadAllText($_.FullName)
        if($text -match '"Guid"\s*:\s*"([a-fA-F0-9-]{36})"'){ $files[[guid]$Matches[1]]=$_.FullName }
    }
    function Read-Chain($index,[guid]$id,[byte[]]$bytes,[switch]$Flat){
        $d=$index[$id]
        [Keen.VRage.Library.Definitions.DefinitionObjectBuilder]$b=$null
        if(!$Flat -and $d.IsPartial){
            if(!$files.ContainsKey($d.BaseGuid)){throw "Missing $($d.BaseGuid)"}
            $b=Read-Chain $index $d.BaseGuid ([IO.File]::ReadAllBytes($files[$d.BaseGuid]))
        }
        $sc2=[Keen.VRage.Library.Serialization.SerializationContext]::new([IO.MemoryStream]::new($bytes,$false),"$id.def",$services)
        try{
            if($null -eq $b){$b=[Keen.VRage.Library.Serialization.SerializationHelper]::DeserializeAbstract[Keen.VRage.Library.Definitions.DefinitionObjectBuilder]($sc2,'Json')}
            else{[Keen.VRage.Library.Serialization.SerializationHelper]::DeserializeIntoAbstract[Keen.VRage.Library.Definitions.DefinitionObjectBuilder]($sc2,[ref]$b,'Json')}
            return $b
        }finally{$sc2.Dispose()}
    }
    Add-Type -CompilerOptions "/nowarn:1701" -ReferencedAssemblies "$game/VRage.Library.dll" -TypeDefinition '
    using Keen.VRage.Library.Serialization;
    using Keen.VRage.Library.Serialization.Validation;
    public sealed class CheckListener : ValidationListenerBase {
     public string Errors = "";
     protected override bool ReportInfoInternal(MemberReference m,string s,IValidation v,bool b) => true;
     protected override bool ReportWarningInternal(MemberReference m,string s,IValidation v,bool b) => true;
     protected override bool ReportErrorInternal(MemberReference m,string s,IValidation v,bool b) { Errors += m.ToString()+" "+s+" "; return true; }
    }'
    $listener=[CheckListener]::new()
    $vc=[Keen.VRage.Library.Serialization.Validation.ValidationContext]::new($listener,[Keen.VRage.Library.Serialization.Validation.ContentValidationStrategy]::new(),$services,$false,[Threading.CancellationToken]::None)
    $nv=[Keen.VRage.Library.Serialization.Validation.NullableValidator]::new()
    function Test-NullableMembers($builder) {
        $listener.Errors=''
        $om=[Keen.VRage.Library.Serialization.ObjectManipulator]::new($builder,$false)
        $listener.Start($om.Root)
        foreach($m in $om.Members){ Test-Member $m }
        return $listener.Errors
    }
    function Test-Member($m) {
        $a=$m.GetCachedAccessor()
        if(!$vc.Strategy.ShouldValidate($vc,$a)){return}
        $nv.ValidateAsync($vc,$a).GetAwaiter().GetResult()
        if($null -eq $a.Value -or $a.Value -is [Keen.VRage.Library.Definitions.Definition]){ return }
        if($m.IsEnumerableCollection){
            foreach($child in $m.EnumerateCollection()){ Test-Member $child }
        }else{
            foreach($child in $m.Members){ Test-Member $child }
        }
    }
    if($Ammo){
        $characters=Join-Path $game '../GameData/Vanilla/Content/Characters/System'
        foreach($side in 'Client','Server'){
            $character=(Get-Content "$characters/CompositeCharacter$side.def" -Raw | ConvertFrom-Json).'$Value'
            foreach($slot in 'CharacterLifeComponent','SeatableComponent','OwnershipComponent'){
                $key=($character.TagSlots | Where-Object {$_.'$Key' -eq $slot}).'$Value'
                $type=($character.Components | Where-Object Key -eq $key).Value.Type
                if(!$type -or !$type.EndsWith(".$slot")){throw "$side character missing $slot"}
            }
        }
        $key=($character.TagSlots | Where-Object {$_.'$Key' -eq 'Inventory'}).'$Value'
        $main=(Get-Content "$characters/CharacterInventory.def" -Raw | ConvertFrom-Json).'$Value'.Guid
        if(!$main -or ($character.Components | Where-Object Key -eq $key).Value.Definition -ne $main){
            throw 'Server character Inventory does not map to CharacterInventory'
        }
        "PASS ammo grant character, seat, ownership and main inventory bindings"
        for($units=1;$units -le 1000;$units++){
            $amount=[Keen.VRage.Library.Mathematics.FixedPoint]([decimal]$units/1000)
            if($amount.RawValue -ne $units*1000){throw "Inexact ammo amount for $units units"}
        }
        "PASS native FixedPoint 1..1000 units exact"
        $ammoType=$plugin.GetType('ModularShipWeapons.Game.AmmoDefinition')
        foreach($i in 0..2){
        $ammoId=$ammoType.GetField('Ids',40).GetValue($null)[$i]
        $savedId=$ammoType.GetField('LoadedIds',40).GetValue($null)[$i]
        $marker=Read-Chain $merged $savedId $items[$savedId].Bytes
        if($marker.Guid -ne $savedId -or $marker.Flags.ToString() -ne 'PresetNormal' -or (Test-NullableMembers $marker)){
            throw "Invalid magazine save definition $savedId"
        }
        $part=$ammoType.GetField('Icons',40).GetValue($null)[$i]
        $icon=$plugin.GetType('ModularShipWeapons.Game.MenuIcons').GetMethod('Handle',40).Invoke($null,@($part))
        $ammoItem=$items[$ammoId]
        $ammoBuilder=Read-Chain $merged $ammoId $ammoItem.Bytes
        $ammoData=([Text.Encoding]::UTF8.GetString($ammoItem.Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
        $issues=Test-NullableMembers $ammoBuilder
        if($issues -or $ammoBuilder -isnot [Keen.Game2.Simulation.WorldObjects.Items.ItemDefinitionObjectBuilder] -or
            $ammoBuilder.Guid -ne $ammoId -or $ammoBuilder.Type.ToString() -ne 'Item' -or
            $ammoBuilder.Flags.ToString() -ne 'PresetNormal' -or $ammoBuilder.ExplosiveRisk -ne 0 -or
            $ammoBuilder.IsRareLoot -or $ammoData.MassPerUnit -ne 35 -or
            $texts[$ammoData.DisplayName] -ne @('MSW Armor Piercing','MSW High Explosive','MSW Tracer')[$i] -or
            $ammoData.Icon -ne $icon){
            throw "$part failed item validation $issues"
        }
        "PASS $part $ammoId native stackable item builder, custom icon, mass 35, explosive risk 0"
        }
    }
    $flat=Read-Chain $merged $server $partialServer -Flat
    if((Test-NullableMembers $flat) -notmatch 'TagSlots'){ throw 'Negative control failed to detect missing TagSlots' }
    # Cube_100 has no fracture variants or breakable collider. Validate resolved
    # types, not just the leaf JSON, since the offending component was inherited.
    if($Turret){
        $steam=$plugin.GetType('ModularShipWeapons.Game.ContentRegistration+SteamContent',$true)
        foreach($prefix in '','Jet'){
            $effectId=$steam.GetField($prefix+"Effect",40).GetValue($null)
            $emitterId=$steam.GetField($prefix+"Emitter",40).GetValue($null)
            $textureId=$steam.GetField('Texture',40).GetValue($null)
            $gas=Read-Chain $merged $emitterId $items[$emitterId].Bytes
            $steamFx=Read-Chain $merged $effectId $items[$effectId].Bytes
            $frames=$gas.AnimationParameters
            $expectedBurst=if($prefix){1}else{2}
            $emission=Read-MenuValue $emitterId
            if($emission.EmissionParameters.ParticleBurst -ne $expectedBurst -or
               $emission.TimeLines.ParticlesPerSecond.KeyFrames._data[0].Value.Value -ne 0 -or
               (Read-MenuValue $effectId).ParticleEmitters.Count -ne 1){throw "Unexpected $prefix steam emission"}
            if($gas.Guid -ne $emitterId -or $steamFx.Guid -ne $effectId -or
               $steamFx.IsLooping -or $steamFx.ParticleAudio -or $steamFx.ParticleLight.Count -or
               $frames.NumFramesInAtlas.X -ne 4 -or $frames.NumFramesInAtlas.Y -ne 4 -or
               $frames.NumFramesInAnimation -ne 16 -or $frames.TextureIsMonochromatic -or
               (Read-MenuValue $emitterId).AnimationParameters.AtlasTexture -ne "{G}$textureId" -or
               (Read-MenuValue $effectId).ParticleEmitters[0].Value.Definition -ne "$emitterId" -or
               (Test-NullableMembers $gas) -or (Test-NullableMembers $steamFx)){throw "Invalid custom vent definitions"}
        }
        $atlas=$plugin.GetManifestResourceStream("MSW.Steam.dds")
        try{
            $buf=[byte[]]::new(148)
            $atlas.ReadExactly($buf)
            if([Text.Encoding]::ASCII.GetString($buf,0,4) -ne 'DDS ' -or
               [BitConverter]::ToInt32($buf,128) -ne 99 -or $atlas.Length -ne 349332){throw "Invalid steam atlas"}
        }finally{$atlas.Dispose()}
        "PASS single-particle external jet, paired sight emitter and 16-frame BC7 atlas"
        $custom=$plugin.GetType('ModularShipWeapons.Game.ContentRegistration+MuzzleContent',$true)
        $layers=$custom.GetField('Layers',40).GetValue($null)
        if($layers.Length -ne 9){throw 'Muzzle layer count'}
        foreach($layer in $layers){
            $emitterId=$custom.GetMethod('Emitter',40).Invoke($null,@($layer))
            $effectId=$custom.GetMethod('Effect',40).Invoke($null,@($layer))
            $textureId=$custom.GetMethod('Texture',40).Invoke($null,@($layer))
            $emitter=Read-Chain $merged $emitterId $items[$emitterId].Bytes
            $fx=Read-Chain $merged $effectId $items[$effectId].Bytes
            $row=Read-MenuValue $emitterId
            $frames=$emitter.AnimationParameters
            $side=if("$layer" -in 'Glow','Spark'){1}else{4}
            $rowsInSheet=if($side -eq 1){1}else{8}
            $size=256*$side
            $flow=$custom.GetMethod('Texture',40).Invoke($null,@([MSW.Turrets.MuzzleLayer]::Glow))
            if($fx.Guid -ne $effectId -or $emitter.Guid -ne $emitterId -or
               $fx.IsLooping -or $fx.ParticleAudio -or $fx.ParticleLight.Count -or
               $row.EmissionParameters.ParticleBurst -ne 1 -or
               $row.TimeLines.ParticlesPerSecond.KeyFrames._data[0].Value.Value -ne 0 -or
               $frames.NumFramesInAtlas.X -ne $side -or $frames.NumFramesInAtlas.Y -ne $rowsInSheet -or
               $frames.NumFramesInAnimation -ne ($side*$rowsInSheet) -or $frames.TextureIsMonochromatic -or
               $frames.TextureIsAdditive -ne ("$layer" -ne 'Smoke') -or
               $emitter.EmitterFlags.AlwaysVisibleInFirstPersonView -or
               !$emitter.EmitterFlags.EnableLocalSpaceSimulation -or
               $emitter.EmitterFlags.EnableAxisOrientedBillboard -or
               $emitter.EmitterFlags.EnableLocalRotation -ne ("$layer" -notin 'Front','Glow') -or
               ($side -eq 4 -and ($row.AnimationParameters.FlowMapTexture -ne "{G}$flow" -or $frames.FlowMapStrength -ne 0)) -or
               $row.AnimationParameters.AtlasTexture -ne "{G}$textureId" -or
               (Read-MenuValue $effectId).ParticleEmitters[0].Value.Definition -ne "$emitterId" -or
               (Test-NullableMembers $emitter) -or (Test-NullableMembers $fx)){throw "Invalid muzzle $layer"}
            $atlas=$plugin.GetManifestResourceStream("MSW.Muzzle.$layer.dds")
            try{
                $atlas.ReadExactly($buf)
                if([Text.Encoding]::ASCII.GetString($buf,0,4) -ne 'DDS ' -or
                    [BitConverter]::ToInt32($buf,12) -ne (256*$rowsInSheet) -or [BitConverter]::ToInt32($buf,16) -ne $size -or
                    [BitConverter]::ToInt32($buf,28) -ne 4 -or [BitConverter]::ToInt32($buf,128) -ne 99 -or
                    [BitConverter]::ToInt32($buf,144) -ne 2 -or $atlas.Length -ne (148+87040*$side*$rowsInSheet)){throw "Invalid muzzle atlas $layer"}
            }finally{$atlas.Dispose()}
        }
        "PASS nine silent muzzle pairs, anchored local quads and zero-flow animation, BC7 sRGB atlas headers"
    }
    function Test-SpineComposition($builder,[bool]$clientSide){
        $types=@(foreach($component in $builder.Components){$component.Type.Name})
        return ($types -notcontains 'BreakableBlockComponent' -and
            @($types -eq 'CubeBlockComponent').Count -eq 1 -and
            @($types -eq 'BlockModelComponent').Count -eq 1 -and
            (!$clientSide -or $types -contains 'BlockRenderComponent'))
    }
    $spineSides=@{
        'eedd2cfb-4e0e-435e-ae65-3fe1c091ed57'='Client'
        '2d2d91a9-249e-4669-9e68-09fa23710560'='Server'
    }
    $checkedSides=0
    $entries=@($recipe.GetField("SpineEntries",[Reflection.BindingFlags]"Static,NonPublic").GetValue($null))
    $moduleSets=@{}
    if($Modules){$checks=@([ModularShipWeapons.Core.Adapter.ModuleCatalog]::All)}
    if($Turret){
        $checks+=@([ModularShipWeapons.Core.Adapter.ModuleCatalog]::Turrets)
        $checks+=@([ModularShipWeapons.Core.Adapter.ModuleCatalog]::Upgrades)
    }
    if($Modules){
        $factory=$recipe.GetMethod("ModuleEntries",[Reflection.BindingFlags]"Static,NonPublic")
        foreach($module in $checks){
            $rows=$factory.Invoke($null,@($module))
            if([guid]$rows[2].Id -ne $module.Id){throw "Module identity mismatch"}
            $moduleSets[$module.Id]=$rows
            $entries+=$rows
            $spineSides[$rows[1].Id]="Client"
            $spineSides[$rows[4].Id]="Server"
        }
    }
    if($NativePanel){
        $namesSeen=[Collections.Generic.HashSet[string]]::new()
        $targets=@($moduleSets.Keys)+[guid]"934e2bbc-529f-4429-a469-206936d764d1"
        foreach($id in $targets){
            $slots=$recipe.GetMethod("Slots",40).Invoke($null,@($id))
            $name=([Text.Encoding]::UTF8.GetString($items[$id].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'.UIData.Name
            $name=$texts[$name]
            if(!$name -or !$namesSeen.Add($name)){throw "Invalid native display name for $id"}
            foreach($prefab in 0,3){
                $body=([Text.Encoding]::UTF8.GetString($items[$slots[$prefab]].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'._entity
                $functional=@($body.ObjectBuilders.Changed|Where-Object {$_.Value.'$Type' -like "*.FunctionalBlockObjectBuilder"})
                if($functional.Count -ne 1 -or $functional[0].Value.DisplayName.RawText -ne $name){throw "Native name mismatch $id"}
            }
        }
        "PASS Native panel functional prefab names $($namesSeen.Count)"
    }
    if($Modules){
        foreach($id in $moduleSets.Keys){
            $slots=$recipe.GetMethod("Slots",40).Invoke($null,@($id))
            $model=([Text.Encoding]::UTF8.GetString($items[$slots[8]].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
            if(!$Inventory -or $id -notin $loaderSlots){
                if($model.Dummies){throw "Unexpected model dummies on $id"}
                continue
            }
            $d=$model.Dummies.Changed[0].Value
            $p=$d.Transform.Transform.Position
            $q=$d.Transform.Transform.Orientation
            if($model.Dummies.Changed.Count -ne 1 -or $model.Dummies.Keys.Count -ne 1 -or
               $d.Type -ne '29d45e5b-2ddf-4ba5-9031-885260550947' -or $null -ne $d.SupportingFracture -or
               $d.Scale.X -ne .5 -or $d.Scale.Y -ne .5 -or $d.Scale.Z -ne .05 -or
               $p.X -ne 1.1 -or $p.Y -ne .375 -or $p.Z -ne .125 -or
               $q.X -ne 0 -or $q.Z -ne 0 -or [math]::Abs($q.Y + .70710678) -gt .000001 -or
               [math]::Abs($q.W - .70710678) -gt .000001){throw "Invalid loader conveyor dummy"}
            "PASS Loader only, centered native +X ConveyorStraight50 endpoint"
        }
    }
    foreach($entry in $entries){
        $key=[guid]$entry.Id
        $row=$items[$key]
        $path="$game\..\GameData\Vanilla\Content\$($entry.File).def"
        if(($Inventory -and $key -in $loaderSlots -and $catalog.ById.ContainsKey($key)) -or ($NativePanel -and $entry.File -like "*_StructuralCubeBlockDefinition")){
            $path="$game\..\GameData\Vanilla\Content\Blocks\Crate\100\Crate100_CargoContainersFunctionalBlockDefinition.def"
        }
        $original=Read-Chain $baseIndex $row.Template ([IO.File]::ReadAllBytes($path))
        $candidate=Read-Chain $merged $key $row.Bytes
        if($original.Guid -ne $row.Template -or $candidate.Guid -ne $key -or $candidate.GetType() -ne $original.GetType()){throw "Bad deserialization $key"}
        foreach($obj in $original,$candidate){
            $issues=Test-NullableMembers $obj
            if($issues){throw "$($obj.Guid) $issues"}
        }
        if($candidate -is [Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder]){
            if($spineSides.ContainsKey($key.ToString())){
                $side=$spineSides[$key.ToString()]
                $parent=$files[$merged[$key].BaseGuid]
                if(!$parent -or (Split-Path (Split-Path $parent) -Leaf) -ne 'Non-Breakable'){
                    throw "Unexpected spine composition base on $side"
                }
                $controlPath="$game\..\GameData\Vanilla\Content\Blocks\Sink\100\Sink100_${side}Composition.def"
                $controlBytes=[IO.File]::ReadAllBytes($controlPath)
                $controlId=[guid]([Text.Encoding]::UTF8.GetString($controlBytes)|ConvertFrom-Json -AsHashtable).'$Value'.Guid
                $control=Read-Chain $baseIndex $controlId $controlBytes
                if(Test-SpineComposition $control ($side -eq 'Client')){throw "Breakable $side regression was missed"}
                $withInventory=$Inventory -and $key -in $loaderSlots
                if($NativePanel -or $withInventory){
                    $types=@(foreach($component in $candidate.Components){$component.Type.Name})
                    $serverOnly=[int]($side -eq 'Server')
                    if(@($types -eq 'FunctionalBlockComponent').Count -ne 1 -or
                       @($types -eq 'BlockModelComponent').Count -ne 1 -or
                       @($types -eq 'ConveyorComponent').Count -ne [int]$withInventory -or
                       @($types -eq 'InventoryComponent').Count -ne [int]($serverOnly -and $withInventory) -or
                       @($types -eq 'BlockPermissionsComponent').Count -ne $serverOnly -or
                       $types -contains 'BreakableBlockComponent' -or $types -contains 'CubeBlockComponent' -or
                       (!$serverOnly -and $types -notcontains 'BlockRenderComponent')){throw "Unexpected functional components $key $types"}
                    "PASS experimental $key $side components $types"
                }elseif(!(Test-SpineComposition $candidate ($side -eq 'Client'))){throw "Incompatible spine components on $side"}
                $checkedSides++
                "PASS $side non-breakable spine composition, rejected original breakable control"
            }
            $expected=$original.TagSlots.Count
            $functionalSide=($NativePanel -or ($Inventory -and $key -in $loaderSlots)) -and $spineSides.ContainsKey($key.ToString())
            $extra=if($functionalSide -and $side -eq 'Server'){1+[int]$withInventory}else{0}
            if($functionalSide -and $withInventory){$extra++}
            if($candidate.TagSlots.Count -ne ($expected+$extra) -or $original.TagSlots.Count -ne $expected){ throw "Lost inherited tags $key" }
            $bound=@{}
            if($functionalSide){
                $bound=@{GridBlockComponent='FunctionalBlockComponent';MaxHealthComponent='FunctionalBlockComponent';IBoundsProvider='FunctionalBlockComponent'}
                if($side -eq 'Server'){$bound.BlockPermissionsComponent="BlockPermissionsComponent"}
                if($withInventory){$bound.ConveyorComponent="ConveyorComponent"}
                if($withInventory -and $side -eq 'Server'){
                    $cargoTag=$plugin.GetType('ModularShipWeapons.Game.LoaderInventory',$true).GetProperty('CargoTag',40).GetValue($null)
                    # Format through .NET because StringId has case-only member names.
                    $cargoName=[string]::Format('{0}',[object]$cargoTag)
                    if($cargoName -cne 'Inventory'){throw 'Loader runtime cargo tag mismatch'}
                    $bound[$cargoName]='InventoryComponent'
                }
                $resolved=@{}
                $keys=$plugin.GetType("ModularShipWeapons.Game.LoaderInventory",$true).GetMethod("ResolvedKeys",40).Invoke($null,@($candidate))
                if($keys.Count -ne $candidate.Components.Count){throw "Loader composition key count"}
                for($i=0;$i -lt $candidate.Components.Count;$i++){
                    $resolved[$keys[$i].ToString()]=$candidate.Components[$i].Type.Name
                }
                foreach($name in $bound.Keys){
                    $tag=@($candidate.TagSlots.Keys|Where-Object {"$_" -eq $name})
                    if($tag.Count -ne 1 -or $resolved[$candidate.TagSlots[$tag[0]].ToString()] -ne $bound[$name]){
                        throw "$key $side unsatisfied tag $name expected $($bound[$name])"
                    }
                }
                "PASS $key $side resolved $($bound.Count) dependency tags"
            }
            foreach($slot in $original.TagSlots.Keys){
                if($bound.ContainsKey("$slot")){continue}
                if(!$candidate.TagSlots.ContainsKey($slot) -or $candidate.TagSlots[$slot] -ne $original.TagSlots[$slot]){throw "Changed inherited tag $key"}
            }
            "PASS $key matches all $expected vanilla tag slots"
        }
    }

    if ($Spine) {
        if($checkedSides -ne (2*$visible.Count)){throw "Missing spine component validation"}
        # Inspect installed generated data directly. No regeneration or writes.
        $stream2=[IO.File]::OpenRead((Resolve-Path "$game\..\GameData\Vanilla\Content\contentcache.vrb"))
        $sc2=[Keen.VRage.Library.Serialization.SerializationContext]::new($stream2,[Keen.VRage.Library.Serialization.CustomSerializationContext[]]@())
        $p2=[Keen.VRage.Library.Serialization.Binary.Archive.BinaryArchiveParser]::new($sc2)
        $h2=$p2.ReadHeader()
        $sc2.Bundles=[Activator]::CreateInstance($sc2.GetType().GetProperty('Bundles').PropertyType)
        $p2.ReadBundleTable([ref]$h2,$sc2.Bundles)
        $m2=$p2.ReadTypeModel([ref]$h2)
        $blob=$p2.DeserializeMainChunk[Keen.VRage.Library.Filesystem.ContentCache.ContentBlobData]($m2,[ref]$h2)
        try {
            $id=[guid]'3765ea48-b456-45f5-a251-7041c6102370'
            $handle=[Keen.VRage.Library.Utils.ResourceHandle]::new([ref]$id)
            $blockData=$blob.BlobData[[Keen.Game2.Simulation.GameSystems.BlockDataGenerators.GeneratedBlockData]].Data[$handle]
            $occ=$blockData.Occupancy
            if(!$occ.IsValid() -or $occ.CellGroups.Length -ne 1 -or ![object]::Equals($occ.CellGroups[0],$occ.Bounds)){
                throw 'Missing solid cube occupancy'
            }
            $size=$occ.Bounds.GetSizeIncludingMax()
            $local=[Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridCoords]::GridToLocal($occ.Bounds)
            if($size.X -ne 4 -or $size.Y -ne 4 -or $size.Z -ne 4 -or $blockData.MountPointSurfels.Count -ne 6){
                throw 'Unexpected spine volume or sampled faces'
            }
            $modelId=[guid]'10fea53b-3d7d-46a1-9510-08e710a1da83'
            $model=([Text.Encoding]::UTF8.GetString($items[$modelId].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
            if($model.Model -ne "{G}$id"){throw 'Spine references wrong system model'}
            foreach($composite in 'eedd2cfb-4e0e-435e-ae65-3fe1c091ed57','2d2d91a9-249e-4669-9e68-09fa23710560'){
                $json=[Text.Encoding]::UTF8.GetString($items[[guid]$composite].Bytes)
                if(!$json.Contains("$modelId") -or !$json.Contains('934e2bbc-529f-4429-a469-206936d764d1')){throw 'Incomplete spine links'}
            }
            "PASS installed spine cube $size center=$($local.Center), six sampled faces and both compositions linked"
            if($Modules){
                $primary=[pscustomobject]@{Id=[guid]'934e2bbc-529f-4429-a469-206936d764d1';Part=[ModularShipWeapons.Core.Adapter.ProductionCatalog]::Primary;Name='Primary';Size=[ModularShipWeapons.Core.Cell]::new(4,4,4)}
                & "$PSScriptRoot/check-mounts.ps1" $plugin $primary $blockData
                foreach($module in $checks){
                    $rows=$moduleSets[$module.Id]
                    $id=[guid]$module.ModelId
                    $handle=[Keen.VRage.Library.Utils.ResourceHandle]::new([ref]$id)
                    $record=$blob.BlobData[[Keen.Game2.Simulation.GameSystems.BlockDataGenerators.GeneratedBlockData]].Data[$handle]
                    & "$PSScriptRoot/check-mounts.ps1" $plugin $module $record
                    $occ=$record.Occupancy
                    if($module.Part.Type -eq 'Magazine'){
                        if($occ.Bounds.GetSizeIncludingMax() -ne [Keen.VRage.Library.Mathematics.Vector3I]::new(4,2,4)){throw 'Unexpected magazine proxy'}
                        $occ=$plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Magazine',40).Invoke($null,@())
                    }
                    if($catalog.ById[$module.Id].Turret){
                        if(!$occ.IsValid() -or $occ.Bounds.GetSizeIncludingMax() -ne [Keen.VRage.Library.Mathematics.Vector3I]::new(4,2,4)){
                            throw 'Unexpected T100 collision proxy size'
                        }
                        $occ=$plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Foundation',40).Invoke($null,@())
                    }
                    $groups=1
                    if($catalog.ById[$module.Id].Native.Mounts -eq "ExposedCells" -and !$catalog.ById[$module.Id].Magazine){
                        $groups=[ModularShipWeapons.Core.Adapter.CompoundGeometry]::Boxes[$module.Part.Model].Length
                        $occ=$plugin.GetType('ModularShipWeapons.Game.ModuleMounts',$true).GetMethod('Geometry',40).Invoke($null,@($module.Id))
                    }
                    $size=$occ.Bounds.GetSizeIncludingMax()
                    $native=$module.NativeSize
                    if(!$occ.IsValid() -or $occ.CellGroups.Length -ne $groups -or ($groups -eq 1 -and ![object]::Equals($occ.CellGroups[0],$occ.Bounds)) -or
                       $size.X -ne $native.A -or $size.Y -ne $native.B -or $size.Z -ne $native.C -or $record.MountPointSurfels.Count -ne 6){
                        throw "Physical mismatch for $($module.Name)"
                    }
                    $values=foreach($row in $rows){
                        ([Text.Encoding]::UTF8.GetString($items[[guid]$row.Id].Bytes)|ConvertFrom-Json -AsHashtable).'$Value'
                    }
                    if($values[8].Model -ne "{G}$id" -or $values[2].BlockKind -ne $rows[7].Id -or
                       $values[7].BlockGroups[0].Value -ne $rows[6].Id -or $texts[$values[2].UIData.Name] -ne $module.Name -or
                       $texts[$values[6].Name] -ne $module.Name -or $texts[$values[7].Name] -ne $module.Name -or
                       $values[0]._entity.Definition -ne $rows[1].Id -or $values[3]._entity.Definition -ne $rows[4].Id -or
                       $values[5].ClientPrefab -ne $rows[0].Id -or $values[5].ServerComposite -ne $rows[4].Id){
                        throw "Bad definition links for $($module.Name)"
                    }
                    foreach($side in 1,4){
                        $refs=@($values[$side].Components.Changed | ForEach-Object {$_.Value.Definition})
                        if($refs -notcontains $rows[2].Id -or $refs -notcontains $rows[8].Id){throw 'Bad composition'}
                    }
                    "PASS $($module.Part.Model) $($module.Id) native=$size proxyFaces=6"
                }
            }
        } finally { $sc2.Dispose(); $stream2.Dispose() }
    }

    "PASS $Configuration World $($baseIndex.Count) -> $($merged.Count). Source unchanged, $copies Copy links, $total builders deserialized and checked for nullability, blocks=$blocks."
    'Full loader, postprocessors, placement, saves and replication require SE2.'
} finally {
    if ($sc) { $sc.Dispose() }
    if ($stream) { $stream.Dispose() }
    $manager.PopContext()
    [Keen.VRage.Library.Memory.BumpAllocator]::DisposeAll()
}
