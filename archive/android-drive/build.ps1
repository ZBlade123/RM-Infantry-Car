param(
    [string]$Jdk = 'C:\AndroidBuild\jdk-17.0.20.1+1',
    [string]$Sdk = 'C:\AndroidBuild\sdk',
    [string]$OutApk = (Join-Path $PSScriptRoot 'build\Mecanum-Drive.apk')
)
$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot 'build'
$work = Join-Path $build ([guid]::NewGuid().ToString('N'))
$classes = Join-Path $work 'classes'
$tests = Join-Path $work 'tests'
$dex = Join-Path $work 'dex'
New-Item -ItemType Directory -Path $classes,$tests,$dex -Force | Out-Null
$tools = Join-Path $Sdk 'build-tools\34.0.0'
$platform = Join-Path $Sdk 'platforms\android-34\android.jar'
$javac = Join-Path $Jdk 'bin\javac.exe'
$java = Join-Path $Jdk 'bin\java.exe'
$keys = Join-Path $Jdk 'bin\keytool.exe'
$signer = Join-Path $tools 'lib\apksigner.jar'
$compiled = Join-Path $work 'manifest.apk'
$aligned = Join-Path $work 'aligned.apk'
$signed = Join-Path $work 'verified.apk'
function Run([string]$program,[string[]]$argv) {
    & $program @argv
    if ($LASTEXITCODE -ne 0) { throw "$program exited $LASTEXITCODE" }
}
try {
    $src = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.java' -Recurse | ForEach-Object FullName)
    Run $javac (@('--release','8','-encoding','UTF-8','-cp',$platform,'-d',$classes) + $src)
    Run $javac @('--release','17','-encoding','UTF-8','-cp',$classes,'-d',$tests,(Join-Path $PSScriptRoot 'tests\DriveTest.java'))
    Run $java @('-cp',"$classes;$tests",'com.rm.drive.DriveTest')
    $bytecode = @(Get-ChildItem -LiteralPath $classes -Recurse -Filter '*.class' | ForEach-Object FullName)
    Run $java (@('-cp',(Join-Path $tools 'lib\d8.jar'),'com.android.tools.r8.D8','--release','--min-api','21','--lib',$platform,'--output',$dex) + $bytecode)
    Run (Join-Path $tools 'aapt2.exe') @('link','-o',$compiled,'--manifest',(Join-Path $PSScriptRoot 'AndroidManifest.xml'),'-I',$platform,'--min-sdk-version','21','--target-sdk-version','34')
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::Open($compiled,'Update')
    try { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $dex 'classes.dex'),'classes.dex') } finally { $zip.Dispose() }
    Run (Join-Path $tools 'zipalign.exe') @('-f','4',$compiled,$aligned)
    $key = Join-Path $build 'drive-debug.keystore'
    if (!(Test-Path -LiteralPath $key)) {
        Run $keys @('-genkeypair','-keystore',$key,'-storepass','android','-keypass','android','-alias','drive','-keyalg','RSA','-keysize','2048','-validity','10000','-dname','CN=Drive Local Debug')
    }
    Run $java @('-jar',$signer,'sign','--ks',$key,'--ks-pass','pass:android','--key-pass','pass:android','--out',$signed,$aligned)
    Run $java @('-jar',$signer,'verify','--verbose',$signed)
    Copy-Item -LiteralPath $signed -Destination $OutApk -Force
    Get-FileHash -LiteralPath $OutApk -Algorithm SHA256 | Format-List
} finally {
    $dir = (Resolve-Path -LiteralPath $work).Path
    $parent = (Resolve-Path -LiteralPath $build).Path
    if ((Split-Path -Parent $dir) -eq $parent -and (Split-Path -Leaf $dir) -match '^[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
}
