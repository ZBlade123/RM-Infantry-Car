# 协议与指令

上位机（手机 App / 电脑脚本）→ 主控只有一条链路：USART1（PA9/PA10，9600 8N1）上的 **ASCII 文本行**，行尾 `\r\n` 或 `\n`。主控回包都是可读文本行。

所有文本指令最终被翻译成内部帧（`A5 5A | seq | cmd | len | payload | crc8`），这一层对使用者透明；要直接发二进制帧就用 `tools/rm_remote.py`。

## 单字符（按下即走，松手要发 `x`）

| 指令 | 动作 |
|---|---|
| `w` / `s` | 前进 / 后退（vx ±`RM_LEGACY_SPEED`，默认 400） |
| `a` / `d` | 左移 / 右移（vy ±400） |
| `q` / `e` / `z` / `c` | 四个斜向（vx、vy 各 ±400） |
| `j` / `k` | 原地逆/顺时针自转（wz ±400） |
| `x` | 停车并清目标速度 |
| `g` | 打印云台读数：`gimbal yaw=90.0 pitch=60.0 homing=0 follow=0` |
| `1` / `2` / `3` | 俯仰 30° / 45° / 60° |
| `f` | 三连发（AEG 单发会卡半压缩位，所以默认 3 发） |
| `r` | 单发 |
| `p` | 握手，回 `RM-INFANTRY-CAR` |
| `h` | 打印帮助 |

## 带参数

| 指令 | 含义 |
|---|---|
| `v <vx> <vy> <wz>` | 矢量速度，每轴 -1000~+1000 |
| `y <deg10>` | 偏航角，度×10（0~1800，900 = 中位） |
| `s <deg10>` | 俯仰角，度×10（注意 `s` 单独出现是「后退」） |
| `m <idx> <spd>` | 单轮测试，idx 0~3 = FL/RL/RR/FR |
| `f <n>` | 发射 n 发（1~5） |
| `t <0\|1>` | 遥测开关 |
| `follow <0\|1>` | 云台系驱动：底盘跟着云台朝向走 |
| `aim <0\|1>` | 视觉自动瞄准（`RM_ENABLE_VISION` 打开时才有意义） |
| `id <0~254>` | 广播改总线舵机 ID：发 `#255PID<nnn>!` |
| `#<id>P<pwm>T<ms>!` | 直发总线舵机帧，原样透传到 USART3 |
| `keepalive` | 保活（不改变目标） |
| `cal` | 打印当前标定/限幅 |
| `rf` / `rftest` | 裁判系统（`RM_ENABLE_REFEREE=0` 时不编译） |
| `kb` | 裁判系统键鼠（同上） |

## 回包

- 文本：`OK`、`RM-INFANTRY-CAR`、`gimbal ...`、`busid sent` 等。
- 二进制遥测帧 `cmd=0x07`：18 字节，`p[16..17]` 是 yaw×10，`p[18..19]`（v3.6+ 起）为扩展位，逐字节偏移见 [调试指令.md](调试指令.md)。

## 内部帧格式

```
A5 5A | seq | cmd | len | payload[len] | crc8
```

| cmd | 名称 | payload |
|---|---|---|
| 0x01 | VEL | vx,vy,wz 各 int16 小端（6B） |
| 0x02 | SERVO | 仅 pitch（2B）或 yaw+pitch（4B） |
| 0x03 | FIRE | 发数（1B） |
| 0x04 | PING | — |
| 0x05 | WHEELTEST | idx, spd(2B) |
| 0x06 | FLIP | — |
| 0x07 | TELEM | 遥测载荷 |
| 0x08 | STOP | — |
| 0x09 | CAL | — |
| 0x0A | REF | 裁判系统请求 |

应答：`0x81` 遥测、`0x82` PONG、`0x83` ACK、`0x84` 文本。CRC8 多项式 `0x07`，初值 0，覆盖 seq/cmd/len/payload。

## 安全行为

- 500 ms 收不到任何帧就停车（`RM_LINK_TIMEOUT_MS`）。
- 云台单轴斜坡 `RM_GIMBAL_SLEW_10MS`，回中走 1500 ms 慢速，避免甩头。
- 发射有最长通电与占空比限制，超时强制断电。
- 文本指令逐行解析，一次发多行也可以，但**不要跨行拼接**。