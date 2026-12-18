# Build LanShare Mac app (Go + garble obfuscation + .app bundle)
$ErrorActionPreference='Stop'
$env:PATH="D:\DSH\work\tmp\mingit\cmd;D:\DSH\work\gopath\bin;D:\DSH\work\tmp\go127\go\bin;"+$env:PATH
$env:GOROOT='D:\DSH\work\tmp\go127\go'
$env:GOPATH='D:\DSH\work\gopath';$env:GOTOOLCHAIN='local';$env:GOFLAGS='-mod=mod'
$env:GOPROXY='https://goproxy.cn,direct';$env:CGO_ENABLED='0'

$proj='D:\DSH\projects\LanShareMac'
$dist='D:\DSH\dist\mac'
$tmp='D:\DSH\work\tmp\lanshare_mac'
Remove-Item $dist,$tmp -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dist,$tmp|Out-Null

Set-Location $proj
if(-not (Test-Path 'go.mod')){ & go mod init lanshare|Out-Null }
$env:GOOS='darwin'
foreach($a in @('arm64','amd64')){
  $env:GOARCH=$a
  Write-Output "[build $a]"
  & 'D:\DSH\work\gopath\bin\garble.exe' -tiny -literals build -ldflags "-s -w" -o "$tmp\lanshare-$a" .
  if($LASTEXITCODE -ne 0){throw "build $a failed"}
}

$plist='<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleName</key><string>局域网代理共享</string><key>CFBundleIdentifier</key><string>com.lanproxy.share</string><key>CFBundleVersion</key><string>1.0</string><key>CFBundleShortVersionString</key><string>1.0</string><key>CFBundleExecutable</key><string>lanshare</string><key>CFBundlePackageType</key><string>APPL</string><key>LSMinimumSystemVersion</key><string>10.15</string><key>LSUIElement</key><false/><key>NSHighResolutionCapable</key><true/></dict></plist>'
foreach($a in @('arm64','amd64')){
  $app="$dist\LanShare-$a.app"
  New-Item -ItemType Directory -Force "$app\Contents\MacOS"|Out-Null
  Copy-Item "$tmp\lanshare-$a" "$app\Contents\MacOS\lanshare" -Force
  Set-Content "$app\Contents\Info.plist" $plist -Encoding UTF8
}
Compress-Archive -Path "$dist\LanShare-arm64.app" -DestinationPath "$dist\LanShare-arm64.zip" -Force
Compress-Archive -Path "$dist\LanShare-amd64.app" -DestinationPath "$dist\LanShare-amd64.zip" -Force
Get-ChildItem $dist -File|Select-Object Name,Length|Format-Table -AutoSize
Write-Output "DONE"
