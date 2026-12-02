# 版本记录

## 5.0 · 2026-12-03

- 工程按职责重排为 firmware / android / desktop / tests / tools / docs / release / archive。
- 新增 	ests\check.ps1（4 组 C 仿真 + Android 回放）与 	ools\build-final.ps1（自检→固件→APK→release/<版本>/+哈希）。
- 固件裁掉未使用的 CMSIS 组件，工程文件不变，仍 0 Error 0 Warning，Code=20320。
- 原厂云台套件只保留 User 源码与手册；旧 App、旧驱动移入 archive/。
- 文档补齐 getting-started / hardware / development / protocol 四篇入口。

## 3.8 · 2026-11-05

- 按实价与 PCB Gerber 复核硬件表；云台改总线舵机（RM_GIMBAL_MODE=2，USART3 PB10）。
- 右后方向 IN1 改 PA15（飞线），PB11 保留 IN2；视觉模块方案停用。
- 发射三连发、云台斜坡与慢回中、断链 500 ms 保护。

## 更早

3.0~3.6 的逐版变更见 git 历史与 docs/修订与验收记录.md。