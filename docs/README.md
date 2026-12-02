# 文档索引

## 按角色找

| 你是 | 先看这两篇 |
|---|---|
| 第一次接触这个工程 | [getting-started.md](getting-started.md) → [faq.md](faq.md) |
| 接手接线的队友 | [hardware.md](hardware.md) → [接线总表.md](接线总表.md) → [配件与PCB核对.md](配件与PCB核对.md) |
| 要改固件的人 | [development.md](development.md) → [protocol.md](protocol.md) → [调试指令.md](调试指令.md) |
| 只想装 App 开车 | [../README.md](../README.md) 的 5 分钟路线 → [../android/README.md](../android/README.md) |
| 评审/答辩看设计 | [development.md](development.md) + [release-5.0.md](release-5.0.md) + [修订与验收记录.md](修订与验收记录.md) |

## 核心四篇

| 文档 | 内容 |
|---|---|
| [getting-started.md](getting-started.md) | 接线四件事 → 烧录 → 连手机 → 首次上电检查 → 排障顺序 |
| [hardware.md](hardware.md) | 引脚表、两处必改动板、电源树、6P 针序、上电顺序 |
| [development.md](development.md) | 目录结构、固件构建、四组主机测试、App 构建、出发布包、脚本清单 |
| [protocol.md](protocol.md) | 文本指令全表、内部帧格式、回包与安全行为 |

## 专题

| 文档 | 内容 |
|---|---|
| [faq.md](faq.md) | 常见故障按现象速查：蓝牙、底盘、云台、烧录、App |
| [接线总表.md](接线总表.md) | 当前唯一接线标准：电源树、逐路引脚、改板、6P 核线、上电验收 |
| [引脚与接线.md](引脚与接线.md) | 板级引脚表与飞线、割线说明 |
| [配件与PCB核对.md](配件与PCB核对.md) | 实购数量金额、Gerber 可确认与未确认项 |
| [采购清单.md](采购清单.md) | 实购物料、缺件、规格待核 |
| [电机与编码器.md](电机与编码器.md) | 开环边界与参数条件 |
| [云台套件说明.md](云台套件说明.md) | 总线舵机兼容性、供电、小步标定 |
| [发射机构.md](发射机构.md) | MOS 接法与保护器件 |
| [烧写固件.md](烧写固件.md) | SWD 烧录步骤与常见错误 |
| [调试指令.md](调试指令.md) | 文本指令逐条说明与排障顺序 |
| [电脑操控与图传.md](电脑操控与图传.md) | 用电脑键盘开车、图传注意事项 |
| [视觉模块对接.md](视觉模块对接.md) | 视觉方案为何停用、恢复需要换什么 |
| [新手指南_PowerShell与工具.md](新手指南_PowerShell与工具.md) | 命令行零基础：怎么跑脚本、怎么连车 |
| [修订与验收记录.md](修订与验收记录.md) | 已做过的检查与未完成的实车验收 |
| [比赛规则.md](比赛规则.md) | 校内赛规则原文（尺寸、通讯、装甲板、图传） |
| [release-5.0.md](release-5.0.md) | 当前发布说明（打包时复制为 `release/5.0/README.md`） |

## 归档

`archive/` 里是参考资料，不参与编译：

- `archive/gimbal-kit/` 松甲二维云台原厂例程（只保留 User 源码与手册 PDF）
- `archive/android-drive/` 早期「麦轮驾驶台」实验 App
- `archive/legacy/` 被 `rm_*` 模块取代的旧驱动（bluetooth/car/motor/servo）