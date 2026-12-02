# 发布打包：自检 -> 编译固件 -> 编译 APK -> 生成 release/<版本>/（含 manifest.json 与哈希）。
#   powershell -ExecutionPolicy Bypass -File tools\build-final.ps1
#   powershell -ExecutionPolicy Bypass -File tools\build-final.ps1 -Uv4 'D:\keil5\Core\UV4\UV4.exe'
param(
    [string]$Uv4 = 'D:\keil5\Core\UV4\UV4.exe',
    [string]$Jdk = 'C:\AndroidBuild\jdk-17.0.20.1+1',
    [string]$Sdk = 'C:\AndroidBuild\sdk',
    [string]$Compiler = 'gcc'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Push-Location $root
try {
    & (Join-Path $root 'tests\check.ps1') -Compiler $Compiler -Jdk $Jdk

    $proj = Join-Path $root 'firmware\Mecanum-Car\MDK-ARM\Mecanum-Car.uvprojx'
    $log = Join-Path $env:TEMP ('rm-car-build-' + [guid]::NewGuid().ToString('N') + '.log')
    $proc = Start-Process -FilePath $Uv4 -ArgumentList '-b', $proj, '-j0', '-o', $log -Wait -PassThru
    if ($proc.ExitCode -ne 0) {
        Get-Content $log | Select-Object -Last 20
        throw "Keil build failed, exit=$($proc.ExitCode)"
    }
    $size = Select-String -Path $log -Pattern 'Program Size' | Select-Object -First 1
    if ($size) { Write-Host $size.Line.Trim() }

    $apkTmp = Join-Path $env:TEMP 'rm-car-app.apk'
    & (Join-Path $root 'android\build.ps1') -Jdk $Jdk -Sdk $Sdk -OutApk $apkTmp

    $app = [xml](Get-Content -LiteralPath (Join-Path $root 'android\AndroidManifest.xml') -Encoding UTF8 -Raw)
    $version = $app.manifest.GetAttribute('versionName', 'http://schemas.android.com/apk/res/android')
    $code = [int]$app.manifest.GetAttribute('versionCode', 'http://schemas.android.com/apk/res/android')
    $label = [string]$app.manifest.application.label
    $apkName = $label + '.apk'
    $hexSrc = Join-Path $root 'firmware\Mecanum-Car\MDK-ARM\Mecanum-Car\Mecanum-Car.hex'
    if (-not (Test-Path $hexSrc)) { throw "missing hex: $hexSrc" }

    $note = Join-Path $root ("docs\release-$version.md")
    if (-not (Test-Path $note)) { throw "missing release note: $note" }

    $out = [IO.Directory]::CreateDirectory((Join-Path $root "release\$version")).FullName
    Copy-Item -LiteralPath $apkTmp -Destination (Join-Path $out $apkName) -Force
    Copy-Item -LiteralPath $hexSrc -Destination (Join-Path $out 'Mecanum-Car.hex') -Force
    [IO.File]::Copy($note, (Join-Path $out 'README.md'), $true)

    $names = @($apkName, 'Mecanum-Car.hex', 'README.md')
    $record = [ordered]@{ version = $version; versionCode = $code; package = [string]$app.manifest.package; label = $label; board = 'PCB1103'; files = @() }
    foreach ($name in $names) {
        $p = Join-Path $out $name
        $record.files += @{ name = $name; bytes = (Get-Item -LiteralPath $p).Length; sha256 = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash }
    }
    [IO.File]::WriteAllText((Join-Path $out 'manifest.json'), ($record | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Write-Output "Verified release: $out"
} finally {
    Pop-Location
}