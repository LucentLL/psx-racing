# Two identity dumps (CityTileIdentity's or TruthTileIdentity's, from Unity or citysim) compared mesh by mesh.
#   compare.ps1 -A unity.txt -B citysim.txt [-List 40] [-Ignore regex]
# "generated" = the meshes the city code makes; a mesh both dumps do not hold (a pack prefab citysim does not load) is counted apart.
param([Parameter(Mandatory = $true)][string]$A, [Parameter(Mandatory = $true)][string]$B, [int]$List = 40, [string]$Ignore = "")
$ErrorActionPreference = "Stop"
function Read-Dump($file) {
    $tiles = [ordered]@{}; $cur = $null
    foreach ($l in [IO.File]::ReadLines((Resolve-Path $file).Path)) {
        if ($l.StartsWith("TILE ")) { $cur = $l.Substring(5).Split("`t")[0]; $tiles[$cur] = @{} }
        elseif ($l.StartsWith("T ")) { $q = $l.Split(' '); $cur = $q[1] + "," + $q[2]; $tiles[$cur] = @{} }
        elseif ($null -ne $cur -and ($l.StartsWith("M ") -or $l.StartsWith("C "))) { $k = $l.IndexOf("`t"); $key = $l.Substring(0, $k); $v = $l.Substring($k + 1); $t = $tiles[$cur]; if ($t.ContainsKey($key)) { $t[$key] += "||" + $v } else { $t[$key] = $v } }
        elseif ($null -ne $cur -and $l.StartsWith("  ")) { $s = $l.Trim(); $k = $s.IndexOf(' ', 2); $key = $s.Substring(0, $k); $v = $s.Substring($k + 1); $t = $tiles[$cur]; if ($t.ContainsKey($key)) { $t[$key] += "||" + $v } else { $t[$key] = $v } }
    }
    return $tiles
}
$ta = Read-Dump $A; $tb = Read-Dump $B; $same = 0; $diff = 0; $onlyA = @{}; $onlyB = @{}; $kinds = @{}; $out = New-Object Collections.Generic.List[string]; $tilesDiff = 0; $common = 0; $sameTiles = 0
foreach ($t in $ta.Keys) {
    if (-not $tb.Contains($t)) { continue }; $common++; $a1 = $ta[$t]; $b1 = $tb[$t]; $bad = $false
    foreach ($k in $a1.Keys) {
        $kind = ($k -replace 'Tile_-?\d+_-?\d+/', '')
        if ($Ignore -and $kind -match $Ignore) { continue }
        if (-not $b1.ContainsKey($k)) { $onlyA[$kind] = 1 + $onlyA[$kind]; continue }
        if ($a1[$k] -ceq $b1[$k]) { $same++; continue }
        $diff++; $bad = $true; $fa = $a1[$k].Split("`t"); $fb = $b1[$k].Split("`t"); $what = @(); for ($i = 0; $i -lt [Math]::Max($fa.Length, $fb.Length); $i++) { if ($fa[$i] -cne $fb[$i]) { $what += ("" + $fa[$i]).Split(' ')[0] } }
        $kk = "$kind [" + ($what -join ',') + "]"; $kinds[$kk] = 1 + $kinds[$kk]; if ($out.Count -lt $List) { $out.Add("  tile $t $k : " + (($what | ForEach-Object { $w = $_; $x = ($fa | Where-Object { $_.StartsWith("$w ") }); $y = ($fb | Where-Object { $_.StartsWith("$w ") }); "$x -> $y" }) -join '; ')) }
    }
    foreach ($k in $b1.Keys) { if (-not $a1.ContainsKey($k)) { $kind = ($k -replace 'Tile_-?\d+_-?\d+/', ''); if ($Ignore -and $kind -match $Ignore) { continue }; $onlyB[$kind] = 1 + $onlyB[$kind]; $bad = $true } }
    if ($bad) { $tilesDiff++ } else { $sameTiles++ }
}
Write-Host "COMPARE $A ($($ta.Count) tiles)`n   with $B ($($tb.Count) tiles): $common tiles in both"
Write-Host "  meshes in both: $same identical, $diff different; $sameTiles tiles with every mesh of B identical, $tilesDiff with a difference"
foreach ($k in ($kinds.Keys | Sort-Object { - $kinds[$_] })) { Write-Host ("  {0,6}  differs: {1}" -f $kinds[$k], $k) }
foreach ($k in ($onlyA.Keys | Sort-Object { - $onlyA[$_] } | Select-Object -First 25)) { Write-Host ("  {0,6}  only in A: {1}" -f $onlyA[$k], $k) }
foreach ($k in ($onlyB.Keys | Sort-Object { - $onlyB[$_] } | Select-Object -First 25)) { Write-Host ("  {0,6}  only in B: {1}" -f $onlyB[$k], $k) }
$out | ForEach-Object { Write-Host $_.Substring(0, [Math]::Min(420, $_.Length)) }
