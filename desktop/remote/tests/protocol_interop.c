#include "rm_protocol.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
static unsigned received;
static void receive(uint8_t cmd, const uint8_t *p, uint8_t len)
{
    static const uint8_t cmds[] = {RM_CMD_VEL, RM_CMD_SERVO, RM_CMD_PING, RM_CMD_TELEM, RM_CMD_STOP};
    if (received >= 5 || cmd != cmds[received]) exit(10);
    if (cmd == RM_CMD_VEL && (len != 6 || Proto_GetI16(p) != 300 || Proto_GetI16(p+2) != -200 || Proto_GetI16(p+4) != -600)) exit(11);
    if (cmd == RM_CMD_SERVO && (len != 4 || Proto_GetI16(p) != 1200 || Proto_GetI16(p+2) != 450)) exit(12);
    if ((cmd == RM_CMD_PING || cmd == RM_CMD_STOP) && len != 0) exit(13);
    if (cmd == RM_CMD_TELEM && (len != 1 || p[0] != 1)) exit(14);
    received++;
}
static void emit(uint8_t cmd, uint8_t *p, uint8_t len)
{
    uint8_t out[38], i, n = Proto_BuildFrame(out, cmd, p, len);
    for (i = 0; i < n; i++) printf("%02X", out[i]);
    puts("");
}
int main(int argc, char **argv)
{
    size_t i; unsigned value; uint8_t pong[7] = {3,8,0,0,0,0,0}, telem[20] = {0};
    if (argc != 2 || strlen(argv[1]) % 2 != 0) return 2;
    Proto_Init(receive);
    for (i = 0; argv[1][i]; i += 2) {
        if (sscanf(argv[1]+i, "%2x", &value) != 1) return 3;
        Proto_ParseByte((uint8_t)value, 100);
    }
    if (received != 5) return 15;
    Proto_PutU32(pong+3, 123456); emit(RM_RSP_PONG, pong, 7);
    Proto_PutU16(telem, 7400); Proto_PutI16(telem+2, 300); Proto_PutI16(telem+4, -200);
    Proto_PutI16(telem+6, -600); Proto_PutI16(telem+8, 450); telem[11] = 0x11;
    Proto_PutU32(telem+12, 123456); Proto_PutI16(telem+16, 1200); emit(RM_RSP_TELEM, telem, 20);
    return 0;
}
