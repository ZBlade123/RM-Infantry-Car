# RM 步兵战车 · 电控固件与遥控端

一辆能跑、能瞄、能打的水弹步兵小车完整工程：**STM32F103C8T6 麦轮底盘 + 总线舵机二维云台 + 水弹发射 + 手机/电脑遥控**。

固件 v3.8 · 手机 App 5.0 · 硬件 PCB1103 · 代码全部开放在本仓库，可直接下载烧录和安装。

**第一次来？** → [5 分钟路线](#5-分钟路线) ｜ **想直接跑起来？** → [release/5.0](release/5.0/) ｜ **要改代码？** → [docs/development.md](docs/development.md)

---

## 5 分钟路线

1. **下载**：[`RM步兵战车遥控.apk`](release/5.0/RM步兵战车遥控.apk)（安卓 6.0+）+ [`Mecanum-Car.hex`](release/5.0/Mecanum-Car.hex)（主控固件）。
2. **烧录**：SWD 四线接 ST-Link / DAP-Link，用 Keil 或 FlyMcu 烧 hex。烧录时**断开电机、舵机、波箱**。
3. **连手机**：系统设置里配对蓝牙模块（HC-05 / JDY-31，密码 1234）→ 打开 App 选设备 → 发 `p`，收到 `RM-INFANTRY-CAR` 即通。

完整步骤与上电检查单：[docs/getting-started.md](docs/getting-started.md)

## 仓库地图

| 我想… | 去哪儿 |
|---|---|
| 看怎么接线、针序、电源怎么分 | [docs/hardware.md](docs/hardware.md) → [docs/接线总表.md](docs/接线总表.md) |
| 编译固件、跑测试、出发布包 | [docs/development.md](docs/development.md) |
| 知道手机/电脑能发什么指令 | [docs/protocol.md](docs/protocol.md)、[docs/调试指令.md](docs/调试指令.md) |
| 车不动 / 蓝牙连不上 / 云台没反应 | [docs/faq.md](docs/faq.md) → [docs/调试指令.md](docs/调试指令.md) |
| 看采购、PCB 核对、物料清单 | [docs/采购清单.md](docs/采购清单.md)、[docs/配件与PCB核对.md](docs/配件与PCB核对.md) |
| 看比赛规则（尺寸、装甲板、图传限制） | [docs/比赛规则.md](docs/比赛规则.md) |
| 只想要现成固件/APK | [release/5.0](release/5.0/) |

```
firmware/Mecanum-Car/   Keil 工程（HAL）：Core/Src/rm_*.c 业务模块，Core/Inc/rm_config.h 全部引脚与开关
android/                手机 App 源码（无 Gradle：javac + d8 + aapt2 + apksigner），一个 build.ps1 出包
desktop/remote/         Windows WinForms 遥控端（备用）
tests/                  check.ps1：4 组 C 主机仿真 + 1 组 Android 回放
tools/                  rm_send / rm_remote / pc_remote / build-final / gh_push
hardware/pcb/           PCB 工程源文件（嘉立创 EDA .epro，可反查网络与封装）
docs/                   全部文档，入口见 docs/README.md
release/5.0/            可下载的 APK、HEX、manifest.json（含 SHA-256）
archive/                原厂云台例程、旧 App、旧驱动，仅参考，不参与编译
```

## 硬件一览

| 项目 | 配置 |
|---|---|
| 主控 | STM32F103C8T6，72 MHz，64 KB Flash / 20 KB RAM |
| 底盘 | 60 mm 麦轮 ×4，轮序 FL/RL/RR/FR，TIM2 PA0~PA3 PWM，两颗 TB6612FNG |
| 电机 | 310 带编码器，A/B 未接入 PCB → **开环占空比控制，没有速度环** |
| 云台 | 总线舵机 ×2，USART3 PB10 只发，115200，帧 `#idPpwmTtime!` |
| 遥控 | HC-05 / JDY-31 经典蓝牙 SPP，USART1 PA9/PA10，9600 8N1 |
| 发射 | PB14，3.3V 高有效外置 MOS（HW-517） |
| 电源 | 单块 2S 7.4V（H2 丝印写 12V，严禁 3S），舵机独立 6V ≥5A BEC |

## 三条命令

```powershell
# 自检（gcc + JDK）
powershell -ExecutionPolicy Bypass -File tests\check.ps1

# 编译固件（无头 Keil，exit=0 才成功）
powershell -Command "Start-Process 'D:\keil5\Core\UV4\UV4.exe' -ArgumentList '-b','firmware\Mecanum-Car\MDK-ARM\Mecanum-Car.uvprojx','-j0','-o','build.log' -Wait"

# 出发布包（自检 → 固件 → APK → release/<版本>/ + 哈希）
powershell -ExecutionPolicy Bypass -File tools\build-final.ps1
```

## 上车前请先读

- 编码器没接进 PCB，**没有速度环**；65% PWM 限幅不是限流保护。
- 电压检测默认关闭，需要自己加 33k/10k 分压才能用。
- 视觉瞄准方案已停用：USART3 让给总线云台，PB11 被右后方向占用。
- 全部功能在主机仿真与台架上验证，**未做满载实车验收**。首次上电架空车轮，先 `p` 握手再动。

## 文档与版本

- 全部文档索引：[docs/README.md](docs/README.md)
- 版本变更：[CHANGELOG.md](CHANGELOG.md) ｜ 当前发布说明：[docs/release-5.0.md](docs/release-5.0.md)
- 参与修改：[CONTRIBUTING.md](CONTRIBUTING.md) ｜ 许可：[LICENSE.md](LICENSE.md)

## 致谢

底盘与协议方向参考了 RM 社区公开的哨兵/步兵开源工程；云台例程来自松甲科技（`archive/gimbal-kit/`，版权归原厂）；STM32 HAL/CMSIS 来自 ST 官方。