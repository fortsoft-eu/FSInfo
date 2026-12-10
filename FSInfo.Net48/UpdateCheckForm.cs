/**
 * This is open-source software licensed under the terms of the MIT License.
 *
 * Copyright (c) 2021-2026 Petr Červinka - FortSoft <cervinka@fortsoft.eu>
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
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Resources;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

namespace FortSoft.Tools {

    /// <summary>
    /// Checks the available application version and displays the result and update links.
    /// </summary>
    public partial class UpdateCheckForm : Form {

        /// <summary>
        /// Own invariant resources containing every supported language.
        /// </summary>
        private static readonly ComponentResourceManager languageResources =
            new ComponentResourceManager(typeof(UpdateCheckForm));

        /// <summary>
        /// Existing menu and button bindings retained across language changes.
        /// </summary>
        private readonly Dictionary<Component, string> localizedComponents =
            new Dictionary<Component, string>();

        /// <summary>
        /// Explicit host-selected language code.
        /// </summary>
        private string language = "en-US";

        /// <summary>
        /// Defines the callback used to report form factory.
        /// </summary>
        public delegate UpdateCheckForm FormFactory();

        /// <summary>
        /// Identifies how an update check is initiated and when its result is shown.
        /// </summary>
        public enum CheckType {

            /// <summary>
            /// Identifies an update check explicitly requested by the user.
            /// </summary>
            User,

            /// <summary>
            /// Identifies an update check started automatically.
            /// </summary>
            Auto,

            /// <summary>
            /// Identifies a check requested without the normal progress display.
            /// </summary>
            Silent
        }

        /// <summary>
        /// Identifies the current outcome of an update check.
        /// </summary>
        public enum State {

            /// <summary>
            /// Indicates that the request for update information is in progress.
            /// </summary>
            Connecting,

            /// <summary>
            /// Indicates that no newer application version is available.
            /// </summary>
            UpToDate,

            /// <summary>
            /// Indicates that the update source reports a newer version.
            /// </summary>
            UpdateAvailable,

            /// <summary>
            /// Indicates that update information could not be obtained or processed.
            /// </summary>
            Error,

            /// <summary>
            /// Indicates that the current update check was cancelled.
            /// </summary>
            Cancelled
        }

        /// <summary>
        /// Carries the update check state and message delivered with a notification.
        /// </summary>
        public sealed class StateEventArgs : EventArgs {

            /// <summary>
            /// Gets or sets the dialog.
            /// </summary>
            public Form Dialog { get; private set; }

            /// <summary>
            /// Gets or sets the state.
            /// </summary>
            public State State { get; private set; }

            /// <summary>
            /// Gets or sets the message.
            /// </summary>
            public string Message { get; private set; }

            /// <summary>
            /// Initializes a new <c>StateEventArgs</c> instance.
            /// </summary>
            public StateEventArgs(Form dialog, State state, string message) {
                Dialog = dialog;
                State = state;
                Message = message;
            }
        }

        /// <summary>
        /// Supplies the owner handle when the update window is shown on its own UI thread.
        /// </summary>
        private sealed class WindowOwner : IWin32Window {

            /// <summary>
            /// Gets or sets the handle.
            /// </summary>
            public IntPtr Handle { get; private set; }

            /// <summary>
            /// Initializes a new <c>WindowOwner</c> instance.
            /// </summary>
            public WindowOwner(IntPtr handle) {
                Handle = handle;
            }
        }

        /// <summary>
        /// Stores the modeless sync for the dialog.
        /// </summary>
        private static readonly object modelessSync = new object();

        /// <summary>
        /// Stores the modeless thread for the dialog.
        /// </summary>
        private static Thread modelessThread;

        /// <summary>
        /// Stores the modeless context for the dialog.
        /// </summary>
        private static WindowsFormsSynchronizationContext modelessContext;

        /// <summary>
        /// Stores the modeless window for the dialog.
        /// </summary>
        private static UpdateCheckForm modelessWindow;

        /// <summary>
        /// Tracks whether the modeless stopping condition holds.
        /// </summary>
        private static volatile bool modelessStopping;

        /// <summary>
        /// Stores the requested check type for the dialog.
        /// </summary>
        private static CheckType requestedCheckType;

        /// <summary>
        /// Stores the requested owner for the dialog.
        /// </summary>
        private static IWin32Window requestedOwner;

        /// <summary>
        /// Stores the background window for the dialog.
        /// </summary>
        private static UpdateCheckForm backgroundWindow;

        /// <summary>
        /// Determines whether the form provides custom context menus.
        /// </summary>
        private readonly bool useCustomMenu;

        /// <summary>
        /// Determines whether custom menus use managed menu strips.
        /// </summary>
        private readonly bool useContextMenuStrip;

        /// <summary>
        /// Stores the request sync for the dialog.
        /// </summary>
        private readonly object requestSync = new object();

        /// <summary>
        /// Stores the resources for the dialog.
        /// </summary>
        private readonly ComponentResourceManager resources =
            new ComponentResourceManager(typeof(UpdateCheckForm));

        /// <summary>
        /// Stores the active request for the dialog.
        /// </summary>
        private HttpWebRequest activeRequest;

        /// <summary>
        /// Stores the request revision for the dialog.
        /// </summary>
        private int requestRevision;

        /// <summary>
        /// Stores the started, checking and background modal values.
        /// </summary>
        private bool started, checking, backgroundModal;

        /// <summary>
        /// Stores the modal owner for the dialog.
        /// </summary>
        private IWin32Window modalOwner;

        /// <summary>
        /// Stores the modeless owner for the dialog.
        /// </summary>
        private IWin32Window modelessOwner;

        /// <summary>
        /// Stores the owner control for the dialog.
        /// </summary>
        private Control ownerControl;

        /// <summary>
        /// Stores the check type for the dialog.
        /// </summary>
        private CheckType checkType;

        /// <summary>
        /// Stores the current state for the dialog.
        /// </summary>
        private State currentState;

        /// <summary>
        /// Stores the version for the dialog.
        /// </summary>
        private string version;

        /// <summary>
        /// Stores the size for the dialog.
        /// </summary>
        private Size size;

        /// <summary>
        /// Stores the restored window state for the dialog.
        /// </summary>
        private FormWindowState restoredWindowState;

        /// <summary>
        /// Provides the modeless exception notification to subscribers.
        /// </summary>
        public static event ThreadExceptionEventHandler ModelessException;

        /// <summary>
        /// Indicates that update information could not be obtained or processed.
        /// </summary>
        public event ThreadExceptionEventHandler Error;

        /// <summary>
        /// Provides the F7 pressed notification to subscribers.
        /// </summary>
        public event EventHandler F7Pressed;

        /// <summary>
        /// Occurs when the state changes.
        /// </summary>
        public event EventHandler<StateEventArgs> StateChanged;

        /// <summary>
        /// Initializes a new <c>UpdateCheckForm</c> instance.
        /// </summary>
        public UpdateCheckForm() : this(true, true) { }

        /// <summary>
        /// Initializes a new instance with the selected context menu type.
        /// </summary>
        public UpdateCheckForm(bool useContextMenuStrip) : this(useContextMenuStrip, true) { }

        /// <summary>
        /// Initializes a new instance with the selected context menu settings.
        /// </summary>
        public UpdateCheckForm(bool useContextMenuStrip, bool useCustomMenu) {
            InitializeComponent();
            this.useContextMenuStrip = useContextMenuStrip;
            this.useCustomMenu = useCustomMenu;
            Text = Application.ProductName + " — " + GetResourceText("CaptionUpdateCheck", "Update Check");
            label1.Text = GetResourceText("LabelCurrentVersion", "Current version:");
            label3.Text = GetResourceText("LabelAvailableVersion", "Available version:");
            label6.Text = GetResourceText("LabelWebsite", "Website:");
            button.Text = GetResourceText("ButtonClose", "Clos&e");
            toolTip.SetToolTip(linkLabel, GetResourceText("ToolTipVisit", "Visit website"));
            InitializeMenus();
            ActiveControl = button;
            InitializeLocalization();
        }

        /// <summary>
        /// Initializes a new <c>UpdateCheckForm</c> instance.
        /// </summary>
        public UpdateCheckForm(string version) : this(version, true, true) { }

        /// <summary>
        /// Initializes a known-version result with the selected context menu settings.
        /// </summary>
        public UpdateCheckForm(string version, bool useContextMenuStrip, bool useCustomMenu = true)
                : this(useContextMenuStrip, useCustomMenu) {
            this.version = version;
        }

        /// <summary>
        /// Gets whether the form provides custom context menus.
        /// </summary>
        [DefaultValue(true)]
        public bool UseCustomMenu {
            get {
                return useCustomMenu;
            }
        }

        /// <summary>
        /// Gets whether custom menus use managed menu strips.
        /// </summary>
        [DefaultValue(true)]
        public bool UseContextMenuStrip {
            get {
                return useContextMenuStrip;
            }
        }

        /// <summary>
        /// Gets or sets the website URL.
        /// </summary>
        [DefaultValue("")]
        public string WebsiteUrl {
            get {
                return linkLabel.Text;
            }
            set {
                linkLabel.Text = value ?? string.Empty;
            }
        }

        /// <summary>
        /// Gets or sets the update URL.
        /// </summary>
        [DefaultValue("")]
        public string UpdateUrl { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the current version.
        /// </summary>
        public string CurrentVersion { get; set; } = Application.ProductVersion;

        /// <summary>
        /// Gets or sets the success icon.
        /// </summary>
        [DefaultValue(null)]
        public Icon SuccessIcon { get; set; }

        /// <summary>
        /// Shows an update check with the requested owner and window settings.
        /// </summary>
        public static DialogResult Display(IWin32Window owner, bool modalDialog, FormFactory createForm) {
            return Display(owner, modalDialog, CheckType.User, createForm);
        }

        /// <summary>
        /// Shows an update check with the requested owner and window settings.
        /// </summary>
        public static DialogResult Display(IWin32Window owner, bool modalDialog, CheckType checkType,
                FormFactory createForm) {
            if (createForm == null) {
                throw new ArgumentNullException(nameof(createForm));
            }
            if (!modalDialog) {
                IWin32Window windowOwner = owner == null ? null : new WindowOwner(owner.Handle);
                StartModeless(checkType, createForm, windowOwner);
                return DialogResult.None;
            }
            UpdateCheckForm form = backgroundWindow;
            if (form == null || form.IsDisposed || !ReferenceEquals(form.modalOwner, owner)) {
                form = createForm();
            }
            if (checkType != CheckType.User) {
                backgroundWindow = form;
            }
            return form.DisplayModal(owner, checkType);
        }

        /// <summary>
        /// Runs a modal update check for this form and disposes it when the check is finished.
        /// </summary>
        public DialogResult DisplayModal(IWin32Window owner, CheckType checkType) {
            this.checkType = checkType;
            if (checkType == CheckType.User) {
                if (backgroundWindow == this) {
                    backgroundWindow = null;
                }
                backgroundModal = false;
                using (this) {
                    return ShowDialog(owner);
                }
            }
            if (!started) {
                backgroundModal = true;
                modalOwner = owner;
                ownerControl = owner as Control;
                if (ownerControl != null) {
                    ownerControl.Disposed += new EventHandler(OnOwnerDisposed);
                }
                try {
                    BeginCheck();
                } catch {
                    Dispose();
                    throw;
                }
            }
            return DialogResult.None;
        }

        /// <summary>
        /// Starts the modeless update window on its dedicated UI thread.
        /// </summary>
        private static void StartModeless(CheckType checkType, FormFactory createForm, IWin32Window owner) {
            lock (modelessSync) {
                if (modelessThread == null) {
                    modelessStopping = false;
                    requestedCheckType = checkType;
                    requestedOwner = owner;
                    Thread thread = new Thread(() => RunModeless(createForm)) {
                        IsBackground = true,
                        Name = "UpdateCheckForm"
                    };
                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                    modelessThread = thread;
                } else if (!modelessStopping) {
                    if (modelessContext != null) {
                        modelessContext.Post(state => CheckModeless(checkType, createForm, owner), null);
                    } else if (checkType == CheckType.User) {
                        requestedCheckType = checkType;
                        requestedOwner = owner;
                    }
                }
            }
        }

        /// <summary>
        /// Requests closure of the active modeless update window.
        /// </summary>
        public static void CloseModeless() {
            Thread running;
            lock (modelessSync) {
                modelessStopping = true;
                running = modelessThread;
                modelessContext?.Post(StopModeless, null);
            }
            if (running != null && running != Thread.CurrentThread) {
                running.Join();
            }
        }

        /// <summary>
        /// Creates and runs the modeless update window on its UI thread.
        /// </summary>
        private static void RunModeless(FormFactory createForm) {
            WindowsFormsSynchronizationContext context = null;
            Application.ThreadException += new ThreadExceptionEventHandler(OnModelessException);
            try {
                modelessWindow = createForm();
                context = new WindowsFormsSynchronizationContext();
                CheckType checkType;
                IWin32Window owner;
                lock (modelessSync) {
                    if (modelessStopping) {
                        return;
                    }
                    modelessContext = context;
                    checkType = requestedCheckType;
                    owner = requestedOwner;
                }
                CheckModeless(checkType, createForm, owner);
                Application.Run();
            } catch (Exception exception) {
                OnModelessException(null, new ThreadExceptionEventArgs(exception));
            } finally {
                modelessWindow?.Dispose();
                modelessWindow = null;
                Application.ThreadException -= new ThreadExceptionEventHandler(OnModelessException);
                lock (modelessSync) {
                    modelessContext = null;
                    modelessThread = null;
                }
                context?.Dispose();
            }
        }

        /// <summary>
        /// Checks the modeless.
        /// </summary>
        private static void CheckModeless(CheckType checkType, FormFactory createForm, IWin32Window owner) {
            if (modelessStopping) {
                return;
            }
            if (modelessWindow == null || modelessWindow.IsDisposed) {
                modelessWindow = createForm();
            }
            modelessWindow.modelessOwner = owner;
            if (checkType == CheckType.User && modelessWindow.Visible) {
                modelessWindow.ShowModelessWindow();
                return;
            }
            modelessWindow.checkType = checkType;
            if (!modelessWindow.checking) {
                modelessWindow.BeginCheck();
            }
            if (checkType == CheckType.User) {
                modelessWindow.ShowModelessWindow();
            }
        }

        /// <summary>
        /// Shows the modeless window.
        /// </summary>
        private void ShowModelessWindow() {
            ShowInTaskbar = true;
            MinimizeBox = true;
            if (WindowState == FormWindowState.Minimized) {
                WindowState = restoredWindowState;
            }
            if (Visible) {
                Activate();
            } else {
                Show(modelessOwner);
            }
        }

        /// <summary>
        /// Stops the modeless.
        /// </summary>
        private static void StopModeless(object state) {
            modelessWindow?.Close();
            Application.ExitThread();
        }

        /// <summary>
        /// Handles an exception raised by the modeless update window.
        /// </summary>
        private static void OnModelessException(object sender, ThreadExceptionEventArgs e) {
            Trace.TraceError("UpdateCheckForm modeless UI thread failed: {0}", e.Exception);
            ModelessException?.Invoke(sender, e);
        }

        /// <summary>
        /// Handles the resize event.
        /// </summary>
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (WindowState != FormWindowState.Minimized) {
                restoredWindowState = WindowState;
            }
        }

        /// <summary>
        /// Handles the shown event.
        /// </summary>
        protected override void OnShown(EventArgs e) {
            if (StartPosition == FormStartPosition.CenterParent) {
                CenterToParent();
            } else if (StartPosition == FormStartPosition.CenterScreen) {
                CenterToScreen();
            }
            base.OnShown(e);
        }

        /// <summary>
        /// Handles command keys before forwarding unhandled keys to the base implementation.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (keyData == Keys.F7) {
                F7Pressed?.Invoke(this, EventArgs.Empty);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// Handles the form load event.
        /// </summary>
        private void OnFormLoad(object sender, EventArgs e) {
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) {
                return;
            }
            linkLabel.Location = new Point(linkLabel.Location.X + label6.Width + 10, linkLabel.Location.Y);
            button.Select();
            button.Focus();
            if (!started) {
                checkType = CheckType.User;
                BeginCheck();
            }
            size = Size;
            SizeChanged += new EventHandler(OnSizeChanged);
        }

        /// <summary>
        /// Responds when the size changes.
        /// </summary>
        private void OnSizeChanged(object sender, EventArgs e) {
            Form form = (Form)sender;
            if (StartPosition == FormStartPosition.Manual || size.Equals(form.Size)) {
                size = form.Size;
                return;
            }
            Point point = new Point(
                form.Location.X - (form.Width - size.Width) / 2,
                form.Location.Y - (form.Height - size.Height) / 2);
            if (point.X + form.Size.Width > SystemInformation.VirtualScreen.Width) {
                point.X = SystemInformation.VirtualScreen.Width - form.Size.Width;
            } else if (point.X < SystemInformation.VirtualScreen.Left) {
                point.X = SystemInformation.VirtualScreen.Left;
            }
            if (point.Y + form.Size.Height > SystemInformation.VirtualScreen.Height) {
                point.Y = SystemInformation.VirtualScreen.Height - form.Size.Height;
            } else if (point.Y < SystemInformation.VirtualScreen.Top) {
                point.Y = SystemInformation.VirtualScreen.Top;
            }
            form.Location = point;
            size = form.Size;
        }

        /// <summary>
        /// Starts the update request and puts the form into its checking state.
        /// </summary>
        private void BeginCheck() {
            started = true;
            if (!string.IsNullOrEmpty(version)) {
                Response(version);
                if (backgroundModal) {
                    CompleteBackgroundCheck();
                } else if (checkType == CheckType.Auto && currentState == State.UpdateAvailable) {
                    ShowModelessWindow();
                }
                return;
            }
            IntPtr handle = Handle;
            int revision;
            lock (requestSync) {
                revision = ++requestRevision;
            }
            SetState(State.Connecting);
            string url = string.IsNullOrEmpty(UpdateUrl)
                ? WebsiteUrl.TrimEnd('/') + "/api.php?get=ProductLatestVersion"
                : UpdateUrl;
            Thread thread = new Thread(() => CheckForUpdates(url, revision)) {
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal,
                Name = "UpdateCheckForm HTTP"
            };
            thread.Start();
        }

        /// <summary>
        /// Requests available version information and converts the response to an update state.
        /// </summary>
        private void CheckForUpdates(string url, int revision) {
            HttpWebRequest request = null;
            try {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)0xC00
                    | (SecurityProtocolType)0x300;
                request = (HttpWebRequest)WebRequest.Create(url);
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                lock (requestSync) {
                    if (revision != requestRevision) {
                        return;
                    }
                    activeRequest = request;
                }
                string responseVersion = string.Empty;
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream)) {
                    XmlDocument document = new XmlDocument { XmlResolver = null };
                    document.LoadXml(reader.ReadToEnd());
                    foreach (XmlElement element in document.GetElementsByTagName("Version")) {
                        responseVersion = element.InnerText;
                    }
                }
                if (!Regex.IsMatch(responseVersion, @"^\d+\.\d+\.\d+\.\d+$")) {
                    throw new WebException(GetResourceText("MessageInvalidResponse",
                        "Invalid server response"));
                }
                PostResult(revision, responseVersion, null);
            } catch (Exception exception) {
                PostResult(revision, null, exception);
            } finally {
                lock (requestSync) {
                    if (activeRequest == request) {
                        activeRequest = null;
                    }
                }
                request?.Abort();
            }
        }

        /// <summary>
        /// Posts the completed update result to the form's UI thread.
        /// </summary>
        private void PostResult(int revision, string responseVersion, Exception exception) {
            lock (requestSync) {
                if (revision != requestRevision) {
                    Trace.WriteLine("UpdateCheckForm ignored a cancelled HTTP result: " + exception);
                    return;
                }
            }
            try {
                BeginInvoke(new MethodInvoker(() => {
                    if (IsDisposed || Disposing || revision != requestRevision) {
                        return;
                    }
                    if (exception == null) {
                        Response(responseVersion);
                    } else {
                        ReportError(exception);
                        SetState(State.Error, exception.Message);
                    }
                    if (backgroundModal) {
                        CompleteBackgroundCheck();
                    } else if (checkType == CheckType.Auto && currentState == State.UpdateAvailable) {
                        ShowModelessWindow();
                    }
                }));
            } catch (InvalidOperationException dispatchException) {
                Trace.TraceError("UpdateCheckForm could not deliver an HTTP result: {0}", dispatchException);
            }
        }

        /// <summary>
        /// Completes the background check.
        /// </summary>
        private void CompleteBackgroundCheck() {
            try {
                if (checkType == CheckType.Auto && currentState == State.UpdateAvailable) {
                    ShowDialog(modalOwner);
                }
            } finally {
                Dispose();
            }
        }

        /// <summary>
        /// Handles the owner disposed event.
        /// </summary>
        private void OnOwnerDisposed(object sender, EventArgs e) {
            Dispose();
        }

        /// <summary>
        /// Handles response for the dialog.
        /// </summary>
        private void Response(string responseVersion) {
            try {
                label2.Text = CurrentVersion;
                label4.Text = responseVersion;
                SetState(CompareVersion(responseVersion, CurrentVersion) > 0
                    ? State.UpdateAvailable
                    : State.UpToDate);
            } catch (Exception exception) {
                ReportError(exception);
                SetState(State.Error, GetResourceText("MessageUpdateCheckError",
                    "Error checking for updates. Please try again later."));
            }
        }

        /// <summary>
        /// Compares the version.
        /// </summary>
        public static int CompareVersion(string versionA, string versionB) {
            return new Version(versionA).CompareTo(new Version(versionB));
        }

        /// <summary>
        /// Sets the state.
        /// </summary>
        private void SetState(State state) {
            try {
                SetState(state, null);
            } catch (Exception exception) {
                ReportError(exception);
            }
        }

        /// <summary>
        /// Sets the state.
        /// </summary>
        private void SetState(State state, string message) {
            currentState = state;
            checking = state == State.Connecting;
            Cursor = checking ? Cursors.AppStarting : Cursors.Default;
            Image previous = pictureBox.Image;
            switch (state) {
                case State.Connecting:
                    Size = new Size(Size.Width, 158);
                    label1.Visible = false;
                    label2.Visible = false;
                    label3.Visible = false;
                    label4.Visible = false;
                    pictureBox.Image = SystemIcons.Information.ToBitmap();
                    label5.Text = string.IsNullOrEmpty(message)
                        ? GetResourceText("MessageConnecting", "Connecting...")
                        : message;
                    break;
                case State.UpToDate:
                    Size = new Size(Size.Width, 210);
                    label1.Visible = true;
                    label2.Visible = true;
                    label3.Visible = true;
                    label4.Visible = true;
                    label1.Text = GetResourceText("LabelCurrentVersion", "Current version:");
                    label2.Text = CurrentVersion;
                    label3.Text = GetResourceText("LabelAvailableVersion", "Available version:");
                    pictureBox.Image = (SuccessIcon ?? SystemIcons.Information).ToBitmap();
                    label5.Text = string.IsNullOrEmpty(message)
                        ? GetResourceText("MessageUpToDate", "Application is up to date.")
                        : message;
                    break;
                case State.UpdateAvailable:
                    Size = new Size(Size.Width, 210);
                    label1.Visible = true;
                    label2.Visible = true;
                    label3.Visible = true;
                    label4.Visible = true;
                    label1.Text = GetResourceText("LabelCurrentVersion", "Current version:");
                    label2.Text = CurrentVersion;
                    label3.Text = GetResourceText("LabelAvailableVersion", "Available version:");
                    label3.Font = new Font(label3.Font.FontFamily, label3.Font.Size, FontStyle.Bold);
                    label4.Font = new Font(label4.Font.FontFamily, label4.Font.Size, FontStyle.Bold);
                    pictureBox.Image = SystemIcons.Shield.ToBitmap();
                    label5.Text = string.IsNullOrEmpty(message)
                        ? GetResourceText("MessageUpdateAvailable", "An update is available.")
                        : message;
                    label5.Font = new Font(label5.Font.FontFamily, label5.Font.Size, FontStyle.Bold);
                    break;
                default:
                    Size = new Size(Size.Width, 158);
                    label1.Visible = false;
                    label2.Visible = false;
                    label3.Visible = false;
                    label4.Visible = false;
                    pictureBox.Image = SystemIcons.Error.ToBitmap();
                    label5.Text = string.IsNullOrEmpty(message)
                        ? GetResourceText("MessageUpdateCheckError",
                            "Error checking for updates. Please try again later.")
                        : message;
                    break;
            }
            previous?.Dispose();
            StateChanged?.Invoke(this, new StateEventArgs(this, state, label5.Text));
        }

        /// <summary>
        /// Handles cancel request for the dialog.
        /// </summary>
        private void CancelRequest() {
            lock (requestSync) {
                requestRevision++;
                activeRequest?.Abort();
                activeRequest = null;
            }
            if (checking) {
                checking = false;
                StateChanged?.Invoke(this, new StateEventArgs(this, State.Cancelled, string.Empty));
            }
        }

        /// <summary>
        /// Handles the form closed event.
        /// </summary>
        private void OnFormClosed(object sender, FormClosedEventArgs e) {
            CancelRequest();
        }

        /// <summary>
        /// Handles clicks on the close command.
        /// </summary>
        private void OnCloseClick(object sender, EventArgs e) {
            Close();
        }

        /// <summary>
        /// Gets the localized text or the default used when the form resource has no entry.
        /// </summary>
        private string GetResourceText(string name, string defaultText) {
            string text = languageResources.GetString(language + "." + name + ".Text",
                CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(text)) {
                return defaultText;
            }
            return text;
        }

        /// <summary>
        /// Builds the selected context menus for the version, status and website controls.
        /// </summary>
        private void InitializeMenus() {
            if (!useCustomMenu) {
                return;
            }
            string copyVersion = GetResourceText("MenuItemCopyVersion", "&Copy Version");
            string copy = GetResourceText("MenuItemCopy", "&Copy");
            string openWebsite = GetResourceText("MenuItemOpenInDefaultBrowser", "&Open in default browser");
            string copyUrl = GetResourceText("MenuItemCopyUrl", "Copy &URL");
            if (useContextMenuStrip) {
                label2.ContextMenuStrip = CreateCopyMenu(copyVersion);
                label4.ContextMenuStrip = CreateCopyMenu(copyVersion);
                label5.ContextMenuStrip = CreateCopyMenu(copy);
                ContextMenuStrip menu = new ContextMenuStrip(components);
                menu.Items.Add(new ToolStripMenuItem(openWebsite, null, new EventHandler(OpenLink)));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem(copyUrl, null, new EventHandler(CopyText)));
                linkLabel.ContextMenuStrip = menu;
            } else {
                label2.ContextMenu = CreateLegacyCopyMenu(copyVersion);
                label4.ContextMenu = CreateLegacyCopyMenu(copyVersion);
                label5.ContextMenu = CreateLegacyCopyMenu(copy);
                ContextMenu menu = new ContextMenu();
                components.Add(menu);
                menu.MenuItems.Add(new MenuItem(openWebsite, new EventHandler(OpenLink)));
                menu.MenuItems.Add(new MenuItem("-"));
                menu.MenuItems.Add(new MenuItem(copyUrl, new EventHandler(CopyText)));
                linkLabel.ContextMenu = menu;
            }
        }

        /// <summary>
        /// Creates the copy menu.
        /// </summary>
        private ContextMenuStrip CreateCopyMenu(string caption) {
            ContextMenuStrip menu = new ContextMenuStrip(components);
            menu.Items.Add(new ToolStripMenuItem(caption, null, new EventHandler(CopyText)));
            return menu;
        }

        /// <summary>
        /// Creates a classic context menu with a copy command.
        /// </summary>
        private ContextMenu CreateLegacyCopyMenu(string caption) {
            ContextMenu menu = new ContextMenu();
            components.Add(menu);
            menu.MenuItems.Add(new MenuItem(caption, new EventHandler(CopyText)));
            return menu;
        }

        /// <summary>
        /// Handles copy text for the dialog.
        /// </summary>
        private void CopyText(object sender, EventArgs e) {
            try {
                Control source;
                if (useContextMenuStrip) {
                    ContextMenuStrip menu = (ContextMenuStrip)((ToolStripItem)sender).Owner;
                    source = menu.SourceControl;
                } else {
                    source = ((MenuItem)sender).GetContextMenu().SourceControl;
                }
                Clipboard.SetText(source.Text);
            } catch (Exception exception) {
                ReportError(exception);
            }
        }

        /// <summary>
        /// Handles the link clicked event.
        /// </summary>
        private void OnLinkClicked(object sender, LinkLabelLinkClickedEventArgs e) {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle) {
                OpenWebsite();
            }
        }

        /// <summary>
        /// Opens the link.
        /// </summary>
        private void OpenLink(object sender, EventArgs e) {
            OpenWebsite();
        }

        /// <summary>
        /// Opens the website.
        /// </summary>
        private void OpenWebsite() {
            try {
                Process.Start(WebsiteUrl);
                linkLabel.LinkVisited = true;
            } catch (Exception exception) {
                ReportError(exception);
                using (MessageForm message = new MessageForm(this, exception.Message, Text,
                        MessageForm.Buttons.OK, MessageForm.BoxIcon.Error, useContextMenuStrip,
                        useCustomMenu)) {
                    message.F7Pressed += new EventHandler((sender, e) => F7Pressed?.Invoke(sender, e));
                    message.ShowDialog(this);
                }
            }
        }

        /// <summary>
        /// Reports the error.
        /// </summary>
        private void ReportError(Exception exception) {
            Trace.TraceError("UpdateCheckForm operation failed: {0}", exception);
            Error?.Invoke(this, new ThreadExceptionEventArgs(exception));
        }

        /// <summary>
        /// Releases the state and resources created for the current update check.
        /// </summary>
        private void DisposeRuntime() {
            if (backgroundWindow == this) {
                backgroundWindow = null;
            }
            if (ownerControl != null) {
                ownerControl.Disposed -= new EventHandler(OnOwnerDisposed);
                ownerControl = null;
            }
            CancelRequest();
            pictureBox.Image?.Dispose();
            pictureBox.Image = null;
            if (label3.Font != Font) {
                label3.Font.Dispose();
            }
            if (label4.Font != Font) {
                label4.Font.Dispose();
            }
            if (label5.Font != Font) {
                label5.Font.Dispose();
            }
        }

        /// <summary>
        /// Gets or sets the language used by newly created instances.
        /// </summary>
        public static string DefaultLanguage { get; set; } = "en-US";

        /// <summary>
        /// Gets or sets the explicit language without changing Windows or thread culture settings.
        /// </summary>
        [DefaultValue("en-US")]
        public string Language {
            get {
                return language;
            }
            set {
                if (Array.IndexOf(GetSupportedLanguages(), value) < 0) {
                    throw new ArgumentException("Unsupported component language.", nameof(value));
                }
                bool ownsTitle = Text == Application.ProductName + " — "
                    + GetResourceText("CaptionUpdateCheck", "Update Check");
                localizedComponents.Remove(label5);
                BindLocalizedCaption(label5, label5.Text, language);
                language = value;
                ApplyLanguage();
                if (ownsTitle) {
                    Text = Application.ProductName + " — "
                        + GetResourceText("CaptionUpdateCheck", "Update Check");
                }
            }
        }

        /// <summary>
        /// Returns language codes in the component's defined display order.
        /// </summary>
        public static string[] GetSupportedLanguages() {
            return languageResources.GetString("Languages", CultureInfo.InvariantCulture).Split(';');
        }

        /// <summary>
        /// Returns a language's native display name from this component's resources.
        /// </summary>
        public static string GetLanguageName(string code) {
            return languageResources.GetString(code + ".LanguageName", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Records existing menu bindings and applies the host's default language.
        /// </summary>
        private void InitializeLocalization() {
            BindLocalizedMenus(this);
            Language = DefaultLanguage;
        }

        /// <summary>
        /// Applies localized properties while preserving the form's input and event handlers.
        /// </summary>
        private void ApplyLanguage() {
            SuspendLayout();
            try {
                ApplyControlLanguage(this);
                foreach (KeyValuePair<Component, string> binding in localizedComponents) {
                    languageResources.ApplyResources(binding.Key, language + "." + binding.Value,
                        CultureInfo.InvariantCulture);
                    MenuItem classicItem = binding.Key as MenuItem;
                    if (classicItem != null && classicItem.Text.IndexOf('&') < 0) {
                        classicItem.Text = "&" + classicItem.Text;
                    }
                    ToolStripMenuItem stripItem = binding.Key as ToolStripMenuItem;
                    if (stripItem != null && stripItem.Text.IndexOf('&') < 0) {
                        stripItem.Text = "&" + stripItem.Text;
                    }
                }
                AdjustLocalizedLayout();
            } finally {
                ResumeLayout(true);
            }
        }

        /// <summary>
        /// Applies this component's localized properties to its existing named controls.
        /// </summary>
        private void ApplyControlLanguage(Control control) {
            string name = control == this ? "$this" : control.Name;
            languageResources.ApplyResources(control, language + "." + name, CultureInfo.InvariantCulture);
            foreach (Control child in control.Controls) {
                ApplyControlLanguage(child);
            }
        }

        /// <summary>
        /// Records captions belonging to the existing classic and strip context menus.
        /// </summary>
        private void BindLocalizedMenus(Control control) {
            if (control.ContextMenu != null) {
                BindClassicMenu(control.ContextMenu.MenuItems);
            }
            if (control.ContextMenuStrip != null) {
                BindStripMenu(control.ContextMenuStrip.Items);
            }
            foreach (Control child in control.Controls) {
                BindLocalizedMenus(child);
            }
        }

        /// <summary>
        /// Records the semantic resource keys for classic menu items.
        /// </summary>
        private void BindClassicMenu(Menu.MenuItemCollection items) {
            foreach (MenuItem item in items) {
                BindLocalizedCaption(item, item.Text);
                BindClassicMenu(item.MenuItems);
            }
        }

        /// <summary>
        /// Records the semantic resource keys for strip menu items.
        /// </summary>
        private void BindStripMenu(ToolStripItemCollection items) {
            foreach (ToolStripItem item in items) {
                BindLocalizedCaption(item, item.Text);
                ToolStripMenuItem menu = item as ToolStripMenuItem;
                if (menu != null) {
                    BindStripMenu(menu.DropDownItems);
                }
            }
        }

        /// <summary>
        /// Matches an initial component-owned caption to its invariant resource key.
        /// </summary>
        private void BindLocalizedCaption(Component component, string caption, string code = "en-US") {
            ResourceSet texts = languageResources.GetResourceSet(CultureInfo.InvariantCulture, true, false);
            foreach (DictionaryEntry entry in texts) {
                string key = (string)entry.Key;
                if (key.StartsWith(code + ".", StringComparison.Ordinal)
                    && key.EndsWith(".Text", StringComparison.Ordinal)
                    && entry.Value is string
                    && ((string)entry.Value).Replace("&", string.Empty)
                        == caption.Replace("&", string.Empty)) {
                    localizedComponents[component] =
                        key.Substring(code.Length + 1, key.Length - code.Length - 6);
                    return;
                }
            }
        }

        /// <summary>
        /// Updates layout after changing localized captions.
        /// </summary>
        private void AdjustLocalizedLayout() {
            toolTip.SetToolTip(linkLabel, GetResourceText("ToolTipVisit", "Visit website"));
            PerformLayout();
        }
    }
}
