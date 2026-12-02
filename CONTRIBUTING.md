# 参与修改

1. 改任何引脚、限幅、模式前先看 irmware/Mecanum-Car/Core/Inc/rm_config.h 顶部说明块。
2. 提交前必须跑通 	ests\check.ps1；改了固件行为就同步补断言。
3. 文档与代码同一次提交：引脚改 docs/hardware.md + docs/接线总表.md，指令改 docs/protocol.md + docs/调试指令.md。
4. 出包用 	ools\build-final.ps1，不要手工往 elease/ 里塞文件。
5. 脚本统一 UTF-8 with BOM；C 代码 4 空格缩进，模块前缀 RM_/m_。