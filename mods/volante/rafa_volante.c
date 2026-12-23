/*
 * Volante do Launcher do Rafa (rafa_volante.dll): o volante e os pedais entram no jogo como o controle 1, sem driver.
 *
 * O Carregador do Rafa (d3dcompiler_47.dll, ao lado do .exe do port) carrega esta DLL quando o launcher manda a
 * LAUNCHERDORAFA_VOLANTE. Ela troca, na tabela de importações do port, o XInputGetState e o XInputSetState (todos os
 * ports importam os dois do xinput1_4.dll): o controle 1 vira a soma do controle de verdade, se houver, com o volante.
 * O carregador não deixa o port abrir o SDL3.dll nessa partida, para ele ler os controles pelo XInput.
 *
 * O volante é lido pelo winmm (joyGetPosEx), igual ao launcher na hora de configurar. A força (centro e vibração) usa o
 * DirectInput; sem ela, o volante funciona igual.
 *
 * LAUNCHERDORAFA_VOLANTE (Wheel.cs), campos separados por ';':
 *   dev=046D:C24F  ped=0000:0000   o volante e, à parte, os pedais (aparelho 0 e 1)
 *   s=eixo,esquerda,centro,direita   g=aparelho.eixo,solto,fundo   b=aparelho.eixo,solto,fundo
 *   btn=<bits do XInput em hex>:aparelho.botão,...   tg=aparelho.botão (liga e desliga a direção e os pedais, para andar a pé)
 *   sens=100  dz=20  ffb=60   (em %)
 */
#define WIN32_LEAN_AND_MEAN
#define DIRECTINPUT_VERSION 0x0800
#ifndef _CRT_SECURE_NO_WARNINGS
#define _CRT_SECURE_NO_WARNINGS
#endif
#include <windows.h>
#include <mmsystem.h>
#include <xinput.h>
#include <dinput.h>
#include <math.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifndef VOLANTE_POS /* o teste põe um volante de mentira aqui */
#define VOLANTE_POS joyGetPosEx
#define VOLANTE_CAPS joyGetDevCapsW
#define VOLANTE_NUM joyGetNumDevs
#endif

/* ------------------------------------------------------------------ configuração */

typedef struct { int dev, axis; long a, b, c; } Axis;           /* direção: esquerda, centro, direita; pedal: solto, fundo */
typedef struct { WORD bits; int dev, button; } Button;
typedef struct {
    DWORD id[2];                                                /* MAKELONG(vid, pid); 0 = não usa */
    Axis steer, gas, brake;
    Button buttons[24];
    int nbuttons;
    int tgDev, tgButton;
    double sens, dz, ffb;
} Config;

static Config g_cfg;

static BOOL ParseConfig(const char *text, Config *c) {
    char buf[1024];
    if (strlen(text) >= sizeof(buf)) return FALSE;
    strcpy(buf, text);
    memset(c, 0, sizeof(*c));
    c->steer.axis = c->gas.axis = c->brake.axis = -1;
    c->tgButton = -1;
    c->sens = 1.0;
    c->dz = 0.2;
    char *next = buf;
    while (next) {
        char *f = next;
        next = strchr(f, ';');
        if (next) *next++ = 0;
        unsigned v, p;
        int n;
        if (sscanf(f, "dev=%x:%x", &v, &p) == 2) c->id[0] = MAKELONG(v, p);
        else if (sscanf(f, "ped=%x:%x", &v, &p) == 2) c->id[1] = MAKELONG(v, p);
        else if (!strncmp(f, "s=", 2)) sscanf(f + 2, "%d,%ld,%ld,%ld", &c->steer.axis, &c->steer.a, &c->steer.b, &c->steer.c);
        else if (!strncmp(f, "g=", 2)) sscanf(f + 2, "%d.%d,%ld,%ld", &c->gas.dev, &c->gas.axis, &c->gas.a, &c->gas.b);
        else if (!strncmp(f, "b=", 2)) sscanf(f + 2, "%d.%d,%ld,%ld", &c->brake.dev, &c->brake.axis, &c->brake.a, &c->brake.b);
        else if (!strncmp(f, "tg=", 3)) sscanf(f + 3, "%d.%d", &c->tgDev, &c->tgButton);
        else if (sscanf(f, "sens=%d", &n) == 1) c->sens = n / 100.0;
        else if (sscanf(f, "dz=%d", &n) == 1) c->dz = n / 100.0;
        else if (sscanf(f, "ffb=%d", &n) == 1) c->ffb = n / 100.0;
        else if (!strncmp(f, "btn=", 4)) {
            char *b = f + 4;
            while (b && *b && c->nbuttons < 24) {
                Button *o = &c->buttons[c->nbuttons];
                unsigned bits;
                if (sscanf(b, "%x:%d.%d", &bits, &o->dev, &o->button) == 3 && o->dev >= 0 && o->dev < 2 && o->button >= 0 && o->button < 32) {
                    o->bits = (WORD)bits;
                    c->nbuttons++;
                }
                b = strchr(b, ',');
                if (b) b++;
            }
        }
    }
#define BADAXIS(x) ((x).axis < 0 || (x).axis > 5 || (x).dev < 0 || (x).dev > 1)
    if (BADAXIS(c->gas)) c->gas.axis = -1;
    if (BADAXIS(c->brake)) c->brake.axis = -1;
    if (c->tgDev < 0 || c->tgDev > 1 || c->tgButton > 31) c->tgButton = -1;
    if (c->sens < 0.25 || c->sens > 4) c->sens = 1.0;
    if (c->dz < 0 || c->dz > 0.5) c->dz = 0.2;
    if (c->ffb < 0 || c->ffb > 1) c->ffb = 0;
    return c->id[0] && !BADAXIS(c->steer) && c->steer.a != c->steer.b && c->steer.c != c->steer.b;
}

/* ------------------------------------------------------------------ conta: do volante para o controle */

typedef struct { BOOL ok; DWORD axis[6]; DWORD buttons; DWORD pov; } Raw;

static double Steer(const Config *c, long v) {
    double d = (double)(v - c->steer.b), r = (double)(c->steer.c - c->steer.b), l = (double)(c->steer.a - c->steer.b);
    double x = d * r > 0 ? d / r : d * l > 0 ? -d / l : 0;
    x *= c->sens;
    if (x > 1) x = 1;
    if (x < -1) x = -1;
    if (fabs(x) < 0.004) return 0;
    /* o jogo ignora o começo do analógico: o volante já começa depois disso, para responder no primeiro grau */
    return x > 0 ? c->dz + (1 - c->dz) * x : -c->dz + (1 - c->dz) * x;
}

static double Pedal(const Axis *p, const Raw *raw) {
    if (p->axis < 0 || !raw[p->dev].ok || p->a == p->b) return 0;
    double x = (double)((long)raw[p->dev].axis[p->axis] - p->a) / (double)(p->b - p->a);
    return x < 0.03 ? 0 : x > 1 ? 1 : x;
}

static BOOL Down(const Raw *raw, int dev, int button) {
    return button >= 0 && raw[dev].ok && (raw[dev].buttons >> button & 1);
}

/* driving = FALSE: a direção e os pedais ficam parados (a pé), os botões continuam */
static XINPUT_GAMEPAD ToPad(const Config *c, const Raw *raw, BOOL driving) {
    XINPUT_GAMEPAD g;
    memset(&g, 0, sizeof(g));
    if (driving) {
        g.sThumbLX = (SHORT)(Steer(c, (long)raw[0].axis[c->steer.axis]) * 32767);
        g.bRightTrigger = (BYTE)(Pedal(&c->gas, raw) * 255);
        g.bLeftTrigger = (BYTE)(Pedal(&c->brake, raw) * 255);
    }
    for (int i = 0; i < c->nbuttons; i++)
        if (Down(raw, c->buttons[i].dev, c->buttons[i].button)) g.wButtons |= c->buttons[i].bits;
    DWORD pov = raw[0].pov;
    if (pov < 36000) {
        if (pov >= 31500 || pov <= 4500) g.wButtons |= XINPUT_GAMEPAD_DPAD_UP;
        if (pov >= 4500 && pov <= 13500) g.wButtons |= XINPUT_GAMEPAD_DPAD_RIGHT;
        if (pov >= 13500 && pov <= 22500) g.wButtons |= XINPUT_GAMEPAD_DPAD_DOWN;
        if (pov >= 22500 && pov <= 31500) g.wButtons |= XINPUT_GAMEPAD_DPAD_LEFT;
    }
    return g;
}

/* o controle de verdade e o volante juntos: os botões somam, e em cada eixo vale o que estiver mais longe do centro */
static XINPUT_GAMEPAD Merge(XINPUT_GAMEPAD a, XINPUT_GAMEPAD w) {
    a.wButtons |= w.wButtons;
    if (w.bLeftTrigger > a.bLeftTrigger) a.bLeftTrigger = w.bLeftTrigger;
    if (w.bRightTrigger > a.bRightTrigger) a.bRightTrigger = w.bRightTrigger;
    if (abs(w.sThumbLX) > abs(a.sThumbLX)) a.sThumbLX = w.sThumbLX;
    return a;
}

/* ------------------------------------------------------------------ log */

static wchar_t g_logPath[MAX_PATH];

static void Log(const char *fmt, ...) {
    if (!g_logPath[0]) return;
    FILE *f = _wfopen(g_logPath, L"a");
    if (!f) return;
    SYSTEMTIME t;
    GetLocalTime(&t);
    fprintf(f, "%02u:%02u:%02u ", t.wHour, t.wMinute, t.wSecond);
    va_list ap;
    va_start(ap, fmt);
    vfprintf(f, fmt, ap);
    va_end(ap);
    fputc('\n', f);
    fclose(f);
}

/* ------------------------------------------------------------------ XInput do port */

typedef DWORD(WINAPI *GetState_t)(DWORD, XINPUT_STATE *);
typedef DWORD(WINAPI *SetState_t)(DWORD, XINPUT_VIBRATION *);
static GetState_t g_realGet;
static SetState_t g_realSet;
static SRWLOCK g_lock = SRWLOCK_INIT;
static BOOL g_on;                 /* o volante está ligado no PC */
static XINPUT_GAMEPAD g_wheel;
static XINPUT_GAMEPAD g_last;
static DWORD g_packet;
static volatile LONG g_realPad;   /* há um controle de verdade no slot 0 (perguntar a um slot vazio demora) */
static volatile LONG g_rumble;    /* 0 a 65535: o motor mais forte que o jogo pediu */

static DWORD WINAPI HookGetState(DWORD slot, XINPUT_STATE *state) {
    if (slot != 0 || !state) return g_realGet(slot, state);
    AcquireSRWLockShared(&g_lock);
    BOOL on = g_on;
    XINPUT_GAMEPAD wheel = g_wheel;
    ReleaseSRWLockShared(&g_lock);
    if (!on) return g_realGet(slot, state);
    XINPUT_STATE real;
    memset(&real, 0, sizeof(real));
    if (g_realPad && g_realGet(0, &real) != ERROR_SUCCESS) {
        InterlockedExchange(&g_realPad, 0);
        memset(&real, 0, sizeof(real));
    }
    XINPUT_GAMEPAD out = Merge(real.Gamepad, wheel);
    AcquireSRWLockExclusive(&g_lock);
    if (memcmp(&out, &g_last, sizeof(out)) != 0) { g_last = out; g_packet++; }
    state->dwPacketNumber = g_packet;
    ReleaseSRWLockExclusive(&g_lock);
    state->Gamepad = out;
    return ERROR_SUCCESS;
}

static DWORD WINAPI HookSetState(DWORD slot, XINPUT_VIBRATION *v) {
    if (slot != 0 || !v || !g_on) return g_realSet(slot, v);
    InterlockedExchange(&g_rumble, v->wLeftMotorSpeed > v->wRightMotorSpeed ? v->wLeftMotorSpeed : v->wRightMotorSpeed);
    if (g_realPad) g_realSet(slot, v);
    return ERROR_SUCCESS;
}

static int PatchXInput(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    IMAGE_NT_HEADERS64 *nt = (IMAGE_NT_HEADERS64 *)(base + ((IMAGE_DOS_HEADER *)base)->e_lfanew);
    IMAGE_DATA_DIRECTORY dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    if (!dir.VirtualAddress) return 0;
    int patched = 0;
    for (IMAGE_IMPORT_DESCRIPTOR *d = (IMAGE_IMPORT_DESCRIPTOR *)(base + dir.VirtualAddress); d->Name; d++) {
        if (_strnicmp((const char *)(base + d->Name), "xinput", 6) != 0 || !d->OriginalFirstThunk) continue;
        IMAGE_THUNK_DATA64 *names = (IMAGE_THUNK_DATA64 *)(base + d->OriginalFirstThunk);
        IMAGE_THUNK_DATA64 *slots = (IMAGE_THUNK_DATA64 *)(base + d->FirstThunk);
        for (; names->u1.AddressOfData; names++, slots++) {
            const char *name = "";
            WORD ord = 0;
            if (IMAGE_SNAP_BY_ORDINAL64(names->u1.Ordinal)) ord = (WORD)IMAGE_ORDINAL64(names->u1.Ordinal);
            else name = (const char *)((IMAGE_IMPORT_BY_NAME *)(base + names->u1.AddressOfData))->Name;
            BOOL get = ord == 2 || !strcmp(name, "XInputGetState"), set = ord == 3 || !strcmp(name, "XInputSetState");
            if (!get && !set) continue;
            DWORD old;
            if (!VirtualProtect(&slots->u1.Function, sizeof(void *), PAGE_READWRITE, &old)) continue;
            if (get) { g_realGet = (GetState_t)(ULONG_PTR)slots->u1.Function; slots->u1.Function = (ULONG_PTR)HookGetState; }
            else { g_realSet = (SetState_t)(ULONG_PTR)slots->u1.Function; slots->u1.Function = (ULONG_PTR)HookSetState; }
            VirtualProtect(&slots->u1.Function, sizeof(void *), old, &old);
            patched++;
        }
    }
    return patched;
}

/* ------------------------------------------------------------------ leitura do volante */

static int g_joy[2] = {-1, -1};

static int FindJoy(DWORD id) {
    UINT n = VOLANTE_NUM();
    for (UINT i = 0; i < n && i < 16; i++) {
        JOYCAPSW caps;
        JOYINFOEX info;
        memset(&info, 0, sizeof(info));
        info.dwSize = sizeof(info);
        info.dwFlags = JOY_RETURNALL;
        if (VOLANTE_CAPS(i, &caps, sizeof(caps)) == JOYERR_NOERROR && (DWORD)MAKELONG(caps.wMid, caps.wPid) == id
            && VOLANTE_POS(i, &info) == JOYERR_NOERROR)
            return (int)i;
    }
    return -1;
}

static void ReadWheel(Raw *raw) {
    memset(raw, 0, 2 * sizeof(Raw));
    for (int d = 0; d < 2; d++) {
        raw[d].pov = JOY_POVCENTERED;
        if (g_joy[d] < 0) continue;
        JOYINFOEX info;
        memset(&info, 0, sizeof(info));
        info.dwSize = sizeof(info);
        info.dwFlags = JOY_RETURNALL;
        if (VOLANTE_POS((UINT)g_joy[d], &info) != JOYERR_NOERROR) { g_joy[d] = -1; continue; }
        raw[d].ok = TRUE;
        raw[d].axis[0] = info.dwXpos; raw[d].axis[1] = info.dwYpos; raw[d].axis[2] = info.dwZpos;
        raw[d].axis[3] = info.dwRpos; raw[d].axis[4] = info.dwUpos; raw[d].axis[5] = info.dwVpos;
        raw[d].buttons = info.dwButtons;
        raw[d].pov = info.dwPOV;
    }
}

static BOOL g_driving = TRUE, g_tgWas;

static void Publish(const Raw *raw) {
    BOOL tg = Down(raw, g_cfg.tgDev, g_cfg.tgButton);
    if (tg && !g_tgWas) g_driving = !g_driving;
    g_tgWas = tg;
    AcquireSRWLockExclusive(&g_lock);
    g_on = raw[0].ok;
    if (g_on) g_wheel = ToPad(&g_cfg, raw, g_driving);
    ReleaseSRWLockExclusive(&g_lock);
}

static DWORD WINAPI ReadThread(LPVOID unused) {
    (void)unused;
    BOOL was = FALSE;
    ULONGLONG look = 0;
    for (;;) {
        if ((g_joy[0] < 0 || (g_cfg.id[1] && g_joy[1] < 0)) && GetTickCount64() >= look) {
            look = GetTickCount64() + 3000;
            for (int d = 0; d < 2; d++)
                if (g_cfg.id[d] && g_joy[d] < 0) g_joy[d] = FindJoy(g_cfg.id[d]);
        }
        Raw raw[2];
        ReadWheel(raw);
        Publish(raw);
        if (raw[0].ok != was) { was = raw[0].ok; Log(was ? "volante conectado (pedais à parte: %s)" : "volante desconectado", raw[1].ok ? "sim" : "não"); }
        Sleep(was ? 4 : 250);
    }
    return 0;
}

/* há um controle de verdade no slot 0? fora da linha do jogo, porque perguntar a um slot vazio demora */
static DWORD WINAPI RealPadThread(LPVOID unused) {
    (void)unused;
    for (;;) {
        XINPUT_STATE s;
        if (!g_realPad && g_realGet(0, &s) == ERROR_SUCCESS) InterlockedExchange(&g_realPad, 1);
        Sleep(2000);
    }
    return 0;
}

/* ------------------------------------------------------------------ força no volante (DirectInput) */

static IDirectInput8W *g_di;
static IDirectInputDevice8W *g_ffDev;
static GUID g_ffGuid;
static BOOL g_ffFound;

static BOOL CALLBACK OnDevice(const DIDEVICEINSTANCEW *d, void *ctx) {
    (void)ctx;
    if (d->guidProduct.Data1 != g_cfg.id[0]) return DIENUM_CONTINUE;
    g_ffGuid = d->guidInstance;
    g_ffFound = TRUE;
    return DIENUM_STOP;
}

static BOOL CALLBACK OnWindow(HWND w, LPARAM out) {
    DWORD pid = 0;
    RECT r;
    GetWindowThreadProcessId(w, &pid);
    if (pid != GetCurrentProcessId() || !IsWindowVisible(w) || GetWindow(w, GW_OWNER) || !GetClientRect(w, &r) || r.right < 640) return TRUE;
    *(HWND *)out = w;
    return FALSE;
}

static IDirectInputEffect *NewEffect(REFGUID kind, void *params, DWORD size) {
    static DWORD axes[1] = {DIJOFS_X};
    static LONG dirs[1] = {0};
    DIEFFECT e;
    memset(&e, 0, sizeof(e));
    e.dwSize = sizeof(e);
    e.dwFlags = DIEFF_CARTESIAN | DIEFF_OBJECTOFFSETS;
    e.dwDuration = INFINITE;
    e.dwGain = DI_FFNOMINALMAX;
    e.dwTriggerButton = DIEB_NOTRIGGER;
    e.cAxes = 1;
    e.rgdwAxes = axes;
    e.rglDirection = dirs;
    e.cbTypeSpecificParams = size;
    e.lpvTypeSpecificParams = params;
    IDirectInputEffect *fx = NULL;
    return SUCCEEDED(IDirectInputDevice8_CreateEffect(g_ffDev, kind, &e, &fx, NULL)) ? fx : NULL;
}

static DWORD WINAPI ForceThread(LPVOID unused) {
    (void)unused;
    HWND game = NULL;
    while (!game || !g_on) { Sleep(1000); EnumWindows(OnWindow, (LPARAM)&game); }
    if (FAILED(DirectInput8Create(GetModuleHandleW(NULL), DIRECTINPUT_VERSION, &IID_IDirectInput8W, (void **)&g_di, NULL))) { Log("força: sem DirectInput"); return 0; }
    IDirectInput8_EnumDevices(g_di, DI8DEVCLASS_GAMECTRL, OnDevice, NULL, DIEDFL_ATTACHEDONLY | DIEDFL_FORCEFEEDBACK);
    if (!g_ffFound || FAILED(IDirectInput8_CreateDevice(g_di, &g_ffGuid, &g_ffDev, NULL))) { Log("força: este volante não tem (ou o programa dele não está instalado)"); return 0; }
    IDirectInputDevice8_SetDataFormat(g_ffDev, &c_dfDIJoystick2);
    if (FAILED(IDirectInputDevice8_SetCooperativeLevel(g_ffDev, game, DISCL_EXCLUSIVE | DISCL_BACKGROUND))) { Log("força: outro programa está usando o volante"); return 0; }
    DIPROPDWORD center;
    memset(&center, 0, sizeof(center));
    center.diph.dwSize = sizeof(center);
    center.diph.dwHeaderSize = sizeof(center.diph);
    center.diph.dwHow = DIPH_DEVICE;
    center.dwData = DIPROPAUTOCENTER_OFF;
    IDirectInputDevice8_SetProperty(g_ffDev, DIPROP_AUTOCENTER, &center.diph);
    HRESULT hr = IDirectInputDevice8_Acquire(g_ffDev);
    LONG k = (LONG)(g_cfg.ffb * DI_FFNOMINALMAX);
    DICONDITION spring;
    memset(&spring, 0, sizeof(spring));
    spring.lPositiveCoefficient = spring.lNegativeCoefficient = k;
    spring.dwPositiveSaturation = spring.dwNegativeSaturation = (DWORD)k;
    DIPERIODIC shake;
    memset(&shake, 0, sizeof(shake));
    shake.dwPeriod = 40000; /* 25 Hz */
    IDirectInputEffect *fxSpring = NewEffect(&GUID_Spring, &spring, sizeof(spring));
    IDirectInputEffect *fxShake = NewEffect(&GUID_Sine, &shake, sizeof(shake));
    if (fxSpring) IDirectInputEffect_Start(fxSpring, 1, 0);
    if (fxShake) IDirectInputEffect_Start(fxShake, 1, 0);
    Log("força: %s (centro %s, vibração %s)", SUCCEEDED(hr) ? "ligada" : "volante não respondeu", fxSpring ? "sim" : "não", fxShake ? "sim" : "não");
    LONG last = 0;
    for (;;) {
        Sleep(20);
        LONG now = g_rumble;
        HRESULT st = IDirectInputDevice8_Poll(g_ffDev);
        if (st == DIERR_INPUTLOST || st == DIERR_NOTACQUIRED) {
            Sleep(500);
            if (SUCCEEDED(IDirectInputDevice8_Acquire(g_ffDev))) {
                if (fxSpring) IDirectInputEffect_Start(fxSpring, 1, 0);
                if (fxShake) IDirectInputEffect_Start(fxShake, 1, 0);
            }
            continue;
        }
        if (!fxShake || now == last) continue;
        last = now;
        shake.dwMagnitude = (DWORD)(now / 65535.0 * g_cfg.ffb * DI_FFNOMINALMAX * 0.6);
        DIEFFECT e;
        memset(&e, 0, sizeof(e));
        e.dwSize = sizeof(e);
        e.cbTypeSpecificParams = sizeof(shake);
        e.lpvTypeSpecificParams = &shake;
        IDirectInputEffect_SetParameters(fxShake, &e, DIEP_TYPESPECIFICPARAMS);
    }
    return 0;
}

/* ------------------------------------------------------------------ entrada: o carregador chama fora do DllMain */

static void Start(LPTHREAD_START_ROUTINE f) {
    HANDLE t = CreateThread(NULL, 0, f, NULL, 0, NULL);
    if (t) CloseHandle(t);
}

/* log = <jogo>\volante\rafa_volante.log. Devolve 0 = ligado. */
__declspec(dllexport) int __cdecl rafa_volante_ligar(const wchar_t *log) {
    char text[1024];
    if (log && wcslen(log) < MAX_PATH) { wcscpy(g_logPath, log); _wremove(log); }
    DWORD n = GetEnvironmentVariableA("LAUNCHERDORAFA_VOLANTE", text, sizeof(text));
    if (n == 0 || n >= sizeof(text) || !ParseConfig(text, &g_cfg)) { Log("configuração do volante ilegível: jogo sem volante"); return 1; }
    int patched = PatchXInput();
    if (!g_realGet || !g_realSet) { Log("o port não importa o XInput (%d): jogo sem volante", patched); return 2; }
    Log("volante %04X:%04X: XInput do port trocado (%d)", LOWORD(g_cfg.id[0]), HIWORD(g_cfg.id[0]), patched);
    Start(ReadThread);
    Start(RealPadThread);
    if (g_cfg.ffb > 0) Start(ForceThread);
    return 0;
}

#ifndef VOLANTE_TESTE
BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(self);
    return TRUE;
}
#endif
