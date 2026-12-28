using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using FoldTab.Native;

namespace FoldTab.Services;

public sealed class AltTabHookService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Win32Interop.LowLevelKeyboardProc _proc;
    private IntPtr _hookId = IntPtr.Zero;
    private bool _disposed;

    public bool IsHookEnabled { get; set; } = true;
    public bool IsSwitcherVisible { get; set; }
    public bool IsTextInputActive { get; set; }

    public event Action<bool>? AltTabPressed;
    public event Action? AltReleased;
    public event Action? EscapePressed;
    public event Action? AltNPressed;
    public event Action<uint, bool>? NavigationKeyPressed;

    public AltTabHookService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _proc = HookCallback;
        InstallHook();
    }

    private void InstallHook()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr moduleHandle = Win32Interop.GetModuleHandle(curModule?.ModuleName);
        _hookId = Win32Interop.SetWindowsHookEx(Win32Interop.WH_KEYBOARD_LL, _proc, moduleHandle, 0);
    }

    public bool IsInstalled => _hookId != IntPtr.Zero;

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && IsHookEnabled)
        {
            int msg = wParam.ToInt32();
            var kb = Marshal.PtrToStructure<Win32Interop.KBDLLHOOKSTRUCT>(lParam);

            bool isKeyDown = msg == Win32Interop.WM_KEYDOWN || msg == Win32Interop.WM_SYSKEYDOWN;
            bool isKeyUp = msg == Win32Interop.WM_KEYUP || msg == Win32Interop.WM_SYSKEYUP;

            if (isKeyDown && kb.vkCode == Win32Interop.VK_TAB)
            {
                bool altDown = (kb.flags & Win32Interop.LLKHF_ALTDOWN) != 0
                               || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_MENU) & 0x8000) != 0;
                bool ctrlDown = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LCONTROL) & 0x8000) != 0
                                || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RCONTROL) & 0x8000) != 0;

                if (altDown && !ctrlDown)
                {
                    bool reverse = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LSHIFT) & 0x8000) != 0
                                   || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RSHIFT) & 0x8000) != 0;

                    _dispatcher.BeginInvoke(() => AltTabPressed?.Invoke(reverse), DispatcherPriority.Send);
                    return new IntPtr(1);
                }
            }
            else if (isKeyDown && kb.vkCode == Win32Interop.VK_N && IsSwitcherVisible && !IsTextInputActive)
            {
                bool altDown = (kb.flags & Win32Interop.LLKHF_ALTDOWN) != 0
                               || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_MENU) & 0x8000) != 0;
                bool ctrlDown = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LCONTROL) & 0x8000) != 0
                                || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RCONTROL) & 0x8000) != 0;

                if (altDown && !ctrlDown)
                {
                    _dispatcher.BeginInvoke(() => AltNPressed?.Invoke(), DispatcherPriority.Send);
                    return new IntPtr(1);
                }
            }
            else if (isKeyDown && kb.vkCode == Win32Interop.VK_ESCAPE && IsSwitcherVisible)
            {
                _dispatcher.BeginInvoke(() => EscapePressed?.Invoke(), DispatcherPriority.Send);
                return new IntPtr(1);
            }
            else if (isKeyDown && IsSwitcherVisible && !IsTextInputActive &&
                     (kb.vkCode == Win32Interop.VK_UP ||
                      kb.vkCode == Win32Interop.VK_DOWN ||
                      kb.vkCode == Win32Interop.VK_LEFT ||
                      kb.vkCode == Win32Interop.VK_RIGHT ||
                      kb.vkCode == Win32Interop.VK_RETURN))
            {
                bool shiftHeld = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LSHIFT) & 0x8000) != 0
                                 || (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RSHIFT) & 0x8000) != 0;
                uint vk = kb.vkCode;
                _dispatcher.BeginInvoke(() => NavigationKeyPressed?.Invoke(vk, shiftHeld), DispatcherPriority.Send);
                return new IntPtr(1);
            }
            else if (isKeyUp && (kb.vkCode == Win32Interop.VK_LMENU || kb.vkCode == Win32Interop.VK_RMENU))
            {
                if (IsSwitcherVisible)
                    _dispatcher.BeginInvoke(() => AltReleased?.Invoke(), DispatcherPriority.Send);
            }
        }

        return Win32Interop.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_hookId != IntPtr.Zero)
        {
            Win32Interop.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }
}
