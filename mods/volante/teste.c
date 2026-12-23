/* Teste do volante sem volante: o winmm é de mentira, e o XInput deste .exe é trocado como o do port. */
#include <windows.h>
#include <mmsystem.h>
static JOYINFOEX g_fake[2];
static BOOL g_plugged = TRUE;
static UINT FakeNum(void) { return 16; }
static MMRESULT FakeCaps(UINT_PTR i, JOYCAPSW *c, UINT size) {
    ZeroMemory(c, size);
    if (i > 1) return JOYERR_UNPLUGGED;
    c->wMid = i ? 0x1234 : 0x046D; c->wPid = i ? 0x5678 : 0xC24F;
    return JOYERR_NOERROR;
}
static MMRESULT FakePos(UINT i, JOYINFOEX *o) { if (i > 1 || !g_plugged) return JOYERR_UNPLUGGED; *o = g_fake[i]; return JOYERR_NOERROR; }
#define VOLANTE_POS FakePos
#define VOLANTE_CAPS FakeCaps
#define VOLANTE_NUM FakeNum
#define VOLANTE_TESTE
#include "rafa_volante.c"

static int g_bad;
#define CHECK(x) do { if (!(x)) { printf("FALHOU linha %d: %s\n", __LINE__, #x); g_bad++; } } while (0)

int main(void) {
    const char *cfg = "dev=046D:C24F;ped=1234:5678;s=0,0,32768,65535;g=0.1,65535,0;b=1.2,0,65535;btn=1000:0.0,2000:1.3;tg=0.8;sens=100;dz=20;ffb=0";
    Config bad;
    CHECK(!ParseConfig("", &bad) && !ParseConfig("dev=046D:C24F", &bad) && !ParseConfig("dev=1:2;s=9,0,1,2", &bad));
    /* volante invertido (esquerda = valor maior) */
    Config inv;
    CHECK(ParseConfig("dev=1:2;s=0,65535,32768,0;dz=0", &inv) && Steer(&inv, 65535) == -1 && Steer(&inv, 0) == 1 && Steer(&inv, 32768) == 0);
    CHECK(ParseConfig("dev=1:2;s=0,0,32768,65535;dz=0;sens=200", &inv) && Steer(&inv, 49152) > 0.99);

    g_fake[0].dwXpos = 32768; g_fake[0].dwYpos = 65535; g_fake[0].dwPOV = g_fake[1].dwPOV = JOY_POVCENTERED;
    SetEnvironmentVariableA("LAUNCHERDORAFA_VOLANTE", cfg);
    XINPUT_STATE s;
    XInputGetState(1, &s);                /* importa os dois, como o port */
    XINPUT_VIBRATION v = {0, 0};
    XInputSetState(1, &v);
    CHECK(rafa_volante_ligar(NULL) == 0);
    Sleep(400);
    CHECK(XInputGetState(0, &s) == 0 && s.Gamepad.bRightTrigger == 0 && s.Gamepad.bLeftTrigger == 0);
    DWORD packet = s.dwPacketNumber;
    g_fake[0].dwXpos = 65535; g_fake[0].dwYpos = 0; g_fake[1].dwZpos = 65535; g_fake[0].dwButtons = 1; g_fake[1].dwButtons = 8; g_fake[0].dwPOV = 0;
    Sleep(100);
    CHECK(XInputGetState(0, &s) == 0 && s.Gamepad.sThumbLX == 32767 && s.Gamepad.bRightTrigger == 255 && s.Gamepad.bLeftTrigger == 255);
    CHECK((s.Gamepad.wButtons & (XINPUT_GAMEPAD_A | XINPUT_GAMEPAD_B | XINPUT_GAMEPAD_DPAD_UP)) == (XINPUT_GAMEPAD_A | XINPUT_GAMEPAD_B | XINPUT_GAMEPAD_DPAD_UP) && s.dwPacketNumber != packet);
    g_fake[0].dwXpos = 33500;             /* um grau: já passa da zona morta do jogo */
    Sleep(100);
    CHECK(XInputGetState(0, &s) == 0 && s.Gamepad.sThumbLX > 6500 && s.Gamepad.sThumbLX < 8000);
    g_fake[0].dwXpos = 65535; g_fake[0].dwButtons = 1u << 8; Sleep(100); g_fake[0].dwButtons = 0; Sleep(100); /* a pé */
    CHECK(XInputGetState(0, &s) == 0 && abs(s.Gamepad.sThumbLX) < 32767 && s.Gamepad.bRightTrigger < 255);
    v.wLeftMotorSpeed = 30000;
    CHECK(XInputSetState(0, &v) == 0 && g_rumble == 30000);
    g_plugged = FALSE;                    /* tirou da tomada: volta a ser o XInput de verdade */
    Sleep(100);
    CHECK(!g_on);
    g_plugged = TRUE;                     /* ligou de novo no meio do jogo */
    Sleep(3600);
    CHECK(g_on);
    XINPUT_GAMEPAD a = {0}, w = {0};
    a.sThumbLX = -20000; w.sThumbLX = 5000; a.wButtons = 1; w.wButtons = 2; w.bLeftTrigger = 9;
    a = Merge(a, w);
    CHECK(a.sThumbLX == -20000 && a.wButtons == 3 && a.bLeftTrigger == 9);
    printf(g_bad ? "%d falha(s)\n" : "volante: ok\n", g_bad);
    return g_bad != 0;
}
