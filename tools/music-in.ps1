# music-1222: stage the soundtrack for a Unity project. The tracks are bought work and stay out of the public repo:
# their masters live in the owner's folder ART\Music (one folder, or one folder per track):
#     Name_AMBIENT.wav  Name_FULL.wav  Name_DNB.wav  Name.txt
# This copies them to <Dest>\Assets\PSXRacing\Resources\Music (gitignored there) and takes out staged tracks whose masters are gone.
# The import sets them up, checks them and writes <Dest>\Screenshots\music_check.txt (Editor/MusicImport.cs).
# Nothing in the owner's folder is changed. No tracks there: nothing to do, the game plays its own stand-in.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\music-in.ps1 -Dest <project>
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Masters = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Music"
)
$ErrorActionPreference = "Stop"
$to = Join-Path $Dest "Assets\PSXRacing\Resources\Music"
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
New-Item -ItemType Directory -Force $to | Out-Null
$want = @{}
if (Test-Path $Masters) {
    foreach ($f in @(Get-ChildItem $Masters -File) + @(Get-ChildItem $Masters -Directory | ForEach-Object { Get-ChildItem $_.FullName -File })) {
        if ($f.Name -match '^(.+)_(AMBIENT|FULL|DNB)\.(wav|ogg)$') { $want[$f.Name] = $f }
    }
    # the text files of those tracks
    foreach ($f in @($want.Values)) {
        $id = $f.BaseName -replace '_(AMBIENT|FULL|DNB)$', ''
        $t = Join-Path $f.DirectoryName "$id.txt"
        if (Test-Path $t) { $want["$id.txt"] = Get-Item $t }
    }
}
$n = 0; $gone = 0
foreach ($k in $want.Keys) {
    $src = $want[$k]; $dst = Join-Path $to $k
    if ((Test-Path $dst) -and (Get-Item $dst).Length -eq $src.Length -and (Get-Item $dst).LastWriteTimeUtc -eq $src.LastWriteTimeUtc) { continue }
    Copy-Item $src.FullName $dst -Force; $n++
}
foreach ($f in Get-ChildItem $to -File | Where-Object { $_.Name -notlike 'PLACEHOLDER*' -and $_.Name -notlike '_measured.txt*' -and $_.Extension -ne '.meta' }) {
    # a text file the import wrote for a staged track stays
    $id = $f.BaseName -replace '_(AMBIENT|FULL|DNB)$', ''
    if ($want.ContainsKey($f.Name) -or ($f.Extension -eq '.txt' -and ($want.Keys | Where-Object { $_ -like "$id`_*" }))) { continue }
    Remove-Item $f.FullName -Confirm:$false
    if (Test-Path "$($f.FullName).meta") { Remove-Item "$($f.FullName).meta" -Confirm:$false }
    $gone++
}
$ids = @($want.Keys | Where-Object { $_ -match '_AMBIENT\.' } | ForEach-Object { $_ -replace '_AMBIENT\..*$', '' } | Sort-Object)
if ($ids.Count) { Write-Host "MUSIC OK: $($ids.Count) track(s) staged ($($ids -join ', ')); $n file(s) copied, $gone taken out" }
else { Write-Host "MUSIC OK: no tracks in $Masters, the game plays its stand-in; $gone taken out" }
exit 0
