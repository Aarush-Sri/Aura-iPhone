using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DesktopBot
{
    public sealed class GlobalHotkey : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_NOREPEAT = 0x4000;

        private sealed class HotkeyBinding
        {
            public int Modifiers;
            public int VirtualKey;
            public Action OnPressed;
            public Action OnReleased;
            public bool IsHeld;
            public DispatcherTimer ReleaseTimer;
        }

        private readonly Dictionary<int, HotkeyBinding> _bindings = new Dictionary<int, HotkeyBinding>();
        private HwndSource _source;
        private IntPtr _hwnd;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        public void Attach(Window window)
        {
            WindowInteropHelper helper = new WindowInteropHelper(window);
            _hwnd = helper.Handle;
            if (_hwnd != IntPtr.Zero && _source == null)
            {
                _source = HwndSource.FromHwnd(_hwnd);
                if (_source != null)
                {
                    _source.AddHook(WndProc);
                }
            }
        }

        public bool Register(int id, int modifiers, int virtualKey, Action callback)
        {
            return RegisterInternal(id, modifiers, virtualKey, callback, null, false);
        }

        public bool RegisterPushToTalk(int id, int modifiers, int virtualKey, Action onPressed, Action onReleased)
        {
            return RegisterInternal(id, modifiers, virtualKey, onPressed, onReleased, true);
        }

        private bool RegisterInternal(int id, int modifiers, int virtualKey, Action onPressed, Action onReleased, bool noRepeat)
        {
            if (_hwnd == IntPtr.Zero) return false;
            Unregister(id);
            if (virtualKey <= 0 || onPressed == null) return false;

            uint fsMod = (uint)modifiers | (noRepeat ? MOD_NOREPEAT : 0u);
            bool ok = RegisterHotKey(_hwnd, id, fsMod, (uint)virtualKey);
            if (!ok && noRepeat)
            {
                ok = RegisterHotKey(_hwnd, id, (uint)modifiers, (uint)virtualKey);
            }

            if (ok)
            {
                _bindings[id] = new HotkeyBinding
                {
                    Modifiers = modifiers,
                    VirtualKey = virtualKey,
                    OnPressed = onPressed,
                    OnReleased = onReleased,
                    IsHeld = false
                };
                return true;
            }
            return false;
        }

        public void Unregister(int id)
        {
            HotkeyBinding binding;
            if (_bindings.TryGetValue(id, out binding))
            {
                if (binding.ReleaseTimer != null)
                {
                    binding.ReleaseTimer.Stop();
                    binding.ReleaseTimer = null;
                }
                binding.IsHeld = false;
                if (_hwnd != IntPtr.Zero)
                {
                    UnregisterHotKey(_hwnd, id);
                }
                _bindings.Remove(id);
            }
        }

        public void UnregisterAll()
        {
            List<int> ids = new List<int>(_bindings.Keys);
            foreach (int id in ids)
            {
                Unregister(id);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                HotkeyBinding binding;
                if (_bindings.TryGetValue(id, out binding) && binding.OnPressed != null)
                {
                    if (binding.OnReleased != null)
                    {
                        if (binding.IsHeld)
                        {
                            handled = true;
                            return IntPtr.Zero;
                        }
                        binding.IsHeld = true;
                        binding.OnPressed();
                        StartReleaseWatcher(binding);
                    }
                    else
                    {
                        binding.OnPressed();
                    }
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void StartReleaseWatcher(HotkeyBinding binding)
        {
            if (binding.ReleaseTimer != null)
            {
                binding.ReleaseTimer.Stop();
            }

            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(25);
            timer.Tick += delegate
            {
                if (!binding.IsHeld)
                {
                    timer.Stop();
                    return;
                }

                if (!IsHotkeyHeld(binding.Modifiers, binding.VirtualKey))
                {
                    timer.Stop();
                    binding.ReleaseTimer = null;
                    binding.IsHeld = false;
                    if (binding.OnReleased != null)
                    {
                        binding.OnReleased();
                    }
                }
            };
            binding.ReleaseTimer = timer;
            timer.Start();
        }

        public static bool IsHotkeyHeld(int modifiers, int virtualKey)
        {
            if (virtualKey <= 0 || !IsKeyDown(virtualKey)) return false;
            if ((modifiers & 1) != 0 && !IsKeyDown(0x12)) return false; // VK_MENU (Alt)
            if ((modifiers & 2) != 0 && !IsKeyDown(0x11)) return false; // VK_CONTROL
            if ((modifiers & 4) != 0 && !IsKeyDown(0x10)) return false; // VK_SHIFT
            if ((modifiers & 8) != 0 && !(IsKeyDown(0x5B) || IsKeyDown(0x5C))) return false; // VK_LWIN / VK_RWIN
            return true;
        }

        private static bool IsKeyDown(int vKey)
        {
            return (GetAsyncKeyState(vKey) & 0x8000) != 0;
        }

        public static string FormatHotkey(int modifiers, int virtualKey)
        {
            if (virtualKey <= 0) return string.Empty;
            string parts = string.Empty;
            if ((modifiers & 2) != 0) parts += "Ctrl+";
            if ((modifiers & 1) != 0) parts += "Alt+";
            if ((modifiers & 4) != 0) parts += "Shift+";
            if ((modifiers & 8) != 0) parts += "Win+";
            char ch = (char)virtualKey;
            string keyName = (virtualKey == 0x20) ? "Space" : ch.ToString();
            return parts + keyName;
        }

        public void Dispose()
        {
            UnregisterAll();
            if (_source != null)
            {
                _source.RemoveHook(WndProc);
                _source = null;
            }
        }
    }
}
