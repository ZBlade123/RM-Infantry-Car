# 发布 5.0 · 2026-12-03

本版把工程按「固件 + 手机 App + 桌面端 + 测试 + 发布包」重排，并给出可直接下载的烧录/安装文件。**固件行为与 v3.8 一致**，改动集中在组织方式、文档与打包流程。

## 下载

| 文件 | 用于 |
|---|---|
| `RM步兵战车遥控.apk` | 安卓手机，Android 6.0+，包名 `com.rm.car`，版本 5.0（构建号 5） |
| `Mecanum-Car.hex` | STM32F103C8 主控，Keil 编译产物，SWD 烧录或 FlyMcu |
| `manifest.json` | 版本、大小与 SHA-256，用于核对下载是否完整 |

## 硬件前提

PCB1103 底盘板 + 2S LiPo + 4×310 编码器电机 + 60 mm 麦轮 + 总线舵机二维云台（PB10）+ PB14 发射。云台若用普通 PWM 舵机，需要把 `rm_config.h` 的 `RM_GIMBAL_MODE` 改成 1 并重新编译。

## 这一版做了什么

- 目录按职责重排：`firmware/` `android/` `desktop/` `tests/` `tools/` `docs/` `release/` `archive/`。
- 新增一键自检 `tests/check.ps1`（4 组 C 仿真 + 1 组 Android 回放）。
- 新增发布打包 `tools/build-final.ps1`：自检 → Keil 编译 → 打 APK → 生成 `release/<版本>/` 与哈希清单。
- 固件裁掉未使用的 CMSIS 组件（DSP/NN/RTOS/Core_A），工程文件不变，编译仍为 `0 Error / 0 Warning`，`Code=20320 RO=644 RW=188 ZI=2180`。
- 原厂云台套件只保留 User 源码与手册（`archive/gimbal-kit/`），旧 App 与旧驱动移入 `archive/`。
- 文档补齐 `getting-started` / `hardware` / `development` / `protocol` 四篇入口，中文专题篇目保留。

## 已知限制

- 仍是开环占空比控制：编码器 A/B 未接到 PCB，速度环没闭合。
- 电压检测（`RM_ENABLE_VBAT`）默认关闭，需要自行加分压网络。
- 视觉模块（`RM_ENABLE_VISION`）出厂关闭，USART3 已让给总线云台，PB11 又是右后方向脚。
- 上表所有功能均在台架与主机仿真验证，**未做满载实车验收**；首次上电务必架空。