// --== SNIPPING-TOOL LISTENER ==--
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <psapi.h>
#include <string.h>
#include <wchar.h>

// --== VARIABLES ==--
#define NAME L"Snipping-Tool"
#define LISTENER L"Snipping-Tool.Listener"
#define WM_TRAY (WM_APP + 1)
#define TICK_UPDATE 1
#define TICK_HOOK 2
#define TICK_DELAY 3
#define TICK_TRIM 4
#define HOURS_3 (3 * 3600 * 1000)
enum { GO_SNIP, GO_SETTINGS, GO_TEXT, GO_RELOAD, GO_READY, GO_NONE, GO_BUSY, GO_COVER, GO_COLOR, GO_REPEAT };
enum { DO_SNIP = 1, DO_TEXT, DO_COLOR, DO_REPEAT, DO_DELAY, DO_LINE1, DO_FOLDER, DO_SETTINGS, DO_UPDATE, DO_LINE2, DO_EXIT, DO_END };
static const COLORREF INK = RGB(0xb0, 0xe0, 0xff), HIGH = RGB(0xb0, 0xff, 0xe0), BACK = RGB(0x08, 0x0e, 0x16), FRAME = RGB(0x33, 0x38, 0x3d);
static HINSTANCE app;
static HWND window, cover;
static HHOOK hook;
static HFONT font;
static UINT snipMessage, taskbarMessage;
static NOTIFYICONDATAW tray;
static BOOL printScreen, overAdmin;
static BYTE held[256];
static wchar_t update[40], labels[DO_END][48] = { L"", L"SNIP", L"GRAB TEXT", L"PICK COLOR", L"REPEAT LAST AREA", L"SNIP IN 3 SECONDS", L"", L"OPEN FOLDER", L"SETTINGS", L"CHECK FOR UPDATE", L"", L"EXIT" };

// --== SETTINGS ==--
static void Load(void)
{
    wchar_t path[MAX_PATH * 2];
    char text[4096];
    DWORD got = 0;
    printScreen = overAdmin = FALSE;
    if (!GetEnvironmentVariableW(L"LOCALAPPDATA", path, MAX_PATH)) return;
    wcscat(path, L"\\MerrickBro\\Snipping-Tool\\settings.json");
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    ReadFile(f, text, sizeof text - 1, &got, NULL);
    CloseHandle(f);
    text[got] = 0;
    printScreen = strstr(text, "\"PrintScreen\":true") != NULL;
    overAdmin = strstr(text, "\"OverAdmin\":true") != NULL;
}

// --== PROGRAMS ==--
static BOOL Run(wchar_t *line, DWORD *code)
{
    STARTUPINFOW s = { sizeof s };
    PROCESS_INFORMATION p;
    if (!CreateProcessW(NULL, line, NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &s, &p)) return FALSE;
    AllowSetForegroundWindow(p.dwProcessId);
    if (code) { WaitForSingleObject(p.hProcess, 15000); GetExitCodeProcess(p.hProcess, code); }
    CloseHandle(p.hThread);
    CloseHandle(p.hProcess);
    return TRUE;
}

// -= The snip screen, editor and settings live in their own program =-
static void Open(const wchar_t *what)
{
    wchar_t line[MAX_PATH * 2] = L"\"";
    GetModuleFileNameW(NULL, line + 1, MAX_PATH);
    wcscpy(wcsrchr(line, L'\\') + 1, L"Snipping-Tool-Window.exe\" ");
    wcscat(line, what);
    Run(line, NULL);
    SetTimer(window, TICK_TRIM, 5000, NULL);
}

static BOOL IsAdmin(void)
{
    TOKEN_ELEVATION e = { 0 };
    DWORD n;
    HANDLE t;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &t)) return FALSE;
    GetTokenInformation(t, TokenElevation, &e, sizeof e, &n);
    CloseHandle(t);
    return e.TokenIsElevated != 0;
}

static BOOL RunAdminTask(void)
{
    wchar_t line[MAX_PATH * 2] = L"\"";
    DWORD code = 1;
    GetSystemDirectoryW(line + 1, MAX_PATH);
    wcscat(line, L"\\schtasks.exe\" /Run /TN \"MerrickBro Snipping-Tool\"");
    return Run(line, &code) && code == 0;
}

// --== KEYS ==--
static BOOL Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

// -= Unassigned key, keeps the Start menu shut when Win is let go =-
static void Tap(void) { keybd_event(0xE8, 0, 0, 0); keybd_event(0xE8, 0, KEYEVENTF_KEYUP, 0); }

static LRESULT CALLBACK OnKey(int code, WPARAM w, LPARAM l)
{
    if (code != HC_ACTION) return CallNextHookEx(hook, code, w, l);
    DWORD vk = ((KBDLLHOOKSTRUCT *)l)->vkCode & 0xFF;
    if (w == WM_KEYUP || w == WM_SYSKEYUP)
    {
        if (!held[vk]) return CallNextHookEx(hook, code, w, l);
        held[vk] = 0;
        return 1;
    }
    if (held[vk]) return 1;
    if (Down(VK_CONTROL) || Down(VK_MENU)) return CallNextHookEx(hook, code, w, l);
    BOOL win = Down(VK_LWIN) || Down(VK_RWIN), shift = Down(VK_SHIFT);
    if ((win && shift && (vk == 'S' || vk == 'T' || vk == 'C' || vk == 'A')) || (vk == VK_SNAPSHOT && printScreen && !win && !shift))
    {
        held[vk] = 1;
        if (win) Tap();
        PostMessageW(window, snipMessage, vk == 'T' ? GO_TEXT : vk == 'C' ? GO_COLOR : vk == 'A' ? GO_REPEAT : GO_SNIP, 0);
        return 1;
    }
    if (cover && !win && (vk == VK_ESCAPE || (vk >= '1' && vk <= '7')) && IsWindow(cover))
    {
        held[vk] = 1;
        PostMessageW(cover, WM_KEYDOWN, vk, 0);
        return 1;
    }
    return CallNextHookEx(hook, code, w, l);
}

// -= Windows drops a slow hook without saying so, so it is set again every minute =-
static void Hook(void)
{
    HHOOK old = hook;
    hook = SetWindowsHookExW(WH_KEYBOARD_LL, OnKey, app, 0);
    if (old) UnhookWindowsHookEx(old);
}

// --== TRAY ==--
static void AddTray(void)
{
    tray.cbSize = sizeof tray;
    tray.hWnd = window;
    tray.uID = 1;
    tray.uFlags = NIF_ICON | NIF_TIP | NIF_MESSAGE;
    tray.uCallbackMessage = WM_TRAY;
    if (!tray.hIcon) tray.hIcon = (HICON)LoadImageW(app, MAKEINTRESOURCEW(1), IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), 0);
    wcscpy(tray.szTip, NAME);
    Shell_NotifyIconW(NIM_ADD, &tray);
}

static void Say(const wchar_t *text)
{
    tray.uFlags = NIF_INFO;
    wcscpy(tray.szInfoTitle, NAME);
    wcscpy(tray.szInfo, text);
    Shell_NotifyIconW(NIM_MODIFY, &tray);
}

// -= The font is only loaded while the menu is open =-
static void Menu(void)
{
    POINT at;
    DWORD count = 0;
    HRSRC r = FindResourceW(app, MAKEINTRESOURCEW(2), RT_RCDATA);
    HANDLE loaded = r ? AddFontMemResourceEx(LockResource(LoadResource(app, r)), SizeofResource(app, r), NULL, &count) : NULL;
    HDC dc = GetDC(NULL);
    font = CreateFontW(-MulDiv(16, GetDeviceCaps(dc, LOGPIXELSY), 96), 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, L"IBM 3270");
    ReleaseDC(NULL, dc);
    HMENU m = CreatePopupMenu();
    HBRUSH back = CreateSolidBrush(BACK);
    MENUINFO look = { sizeof look, MIM_BACKGROUND };
    look.hbrBack = back;
    SetMenuInfo(m, &look);
    for (UINT i = 1; i < DO_END; i++) AppendMenuW(m, MF_OWNERDRAW | (labels[i][0] ? 0 : MF_SEPARATOR), i, labels[i][0] ? labels[i] : NULL);
    GetCursorPos(&at);
    SetForegroundWindow(window);
    int pick = TrackPopupMenu(m, TPM_RETURNCMD | TPM_RIGHTBUTTON, at.x, at.y, 0, window, NULL);
    PostMessageW(window, WM_NULL, 0, 0);
    DestroyMenu(m);
    DeleteObject(back);
    DeleteObject(font);
    if (loaded) RemoveFontMemResourceEx(loaded);
    if (pick == DO_SNIP) Open(L"--snip");
    else if (pick == DO_TEXT) Open(L"--text");
    else if (pick == DO_COLOR) Open(L"--color");
    else if (pick == DO_REPEAT) Open(L"--repeat");
    else if (pick == DO_DELAY) SetTimer(window, TICK_DELAY, 3000, NULL);
    else if (pick == DO_FOLDER) Open(L"--folder");
    else if (pick == DO_SETTINGS) Open(L"--settings");
    else if (pick == DO_UPDATE) Open(update[0] ? L"--install" : L"--check");
    else if (pick == DO_EXIT) DestroyWindow(window);
    SetTimer(window, TICK_TRIM, 5000, NULL);
}

static void Measure(MEASUREITEMSTRUCT *m)
{
    HDC dc = GetDC(window);
    HGDIOBJ old = SelectObject(dc, font);
    SIZE s = { 0 };
    GetTextExtentPoint32W(dc, labels[m->itemID], (int)wcslen(labels[m->itemID]), &s);
    SelectObject(dc, old);
    ReleaseDC(window, dc);
    m->itemWidth = s.cx + s.cy;
    m->itemHeight = labels[m->itemID][0] ? s.cy * 7 / 4 : 7;
}

static void Draw(DRAWITEMSTRUCT *d)
{
    BOOL on = (d->itemState & ODS_SELECTED) && labels[d->itemID][0];
    HBRUSH b = CreateSolidBrush(on ? FRAME : BACK);
    RECT r = d->rcItem;
    FillRect(d->hDC, &r, b);
    DeleteObject(b);
    if (!labels[d->itemID][0])
    {
        r.top += 3; r.bottom = r.top + 1;
        b = CreateSolidBrush(FRAME);
        FillRect(d->hDC, &r, b);
        DeleteObject(b);
        return;
    }
    HGDIOBJ old = SelectObject(d->hDC, font);
    SetBkMode(d->hDC, TRANSPARENT);
    SetTextColor(d->hDC, on ? HIGH : INK);
    r.left += (r.bottom - r.top) / 2;
    DrawTextW(d->hDC, labels[d->itemID], -1, &r, DT_SINGLELINE | DT_VCENTER);
    SelectObject(d->hDC, old);
}

// --== MESSAGES ==--
static void Go(WPARAM what, LPARAM l)
{
    if (what == GO_SNIP) Open(L"--snip");
    else if (what == GO_TEXT) Open(L"--text");
    else if (what == GO_COLOR) Open(L"--color");
    else if (what == GO_REPEAT) Open(L"--repeat");
    else if (what == GO_SETTINGS) Open(L"--settings");
    else if (what == GO_RELOAD) Load();
    else if (what == GO_BUSY) SetTimer(window, TICK_UPDATE, 5 * 60 * 1000, NULL);
    else if (what == GO_COVER) cover = (HWND)l;
    else if (what == GO_NONE) { update[0] = 0; wcscpy(labels[DO_UPDATE], L"CHECK FOR UPDATE"); }
    else if (what == GO_READY)
    {
        wchar_t version[24], text[80];
        wsprintfW(version, L"%u.%u.%u", (UINT)(l >> 24) & 0xFF, (UINT)(l >> 16) & 0xFF, (UINT)l & 0xFFFF);
        wsprintfW(labels[DO_UPDATE], L"UPDATE TO %s", version);
        if (!wcscmp(version, update)) return;
        wcscpy(update, version);
        wsprintfW(text, L"Version %s is ready to install.", version);
        Say(text);
    }
}

static LRESULT CALLBACK OnMessage(HWND h, UINT m, WPARAM w, LPARAM l)
{
    if (m == snipMessage) { Go(w, l); return 0; }
    if (m == taskbarMessage) { AddTray(); return 0; }
    switch (m)
    {
    case WM_TRAY:
        if (l == WM_LBUTTONUP) Open(L"--snip");
        else if (l == WM_RBUTTONUP) Menu();
        else if (l == NIN_BALLOONUSERCLICK) Open(L"--settings");
        return 0;
    case WM_TIMER:
        if (w == TICK_HOOK) Hook();
        else if (w == TICK_DELAY) { KillTimer(h, w); Open(L"--snip"); }
        else if (w == TICK_UPDATE) { SetTimer(h, w, HOURS_3, NULL); Open(L"--auto"); }
        else if (w == TICK_TRIM) { KillTimer(h, w); EmptyWorkingSet(GetCurrentProcess()); }
        return 0;
    case WM_MEASUREITEM: Measure((MEASUREITEMSTRUCT *)l); return TRUE;
    case WM_DRAWITEM: Draw((DRAWITEMSTRUCT *)l); return TRUE;
    case WM_DESTROY:
        Shell_NotifyIconW(NIM_DELETE, &tray);
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(h, m, w, l);
}

// --== START ==--
int WINAPI wWinMain(HINSTANCE me, HINSTANCE none, PWSTR args, int show)
{
    MSG m;
    WNDCLASSW c = { 0 };
    BOOL settings = wcsstr(args, L"--settings") != NULL;
    app = me;
    snipMessage = RegisterWindowMessageW(L"MerrickBro.Snipping-Tool.Snip");
    taskbarMessage = RegisterWindowMessageW(L"TaskbarCreated");
    HANDLE one = CreateMutexW(NULL, FALSE, L"Local\\MerrickBro.Snipping-Tool");
    DWORD wait = one ? WaitForSingleObject(one, wcsstr(args, L"--again") ? 8000 : 0) : WAIT_TIMEOUT;
    if (wait != WAIT_OBJECT_0 && wait != WAIT_ABANDONED)
    {
        HWND other = FindWindowW(LISTENER, NULL);
        DWORD pid = 0;
        GetWindowThreadProcessId(other, &pid);
        AllowSetForegroundWindow(pid);
        if (other && !wcsstr(args, L"--quiet")) PostMessageW(other, snipMessage, settings ? GO_SETTINGS : GO_SNIP, 0);
        return 0;
    }
    Load();
    if (overAdmin && !IsAdmin())
    {
        ReleaseMutex(one);
        CloseHandle(one);
        if (RunAdminTask()) return 0;
        one = CreateMutexW(NULL, TRUE, L"Local\\MerrickBro.Snipping-Tool");
    }
    c.lpfnWndProc = OnMessage;
    c.hInstance = me;
    c.lpszClassName = LISTENER;
    RegisterClassW(&c);
    window = CreateWindowExW(WS_EX_TOOLWINDOW, LISTENER, LISTENER, WS_POPUP, 0, 0, 0, 0, NULL, NULL, me, NULL);
    ChangeWindowMessageFilterEx(window, snipMessage, MSGFLT_ALLOW, NULL);
    AddTray();
    Hook();
    SetTimer(window, TICK_HOOK, 60000, NULL);
    SetTimer(window, TICK_UPDATE, 15000, NULL);
    SetTimer(window, TICK_TRIM, 3000, NULL);
    if (settings) Open(L"--settings");
    while (GetMessageW(&m, NULL, 0, 0) > 0) { TranslateMessage(&m); DispatchMessageW(&m); }
    return 0;
}
