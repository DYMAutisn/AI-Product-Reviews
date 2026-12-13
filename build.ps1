param([string]$GameDir = 'C:\steam\steamapps\common\Software Inc')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$managed = Join-Path $GameDir 'Software Inc_Data\Managed'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $root 'dist\AIReviewMod'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$refs = @('Assembly-CSharp.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll','UnityEngine.UIModule.dll','UnityEngine.InputLegacyModule.dll','UnityEngine.InputModule.dll','UnityEngine.JSONSerializeModule.dll','UnityEngine.UnityWebRequestModule.dll','UnityEngine.UI.dll') | ForEach-Object { Join-Path $managed $_ } | Where-Object { Test-Path $_ }
$source = @(Get-ChildItem (Join-Path $root 'Core') -Filter '*.cs' -File | ForEach-Object FullName) + @(Get-ChildItem (Join-Path $root 'UI') -Filter '*.cs' -File | ForEach-Object FullName) + @(Get-ChildItem (Join-Path $root 'Network') -Filter '*.cs' -File | ForEach-Object FullName)
$promptNames = @('prompt.md','prompt_press_reaction.md','prompt_release_review.md','prompt_media_preview.md','prompt_release_media_comment.md')
$resources = @($promptNames | ForEach-Object { '/resource:' + (Join-Path $root $_) + ',AIReviewMod.Prompts.' + $_ })
$argsList = @('/nologo','/target:library','/optimize+','/codepage:65001',('/out:' + (Join-Path $out 'AIReviewMod.dll'))) + @($refs | ForEach-Object { '/reference:' + $_ }) + $resources + $source
& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
foreach ($name in @('prompt.md','prompt_press_reaction.md','prompt_release_review.md','prompt_media_preview.md','prompt_release_media_comment.md')) {
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination (Join-Path $out $name) -Force
}
Write-Host "Build complete: $out"
