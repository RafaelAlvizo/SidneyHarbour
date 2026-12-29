param([Parameter(Mandatory)][string]$Destination)
# Unity invokes this for Windows builds. Cache only the pinned SDK archive outside Assets.
$ErrorActionPreference = 'Stop'
$version = '1.0.4443.33'
$hash = 'A570CB0767DB31C525040C4F889AA32CEDBD71FF92D5FC2E0E98B85F9530D44B'
$cache = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot '../../LocalToolData/Radio')
$zip = Join-Path $cache "webview2-$version.zip"
if (!(Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip).Hash -ne $hash) {
    Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $zip
    if ((Get-FileHash -LiteralPath $zip).Hash -ne $hash) { throw 'WebView2 SDK download failed integrity check.' }
}
$pkg = Join-Path $cache $version
Expand-Archive -LiteralPath $zip -DestinationPath $pkg -Force
$dest = New-Item -ItemType Directory -Force $Destination
$libs = @('Core','WinForms') | ForEach-Object { Join-Path $pkg "lib/net462/Microsoft.Web.WebView2.$_.dll" }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$dest/HarbourRadio.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$($libs[0])" "/r:$($libs[1])" (Join-Path $PSScriptRoot 'Player.cs')
if ($LASTEXITCODE) { throw 'Could not compile HarbourRadio.' }
Copy-Item -LiteralPath $libs -Destination $dest -Force
foreach ($relative in 'runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt','NOTICE.txt') {
    Copy-Item -LiteralPath (Join-Path $pkg $relative) -Destination $dest -Force
}
$site = New-Item -ItemType Directory -Force (Join-Path $dest 'site')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'player.html') -Destination $site -Force
