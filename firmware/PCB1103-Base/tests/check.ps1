param([string]$Jdk='C:\AndroidBuild\jdk-17.0.20.1+1',[string]$Gcc='gcc')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$work=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('pcb1103-check-'+[guid]::NewGuid().ToString('N')))).FullName
Push-Location $root
try {
    $hostExe=Join-Path $work 'protocol-test.exe'
    & $Gcc -std=c99 -Wall -Wextra -Werror -I firmware firmware/base.c tests/host.c -o $hostExe
    if($LASTEXITCODE){throw 'C protocol test build failed'}
    $sources=@('android/src/org/rmbase/standalone/Wire.java','android/src/org/rmbase/standalone/ReplyInput.java','tests/Interop.java','tests/ReplyInputTest.java')
    & (Join-Path $Jdk 'bin/javac.exe') --release 8 -encoding UTF-8 -d $work @sources
    if($LASTEXITCODE){throw 'Java tests build failed'}
    & (Join-Path $Jdk 'bin/java.exe') -cp $work org.rmbase.standalone.Interop $hostExe
    if($LASTEXITCODE){throw 'Protocol interop failed'}
    & (Join-Path $Jdk 'bin/java.exe') -cp $work org.rmbase.standalone.ReplyInputTest
    if($LASTEXITCODE){throw 'Receive tests failed'}
    $driver=Join-Path $work 'pcb1103-registers.exe'
    & $Gcc -std=c99 -Wall -Wextra -Werror -DRR_ALT=2 -I firmware firmware/base.c tests/registers.c -o $driver
    if($LASTEXITCODE){throw 'PCB1103 register test build failed'}
    & $driver; if($LASTEXITCODE){throw 'PCB1103 register test failed'}
} finally {Pop-Location}
