#requires -Version 7.4
# Offline design checks only. No service, Unity invocation, file writes or model requests.
$ErrorActionPreference = 'Stop'
$schema = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'contract.v01.json') -Raw
$spec = ConvertFrom-Json -InputObject $schema -AsHashtable
$count = 0

function Assert-ContractCase([string]$Name, [bool]$Actual, [bool]$Expected = $true) {
    if ($Actual -ne $Expected) { throw "$Name expected $Expected, got $Actual" }
    $script:count++
}

function Test-WireShape([hashtable]$Packet) {
    $json = ConvertTo-Json -InputObject $Packet -Depth 20 -Compress
    return Test-Json -Json $json -Schema $schema -ErrorAction SilentlyContinue
}

# Additional design constraints, NOT production permissions, scene checks or an executor.
function Test-IntentShape([hashtable]$Packet) {
    if (!(Test-WireShape $Packet) -or !$Packet.ContainsKey('intent')) { return $false }
    $intent = $Packet.intent
    if ($intent.tool -ceq 'camera.set_trajectory') {
        $frames = $intent.arguments['keys']
        if ($frames[0].seconds -ne 0) { return $false }
        for ($i = 1; $i -lt $frames.Count; $i++) {
            if ($frames[$i].seconds -le $frames[$i-1].seconds) { return $false }
        }
    }
    return $true
}

function Test-ReceiptPair([hashtable]$Request, [hashtable]$Receipt) {
    if (!(Test-IntentShape $Request) -or !(Test-WireShape $Receipt)) { return $false }
    foreach ($key in 'projectId','taskId','requestId','baseVersion') {
        if ($Receipt[$key] -cne $Request[$key]) { return $false }
    }
    if ($Receipt.ok -eq $false) { return $Receipt.error.tool -ceq $Request.intent.tool }
    if ($Receipt.result.tool -cne $Request.intent.tool) { return $false }
    $data = $Receipt.result.data
    $inputArgs = $Request.intent.arguments
    foreach ($key in 'entityId','actorId','camera','offset') {
        if ($inputArgs.ContainsKey($key) -and $data[$key] -cne $inputArgs[$key]) { return $false }
    }
    if ($Request.intent.tool -ceq 'scene.read') {
        return $Receipt.observedVersion -ceq $Request.baseVersion
    }
    return $true
}

# Schema fixtures only. These values do not come from a project or from an agent.
$head = @{protocol='sf.draft.1';projectId='p1';taskId='t1';requestId='r1';baseVersion=('a'*64)}
$p = @{x=0;y=0;z=0}
$q = @{x=0.12;y=0;z=0.2}
$prop = @{assetId='umbrella';title='Umbrella';position=$p;yawDeg=30}
$item = $prop + @{entityId='user.prop.test';kind='prop';locked=$false}
$move = @{entityId=$item.entityId;position=$q;yawDeg=0}
$route = @{actorId='user.actor.test';from=$p;to=$q}
$key = @{position=$p;pitchDeg=0;yawDeg=12;fovDeg=52}
$k0 = $key + @{seconds=0}
$k1 = $key + @{seconds=4}
$k1.position = $q
$trajectory = @{camera='B';keys=@($k0,$k1)}
$track = $trajectory + @{locked=$false;lookTargetId=$null}
$cases = @(
    ,@('scene.read','L0',@{offset=0},@{offset=0;total=1;entities=@($item);routes=@();tracks=@($track)})
    ,@('object.spawn','L2',$prop,$item)
    ,@('object.move','L2',$move,($move + @{kind='prop';assetId='umbrella';title='Umbrella';locked=$false}))
    ,@('actor.set_route','L2',$route,$route)
    ,@('camera.set_trajectory','L2',$trajectory,$track)
    ,@('project.save','L3',@{},@{snapshotId='s1';savedCameras=@('B')})
    ,@('qa.verify','L1',@{camera='B'},@{camera='B';passed=1;failed=0;pending=2})
)
$catalog = $spec['x-tools']
Assert-ContractCase 'catalog size' ($catalog.Count -eq $cases.Count)
foreach ($case in $cases) {
    $name,$risk,$parameters,$output = $case
    Assert-ContractCase "$name inactive" ($catalog[$name].enabled -eq $false -and $catalog[$name].risk -ceq $risk)
    $request = $head + @{intent=@{tool=$name;arguments=$parameters}}
    $receipt = $head + @{ok=$true;observedVersion=$head.baseVersion;result=@{tool=$name;data=$output}}
    Assert-ContractCase "$name input" (Test-IntentShape $request)
    Assert-ContractCase "$name response" (Test-ReceiptPair $request $receipt)
    $failure = $head + @{ok=$false;error=@{tool=$name;code='DENIED';retryable=$false}}
    Assert-ContractCase "$name denial" (Test-ReceiptPair $request $failure)
    $receipt.requestId = 'different'
    Assert-ContractCase "$name wrong request" (Test-ReceiptPair $request $receipt) $false
    $request.intent.arguments = $parameters + @{approval=$true}
    Assert-ContractCase "$name self-approval" (Test-IntentShape $request) $false
}

function Assert-Rejected([string]$Label, [string]$Tool, [hashtable]$Parameters) {
    $packet = $head + @{intent=@{tool=$Tool;arguments=$Parameters}}
    Assert-ContractCase $Label (Test-IntentShape $packet) $false
}

Assert-Rejected 'unlisted tool' 'execute_code' @{}
Assert-Rejected 'arbitrary save path' 'project.save' @{path='../'}
Assert-Rejected 'nested extra' 'actor.set_route' @{actorId='a';from=($p + @{shell='x'});to=$q}
Assert-Rejected 'caller ID allocation' 'object.spawn' ($prop + @{entityId='user.other'})
Assert-Rejected 'unknown asset path' 'object.spawn' @{assetId='../model';title='x';position=$p;yawDeg=0}
Assert-Rejected 'read outside project' 'scene.read' @{projectId='other';offset=0}
Assert-Rejected 'missing actor reference' 'actor.set_route' @{from=$p;to=$q}
Assert-Rejected 'bad camera' 'qa.verify' @{camera='C'}
Assert-Rejected 'bad yaw' 'object.move' @{entityId='a';position=$q;yawDeg=181}
Assert-Rejected 'single key' 'camera.set_trajectory' @{camera='B';keys=@($k0)}
Assert-Rejected 'duplicate time' 'camera.set_trajectory' @{camera='B';keys=@($k0,$k0)}
Assert-Rejected 'nonzero start' 'camera.set_trajectory' @{camera='B';keys=@($k1,$k1)}
Assert-Rejected 'reversed time' 'camera.set_trajectory' @{camera='A';keys=@($k0,$k1,($key + @{seconds=1}))}
$bad = $k1.Clone()
$bad.fovDeg = 91
Assert-Rejected 'wide FOV' 'camera.set_trajectory' @{camera='B';keys=@($k0,$bad)}
Assert-ContractCase 'incomplete save' (Test-WireShape ($head + @{
    ok=$true;observedVersion=$head.baseVersion;result=@{tool='project.save';data=@{savedCameras=@()}}
})) $false
Assert-ContractCase 'no base version' (Test-WireShape @{
    protocol='sf.draft.1';projectId='p';taskId='t';requestId='r';intent=@{tool='project.save';arguments=@{}}
}) $false

# Drift alarm only. An identifier match does not prove method semantics or device compatibility.
$sp = Join-Path $PSScriptRoot '../../Assets/Scripts/SP01'
$anchors = @{
    'Sp01EntityRegistry.cs'='ApplyBasePose|ToBase|FromBase'
    'Sp01WorldItem.cs'='Spawn'
    'Sp01WorldPlacement.cs'='Place'
    'Sp01Performance.Routes.cs'='SetRoute'
    'Sp01CastPath.cs'='Save'
    'Sp01ShotRig.Edit.cs'='CaptureTrajectory|ApplyTrajectory'
    'Sp01TakeDirector.cs'='MarkDirty'
    'Sp01TakeDirector.Save.cs'='SaveBoth'
    'Sp01ProjectDocument.cs'='SaveFromScene'
    'Sp01ShotQa.cs'='RunQa'
}
$wireCount = $count
foreach ($file in $anchors.Keys) {
    $source = Get-Content -LiteralPath (Join-Path $sp $file) -Raw
    foreach ($symbol in $anchors[$file].Split('|')) {
        Assert-ContractCase "$file $symbol" ($source -cmatch "(?m)^\s*(?:public |static )*(?:\w+) $symbol\s*\(")
    }
}
"PASS offline only: $wireCount contract checks, $($count-$wireCount) source anchors, 0 tools enabled"
