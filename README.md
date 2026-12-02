# RM步兵战车代码 · 电控固件 + 遥控端

贵州大学 RoboMaster 校内赛步兵小车（PCB1103 底盘）：STM32F103C8T6 开环麦轮底盘 + 总线舵机二维云台 + 水弹发射，手机蓝牙或电脑键盘遥控。

**当前版本：固件 v3.8 · 手机 App 5.0**

## 下载

| 文件 | 说明 |
|---|---|
| [RM步兵战车遥控.apk](release/5.0/RM步兵战车遥控.apk) | 安卓 6.0+，横屏摇杆/方向键 + 云台 + 发射 |
| [Mecanum-Car.hex](release/5.0/Mecanum-Car.hex) | STM32F103C8 主控固件，SWD / FlyMcu 烧录 |
| [manifest.json](release/5.0/manifest.json) | 版本、大小与 SHA-256，核对下载完整性 |
| [5.0 发布说明](release/5.0/README.md) | 本版改了什么、已知限制 |

> APK 与 HEX 必须配套使用：5.0 App 说 5.0 固件的协议；混用旧包会表现为「连上但不动」或「云台无应答」。

## 入口

- 第一次上手：[docs/getting-started.md](docs/getting-started.md)
- 接线与电源：[docs/hardware.md](docs/hardware.md) → [docs/接线总表.md](docs/接线总表.md)
- 改代码/编译/测试/出包：[docs/development.md](docs/development.md)
- 指令与协议：[docs/protocol.md](docs/protocol.md)
- 全部文档：[docs/README.md](docs/README.md)

## 目录

```
firmware/Mecanum-Car/   Keil 工程（HAL，STM32F103C8）
  Core/Src/rm_*.c       app/chassis/motor/servo/shooter/remote/protocol/monitor/pid/crc/vision
  Core/Inc/rm_config.h  所有引脚、限幅、模式开关
android/                手机 App 源码（无 Gradle：javac + d8 + aapt2 + apksigner）
desktop/remote/         Windows WinForms 遥控端
tests/                  check.ps1：4 组 C 仿真 + 1 组 Android 回放
tools/                  rm_send / rm_remote / pc_remote / build-final / gh_push
docs/                   getting-started、hardware、development、protocol + 中文专题
release/5.0/            可下载的 APK、HEX、哈希清单
archive/                原厂云台例程、旧 App、旧驱动（仅供参考，不参与编译）
```

## 硬件一览

| 项目 | 配置 |
|---|---|
| 主控 | STM32F103C8T6，72 MHz，64 KB Flash / 20 KB RAM |
| 底盘 | 60 mm 麦轮，轮序 FL/RL/RR/FR，TIM2 PA0~PA3 PWM，两颗 TB6612FNG |
| 电机 | 310 带编码器，但 A/B 未接入 PCB → **仍是开环占空比控制** |
| 云台 | 总线舵机，USART3 PB10 只发，115200，帧 `#idPpwmTtime!` |
| 遥控 | JDY-31/HC-05 经典蓝牙 SPP，USART1 PA9/PA10，9600 |
| 发射 | PB14，3.3V 高有效外置 MOS |
| 电源 | 单块 2S 7.4V（H2 丝印写了 12V），舵机独立 6V ≥5A BEC |

## 三条命令

```powershell
# 自检（gcc + JDK）
powershell -ExecutionPolicy Bypass -File tests\check.ps1

# 编译固件（无头 Keil）
powershell -Command "Start-Process 'D:\keil5\Core\UV4\UV4.exe' -ArgumentList '-b','firmware\Mecanum-Car\MDK-ARM\Mecanum-Car.uvprojx','-j0','-o','build.log' -Wait"

# 出发布包（自检 + 固件 + APK + release/<版本>/）
powershell -ExecutionPolicy Bypass -File tools\build-final.ps1
```

## 限制（先看清楚再上电）

- 编码器没接进 PCB，**没有速度环**；65% PWM 限幅不是限流保护。
- 电压检测默认关闭；如需启用要自己加 33k/10k 分压。
- 视觉模块方案已停用：USART3 让给总线云台，PB11 被右后方向占用。
- 全部功能在主机仿真与台架上验证，**未做满载实车验收**。首次上电架空车轮，先 `p` 握手再动。

## 许可

见 [LICENSE.md](LICENSE.md)（个人/校内学习用途，商用与转载请联系作者）。