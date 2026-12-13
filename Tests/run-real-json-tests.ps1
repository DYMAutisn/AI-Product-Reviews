param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$artifact = Join-Path $PSScriptRoot 'Artifacts'
New-Item -ItemType Directory -Force $artifact | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { throw 'Offline .NET Framework 4 compiler not available; no package restore is attempted.' }
$exe = Join-Path $artifact 'RealJsonNetworkTests.exe'
& $csc /nologo /target:exe /r:System.Web.Extensions.dll "/out:$exe" (Join-Path $root 'Network\AiHttpClient.cs') (Join-Path $root 'Network\AiJsonCodec.cs') (Join-Path $PSScriptRoot 'UnityTransportDouble.cs') (Join-Path $PSScriptRoot 'RealJsonNetworkTests.cs')
if ($LASTEXITCODE -ne 0) { throw "Compile failed: $LASTEXITCODE" }
& $exe (Join-Path $PSScriptRoot 'Fixtures') | Tee-Object -FilePath (Join-Path $artifact 'results.txt')
if ($LASTEXITCODE -ne 0) { throw "Real JSON test failure: $LASTEXITCODE" }
