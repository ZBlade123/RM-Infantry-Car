# 一键自检：主机仿真测试（不进固件），失败即抛错。
#   powershell -ExecutionPolicy Bypass -File tests\check.ps1
#   powershell -ExecutionPolicy Bypass -File tests\check.ps1 -Compiler D:\Dev-Cpp\TDM-GCC-64\bin\gcc.exe
param(
    [string]$Compiler = 'gcc',
    [string]$Jdk = 'C:\AndroidBuild\jdk-17.0.20.1+1'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$fw = Join-Path $root 'firmware\Mecanum-Car'
$include = Join-Path $fw 'Core\Inc'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('rm-car-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work -Force | Out-Null

Push-Location $root
try {
    $cases = @(
        @{ Name = 'chassis';     Source = 'firmware\Mecanum-Car\Core\Src\rm_chassis.c'; Test = 'tests\chassis_follow_test.c'; Extra = @('-lm') },
        @{ Name = 'vision';      Source = 'firmware\Mecanum-Car\Core\Src\rm_vision.c';  Test = 'tests\vision_test.c';         Extra = @() },
        @{ Name = 'servo_bus';   Source = 'firmware\Mecanum-Car\Core\Src\rm_servo.c';   Test = 'tests\servo_bus_test.c';      Extra = @('-include', 'tests\servo_host_stubs.h') },
        @{ Name = 'shooter_pwm'; Source = 'firmware\Mecanum-Car\Core\Src\rm_shooter.c'; Test = 'tests\shooter_pwm_test.c';    Extra = @('-include', 'tests\servo_host_stubs.h') }
    )
    foreach ($case in $cases) {
        $exe = Join-Path $work ($case.Name + '.exe')
        & $Compiler -std=c99 -Wall -Wextra -Werror -DRM_HOST_TEST -I $include $case.Source $case.Test @($case.Extra) -o $exe
        if ($LASTEXITCODE -ne 0) { throw "compile failed: $($case.Name)" }
        & $exe
        if ($LASTEXITCODE -ne 0) { throw "test failed: $($case.Name)" }
    }

    $javac = Join-Path $Jdk 'bin\javac.exe'
    $java = Join-Path $Jdk 'bin\java.exe'
    if ((Test-Path $javac) -and (Test-Path $java)) {
        & $javac --release 17 -encoding UTF-8 -nowarn -d $work 'tests\android\CapturedReplyReplay.java'
        if ($LASTEXITCODE -ne 0) { throw 'javac failed: CapturedReplyReplay' }
        & $java -cp $work CapturedReplyReplay
        if ($LASTEXITCODE -ne 0) { throw 'java replay failed' }
    } else {
        Write-Host 'SKIP: JDK not found, Android replay test skipped.'
    }

    Write-Host "All host checks passed. Binaries: $work"
} finally {
    Pop-Location
}