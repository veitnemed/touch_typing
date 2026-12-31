using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace TouchTypingStudio
{
    // Suppresses input only while the foreground lesson owns it. While paused, the
    // hook only observes release of previously captured keys. The callback stays short,
    // and all engine work runs on the UI queue after the native event has returned.
    internal sealed class LabKeyboardCapture : IDisposable
    {
        private readonly IntPtr window;
        private readonly Dispatcher dispatcher;
        private readonly Dispatcher captureDispatcher;
        private readonly uint layoutThread;
        private readonly Action<int, int, bool, bool, bool, string, IntPtr> receive;
        private readonly bool editorNavigation;
        private readonly Action<string, string> navigationTap;
        private bool capsDown;
        private readonly Hook callback;
        private readonly byte[] keys = new byte[256];
        private readonly HashSet<int> held = new HashSet<int>();
        private readonly HashSet<int> carried = new HashSet<int>();
        private readonly HashSet<int> systemHeld = new HashSet<int>();
        private IntPtr handle;
        // The capture pump owns held, carried and keys. Only invalidate queued
        // deliveries across threads; do not share the mutable keyboard state.
        private bool suppressCarriedRepeats;
        private volatile bool disposed, suspended;
        private volatile int generation;

        internal LabKeyboardCapture(IntPtr window, Dispatcher dispatcher, Action<int, int, bool, bool, bool, string, IntPtr> receive,
            bool editorNavigation = false, Action<string, string> navigationTap = null)
        {
            this.window = window;
            this.dispatcher = dispatcher;
            this.receive = receive;
            this.editorNavigation = editorNavigation;
            this.navigationTap = navigationTap;
            callback = Capture;
            layoutThread = GetCurrentThreadId();
            if (editorNavigation)
                captureDispatcher = StartEditorPump();
            else
            {
                captureDispatcher = dispatcher;
                Install();
            }
        }

        // A Live editor redraw can be busy building a notebook or waiting for
        // its engine. Keep input ordered independently of that work. Only the
        // foreground lesson receives events, on its original WPF dispatcher.
        private Dispatcher StartEditorPump()
        {
            var ready = new TaskCompletionSource<Dispatcher>();
            var worker = new Thread(delegate()
            {
                Dispatcher pump;
                try
                {
                    pump = Dispatcher.CurrentDispatcher;
                    Install();
                }
                catch (Exception error)
                {
                    ready.SetException(error);
                    return;
                }
                ready.SetResult(pump);
                try { Dispatcher.Run(); }
                finally { Remove(); }
            });
            worker.IsBackground = true;
            worker.Name = "Live lesson input";
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return ready.Task.GetAwaiter().GetResult();
        }

        private void RefreshSystemHeld()
        {
            // Windows must see the matching key-up for presses it handled
            // before the lesson started or while another window was active.
            systemHeld.Clear();
            for (int vk = 8; vk < keys.Length; vk++)
                if ((GetAsyncKeyState(vk) & 0x8000) != 0) systemHeld.Add(vk);
        }

        private void Install()
        {
            RefreshSystemHeld();
            handle = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
            if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        private IntPtr Capture(int code, IntPtr message, IntPtr pointer)
        {
            if (code < 0 || disposed)
                return CallNextHookEx(handle, code, message, pointer);
            int kind = message.ToInt32();
            if (kind != 0x100 && kind != 0x101 && kind != 0x104 && kind != 0x105)
                return CallNextHookEx(handle, code, message, pointer);
            bool down = kind == 0x100 || kind == 0x104;
            bool passive = suspended || GetForegroundWindow() != window;
            if (navigationTap != null)
                return NavigationOnly(code, message, pointer, down, passive);
            if (passive && down && !suppressCarriedRepeats) return CallNextHookEx(handle, code, message, pointer);
            var stroke = (Stroke)Marshal.PtrToStructure(pointer, typeof(Stroke));
            int vk = (int)stroke.VirtualKey;
            // Keep hardware Num Lock under the OS's control while practising.
            bool lockKey = vk == 0x90;
            if (lockKey && (!editorNavigation || passive)) return CallNextHookEx(handle, code, message, pointer);
            int scan = (int)stroke.ScanCode;
            bool extended = (stroke.Flags & 1) != 0;
            // A keypad key's virtual key can change with Num Lock while its switch stays down.
            // Async-held keys from before capture are still identified by virtual key.
            int identity = editorNavigation && scan != 0 ? 0x10000 | (extended ? 0x8000 : 0) | scan : vk;
            bool wasCarried = carried.Contains(identity) || systemHeld.Contains(vk);
            if (passive)
            {
                if (down)
                    return wasCarried && GetForegroundWindow() == window ? new IntPtr(1) :
                        CallNextHookEx(handle, code, message, pointer);
                held.Remove(identity);
                carried.Remove(identity);
                systemHeld.Remove(vk);
                return CallNextHookEx(handle, code, message, pointer);
            }
            if (!lockKey && wasCarried)
            {
                if (!down)
                {
                    carried.Remove(identity);
                    if (systemHeld.Remove(vk)) return CallNextHookEx(handle, code, message, pointer);
                }
                return new IntPtr(1);
            }
            // A navigation remapper installed before the lesson is later
            // in the Windows hook chain. Let it replace these strokes before
            // the editor consumes the original letters. Its extended arrow,
            // Home and End events then follow the ordinary editor input path.
            if (!extended && (vk == 0x14 || scan == 0x3a ||
                scan == 0x24 || scan == 0x25 || scan == 0x26 ||
                scan == 0x17 || scan == 0x16 || scan == 0x18))
            {
                IntPtr mapped = CallNextHookEx(handle, code, message, pointer);
                if (mapped != IntPtr.Zero) return mapped;
            }
            bool repeat = down && !held.Add(identity);
            if (!down) held.Remove(identity);
            if (vk < keys.Length) keys[vk] = down ? (byte)0x80 : (byte)0;
            keys[0x10] = (byte)(keys[0xa0] | keys[0xa1]);
            keys[0x11] = (byte)(keys[0xa2] | keys[0xa3]);
            keys[0x12] = (byte)(keys[0xa4] | keys[0xa5]);
            string text = "";
            // The lesson window and the pump may have different input languages.
            IntPtr inputLayout = GetKeyboardLayout(layoutThread);
            if (down)
            {
                var output = new StringBuilder(8);
                int count = ToUnicodeEx(stroke.VirtualKey, stroke.ScanCode, keys, output, output.Capacity, 4, inputLayout);
                if (count > 0 && count <= output.Length) text = output.ToString(0, count);
            }
            int receivedIn = generation;
            dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (!disposed && !suspended && receivedIn == generation && GetForegroundWindow() == window) receive(vk, scan, extended, down, repeat, text, inputLayout);
            }));
            // The selection lesson receives the change to clear its notice, while
            // Windows must still toggle the actual keypad mode.
            return lockKey ? CallNextHookEx(handle, code, message, pointer) : new IntPtr(1);
        }

        // In the document exercise letters still go through normal text composition.
        // Only handle Caps and its six positions, and only in our foreground window.
        private IntPtr NavigationOnly(int code, IntPtr message, IntPtr pointer, bool down, bool passive)
        {
            if (passive)
            {
                capsDown = false;
                held.Clear();
                return CallNextHookEx(handle, code, message, pointer);
            }
            int scan = Marshal.ReadInt32(pointer, 4);
            if (scan == 0x3a || Marshal.ReadInt32(pointer) == 0x14)
            {
                // Respect an existing system remapper. Its arrows arrive via WPF.
                IntPtr mapped = CallNextHookEx(handle, code, message, pointer);
                capsDown = down && mapped == IntPtr.Zero;
                return new IntPtr(1);
            }
            if ((capsDown || held.Count != 0) && (Marshal.ReadInt32(pointer, 8) & 1) == 0)
            {
                string key = scan == 0x24 ? "Left" : scan == 0x25 ? "Down" : scan == 0x26 ? "Right" :
                    scan == 0x17 ? "Up" : scan == 0x16 ? "Home" : scan == 0x18 ? "End" : null;
                if (key != null && (held.Contains(scan) || (capsDown && down)))
                {
                    if (!down) held.Remove(scan);
                    else if (held.Add(scan))
                    {
                        int current = generation;
                        // A fast Shift release can reach WPF before this queued Caps tap.
                        string shift = (GetAsyncKeyState(0xa0) & 0x8000) != 0 ? "LShift" :
                            (GetAsyncKeyState(0xa1) & 0x8000) != 0 ? "RShift" : null;
                        dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                        {
                            if (!disposed && !suspended && current == generation && GetForegroundWindow() == window)
                                navigationTap(key, shift);
                        }));
                    }
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(handle, code, message, pointer);
        }

        internal void Suspend(bool suppressRepeats = false)
        {
            if (suspended || disposed) return;
            if (!captureDispatcher.CheckAccess())
            {
                captureDispatcher.Invoke(DispatcherPriority.Send, new Action(() => Suspend(suppressRepeats)));
                return;
            }
            suspended = true;
            capsDown = false;
            suppressCarriedRepeats = suppressRepeats;
            generation++;
            carried.UnionWith(held);
            held.Clear();
            Array.Clear(keys, 0, keys.Length);
        }

        internal void Resume()
        {
            if (!suspended || disposed) return;
            if (!captureDispatcher.CheckAccess())
            {
                captureDispatcher.Invoke(DispatcherPriority.Send, new Action(Resume));
                return;
            }
            // Preserve suppressed keys in carried until their own release.
            RefreshSystemHeld();
            suppressCarriedRepeats = false;
            suspended = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (captureDispatcher == dispatcher) Remove();
            else captureDispatcher.Invoke(DispatcherPriority.Send, new Action(delegate
            {
                Remove();
                captureDispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            }));
        }

        private void Remove()
        {
            if (handle != IntPtr.Zero) UnhookWindowsHookEx(handle);
            handle = IntPtr.Zero;
            held.Clear();
            carried.Clear();
            systemHeld.Clear();
        }

        private delegate IntPtr Hook(int code, IntPtr message, IntPtr pointer);
        [StructLayout(LayoutKind.Sequential)]
        private struct Stroke
        {
            public uint VirtualKey, ScanCode, Flags, Time;
            public UIntPtr Extra;
        }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int kind, Hook callback, IntPtr module, uint thread);
        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr pointer);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int ToUnicodeEx(uint key, uint scan, byte[] state, StringBuilder output, int capacity, uint flags, IntPtr layout);
    }
}
