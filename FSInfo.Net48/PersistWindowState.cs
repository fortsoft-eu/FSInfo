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

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Windows.Forms;

namespace FortSoft.Tools {

    /// <summary>
    /// Tracks a form's normal bounds and window state and restores them when the form opens.
    /// </summary>
    public sealed class PersistWindowState : Component {

        /// <summary>
        /// Other opened windows detection options.
        /// </summary>
        public enum WindowDetectionOptions {

            /// <summary>
            /// The default detection method by process file name.
            /// </summary>
            Default,

            /// <summary>
            /// The already opened window will be determined by title comparison.
            /// </summary>
            TitleContains,

            /// <summary>
            /// The already opened window will be determined by title comparison.
            /// </summary>
            TitleStartsWith,

            /// <summary>
            /// The already opened window will be determined by title comparison.
            /// </summary>
            TitleEndsWith,

            /// <summary>
            /// The already opened window will be determined by title comparison.
            /// </summary>
            TitleEquals,

            /// <summary>
            /// No detection of other form instances will be performed. Use this
            /// option only for one instance forms.
            /// </summary>
            NoDetection
        }

        /// <summary>
        /// PersistWindowState saving options.
        /// </summary>
        public enum PersistWindowStateSavingOptions {

            /// <summary>
            /// The state of the parent form will be saved only within the scope
            /// of the running instance of the software application.
            /// </summary>
            None,

            /// <summary>
            /// The state of the parent form will be saved permanently in the
            /// Windows registry.
            /// </summary>
            Registry
        }

        /// <summary>
        /// Registry value suffix for the form's normal location.
        /// </summary>
        private const string LocationValue = "Location";

        /// <summary>
        /// Registry value suffix for the form's normal size.
        /// </summary>
        private const string SizeValue = "Size";

        /// <summary>
        /// Registry value suffix for the form's window state and topmost flag.
        /// </summary>
        private const string StateValue = "State";

        /// <summary>
        /// Topmost flag in the high word of the stored state.
        /// </summary>
        private const int TopMostStateFlag = 0x01;

        /// <summary>
        /// Restore-to-maximized flag in the high word of the stored state.
        /// </summary>
        private const int RestoreMaximizedStateFlag = 0x02;

        /// <summary>
        /// Form whose placement is tracked by this component.
        /// </summary>
        private Form parent;

        /// <summary>
        /// Native subclass installed on the current form handle.
        /// </summary>
        private WindowStateHook windowHook;

        /// <summary>
        /// Form title captured when the component attaches.
        /// </summary>
        private string initialTitle;

        /// <summary>
        /// Form name used as the prefix for its saved registry values.
        /// </summary>
        private string initialName;

        /// <summary>
        /// Window property name used to detect another instance of this form.
        /// </summary>
        private string instanceIdentity;

        /// <summary>
        /// Registry subtree used for persistence.
        /// </summary>
        private string registryPath;

        /// <summary>
        /// Current native handle of the attached form.
        /// </summary>
        private IntPtr parentHandle;

        /// <summary>
        /// Bounds captured before the component applies saved placement.
        /// </summary>
        private Rectangle initialBounds;

        /// <summary>
        /// Last known bounds of the form in its restored state.
        /// </summary>
        private Rectangle normalBounds;

        /// <summary>
        /// Form state captured before applying saved state.
        /// </summary>
        private FormWindowState initialState;

        /// <summary>
        /// Most recently captured normal, minimized, or maximized state.
        /// </summary>
        private FormWindowState windowState;

        /// <summary>
        /// Whether a minimized window returns to its maximized state.
        /// </summary>
        private bool restoreMaximized;

        /// <summary>
        /// Matching rule used to detect another window of the same kind.
        /// </summary>
        private WindowDetectionOptions detectionOptions;

        /// <summary>
        /// Determines whether placement is saved in memory or the registry.
        /// </summary>
        private PersistWindowStateSavingOptions savingOptions;

        /// <summary>
        /// Guards against recursive placement preview during initialization.
        /// </summary>
        private bool preparingPreview;

        /// <summary>
        /// Topmost status before any saved state is applied.
        /// </summary>
        private bool initialTopMost;

        /// <summary>
        /// Controls whether the minimized state is persisted.
        /// </summary>
        private bool allowSaveMinimized;

        /// <summary>
        /// Controls whether the topmost setting is persisted.
        /// </summary>
        private bool allowSaveTopMost;

        /// <summary>
        /// Suppresses saving and restoring the form height.
        /// </summary>
        private bool disableSaveHeight;

        /// <summary>
        /// Suppresses saving and restoring the form position.
        /// </summary>
        private bool disableSavePosition;

        /// <summary>
        /// Suppresses saving and restoring the form dimensions.
        /// </summary>
        private bool disableSaveSize;

        /// <summary>
        /// Suppresses saving and restoring the form width.
        /// </summary>
        private bool disableSaveWidth;

        /// <summary>
        /// Suppresses saving and restoring the form's show state.
        /// </summary>
        private bool disableSaveWindowState;

        /// <summary>
        /// Keeps the form's height fixed when applying the placement.
        /// </summary>
        private bool fixHeight;

        /// <summary>
        /// Keeps the form's width fixed when applying the placement.
        /// </summary>
        private bool fixWidth;

        /// <summary>
        /// Controls whether restored bounds are fitted to the available work areas.
        /// </summary>
        private bool placeOnScreenAfterLoad = true;

        /// <summary>
        /// Last recorded topmost status of the form.
        /// </summary>
        private bool topMost;

        /// <summary>
        /// Indicates that the component holds a previous placement.
        /// </summary>
        private bool hasState;

        /// <summary>
        /// Indicates that placement has been applied to the current form.
        /// </summary>
        private bool loaded;

        /// <summary>
        /// Suppresses placement capture while stored state is being applied.
        /// </summary>
        private bool applying;

        /// <summary>
        /// Indicates that a shown minimized form should restore to maximized.
        /// </summary>
        private bool restoreMaximizedOnShow;

        /// <summary>
        /// Indicates that placement includes an explicit saved location.
        /// </summary>
        private bool hasSavedLocation;

        /// <summary>
        /// Occurs when a placement operation cannot read or apply its data.
        /// </summary>
        public event EventHandler<PersistWindowStateEventArgs> Error;

        /// <summary>
        /// Occurs after the saved placement has been applied.
        /// </summary>
        public event EventHandler<PersistWindowStateEventArgs> Loaded;

        /// <summary>
        /// Occurs after placement is recorded or written to the registry.
        /// </summary>
        public event EventHandler<PersistWindowStateEventArgs> Saved;

        /// <summary>
        /// Initializes window state tracking and the default registry path.
        /// </summary>
        public PersistWindowState() {
            SavingOptions = PersistWindowStateSavingOptions.Registry;
            string company = Path.Combine("Software", Application.CompanyName);
            RegistryPath = Path.Combine(company, Application.ProductName);
        }

        /// <summary>
        /// Allows saving minimized parent form.
        /// </summary>
        public bool AllowSaveMinimized {
            get {
                return allowSaveMinimized;
            }
            set {
                allowSaveMinimized = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Allows saving TopMost property of the parent form.
        /// </summary>
        public bool AllowSaveTopMost {
            get {
                return allowSaveTopMost;
            }
            set {
                allowSaveTopMost = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Other opened windows detection options.
        /// </summary>
        public WindowDetectionOptions DetectionOptions {
            get {
                return detectionOptions;
            }
            set {
                detectionOptions = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Disables saving height od the parent form.
        /// </summary>
        public bool DisableSaveHeight {
            get {
                return disableSaveHeight;
            }
            set {
                disableSaveHeight = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Disables saving position od the parent form.
        /// </summary>
        public bool DisableSavePosition {
            get {
                return disableSavePosition;
            }
            set {
                disableSavePosition = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Disables saving size od the parent form.
        /// </summary>
        public bool DisableSaveSize {
            get {
                return disableSaveSize;
            }
            set {
                disableSaveSize = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Disables saving width od the parent form.
        /// </summary>
        public bool DisableSaveWidth {
            get {
                return disableSaveWidth;
            }
            set {
                disableSaveWidth = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Disables saving WindowState property od the parent form.
        /// </summary>
        public bool DisableSaveWindowState {
            get {
                return disableSaveWindowState;
            }
            set {
                disableSaveWindowState = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Ensures a fixed height of the parent form.
        /// </summary>
        public bool FixHeight {
            get {
                return fixHeight;
            }
            set {
                fixHeight = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Ensures a fixed width of the parent form.
        /// </summary>
        public bool FixWidth {
            get {
                return fixWidth;
            }
            set {
                fixWidth = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Gets / sets parent form whose state will be saved.
        /// </summary>
        public Form Parent {
            get {
                return parent;
            }
            set {
                if (parent == value) {
                    return;
                }
                Capture();
                Detach();
                parent = value;
                loaded = false;
                if (parent == null) {
                    return;
                }
                initialTitle = parent.Text;
                initialName = parent.Name;
                instanceIdentity = CreateIdentity();
                initialState = parent.WindowState;
                initialBounds = initialState == FormWindowState.Normal ? parent.Bounds : parent.RestoreBounds;
                initialTopMost = parent.TopMost;
                parent.Load += new EventHandler(OnLoad);
                parent.Shown += new EventHandler(OnShown);
                parent.FormClosing += new FormClosingEventHandler(OnFormClosing);
                parent.FormClosed += new FormClosedEventHandler(OnFormClosed);
                parent.HandleCreated += new EventHandler(OnHandleCreated);
                parent.HandleDestroyed += new EventHandler(OnHandleDestroyed);
                if (parent.IsHandleCreated) {
                    OnHandleCreated(parent, EventArgs.Empty);
                }
                PreviewStoredState();
                if (parent.Visible) {
                    OnLoad(parent, EventArgs.Empty);
                    OnShown(parent, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Ensures the placement of the parent form on the screen after load.
        /// </summary>
        public bool PlaceOnScreenAfterLoad {
            get {
                return placeOnScreenAfterLoad;
            }
            set {
                placeOnScreenAfterLoad = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Gets / sets Windows registry subtree path. Default value is set after
        /// instantiation.
        /// </summary>
        public string RegistryPath {
            get {
                return registryPath;
            }
            set {
                registryPath = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Gets / sets saving options. (That means if the state of the parent
        /// form will be saved only within the scope of the running instance of
        /// the software application or if it will be saved permanently in the
        /// Windows registry.)
        /// </summary>
        public PersistWindowStateSavingOptions SavingOptions {
            get {
                return savingOptions;
            }
            set {
                savingOptions = value;
                PreviewStoredState();
            }
        }

        /// <summary>
        /// Gets whether the current configuration saves placement to the registry.
        /// </summary>
        private bool UsesRegistry {
            get {
                return SavingOptions == PersistWindowStateSavingOptions.Registry
                    && !string.IsNullOrEmpty(RegistryPath);
            }
        }

        /// <summary>
        /// Gets whether the attached form has a resizable border.
        /// </summary>
        private bool IsResizable {
            get {
                return parent != null
                    && (parent.FormBorderStyle == FormBorderStyle.Sizable
                        || parent.FormBorderStyle == FormBorderStyle.SizableToolWindow);
            }
        }

        /// <summary>
        /// Gets whether the attached form allows its dimensions to be persisted.
        /// </summary>
        private bool CanSaveSize {
            get {
                return !DisableSaveSize && IsResizable;
            }
        }

        /// <summary>
        /// Gets whether the form's minimize or maximize state can be saved.
        /// </summary>
        private bool CanSaveState {
            get {
                return parent != null
                    && !DisableSaveWindowState
                    && parent.ControlBox
                    && (parent.MinimizeBox || parent.MaximizeBox);
            }
        }

        /// <summary>
        /// Makes the attached window visible and requests foreground activation.
        /// </summary>
        public void BringToFront() {
            if (parentHandle != IntPtr.Zero) {
                if (WindowPlacement.IsIconic(parentHandle)) {
                    WindowPlacement.ShowWindow(parentHandle, WindowPlacement.Restore);
                } else if (!WindowPlacement.IsWindowVisible(parentHandle)) {
                    WindowPlacement.ShowWindow(parentHandle, WindowPlacement.Show);
                }
                WindowPlacement.SetForegroundWindow(parentHandle);
            }
        }

        /// <summary>
        /// Restores the attached window asynchronously if it is minimized.
        /// </summary>
        public void Restore() {
            if (parentHandle != IntPtr.Zero && WindowPlacement.IsIconic(parentHandle)) {
                WindowPlacement.ShowWindowAsync(parentHandle, WindowPlacement.Restore);
            }
        }

        /// <summary>
        /// Ensures the attached window is visible behind the specified foreground window.
        /// </summary>
        /// <param name="hWnd">The window that should remain in the foreground.</param>
        public void SetVisible(IntPtr hWnd) {
            SetVisible(hWnd, null);
        }

        /// <summary>
        /// Ensures the attached window is visible behind the specified foreground window.
        /// </summary>
        /// <param name="hWnd">The window that should remain in the foreground.</param>
        /// <param name="skip">Optional native windows to ignore when checking the Z order.</param>
        public void SetVisible(IntPtr hWnd, IntPtr[] skip) {
            if (parentHandle == IntPtr.Zero) {
                return;
            }
            if (WindowPlacement.IsIconic(parentHandle)) {
                WindowPlacement.ShowWindow(parentHandle, WindowPlacement.Restore);
                WindowPlacement.SetForegroundWindow(hWnd);
            } else if (!IsNextWindow(hWnd, skip)) {
                BringToFront();
                WindowPlacement.SetForegroundWindow(hWnd);
            }
        }

        /// <summary>
        /// Applies the saved placement to the current form.
        /// </summary>
        public void Load() {
            if (parent != null && !parent.IsDisposed) {
                OnLoad(parent, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Captures the current placement and persists it when registry saving is enabled.
        /// </summary>
        public void Save() {
            if (parent == null || parent.IsDisposed || !loaded) {
                return;
            }
            Form target = parent;
            Capture();
            if (parent != target || target.IsDisposed) {
                return;
            }
            topMost = parent.TopMost;
            if (!UsesRegistry) {
                Saved?.Invoke(this, new PersistWindowStateEventArgs());
                return;
            }
            RegistryKey key = null;
            try {
                key = Registry.CurrentUser.CreateSubKey(RegistryPath);
                if (key == null) {
                    throw new IOException("The window-state registry key could not be created.");
                }
                WriteState(key);
            } catch (Exception exception) when (IsRegistryException(exception)) {
                ReportError(key, exception);
                return;
            } finally {
                if (key != null) {
                    key.Close();
                }
            }
        }

        /// <summary>
        /// Detaches the form and releases the native placement hook.
        /// </summary>
        protected override void Dispose(bool disposing) {
            if (disposing) {
                Detach();
                parent = null;
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Removes the form event handlers and releases its native hook.
        /// </summary>
        private void Detach() {
            if (parent != null) {
                parent.Load -= new EventHandler(OnLoad);
                parent.Shown -= new EventHandler(OnShown);
                parent.FormClosing -= new FormClosingEventHandler(OnFormClosing);
                parent.FormClosed -= new FormClosedEventHandler(OnFormClosed);
                parent.HandleCreated -= new EventHandler(OnHandleCreated);
                parent.HandleDestroyed -= new EventHandler(OnHandleDestroyed);
            }
            ReleaseWindowHook();
        }

        /// <summary>
        /// Releases the native hook and clears the cached form handle.
        /// </summary>
        private void ReleaseWindowHook() {
            if (windowHook != null) {
                windowHook.Dispose();
                windowHook = null;
            }
            parentHandle = IntPtr.Zero;
        }

        /// <summary>
        /// Hooks the new native window handle and registers the form's identity.
        /// </summary>
        private void OnHandleCreated(object sender, EventArgs e) {
            parentHandle = parent.Handle;
            windowHook = new WindowStateHook(this);
            try {
                windowHook.Attach(parentHandle, instanceIdentity);
            } catch (Win32Exception exception) {
                ReleaseWindowHook();
                ReportError(null, exception);
            }
        }

        /// <summary>
        /// Releases placement tracking for the destroyed handle.
        /// </summary>
        private void OnHandleDestroyed(object sender, EventArgs e) {
            ReleaseWindowHook();
        }

        /// <summary>
        /// Captures the form's placement before it closes.
        /// </summary>
        private void OnFormClosing(object sender, FormClosingEventArgs e) {
            Capture();
        }

        /// <summary>
        /// Saves the form's placement after it closes.
        /// </summary>
        private void OnFormClosed(object sender, FormClosedEventArgs e) {
            Save();
        }

        /// <summary>
        /// Applies the maximized restore flag to a minimized window and records its placement.
        /// </summary>
        private void OnShown(object sender, EventArgs e) {
            if (parent.WindowState == FormWindowState.Minimized && restoreMaximizedOnShow) {
                try {
                    WindowPlacement.SetRestoreMaximized(parentHandle);
                } catch (Win32Exception exception) {
                    ReportError(null, exception);
                }
            }
            restoreMaximizedOnShow = false;
            Capture();
        }

        /// <summary>
        /// Loads the saved placement and applies it once to the attached form.
        /// </summary>
        private void OnLoad(object sender, EventArgs e) {
            if (loaded) {
                return;
            }
            Form target = parent;
            hasSavedLocation = hasState;
            if (!hasState) {
                if (parent.WindowState == FormWindowState.Normal) {
                    normalBounds = parent.Bounds;
                } else {
                    normalBounds = parent.RestoreBounds;
                }
                windowState = parent.WindowState;
                if (windowState == FormWindowState.Maximized) {
                    restoreMaximized = true;
                } else {
                    restoreMaximized = false;
                }
                topMost = parent.TopMost;
            }
            RegistryKey key = null;
            bool restoreWindowState = hasState;
            try {
                if (UsesRegistry) {
                    try {
                        key = Registry.CurrentUser.OpenSubKey(RegistryPath);
                        if (key != null) {
                            restoreWindowState = ReadState(key);
                        }
                    } catch (Exception exception) when (IsRegistryException(exception)) {
                        ReportError(key, exception);
                    }
                }
                if (parent != target || target.IsDisposed) {
                    return;
                }
                ApplyState(restoreWindowState, parent.WindowState);
                if (parent != target || target.IsDisposed) {
                    return;
                }
                loaded = true;
                hasState = true;
                Loaded?.Invoke(this, new PersistWindowStateEventArgs(key));
            } finally {
                if (key != null) {
                    key.Close();
                }
            }
        }

        /// <summary>
        /// Prepares stored bounds before a form with a non-normal initial state creates its handle.
        /// </summary>
        private void PreviewStoredState() {
            if (parent == null
                    || parent.IsDisposed
                    || parent.IsHandleCreated
                    || loaded
                    || preparingPreview
                    || initialState == FormWindowState.Normal) {
                return;
            }
            preparingPreview = true;
            Form target = parent;
            RegistryKey key = null;
            try {
                if (!hasState) {
                    normalBounds = initialBounds;
                    windowState = initialState;
                    if (initialState == FormWindowState.Maximized) {
                        restoreMaximized = true;
                    } else {
                        restoreMaximized = false;
                    }
                    topMost = initialTopMost;
                }
                hasSavedLocation = hasState;
                bool restoreWindowState = hasState;
                if (UsesRegistry) {
                    key = Registry.CurrentUser.OpenSubKey(RegistryPath);
                    if (key != null) {
                        restoreWindowState = ReadState(key);
                    }
                }
                if (parent != target || target.IsDisposed || key == null && !hasState) {
                    return;
                }
                parent.WindowState = FormWindowState.Normal;
                parent.Bounds = initialBounds;
                parent.TopMost = initialTopMost;
                ApplyState(restoreWindowState, initialState);
            } catch (Exception exception) when (IsRegistryException(exception)) {
                ReportError(key, exception);
            } finally {
                if (key != null) {
                    key.Close();
                }
                preparingPreview = false;
            }
        }

        /// <summary>
        /// Applies saved geometry and window state while respecting the form's sizing limits.
        /// </summary>
        private void ApplyState(bool restoreWindowState, FormWindowState initialWindowState) {
            Form target = parent;
            applying = true;
            try {
                bool alreadyRunning = AlreadyRunning();
                bool applyWindowState = CanSaveState && restoreWindowState && !alreadyRunning;
                FormWindowState desiredState = applyWindowState ? windowState : initialWindowState;
                if (applyWindowState) {
                    if (desiredState == FormWindowState.Minimized
                            && (!AllowSaveMinimized || !parent.MinimizeBox)) {
                        if (restoreMaximized) {
                            desiredState = FormWindowState.Maximized;
                        } else {
                            desiredState = FormWindowState.Normal;
                        }
                    }
                    if (desiredState == FormWindowState.Maximized && !parent.MaximizeBox) {
                        desiredState = FormWindowState.Normal;
                    }
                }
                Rectangle bounds;
                if (parent.WindowState == FormWindowState.Normal) {
                    bounds = parent.Bounds;
                } else {
                    bounds = parent.RestoreBounds;
                }
                if (CanSaveSize) {
                    if (!DisableSaveWidth && !FixWidth && normalBounds.Width > 0) {
                        bounds.Width = normalBounds.Width;
                    }
                    if (!DisableSaveHeight && !FixHeight && normalBounds.Height > 0) {
                        bounds.Height = normalBounds.Height;
                    }
                }
                bool applyLocation = !DisableSavePosition && !alreadyRunning && hasSavedLocation;
                if (applyLocation) {
                    bounds.Location = normalBounds.Location;
                }
                Size minimum;
                Size maximum;
                if (parentHandle == IntPtr.Zero) {
                    minimum = parent.MinimumSize;
                    maximum = parent.MaximumSize;
                } else {
                    WindowPlacement.ReadTrackingLimits(parentHandle, out minimum, out maximum);
                }
                if (IsResizable && !FixWidth) {
                    bounds.Width = ConstrainDimension(bounds.Width, minimum.Width, maximum.Width);
                }
                if (IsResizable && !FixHeight) {
                    bounds.Height = ConstrainDimension(bounds.Height, minimum.Height, maximum.Height);
                }
                if (PlaceOnScreenAfterLoad) {
                    bounds = FitBounds(bounds, minimum);
                }
                if (parent != target || target.IsDisposed) {
                    return;
                }
                parent.Size = bounds.Size;
                if (applyLocation || bounds.Location != parent.Location) {
                    parent.StartPosition = FormStartPosition.Manual;
                    parent.Location = bounds.Location;
                }
                if (parent.IsHandleCreated && parent.WindowState != FormWindowState.Normal) {
                    try {
                        WindowPlacement.SetNormalBounds(parentHandle, bounds);
                    } catch (Win32Exception exception) {
                        ReportError(null, exception);
                    }
                }
                ApplyFixedSize();
                normalBounds = bounds;
                if (AllowSaveTopMost) {
                    parent.TopMost = topMost;
                }
                windowState = desiredState;
                restoreMaximizedOnShow = desiredState == FormWindowState.Minimized
                    && restoreMaximized;
                parent.WindowState = desiredState;
            } finally {
                applying = false;
            }
        }

        /// <summary>
        /// Clamps a dimension to the specified positive minimum and maximum.
        /// </summary>
        private static int ConstrainDimension(int value, int minimum, int maximum) {
            if (minimum > 0 && value < minimum) {
                value = minimum;
            }
            if (maximum > 0 && value > maximum) {
                value = maximum;
            }
            return value;
        }

        /// <summary>
        /// Places the requested rectangle within the current monitor work areas.
        /// </summary>
        private Rectangle FitBounds(Rectangle bounds, Size minimum) {
            try {
                return WindowBoundsFitter.Fit(bounds, WindowPlacement.ReadMonitors(),
                    IsResizable && !FixWidth, IsResizable && !FixHeight, minimum);
            } catch (Win32Exception exception) {
                ReportError(null, exception);
                return bounds;
            }
        }

        /// <summary>
        /// Updates placement when the window moves, display settings change, or the session ends.
        /// </summary>
        internal void OnNativeWindowMessage(IntPtr handle, int message) {
            if (!loaded || applying || parent == null || parent.IsDisposed || handle != parentHandle) {
                return;
            }
            if (message == 0x0047) {
                Capture();
            } else if (message == 0x0011) {
                Save();
            } else if ((message == 0x001A || message == 0x007E)
                    && PlaceOnScreenAfterLoad
                    && parent.WindowState == FormWindowState.Normal) {
                Size minimum;
                Size maximum;
                WindowPlacement.ReadTrackingLimits(parentHandle, out minimum, out maximum);
                Rectangle bounds = FitBounds(parent.Bounds, minimum);
                if (parent != null && !parent.IsDisposed && parent.Bounds != bounds) {
                    parent.Bounds = bounds;
                }
            }
        }

        /// <summary>
        /// Locks the configured dimensions at the form's current size.
        /// </summary>
        private void ApplyFixedSize() {
            if (FixWidth && FixHeight) {
                parent.MaximumSize = parent.Size;
                parent.MinimumSize = parent.Size;
            } else if (FixWidth) {
                parent.MaximumSize = new Size(parent.Width, parent.MaximumSize.Height > 0
                    ? parent.MaximumSize.Height
                    : int.MaxValue);
                parent.MinimumSize = new Size(parent.Width, parent.MinimumSize.Height);
            } else if (FixHeight) {
                parent.MaximumSize = new Size(parent.MaximumSize.Width > 0
                    ? parent.MaximumSize.Width
                    : int.MaxValue, parent.Height);
                parent.MinimumSize = new Size(parent.MinimumSize.Width, parent.Height);
            }
        }

        /// <summary>
        /// Records normal bounds, current state, and topmost status from the native window.
        /// </summary>
        private void Capture() {
            if (!loaded || applying || parent == null || parent.IsDisposed || !parent.IsHandleCreated) {
                return;
            }
            Rectangle bounds;
            FormWindowState currentState;
            bool restoreFromPlacement;
            try {
                bool captured = WindowPlacement.TryCapture(parentHandle, out bounds, out currentState,
                    out restoreFromPlacement);
                if (!captured) {
                    ReportError(null, new Win32Exception(Marshal.GetLastWin32Error(),
                        "Could not capture window placement."));
                    return;
                }
            } catch (Win32Exception exception) {
                ReportError(null, exception);
                return;
            }
            if (bounds.Width > 0 && bounds.Height > 0) {
                normalBounds = bounds;
            }
            if (currentState != FormWindowState.Minimized) {
                restoreMaximized = currentState == FormWindowState.Maximized;
            } else if (restoreFromPlacement) {
                restoreMaximized = true;
            }
            windowState = currentState;
            topMost = parent.TopMost;
            hasState = true;
        }

        /// <summary>
        /// Loads saved size, location, state, and topmost status from the registry key.
        /// </summary>
        private bool ReadState(RegistryKey key) {
            bool invalid;
            if (!DisableSavePosition) {
                Point? location = ReadPair(key, LocationValue, out invalid);
                if (location.HasValue) {
                    if (location.Value.X >= -100000
                            && location.Value.X <= 100000
                            && location.Value.Y >= -100000
                            && location.Value.Y <= 100000) {
                        normalBounds.Location = location.Value;
                        hasSavedLocation = true;
                    } else {
                        ReportError(key,
                            new InvalidDataException("Window location is outside the supported range."));
                    }
                }
            }
            if (CanSaveSize) {
                Point? size = ReadPair(key, SizeValue, out invalid);
                if (size.HasValue) {
                    if (size.Value.X >= 0
                            && size.Value.X <= 100000
                            && size.Value.Y >= 0
                            && size.Value.Y <= 100000) {
                        normalBounds.Size = new Size(size.Value.X, size.Value.Y);
                    } else {
                        ReportError(key,
                            new InvalidDataException("Window size is outside the supported range."));
                    }
                }
            }
            if (!CanSaveState && !AllowSaveTopMost) {
                return false;
            }
            int? state = ReadInt(key, StateValue, out invalid);
            if (state.HasValue) {
                int savedState = state.Value & 0xFFFF;
                if (CanSaveState) {
                    if (savedState == 1 || savedState == 2) {
                        windowState = (FormWindowState)savedState;
                    } else {
                        windowState = FormWindowState.Normal;
                    }
                    int flags = (int)((uint)state.Value >> 16);
                    restoreMaximized = savedState == 2 || (flags & RestoreMaximizedStateFlag) != 0;
                }
                if (AllowSaveTopMost) {
                    topMost = ((uint)state.Value >> 16 & TopMostStateFlag) != 0;
                }
            }
            return state.HasValue;
        }

        /// <summary>
        /// Saves the enabled parts of the form's placement.
        /// </summary>
        private void WriteState(RegistryKey key) {
            bool success = true;
            if (!DisableSavePosition) {
                WritePair(key, LocationValue, normalBounds.Location);
            }
            if (CanSaveSize && (!DisableSaveWidth || !DisableSaveHeight)) {
                Point previous = Point.Empty;
                bool invalid = false;
                if (DisableSaveWidth || DisableSaveHeight) {
                    previous = ReadPair(key, SizeValue, out invalid) ?? Point.Empty;
                }
                if (!invalid) {
                    int width = DisableSaveWidth ? previous.X : normalBounds.Width;
                    int height = DisableSaveHeight ? previous.Y : normalBounds.Height;
                    WritePair(key, SizeValue, new Point(width, height));
                } else {
                    success = false;
                }
            }
            if (CanSaveState || AllowSaveTopMost) {
                int previous = 0;
                bool invalid = false;
                if (!CanSaveState || !AllowSaveTopMost) {
                    previous = ReadInt(key, StateValue, out invalid) ?? 0;
                }
                if (!invalid) {
                    int stateValue = previous & 0xFFFF;
                    int flags = (int)((uint)previous >> 16);
                    if (CanSaveState) {
                        if (windowState == FormWindowState.Minimized && !AllowSaveMinimized) {
                            stateValue = restoreMaximized ? 2 : 0;
                        } else {
                            stateValue = (int)windowState;
                        }
                        if (restoreMaximized) {
                            flags |= RestoreMaximizedStateFlag;
                        } else {
                            flags &= ~RestoreMaximizedStateFlag;
                        }
                    }
                    if (AllowSaveTopMost) {
                        if (topMost) {
                            flags |= TopMostStateFlag;
                        } else {
                            flags &= ~TopMostStateFlag;
                        }
                    }
                    int packedState = stateValue | flags << 16;
                    key.SetValue(initialName + StateValue, packedState, RegistryValueKind.DWord);
                } else {
                    success = false;
                }
            }
            if (success) {
                Saved?.Invoke(this, new PersistWindowStateEventArgs(key));
            }
        }

        /// <summary>
        /// Stores two signed coordinates or dimensions as a binary registry value.
        /// </summary>
        private void WritePair(RegistryKey key, string suffix, Point value) {
            byte[] bytes = new byte[8];
            Buffer.BlockCopy(BitConverter.GetBytes(value.X), 0, bytes, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(value.Y), 0, bytes, 4, 4);
            key.SetValue(initialName + suffix, bytes, RegistryValueKind.Binary);
        }

        /// <summary>
        /// Reads a binary pair of signed coordinates or dimensions and reports malformed values.
        /// </summary>
        private Point? ReadPair(RegistryKey key, string suffix, out bool invalid) {
            invalid = false;
            object value = key.GetValue(initialName + suffix, null);
            if (value == null) {
                return null;
            }
            byte[] bytes = value as byte[];
            if (key.GetValueKind(initialName + suffix) == RegistryValueKind.Binary
                    && bytes != null && bytes.Length == 8) {
                return new Point(BitConverter.ToInt32(bytes, 0), BitConverter.ToInt32(bytes, 4));
            }
            invalid = true;
            ReportError(key, new InvalidDataException("Invalid window-state registry value: " + initialName
                + suffix + ". Expected REG_BINARY with two Int32 values."));
            return null;
        }

        /// <summary>
        /// Reads a DWORD setting and reports a value of an unexpected type.
        /// </summary>
        private int? ReadInt(RegistryKey key, string suffix, out bool invalid) {
            invalid = false;
            object value = key.GetValue(initialName + suffix, null);
            if (value == null) {
                return null;
            }
            if (value is int) {
                return (int)value;
            }
            invalid = true;
            ReportError(key, new InvalidDataException("Invalid window-state registry value: " + initialName
                + suffix));
            return null;
        }

        /// <summary>
        /// Traces a placement error and raises the component's error event.
        /// </summary>
        private void ReportError(RegistryKey key, Exception exception) {
            Debug.WriteLine(exception);
            Error?.Invoke(this, new PersistWindowStateEventArgs(key, exception));
        }

        /// <summary>
        /// Identifies the I/O and access failures handled while reading or writing placement.
        /// </summary>
        private static bool IsRegistryException(Exception exception) {
            return exception is IOException
                || exception is SecurityException
                || exception is UnauthorizedAccessException
                || exception is ArgumentException;
        }

        /// <summary>
        /// Derives a stable registration identifier from the executable and form names.
        /// </summary>
        private string CreateIdentity() {
            string application = Path.GetFileName(Application.ExecutablePath).ToLowerInvariant();
            string form = initialName.ToLowerInvariant();
            uint first = 2166136261;
            uint second = 5381;
            foreach (char value in application + form) {
                first = unchecked((first ^ value) * 16777619);
                second = unchecked((second ^ value) * 65599);
            }
            return "FortSoft.PersistWindowState." + first.ToString("X8") + second.ToString("X8");
        }

        /// <summary>
        /// Checks whether another window with matching identity or title is registered.
        /// </summary>
        private bool AlreadyRunning() {
            if (DetectionOptions == WindowDetectionOptions.NoDetection) {
                return false;
            }
            try {
                return WindowPlacement.AlreadyRunning(parentHandle, instanceIdentity, initialTitle,
                    DetectionOptions);
            } catch (Win32Exception exception) {
                ReportError(null, exception);
                return false;
            }
        }

        /// <summary>
        /// Tests whether the attached form is the next visible window below the specified window.
        /// </summary>
        private bool IsNextWindow(IntPtr hWnd, IntPtr[] skip) {
            bool found = false;
            for (IntPtr window = WindowPlacement.GetTopWindow(IntPtr.Zero); window != IntPtr.Zero;
                    window = WindowPlacement.GetWindow(window, WindowPlacement.NextWindow)) {
                if (!WindowPlacement.IsWindowVisible(window)
                        || skip != null && Array.IndexOf(skip, window) >= 0) {
                    continue;
                }
                if (found) {
                    return window == parentHandle;
                }
                found = window == hWnd;
            }
            return false;
        }
    }

    /// <summary>
    /// Implements custom event args used by PersistWindowState class.
    /// </summary>
    public sealed class PersistWindowStateEventArgs : EventArgs {

        /// <summary>
        /// The Exception property.
        /// </summary>
        public Exception Exception { get; private set; }

        /// <summary>
        /// The RegistryKey property.
        /// </summary>
        public RegistryKey RegistryKey { get; private set; }

        /// <summary>
        /// Initializes a new instance of the
        /// <see cref="PersistWindowStateEventArgs"/> class.
        /// </summary>
        public PersistWindowStateEventArgs(RegistryKey registryKey = null, Exception exception = null) {
            Exception = exception;
            RegistryKey = registryKey;
        }
    }

    /// <summary>
    /// Provides native window and monitor operations for capturing and restoring placement.
    /// </summary>
    internal static class WindowPlacement {

        /// <summary>
        /// Stores a native rectangle as signed edge coordinates.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle {

            /// <summary>
            /// Left coordinate of the native rectangle.
            /// </summary>
            internal int Left;

            /// <summary>
            /// Top coordinate of the native rectangle.
            /// </summary>
            internal int Top;

            /// <summary>
            /// Right coordinate of the native rectangle.
            /// </summary>
            internal int Right;

            /// <summary>
            /// Bottom coordinate of the native rectangle.
            /// </summary>
            internal int Bottom;

            /// <summary>
            /// Converts the native edge coordinates into a managed drawing rectangle.
            /// </summary>
            internal Rectangle ToRectangle() {
                return Rectangle.FromLTRB(Left, Top, Right, Bottom);
            }
        }

        /// <summary>
        /// Stores the native show state and position information of a window.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct Placement {

            /// <summary>
            /// Size in bytes of the native placement structure.
            /// </summary>
            internal int Length;

            /// <summary>
            /// Flags returned with the native placement or monitor information.
            /// </summary>
            internal int Flags;

            /// <summary>
            /// Native show state of the tracked window.
            /// </summary>
            internal int ShowCommand;

            /// <summary>
            /// Position of the window in its minimized state.
            /// </summary>
            internal Point MinimumPosition;

            /// <summary>
            /// Position of the window when maximized or its maximum position from tracking information.
            /// </summary>
            internal Point MaximumPosition;

            /// <summary>
            /// Location and size used when the window is restored.
            /// </summary>
            internal NativeRectangle NormalPosition;
        }

        /// <summary>
        /// Stores a monitor's full bounds and usable work area.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInformation {

            /// <summary>
            /// Size of the native information structure in bytes.
            /// </summary>
            internal int Size;

            /// <summary>
            /// Full bounds of the display in desktop coordinates.
            /// </summary>
            internal NativeRectangle Monitor;

            /// <summary>
            /// Work area of the display after system bars have been excluded.
            /// </summary>
            internal NativeRectangle Work;

            /// <summary>
            /// Flags returned with the native placement or monitor information.
            /// </summary>
            internal int Flags;
        }

        /// <summary>
        /// Stores minimum and maximum dimensions returned by the window.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct TrackingInformation {

            /// <summary>
            /// Native tracking field reserved by Windows.
            /// </summary>
            internal Point Reserved;

            /// <summary>
            /// Maximum window size returned by native tracking.
            /// </summary>
            internal Point MaximumSize;

            /// <summary>
            /// Position of the window when maximized or its maximum position from tracking information.
            /// </summary>
            internal Point MaximumPosition;

            /// <summary>
            /// Minimum dimensions allowed when tracking a resize.
            /// </summary>
            internal Point MinimumTrackSize;

            /// <summary>
            /// Maximum dimensions allowed when tracking a resize.
            /// </summary>
            internal Point MaximumTrackSize;
        }

        /// <summary>
        /// Processes one monitor during native display enumeration.
        /// </summary>
        private delegate bool MonitorCallback(IntPtr monitor, IntPtr context, IntPtr rectangle,
            IntPtr parameter);

        /// <summary>
        /// Processes one native window during enumeration.
        /// </summary>
        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        /// <summary>
        /// Native request to get the next window in the Z order.
        /// </summary>
        internal const int NextWindow = 2;

        /// <summary>
        /// Native show command to restore a minimized or maximized window.
        /// </summary>
        internal const int Restore = 9;

        /// <summary>
        /// Native show command that makes a window visible.
        /// </summary>
        internal const int Show = 5;

        /// <summary>
        /// Native placement flag that restores a minimized window to maximized.
        /// </summary>
        private const int RestoreToMaximized = 2;

        /// <summary>
        /// Native show state for a minimized window.
        /// </summary>
        private const int ShowMinimized = 2;

        /// <summary>
        /// Native show state for a maximized window.
        /// </summary>
        private const int ShowMaximized = 3;

        /// <summary>
        /// Native index used to read the window's extended style flags.
        /// </summary>
        private const int ExtendedStyle = -20;

        /// <summary>
        /// Extended style that indicates a tool window.
        /// </summary>
        private const int ToolWindow = 0x80;

        /// <summary>
        /// Flag that requests the nearest monitor when there is no overlap.
        /// </summary>
        private const int MonitorNearest = 2;

        /// <summary>
        /// Reports whether the native window is visible.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr hWnd);

        /// <summary>
        /// Reports whether the native window is minimized.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern bool IsIconic(IntPtr hWnd);

        /// <summary>
        /// Requests foreground activation of a native window.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        /// <summary>
        /// Changes a native window's visibility or display state.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr hWnd, int command);

        /// <summary>
        /// Requests a native window state change without blocking its caller.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern bool ShowWindowAsync(IntPtr hWnd, int command);

        /// <summary>
        /// Gets the first window in the specified native Z order.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern IntPtr GetTopWindow(IntPtr hWnd);

        /// <summary>
        /// Finds a window related to the specified native window.
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern IntPtr GetWindow(IntPtr hWnd, int command);

        /// <summary>
        /// Reads the native show state and placement coordinates of a window.
        /// </summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref Placement placement);

        /// <summary>
        /// Updates the native show state and placement coordinates of a window.
        /// </summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPlacement(IntPtr hWnd, ref Placement placement);

        /// <summary>
        /// Reads a native window's bounding rectangle in desktop coordinates.
        /// </summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRectangle rectangle);

        /// <summary>
        /// Reads the requested style or value from a native window.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);

        /// <summary>
        /// Invokes the callback for each monitor that intersects the supplied area.
        /// </summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumDisplayMonitors(IntPtr context, IntPtr rectangle,
            MonitorCallback callback, IntPtr parameter);

        /// <summary>
        /// Reads the bounds and work area of the specified display monitor.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInformation information);

        /// <summary>
        /// Finds the display monitor matching the specified native window.
        /// </summary>
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        /// <summary>
        /// Sends a native message to a window and returns its result.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam,
            ref TrackingInformation information);

        /// <summary>
        /// Associates a named value with a native window.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetProp(IntPtr window, string name, IntPtr data);

        /// <summary>
        /// Retrieves the value of a named native window property.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetPropW", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetProp(IntPtr window, string name);

        /// <summary>
        /// Removes a named property from a native window.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "RemovePropW", CharSet = CharSet.Unicode)]
        private static extern IntPtr RemoveProp(IntPtr window, string name);

        /// <summary>
        /// Invokes a callback for each top-level native window.
        /// </summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        /// <summary>
        /// Returns the length of the window caption.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr window);

        /// <summary>
        /// Copies native window text into the supplied buffer.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

        /// <summary>
        /// Enumerates the monitors and returns their full bounds and work areas.
        /// </summary>
        internal static WindowMonitorArea[] ReadMonitors() {
            List<WindowMonitorArea> areas = new List<WindowMonitorArea>();
            int failure = 0;
            bool success = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr monitor, IntPtr context, IntPtr rectangle, IntPtr parameter) {
                    MonitorInformation information = new MonitorInformation();
                    information.Size = Marshal.SizeOf(typeof(MonitorInformation));
                    if (!GetMonitorInfo(monitor, ref information)) {
                        failure = Marshal.GetLastWin32Error();
                        return false;
                    }
                    Rectangle work = information.Work.ToRectangle();
                    if (work.Width > 0 && work.Height > 0) {
                        areas.Add(new WindowMonitorArea(information.Monitor.ToRectangle(), work));
                    }
                    return true;
                }, IntPtr.Zero);
            if (!success || areas.Count == 0) {
                if (failure == 0) {
                    failure = Marshal.GetLastWin32Error();
                }
                throw new Win32Exception(failure, "Could not read monitor work areas.");
            }
            return areas.ToArray();
        }

        /// <summary>
        /// Queries a window for its minimum and maximum tracking dimensions.
        /// </summary>
        internal static void ReadTrackingLimits(IntPtr window, out Size minimum, out Size maximum) {
            TrackingInformation information = new TrackingInformation();
            SendMessage(window, 0x0024, IntPtr.Zero, ref information);
            minimum = new Size(information.MinimumTrackSize);
            maximum = new Size(information.MaximumTrackSize);
        }

        /// <summary>
        /// Reads normal bounds, the current show state, and maximized restore information.
        /// </summary>
        /// <param name="handle">Native window whose placement is read.</param>
        /// <param name="bounds">
        /// Receives the rectangle in screen coordinates for the normal window state.
        /// </param>
        /// <param name="state">Receives the current window state.</param>
        /// <param name="restoreMaximized">
        /// Receives whether a minimized window is marked to restore maximized.
        /// </param>
        /// <returns>True when native placement and the required bounds were read.</returns>
        internal static bool TryCapture(IntPtr handle, out Rectangle bounds, out FormWindowState state,
                out bool restoreMaximized) {
            bounds = Rectangle.Empty;
            state = FormWindowState.Normal;
            restoreMaximized = false;
            Placement placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            if (handle == IntPtr.Zero || !GetWindowPlacement(handle, ref placement)) {
                return false;
            }
            if (placement.ShowCommand == ShowMinimized) {
                state = FormWindowState.Minimized;
            } else if (placement.ShowCommand == ShowMaximized) {
                state = FormWindowState.Maximized;
            } else {
                state = FormWindowState.Normal;
            }
            restoreMaximized = (placement.Flags & RestoreToMaximized) != 0;
            if (state == FormWindowState.Normal) {
                NativeRectangle rectangle;
                if (!GetWindowRect(handle, out rectangle)) {
                    return false;
                }
                bounds = rectangle.ToRectangle();
            } else {
                bounds = WorkspaceBounds(handle, placement.NormalPosition.ToRectangle(), true);
            }
            return true;
        }

        /// <summary>
        /// Updates the bounds at which a window returns to its normal state.
        /// </summary>
        internal static void SetNormalBounds(IntPtr window, Rectangle bounds) {
            Placement placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            if (!GetWindowPlacement(window, ref placement)) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Could not read normal window placement.");
            }
            Rectangle workspace = WorkspaceBounds(window, bounds, false);
            placement.NormalPosition = new NativeRectangle {
                Left = workspace.Left,
                Top = workspace.Top,
                Right = workspace.Right,
                Bottom = workspace.Bottom
            };
            if (!IsWindowVisible(window)) {
                placement.ShowCommand = 0;
            }
            if (!SetWindowPlacement(window, ref placement)) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Could not restore normal window bounds.");
            }
        }

        /// <summary>
        /// Marks a minimized window to return to its maximized state.
        /// </summary>
        internal static void SetRestoreMaximized(IntPtr handle) {
            Placement placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            if (!GetWindowPlacement(handle, ref placement)) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Could not read minimized window placement.");
            }
            if (placement.ShowCommand == ShowMinimized) {
                placement.Flags |= RestoreToMaximized;
                if (!SetWindowPlacement(handle, ref placement)) {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "Could not restore maximized return state.");
                }
            }
        }

        /// <summary>
        /// Translates normal bounds between desktop coordinates and monitor workspace coordinates.
        /// </summary>
        private static Rectangle WorkspaceBounds(IntPtr window, Rectangle bounds, bool toScreen) {
            if ((GetWindowLong(window, ExtendedStyle) & ToolWindow) != 0) {
                return bounds;
            }
            WindowMonitorArea area;
            if (toScreen) {
                MonitorInformation information = new MonitorInformation();
                information.Size = Marshal.SizeOf(typeof(MonitorInformation));
                if (!GetMonitorInfo(MonitorFromWindow(window, MonitorNearest), ref information)) {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "Could not read the window's monitor.");
                }
                area = new WindowMonitorArea(information.Monitor.ToRectangle(),
                    information.Work.ToRectangle());
            } else {
                WindowMonitorArea[] areas = ReadMonitors();
                area = areas[WindowBoundsFitter.Nearest(bounds, areas)];
            }
            int x = area.WorkingArea.Left - area.Bounds.Left;
            int y = area.WorkingArea.Top - area.Bounds.Top;
            bounds.Offset(toScreen ? x : -x, toScreen ? y : -y);
            return bounds;
        }

        /// <summary>
        /// Marks the native window with a property identifying its persisted form.
        /// </summary>
        internal static void Register(IntPtr window, string identity) {
            if (!SetProp(window, identity, window)) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Could not register the persisted form.");
            }
        }

        /// <summary>
        /// Removes the native property that registers a form for placement matching.
        /// </summary>
        internal static void Unregister(IntPtr window, string identity) {
            RemoveProp(window, identity);
        }

        /// <summary>
        /// Finds another registered window using the requested title matching rule.
        /// </summary>
        internal static bool AlreadyRunning(IntPtr parent, string identity, string title,
                PersistWindowState.WindowDetectionOptions options) {
            bool found = false;
            bool success = EnumWindows(delegate(IntPtr window, IntPtr parameter) {
                if (window == parent || GetProp(window, identity) == IntPtr.Zero) {
                    return true;
                }
                StringBuilder caption = new StringBuilder(GetWindowTextLength(window) + 1);
                GetWindowText(window, caption, caption.Capacity);
                string text = caption.ToString();
                switch (options) {
                    case PersistWindowState.WindowDetectionOptions.TitleContains:
                        found = text.IndexOf(title, StringComparison.Ordinal) >= 0;
                        break;
                    case PersistWindowState.WindowDetectionOptions.TitleStartsWith:
                        found = text.StartsWith(title, StringComparison.Ordinal);
                        break;
                    case PersistWindowState.WindowDetectionOptions.TitleEndsWith:
                        found = text.EndsWith(title, StringComparison.Ordinal);
                        break;
                    case PersistWindowState.WindowDetectionOptions.TitleEquals:
                        found = text == title;
                        break;
                    default:
                        found = true;
                        break;
                }
                return !found;
            }, IntPtr.Zero);
            if (!success && !found) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect registered forms.");
            }
            return found;
        }
    }

    /// <summary>
    /// Represents the dimensions and usable work area of one monitor.
    /// </summary>
    internal struct WindowMonitorArea {

        /// <summary>
        /// Full monitor bounds in desktop coordinates.
        /// </summary>
        internal Rectangle Bounds;

        /// <summary>
        /// Usable monitor area in desktop coordinates.
        /// </summary>
        internal Rectangle WorkingArea;

        /// <summary>
        /// Stores the full monitor bounds and its usable work area.
        /// </summary>
        internal WindowMonitorArea(Rectangle bounds, Rectangle workingArea) {
            Bounds = bounds;
            WorkingArea = workingArea;
        }
    }

    /// <summary>
    /// Keeps a window rectangle within the usable areas of the connected monitors.
    /// </summary>
    internal static class WindowBoundsFitter {

        /// <summary>
        /// Fits the requested bounds into the combined work areas and respects resizing limits.
        /// </summary>
        internal static Rectangle Fit(Rectangle requested, WindowMonitorArea[] areas, bool resizeWidth,
                bool resizeHeight, Size minimum) {
            if (areas.Length == 0 || requested.Width <= 0 || requested.Height <= 0) {
                return requested;
            }
            using (Region available = new Region()) {
                available.MakeEmpty();
                List<int> xEdges = new List<int>();
                List<int> yEdges = new List<int>();
                foreach (WindowMonitorArea area in areas) {
                    available.Union(area.WorkingArea);
                    InsertEdge(xEdges, area.WorkingArea.Left);
                    InsertEdge(xEdges, area.WorkingArea.Right);
                    InsertEdge(yEdges, area.WorkingArea.Top);
                    InsertEdge(yEdges, area.WorkingArea.Bottom);
                }
                using (Region remainder = new Region()) {
                    using (Matrix identity = new Matrix()) {
                        if (Contains(available, remainder, identity, requested)) {
                            return requested;
                        }
                        Rectangle best = Rectangle.Empty;
                        long greatest = -1;
                        long closest = 0;
                        for (int left = 0; left < xEdges.Count; left++) {
                            for (int right = left + 1; right < xEdges.Count; right++) {
                                for (int top = 0; top < yEdges.Count; top++) {
                                    for (int bottom = top + 1; bottom < yEdges.Count; bottom++) {
                                        Rectangle space = Rectangle.FromLTRB(xEdges[left], yEdges[top],
                                            xEdges[right], yEdges[bottom]);
                                        if (!resizeWidth && requested.Width > space.Width
                                                || !resizeHeight && requested.Height > space.Height
                                                || !Contains(available, remainder, identity, space)) {
                                            continue;
                                        }
                                        int width;
                                        if (resizeWidth) {
                                            width = Math.Min(requested.Width, space.Width);
                                        } else {
                                            width = requested.Width;
                                        }
                                        int height;
                                        if (resizeHeight) {
                                            height = Math.Min(requested.Height, space.Height);
                                        } else {
                                            height = requested.Height;
                                        }
                                        if (width < minimum.Width || height < minimum.Height) {
                                            continue;
                                        }
                                        Rectangle candidate = new Rectangle(
                                            Clamp(requested.Left, space.Left, space.Right - width),
                                            Clamp(requested.Top, space.Top, space.Bottom - height),
                                            width, height);
                                        long area = (long)width * height;
                                        long distance = Distance((long)candidate.Left - requested.Left,
                                            (long)candidate.Top - requested.Top);
                                        if (area > greatest || area == greatest && distance < closest) {
                                            best = candidate;
                                            greatest = area;
                                            closest = distance;
                                        }
                                    }
                                }
                            }
                        }
                        if (greatest >= 0) {
                            return best;
                        }
                    }
                }
            }
            Rectangle work = areas[Nearest(requested, areas)].WorkingArea;
            int fittedWidth = requested.Width;
            int fittedHeight = requested.Height;
            if (resizeWidth && fittedWidth > work.Width) {
                fittedWidth = Math.Max(work.Width, minimum.Width);
            }
            if (resizeHeight && fittedHeight > work.Height) {
                fittedHeight = Math.Max(work.Height, minimum.Height);
            }
            return new Rectangle(Clamp(requested.Left, work.Left, work.Right - fittedWidth),
                Clamp(requested.Top, work.Top, work.Bottom - fittedHeight), fittedWidth, fittedHeight);
        }

        /// <summary>
        /// Returns the monitor with the largest overlap or the nearest monitor when none overlaps.
        /// </summary>
        internal static int Nearest(Rectangle bounds, WindowMonitorArea[] areas) {
            int nearest = 0;
            long greatest = -1;
            long closest = 0;
            for (int index = 0; index < areas.Length; index++) {
                Rectangle monitor = areas[index].Bounds;
                Rectangle intersection = Rectangle.Intersect(bounds, monitor);
                long area = (long)intersection.Width * intersection.Height;
                long dx;
                if (bounds.Right < monitor.Left) {
                    dx = (long)monitor.Left - bounds.Right;
                } else if (monitor.Right < bounds.Left) {
                    dx = (long)bounds.Left - monitor.Right;
                } else {
                    dx = 0;
                }
                long dy;
                if (bounds.Bottom < monitor.Top) {
                    dy = (long)monitor.Top - bounds.Bottom;
                } else if (monitor.Bottom < bounds.Top) {
                    dy = (long)bounds.Top - monitor.Bottom;
                } else {
                    dy = 0;
                }
                long distance = Distance(dx, dy);
                if (area > greatest || area == greatest && distance < closest) {
                    nearest = index;
                    greatest = area;
                    closest = distance;
                }
            }
            return nearest;
        }

        /// <summary>
        /// Checks whether the entire requested rectangle is within the available region.
        /// </summary>
        private static bool Contains(Region available, Region remainder, Matrix identity, Rectangle bounds) {
            remainder.MakeEmpty();
            remainder.Union(bounds);
            remainder.Exclude(available);
            return remainder.GetRegionScans(identity).Length == 0;
        }

        /// <summary>
        /// Records a distinct monitor boundary for the rectangle search.
        /// </summary>
        private static void InsertEdge(List<int> edges, int value) {
            int index = edges.BinarySearch(value);
            if (index < 0) {
                edges.Insert(~index, value);
            }
        }

        /// <summary>
        /// Limits one coordinate to the given interval.
        /// </summary>
        private static int Clamp(int value, int minimum, int maximum) {
            if (value < minimum || maximum < minimum) {
                return minimum;
            }
            return Math.Min(value, maximum);
        }

        /// <summary>
        /// Calculates the squared distance between two offsets.
        /// </summary>
        private static long Distance(long x, long y) {
            return x * x + y * y;
        }
    }

    /// <summary>
    /// Connects a form's native window messages to its placement component.
    /// </summary>
    internal sealed class WindowStateHook : NativeWindow, IDisposable {

        /// <summary>
        /// Placement component receiving notifications from the native window.
        /// </summary>
        private readonly PersistWindowState owner;

        /// <summary>
        /// Window property used to register the attached form.
        /// </summary>
        private string identity;

        /// <summary>
        /// Creates the native hook that sends placement messages to its owner.
        /// </summary>
        internal WindowStateHook(PersistWindowState owner) {
            this.owner = owner;
        }

        /// <summary>
        /// Subclasses the window and registers its placement identity.
        /// </summary>
        internal void Attach(IntPtr handle, string name) {
            identity = name;
            AssignHandle(handle);
            WindowPlacement.Register(handle, identity);
        }

        /// <summary>
        /// Unregisters the form and releases its native handle.
        /// </summary>
        public void Dispose() {
            if (Handle != IntPtr.Zero) {
                WindowPlacement.Unregister(Handle, identity);
                ReleaseHandle();
            }
        }

        /// <summary>
        /// Passes messages to the native window and reports placement changes to the owner.
        /// </summary>
        protected override void WndProc(ref Message message) {
            base.WndProc(ref message);
            if (Handle != IntPtr.Zero) {
                owner.OnNativeWindowMessage(message.HWnd, message.Msg);
            }
        }
    }
}
