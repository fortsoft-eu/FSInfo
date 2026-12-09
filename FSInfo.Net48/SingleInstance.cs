/**
 * This is open-source software licensed under the terms of the MIT License.
 *
 * Copyright (c) 2009-2026 Petr Červinka - FortSoft <cervinka@fortsoft.eu>
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
 **
 * Last modified for version 2.0.0.0
 */

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FortSoft.Tools {

    /// <summary>
    /// Limits an application identity to one running instance and activates its existing window.
    /// </summary>
    public static class SingleInstance {

        /// <summary>
        /// Creates the main form after the primary instance has acquired its lock.
        /// </summary>
        public delegate Form FormFactory();

        /// <summary>
        /// Maximum wait in milliseconds for the primary process to create an activation endpoint.
        /// </summary>
        private const int StartupTimeout = 5000;

        /// <summary>
        /// Native error code for an activation window that disappeared before posting.
        /// </summary>
        private const int InvalidWindowHandle = 1400;

        /// <summary>
        /// Native command for restoring a minimized window.
        /// </summary>
        private const int RestoreWindow = 9;

        /// <summary>
        /// Native request to locate an enabled popup owned by a window.
        /// </summary>
        private const uint EnabledPopup = 6;

        /// <summary>
        /// Special native parent handle for message-only windows.
        /// </summary>
        private static readonly IntPtr MessageOnlyWindow = new IntPtr(-3);

        /// <summary>
        /// Process-wide guard against entering the single-instance loop twice.
        /// </summary>
        private static int running;

        /// <summary>
        /// Receives instance activation requests and forwards them to the main form.
        /// </summary>
        private sealed class ActivationWindow : NativeWindow, IDisposable {

            /// <summary>
            /// Registered message identifying a request to bring the running instance forward.
            /// </summary>
            private readonly uint activationMessage;

            /// <summary>
            /// Main form owned by the primary instance's UI thread.
            /// </summary>
            private Form mainForm;

            /// <summary>
            /// Indicates that the main form has appeared and can be activated.
            /// </summary>
            private bool shown;

            /// <summary>
            /// Records an activation request received before the form appeared.
            /// </summary>
            private bool pending;

            /// <summary>
            /// Receives instance activation requests and forwards them to the main form.
            /// </summary>
            internal ActivationWindow(string name, uint message) {
                activationMessage = message;
                CreateParams parameters = new CreateParams();
                parameters.Caption = name;
                parameters.Parent = MessageOnlyWindow;
                parameters.ExStyle = 0x08000000;
                CreateHandle(parameters);
            }

            /// <summary>
            /// Connects the activation window to the main form.
            /// </summary>
            internal void Attach(Form form) {
                mainForm = form;
                mainForm.Shown += new EventHandler(OnShown);
            }

            /// <summary>
            /// Processes any activation request received before the main form was shown.
            /// </summary>
            private void OnShown(object sender, EventArgs e) {
                shown = true;
                if (pending) {
                    pending = false;
                    ActivateExisting();
                }
            }

            /// <summary>
            /// Restores the main window if necessary and activates its visible enabled window.
            /// </summary>
            private void ActivateExisting() {
                if (mainForm.IsDisposed || mainForm.Disposing) {
                    return;
                }
                IntPtr window = mainForm.Handle;
                if (IsIconic(window)) {
                    ShowWindow(window, RestoreWindow);
                } else if (!mainForm.Visible) {
                    mainForm.Show();
                }
                window = GetActivationWindow(window);
                if (window != IntPtr.Zero && IsWindowEnabled(window) && IsWindowVisible(window)) {
                    if (!SetForegroundWindow(window)) {
                        Trace.TraceWarning(
                            "SingleInstance could not bring the existing window to the foreground.");
                    }
                }
            }

            /// <summary>
            /// Handles the registered activation message and defers it until the form is ready.
            /// </summary>
            protected override void WndProc(ref Message message) {
                if (message.Msg == activationMessage) {
                    if (shown) {
                        ActivateExisting();
                    } else {
                        pending = true;
                    }
                    message.Result = new IntPtr(1);
                    return;
                }
                base.WndProc(ref message);
            }

            /// <summary>
            /// Detaches the main form and destroys the activation window.
            /// </summary>
            public void Dispose() {
                if (mainForm != null) {
                    mainForm.Shown -= new EventHandler(OnShown);
                    mainForm = null;
                }
                DestroyHandle();
            }
        }

        /// <summary>
        /// Registers a message name and returns its system-wide message identifier.
        /// </summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint RegisterWindowMessageW(string message);

        /// <summary>
        /// Finds a native child window that matches the requested class or name.
        /// </summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className,
                string name);

        /// <summary>
        /// Gets the thread and process identifiers associated with a native window.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        /// <summary>
        /// Allows the specified process to request foreground activation.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(uint process);

        /// <summary>
        /// Queues a native message without waiting for the destination window to handle it.
        /// </summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Reports whether the native window is minimized.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr window);

        /// <summary>
        /// Reports whether the native window is visible.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr window);

        /// <summary>
        /// Reports whether the native window accepts input.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowEnabled(IntPtr window);

        /// <summary>
        /// Changes a native window's visibility or display state.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr window, int command);

        /// <summary>
        /// Requests foreground activation of a native window.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);

        /// <summary>
        /// Finds the most recently active popup owned by the specified window.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetLastActivePopup(IntPtr window);

        /// <summary>
        /// Finds a window related to the specified native window.
        /// </summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetWindow(IntPtr window, uint command);

        /// <summary>
        /// Runs one application instance per user and Windows session, using company and product identity.
        /// The main form is created only by the primary instance and is disposed when its message loop ends.
        /// </summary>
        public static void Run(FormFactory createForm) {
            Run(GetDefaultIdentity(), createForm);
        }

        /// <summary>
        /// Asks the running primary instance of the application to activate its window.
        /// </summary>
        public static bool TryActivate() {
            return TryActivate(GetDefaultIdentity());
        }

        /// <summary>
        /// Sends an activation request to the running instance for the specified identity.
        /// Returns whether the request was delivered to its message queue.
        /// </summary>
        public static bool TryActivate(string identity) {
            string name = GetIdentityName(identity);
            return TryNotify(name, RegisterActivationMessage(name));
        }

        /// <summary>
        /// Runs a primary instance or asks the existing instance to restore and activate its current window.
        /// Call on the application's STA thread with a stable identity independent of window captions.
        /// </summary>
        public static void Run(string identity, FormFactory createForm) {
            if (createForm == null) {
                throw new ArgumentNullException("createForm");
            }
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA || Application.MessageLoop) {
                throw new InvalidOperationException(
                    "SingleInstance.Run requires an STA application entry thread.");
            }
            if (Interlocked.CompareExchange(ref running, 1, 0) != 0) {
                throw new InvalidOperationException("SingleInstance.Run is already running in this process.");
            }
            try {
                string name = GetIdentityName(identity);
                uint message = RegisterActivationMessage(name);
                using (Mutex mutex = new Mutex(false, "Local\\" + name)) {
                    if (!AcquireOrActivate(mutex, name, message)) {
                        return;
                    }
                    try {
                        using (ActivationWindow activation = new ActivationWindow(name, message)) {
                            using (Form form = createForm()) {
                                if (form == null) {
                                    throw new InvalidOperationException(
                                        "The main-form factory returned null.");
                                }
                                activation.Attach(form);
                                Application.Run(form);
                            }
                        }
                    } finally {
                        mutex.ReleaseMutex();
                    }
                }
            } finally {
                Interlocked.Exchange(ref running, 0);
            }
        }

        /// <summary>
        /// Combines the application's company name and product name.
        /// </summary>
        private static string GetDefaultIdentity() {
            return Application.CompanyName + "." + Application.ProductName;
        }

        /// <summary>
        /// Derives a case-insensitive instance name scoped to the current user.
        /// </summary>
        private static string GetIdentityName(string identity) {
            if (string.IsNullOrEmpty(identity) || identity.Trim().Length == 0) {
                throw new ArgumentException("An application identity is required.", "identity");
            }
            using (WindowsIdentity user = WindowsIdentity.GetCurrent()) {
                byte[] value = Encoding.UTF8.GetBytes(user.User.Value + "|" + identity.ToUpperInvariant());
                using (SHA256 hash = SHA256.Create()) {
                    string identifier = BitConverter.ToString(hash.ComputeHash(value)).Replace("-", "");
                    return "FortSoft.SingleInstance." + identifier;
                }
            }
        }

        /// <summary>
        /// Registers the activation message associated with the instance name.
        /// </summary>
        private static uint RegisterActivationMessage(string name) {
            uint message = RegisterWindowMessageW(name + ".Activate");
            if (message == 0) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Registering instance activation failed.");
            }
            return message;
        }

        /// <summary>
        /// Attempts to acquire the instance mutex and recovers it when its owner terminated.
        /// </summary>
        /// <param name="mutex">The mutex that guards this application identity.</param>
        /// <returns>True when the current thread holds the mutex.</returns>
        private static bool TryAcquire(Mutex mutex) {
            try {
                return mutex.WaitOne(0, false);
            } catch (AbandonedMutexException exception) {
                Trace.TraceWarning("SingleInstance recovered the previous instance's abandoned mutex: "
                    + exception);
                return true;
            }
        }

        /// <summary>
        /// Follows the active popup chain to find the window that should receive focus.
        /// </summary>
        private static IntPtr GetActivationWindow(IntPtr current) {
            while(true) {
                IntPtr popup = GetLastActivePopup(current);
                if (popup == IntPtr.Zero || popup == current || !IsWindowVisible(popup)) {
                    if (IsWindowEnabled(current)) {
                        return current;
                    }
                    popup = GetWindow(current, EnabledPopup);
                    if (popup == IntPtr.Zero || popup == current || !IsWindowVisible(popup)) {
                        return current;
                    }
                }
                current = popup;
            }
        }

        /// <summary>
        /// Posts an activation request to the existing instance if its message window is available.
        /// </summary>
        private static bool TryNotify(string name, uint message) {
            IntPtr window = FindWindowExW(MessageOnlyWindow, IntPtr.Zero, null, name);
            uint process;
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out process) == 0) {
                return false;
            }
            if (!AllowSetForegroundWindow(process)) {
                Trace.TraceWarning("SingleInstance could not grant foreground permission: "
                    + new Win32Exception(Marshal.GetLastWin32Error()));
            }
            if (PostMessageW(window, message, IntPtr.Zero, IntPtr.Zero)) {
                return true;
            }
            int error = Marshal.GetLastWin32Error();
            if (error == InvalidWindowHandle) {
                return false;
            }
            throw new Win32Exception(error, "Notifying the existing application instance failed.");
        }

        /// <summary>
        /// Acquires the mutex or delivers an activation request to the existing instance.
        /// </summary>
        /// <param name="mutex">The mutex that guards this application identity.</param>
        /// <param name="name">Name used to locate the existing activation window.</param>
        /// <param name="message">Registered activation message to post.</param>
        /// <returns>
        /// True if the caller acquired the mutex; false after notifying the existing instance.
        /// </returns>
        private static bool AcquireOrActivate(Mutex mutex, string name, uint message) {
            Stopwatch elapsed = Stopwatch.StartNew();
            while(true) {
                if (TryAcquire(mutex)) {
                    return true;
                }
                if (TryNotify(name, message)) {
                    return false;
                }
                if (elapsed.ElapsedMilliseconds >= StartupTimeout) {
                    throw new TimeoutException("Another application instance is starting or shutting down "
                        + "and could not be contacted. Try starting the application again.");
                }
                Thread.Sleep(25);
            }
        }
    }
}
