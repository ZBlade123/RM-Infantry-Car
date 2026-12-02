# 开发、构建与测试

## 目录

```
firmware/Mecanum-Car/   Keil 工程（STM32F103C8，HAL）
  Core/Src/rm_*.c       业务模块：app / chassis / motor / servo / shooter / remote / protocol / monitor / pid / crc / referee / vision
  Core/Inc/             头文件与 rm_config.h（全部引脚、限幅、模式开关都在这里）
  MDK-ARM/              uvprojx / uvoptx
android/                手机 App（无 Gradle，javac + d8 + aapt2 + zipalign + apksigner）
desktop/remote/         Windows WinForms 遥控端（.NET Framework）
tests/                  主机仿真测试（gcc）与 Android 侧回放测试
tools/                  命令行脚本与发布打包
docs/                   文档
release/<版本>/         可下载的 APK / HEX / manifest.json
archive/                原厂例程、旧 App、旧驱动
```

## 固件

```
# Keil GUI：打开 firmware/Mecanum-Car/MDK-ARM/Mecanum-Car.uvprojx，F7
# 无头编译：
powershell -Command "Start-Process 'D:\keil5\Core\UV4\UV4.exe' -ArgumentList '-b','firmware\Mecanum-Car\MDK-ARM\Mecanum-Car.uvprojx','-j0','-o','build.log' -Wait"
```

- exit=0 才算成功，编译日志里搜 `Program Size` 与 `0 Error(s)`。
- 关键开关全在 `Core/Inc/rm_config.h`：`RM_GIMBAL_MODE`（1=PWM / 2=总线）、`RM_ENABLE_VISION`、`RM_ENABLE_VBAT`、`RM_ENABLE_REFEREE`、各轴限幅与斜坡。
- 改引脚前先读该文件顶部的硬件说明块，`PB10`/`PB11`/`PA15` 三个脚互相牵制。

## 主机测试

```
powershell -ExecutionPolicy Bypass -File tests\check.ps1
```

四组 C 仿真（`gcc -std=c99 -Wall -Wextra -Werror -DRM_HOST_TEST`）：

| 组 | 覆盖 |
|---|---|
| chassis | 麦轮逆解符号、云台系跟随旋转、摇杆死区、斜坡、超限归一化 |
| vision | 帧解析、丢目标超时、瞄准输出 |
| servo_bus | 角度→脉宽、限位、斜坡、`#001P1500T200!` 总线帧 |
| shooter_pwm | 单发/三连发、冷却、最长通电、占空比 |

再加一组 Android 侧回放（`tests/android/CapturedReplyReplay.java`，需 JDK）。全绿输出 `All host checks passed.`；`gcc` 不在 PATH 时用 `-Compiler` 指定（本机 TDM-GCC 在 `D:\Dev-Cpp\TDM-GCC-64\bin`）。

## 手机 App

```
powershell -ExecutionPolicy Bypass -File android\build.ps1
# 产物：android\build\RM-Car-Remote.apk
```

无 Gradle/Android Studio 依赖：`javac --release 11` → `d8` → `aapt2 link` → 注入 `classes.dex` → `zipalign` → `apksigner`（debug keystore）。默认工具链 `C:\AndroidBuild\{jdk-17.0.20.1+1,sdk}`，可用 `-Jdk/-Sdk/-Bt/-Api/-OutApk` 覆盖。

改版本号：`android/AndroidManifest.xml` 的 `versionCode`/`versionName`/`label`。注意该文件用单引号，正则替换要写 `android:versionCode='\d+'`，双引号会静默改不动。

## 出发布包

```
powershell -ExecutionPolicy Bypass -File tools\build-final.ps1
```

依次做：`tests\check.ps1` → Keil 编译 → `android\build.ps1` → 读 manifest 的版本与名称 → 建 `release\<版本>\`，放入 `<label>.apk`、`Mecanum-Car.hex`、发布说明（`docs\release-<版本>.md` 复制为 `README.md`）、`manifest.json`（含每个文件的 SHA-256）。

## 桌面端

`desktop/remote/` 是 WinForms 工程（`RMRemote.csproj`），需要 .NET Framework；日常调车用手机或 `tools\pc_remote.ps1` 就够。

## 脚本

| 脚本 | 用途 |
|---|---|
| `tools\rm_send.ps1` | 串口发一条文本指令并打印回包 |
| `tools\rm_remote.py` | A5 5A 二进制帧构造/解析、`--selftest` |
| `tools\pc_remote.ps1` | 电脑键盘开车（`-Probe` 找串口、`-Dry` 演练） |
| `tools\build-final.ps1` | 出发布包 |
| `tools\gh_push.ps1`、`tools\gh_tunnel.py` | 本机 hosts 屏蔽 GitHub 时的推送（隧道 + token） |

PowerShell 脚本必须存成 **UTF-8 with BOM**，否则 Windows PowerShell 5.1 按 GBK 解析中文注释直接 ParserError。