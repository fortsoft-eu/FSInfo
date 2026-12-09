/**
 * This is open-source software licensed under the terms of the MIT License.
 *
 * Copyright (c) 2022-2026 Petr Červinka - FortSoft <cervinka@fortsoft.eu>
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

using System.Resources;
using System.Globalization;
using System.Collections.Generic;
using System.Collections;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FortSoft.Tools {

    /// <summary>
    /// Displays application information, a website link, and license text.
    /// </summary>
    public partial class AboutForm : Form {

        /// <summary>
        /// Own invariant resources containing every supported language.
        /// </summary>
        private static readonly ComponentResourceManager languageResources =
            new ComponentResourceManager(typeof(AboutForm));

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
        /// Creates a configured About form on the thread that will display it.
        /// </summary>
        public delegate AboutForm FormFactory();

        /// <summary>
        /// Stores a native text or window rectangle as four edge coordinates.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle {
            /// <summary>
            /// Edge coordinates of the native rectangle.
            /// </summary>
            public int Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Native messages used to measure the license edit area and reset horizontal scrolling.
        /// </summary>
        private const int EmGetRectangle = 0x00B2, WmHorizontalScroll = 0x0114;

        /// <summary>
        /// Native flags used to check whether the license control has a horizontal scrollbar.
        /// </summary>
        private const int WindowStyle = -16, HorizontalScrollStyle = 0x00100000;

        /// <summary>
        /// Native scrollbar identifier and command used to scroll the license back to its left edge.
        /// </summary>
        private const int HorizontalScrollBar = 0, ScrollLeft = 6;

        /// <summary>
        /// Text rendering flags used to measure a license line.
        /// </summary>
        private const TextFormatFlags LicenseMeasureFlags = TextFormatFlags.NoPadding
            | TextFormatFlags.NoPrefix
            | TextFormatFlags.ExpandTabs;

        /// <summary>
        /// Synchronizes access to the shared modeless window and its UI thread.
        /// </summary>
        private static readonly object modelessSync = new object();

        /// <summary>
        /// Dedicated STA thread that owns the modeless window.
        /// </summary>
        private static Thread modelessThread;

        /// <summary>
        /// Synchronization context used to post work to the modeless UI thread.
        /// </summary>
        private static WindowsFormsSynchronizationContext modelessContext;

        /// <summary>
        /// Current modeless form owned by the dedicated UI thread.
        /// </summary>
        private static AboutForm modelessWindow;

        /// <summary>
        /// Indicates that the modeless window and its thread are shutting down.
        /// </summary>
        private static volatile bool modelessStopping;

        /// <summary>
        /// Determines whether the form provides a custom context menu.
        /// </summary>
        private readonly bool useCustomMenu;

        /// <summary>
        /// Determines whether the custom menu uses the managed menu strip.
        /// </summary>
        private readonly bool useContextMenuStrip;
#if NET48

        /// <summary>
        /// Print configuration associated with the license text.
        /// </summary>
        private Print printSettings;
#endif

        /// <summary>
        /// Guards against recursive license layout updates.
        /// </summary>
        private bool layingOut;

        /// <summary>
        /// Sends a native message to a window and returns its result.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Sends a native message to a window and returns its result.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam,
            ref NativeRectangle rectangle);

        /// <summary>
        /// Reads the requested style or value from a native window.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        /// <summary>
        /// Shows or hides the specified native scrollbar.
        /// </summary>
        [DllImport("user32.dll")]
        private static extern bool ShowScrollBar(IntPtr window, int bar, bool show);

        /// <summary>
        /// Occurs when the dedicated About UI thread reports an exception.
        /// </summary>
        public static event ThreadExceptionEventHandler ModelessException;

        /// <summary>
        /// Occurs when the F7 shortcut is pressed in the dialog.
        /// </summary>
        public event EventHandler F7Pressed;

        /// <summary>
        /// Creates the product information dialog and prepares its license and website controls.
        /// </summary>
        public AboutForm() : this(true, true) { }

        /// <summary>
        /// Creates the product information dialog and prepares its license and website controls.
        /// </summary>
        public AboutForm(bool useContextMenuStrip) : this(useContextMenuStrip, true) { }

        /// <summary>
        /// Creates the product information dialog and prepares its license and website controls.
        /// </summary>
        public AboutForm(bool useContextMenuStrip, bool useCustomMenu) {
            InitializeComponent();
            Text = languageResources.GetString("en-US.Caption.Text", CultureInfo.InvariantCulture);
            this.useContextMenuStrip = useContextMenuStrip;
            this.useCustomMenu = useCustomMenu;
            InitializeMenus();
            FortSoft.Tools.FindForm.Attach(this, textBox);
#if NET48
            Print.Attach(this, textBox);
#endif
            ActiveControl = button;
            InitializeLocalization();
        }

#if NET48

        /// <summary>
        /// Gets or sets the print settings used for the license text.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Print PrintSettings {
            get {
                return printSettings;
            }
            set {
                printSettings = value;
                Print.SetSettings(textBox, value);
            }
        }

#endif

        /// <summary>
        /// Gets whether the dialog supplies a custom context menu for its text.
        /// </summary>
        [DefaultValue(true)]
        public bool UseCustomMenu => useCustomMenu;

        /// <summary>
        /// Gets whether the custom menu uses the managed context menu strip.
        /// </summary>
        [DefaultValue(true)]
        public bool UseContextMenuStrip => useContextMenuStrip;

        /// <summary>
        /// Gets or sets the product metadata shown above the license.
        /// </summary>
        [DefaultValue("")]
        public string ProductInformation {
            get {
                return labelProductInfo.Text;
            }
            set {
                labelProductInfo.Text = value;
                PerformLayout();
            }
        }

        /// <summary>
        /// Gets or sets the image displayed beside the product information.
        /// </summary>
        [DefaultValue(null)]
        public Image ProductImage {
            get {
                return pictureBox.Image;
            }
            set {
                pictureBox.Image = value;
            }
        }

        /// <summary>
        /// Gets or sets the link caption displayed on the form.
        /// </summary>
        [DefaultValue("Website:")]
        public string WebsiteLabel {
            get {
                return labelWebsite.Text;
            }
            set {
                labelWebsite.Text = value;
            }
        }

        /// <summary>
        /// Gets or sets the destination used when opening or copying the website link.
        /// </summary>
        [DefaultValue("")]
        public string WebsiteUrl {
            get {
                return linkLabel.Text;
            }
            set {
                linkLabel.Text = value;
                linkLabel.LinkVisited = false;
                toolTip.SetToolTip(linkLabel, value);
            }
        }

        /// <summary>
        /// Gets or sets the license displayed in the read-only text control.
        /// </summary>
        [DefaultValue("")]
        public string LicenseText {
            get {
                return textBox.Text;
            }
            set {
                textBox.Text = NormalizeLicenseText(value);
            }
        }

        /// <summary>
        /// Displays the About form modally or reuses its modeless window.
        /// </summary>
        /// <param name="owner">Window that owns the modal dialog.</param>
        /// <param name="modalDialog">Whether to block the owner until the dialog closes.</param>
        /// <param name="createForm">Factory that initializes the form on its owning thread.</param>
        /// <returns>The modal dialog result, or None after requesting modeless display.</returns>
        public static DialogResult Display(IWin32Window owner, bool modalDialog,
                FormFactory createForm) {
            if (createForm == null) {
                throw new ArgumentNullException(nameof(createForm));
            }
            if (modalDialog) {
                using (AboutForm form = createForm()) {
                    return form.ShowDialog(owner);
                }
            }
            lock (modelessSync) {
                if (modelessThread == null) {
                    modelessStopping = false;
                    Thread thread = new Thread(() => RunModeless(createForm)) {
                        IsBackground = true,
                        Name = "AboutForm"
                    };
                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                    modelessThread = thread;
                } else if (modelessContext != null && !modelessStopping) {
                    modelessContext.Post(state => ShowModelessWindow(createForm), null);
                }
            }
            return DialogResult.None;
        }

        /// <summary>
        /// Requests closure of the modeless window and stops its dedicated UI thread.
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
        /// Creates the modeless window and runs its Windows Forms message loop.
        /// </summary>
        private static void RunModeless(FormFactory createForm) {
            WindowsFormsSynchronizationContext context = null;
            Application.ThreadException += new ThreadExceptionEventHandler(OnModelessException);
            try {
                modelessWindow = createForm();
                context = new WindowsFormsSynchronizationContext();
                lock (modelessSync) {
                    if (modelessStopping) {
                        return;
                    }
                    modelessContext = context;
                }
                ShowModelessWindow(createForm);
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
        /// Shows or restores the About window on its owning UI thread.
        /// </summary>
        private static void ShowModelessWindow(FormFactory createForm) {
            if (modelessStopping) {
                return;
            }
            if (modelessWindow == null || modelessWindow.IsDisposed) {
                modelessWindow = createForm();
            }
            modelessWindow.ShowInTaskbar = true;
            modelessWindow.MinimizeBox = true;
            if (modelessWindow.WindowState == FormWindowState.Minimized) {
                modelessWindow.WindowState = FormWindowState.Normal;
            }
            if (modelessWindow.Visible) {
                modelessWindow.Activate();
            } else {
                modelessWindow.Show();
            }
        }

        /// <summary>
        /// Closes the modeless About window and exits its message loop.
        /// </summary>
        private static void StopModeless(object state) {
            modelessWindow?.Close();
            Application.ExitThread();
        }

        /// <summary>
        /// Traces a modeless UI failure and sends it to the registered error handlers.
        /// </summary>
        private static void OnModelessException(object sender, ThreadExceptionEventArgs e) {
            Trace.TraceError("AboutForm modeless UI thread failed: {0}", e.Exception);
            ModelessException?.Invoke(sender, e);
        }

        /// <summary>
        /// Recalculates the horizontal scrollbar after a license layout or text change.
        /// </summary>
        private void OnLicenseLayoutChanged(object sender, EventArgs e) {
            if (!textBox.IsHandleCreated) {
                return;
            }
            NativeRectangle format = new NativeRectangle();
            SendMessage(textBox.Handle, EmGetRectangle, IntPtr.Zero, ref format);
            Size unconstrained = new Size(int.MaxValue, int.MaxValue);
            Size textSize = TextRenderer.MeasureText(textBox.Text, textBox.Font,
                unconstrained, LicenseMeasureFlags);
            bool needed = textSize.Width > format.Right - format.Left;
            bool visible = (GetWindowLong(textBox.Handle, WindowStyle) & HorizontalScrollStyle) != 0;
            if (needed != visible) {
                if (!needed) {
                    SendMessage(textBox.Handle, WmHorizontalScroll, new IntPtr(ScrollLeft), IntPtr.Zero);
                }
                ShowScrollBar(textBox.Handle, HorizontalScrollBar, needed);
            }
        }

        /// <summary>
        /// Creates the context menus for the product information, website, and license.
        /// </summary>
        private void InitializeMenus() {
            if (!useCustomMenu) {
                return;
            }
            ComponentResourceManager resources = new ComponentResourceManager(typeof(AboutForm));
            string copyInformation = resources.GetString("CopyInformation") ?? "Copy &about information";
            string openWebsite = resources.GetString("OpenWebsite") ?? "&Open in default web browser";
            string copyUrl = resources.GetString("CopyUrl") ?? "Copy &URL";
            string copy = resources.GetString("Copy") ?? "&Copy";
            string selectAll = resources.GetString("SelectAll") ?? "Select &all";
            if (useContextMenuStrip) {
                ContextMenuStrip informationMenu = new ContextMenuStrip(components);
                informationMenu.Items.Add(copyInformation, null, CopyAbout);
                ContextMenuStrip websiteMenu = new ContextMenuStrip(components);
                websiteMenu.Items.Add(openWebsite, null, OpenLink);
                websiteMenu.Items.Add(new ToolStripSeparator());
                websiteMenu.Items.Add(copyUrl, null, CopyLink);
                websiteMenu.Items.Add(new ToolStripSeparator());
                websiteMenu.Items.Add(copyInformation, null, CopyAbout);
                ContextMenuStrip licenseMenu = new ContextMenuStrip(components);
                ToolStripMenuItem copyItem = new ToolStripMenuItem(copy, null, new EventHandler(CopyLicense),
                    Keys.Control | Keys.C);
                licenseMenu.Items.Add(copyItem);
                licenseMenu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem selectAllItem = new ToolStripMenuItem(selectAll, null,
                    new EventHandler(SelectLicense),
                    Keys.Control | Keys.A);
                licenseMenu.Items.Add(selectAllItem);
                licenseMenu.Opening += new CancelEventHandler((sender, e) => {
                    copyItem.Enabled = textBox.SelectionLength > 0;
                    selectAllItem.Enabled = textBox.SelectionLength < textBox.TextLength;
                });
                labelProductInfo.ContextMenuStrip = informationMenu;
                labelWebsite.ContextMenuStrip = informationMenu;
                linkLabel.ContextMenuStrip = websiteMenu;
                licenseMenu.Items.Add(new ToolStripSeparator());
                licenseMenu.Items.Add(new ToolStripMenuItem("&Find...", null, new EventHandler(FindText),
                    Keys.Control | Keys.F));
                licenseMenu.Items.Add(new ToolStripMenuItem("Find &next", null,
                    new EventHandler(FindNextText), Keys.F3));
                licenseMenu.Items.Add(new ToolStripMenuItem("Find &previous", null,
                    new EventHandler(FindPreviousText),
                    Keys.Shift | Keys.F3));
                textBox.ContextMenuStrip = licenseMenu;
            } else {
                ContextMenu informationMenu = new ContextMenu();
                components.Add(informationMenu);
                informationMenu.MenuItems.Add(new MenuItem(copyInformation, new EventHandler(CopyAbout)));
                ContextMenu websiteMenu = new ContextMenu();
                components.Add(websiteMenu);
                websiteMenu.MenuItems.Add(new MenuItem(openWebsite, new EventHandler(OpenLink)));
                websiteMenu.MenuItems.Add(new MenuItem("-"));
                websiteMenu.MenuItems.Add(new MenuItem(copyUrl, new EventHandler(CopyLink)));
                websiteMenu.MenuItems.Add(new MenuItem("-"));
                websiteMenu.MenuItems.Add(new MenuItem(copyInformation, new EventHandler(CopyAbout)));
                ContextMenu licenseMenu = new ContextMenu();
                components.Add(licenseMenu);
                MenuItem copyItem = new MenuItem(copy, new EventHandler(CopyLicense), Shortcut.CtrlC);
                licenseMenu.MenuItems.Add(copyItem);
                licenseMenu.MenuItems.Add(new MenuItem("-"));
                MenuItem selectAllItem = new MenuItem(selectAll,
                    new EventHandler(SelectLicense), Shortcut.CtrlA);
                licenseMenu.MenuItems.Add(selectAllItem);
                licenseMenu.Popup += new EventHandler((sender, e) => {
                    copyItem.Enabled = textBox.SelectionLength > 0;
                    selectAllItem.Enabled = textBox.SelectionLength < textBox.TextLength;
                });
                labelProductInfo.ContextMenu = informationMenu;
                labelWebsite.ContextMenu = informationMenu;
                linkLabel.ContextMenu = websiteMenu;
                licenseMenu.MenuItems.Add(new MenuItem("-"));
                licenseMenu.MenuItems.Add(new MenuItem("&Find...",
                    new EventHandler(FindText), Shortcut.CtrlF));
                licenseMenu.MenuItems.Add(new MenuItem("Find &next",
                    new EventHandler(FindNextText), Shortcut.F3));
                licenseMenu.MenuItems.Add(new MenuItem("Find &previous",
                    new EventHandler(FindPreviousText), Shortcut.ShiftF3));
                textBox.ContextMenu = licenseMenu;
            }
        }

        /// <summary>
        /// Updates license layout after the form or its child controls are arranged.
        /// </summary>
        protected override void OnLayout(LayoutEventArgs e) {
            base.OnLayout(e);
            if (layingOut || !IsHandleCreated || labelProductInfo == null || textBox == null) {
                return;
            }
            layingOut = true;
            try {
                int gap = textBox.Left;
                Size preferred = labelProductInfo.GetPreferredSize(new Size(labelProductInfo.Width, 0));
                labelProductInfo.Height =
                    Math.Max(preferred.Height, pictureBox.Bottom - labelProductInfo.Top);
                panelWebsite.Top = labelProductInfo.Bottom + gap;
                panelWebsite.Height = Math.Max(labelWebsite.PreferredHeight, linkLabel.PreferredHeight);
                int top = panelWebsite.Bottom + gap;
                int difference = top - textBox.Top;
                if (difference != 0) {
                    int height = textBox.Height;
                    ClientSize = new Size(ClientSize.Width, ClientSize.Height + difference);
                    textBox.SetBounds(textBox.Left, top, textBox.Width, height);
                }
            } finally {
                layingOut = false;
            }
        }

        /// <summary>
        /// Opens Find with the license text as its current target.
        /// </summary>
        private void FindText(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.ShowFor(textBox);
        }

        /// <summary>
        /// Repeats the search forward in the license text.
        /// </summary>
        private void FindNextText(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.FindNextFor(textBox, false);
        }

        /// <summary>
        /// Repeats the search backward in the license text.
        /// </summary>
        private void FindPreviousText(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.FindNextFor(textBox, true);
        }

        /// <summary>
        /// Copies the displayed product information to the clipboard.
        /// </summary>
        private void CopyAbout(object sender, EventArgs e) {
            CopyText(ProductInformation + Environment.NewLine + WebsiteLabel + " " + WebsiteUrl);
        }

        /// <summary>
        /// Copies the website address to the clipboard.
        /// </summary>
        private void CopyLink(object sender, EventArgs e) {
            CopyText(WebsiteUrl);
        }

        /// <summary>
        /// Copies the selected license text to the clipboard.
        /// </summary>
        private void CopyLicense(object sender, EventArgs e) {
            CopyText(textBox.SelectedText);
        }

        /// <summary>
        /// Selects the entire license text.
        /// </summary>
        private void SelectLicense(object sender, EventArgs e) {
            textBox.SelectAll();
        }

        /// <summary>
        /// Copies text to the clipboard and reports any failure.
        /// </summary>
        private void CopyText(string text) {
            try {
                if (!string.IsNullOrEmpty(text)) {
                    Clipboard.SetText(text);
                }
            } catch (Exception exception) {
                ReportError(exception);
            }
        }

        /// <summary>
        /// Opens the website associated with the selected link.
        /// </summary>
        private void OnLinkClicked(object sender, LinkLabelLinkClickedEventArgs e) {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle) {
                OpenLink(sender, e);
            }
        }

        /// <summary>
        /// Launches the website using its registered system handler.
        /// </summary>
        private void OpenLink(object sender, EventArgs e) {
            try {
                Process.Start(new ProcessStartInfo(WebsiteUrl) { UseShellExecute = true });
                linkLabel.LinkVisited = true;
            } catch (Exception exception) {
                ReportError(exception);
            }
        }

        /// <summary>
        /// Traces the failure and displays its message in the About dialog.
        /// </summary>
        private void ReportError(Exception exception) {
            Trace.TraceError("About box operation failed: {0}", exception);
            MessageBox.Show(this, exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        /// <summary>
        /// Closes the About form in response to its Close button.
        /// </summary>
        private void OnCloseClick(object sender, EventArgs e) {
            Close();
        }

        /// <summary>
        /// Routes search and other supported shortcuts to the license text control.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
            if (keyData == Keys.F1) {
                OnHelpRequested(new HelpEventArgs(Cursor.Position));
                return true;
            }
            if (keyData == (Keys.Control | Keys.F)) {
                FortSoft.Tools.FindForm.ShowFor(textBox);
                return true;
            }
            if (keyData == Keys.F3 || keyData == (Keys.Shift | Keys.F3)) {
                FortSoft.Tools.FindForm.FindNextFor(textBox, (keyData & Keys.Shift) != 0);
                return true;
            }
#if NET48
            if (keyData == (Keys.Control | Keys.P)) {
                Print.Show(textBox);
                return true;
            }
#endif
            return base.ProcessCmdKey(ref message, keyData);
        }

        /// <summary>
        /// Handles the About form's clipboard, search, or application shortcuts.
        /// </summary>
        private void OnKeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.F7) {
                F7Pressed?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        /// <summary>
        /// Trims the license and recognizes standard MIT headings before display.
        /// </summary>
        private static string NormalizeLicenseText(string value) {
            string text = (value ?? string.Empty).TrimStart('\uFEFF').Trim();
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            string heading = end < 0 ? text : text.Substring(0, end);
            heading = string.Join(" ", heading.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (string.Equals(heading, "MIT License", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(heading,
                        "This is open-source software licensed under the terms of the MIT License.",
                        StringComparison.OrdinalIgnoreCase)) {
                text = end < 0 ? string.Empty : text.Substring(end).Trim();
            }
            return text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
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
                string previousTitle = languageResources.GetString(language + ".Caption.Text",
                    CultureInfo.InvariantCulture);
                bool ownsTitle = Text == previousTitle;
                language = value;
                ApplyLanguage();
                if (ownsTitle) {
                    Text = languageResources.GetString(language + ".Caption.Text",
                        CultureInfo.InvariantCulture);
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
        private void BindLocalizedCaption(Component component, string caption) {
            ResourceSet texts = languageResources.GetResourceSet(CultureInfo.InvariantCulture, true, false);
            foreach (DictionaryEntry entry in texts) {
                string key = (string)entry.Key;
                if (key.StartsWith("en-US.", StringComparison.Ordinal)
                        && key.EndsWith(".Text", StringComparison.Ordinal)
                        && entry.Value is string
                        && ((string)entry.Value).Replace("&", string.Empty)
                            == caption.Replace("&", string.Empty)) {
                    localizedComponents[component] = key.Substring(6, key.Length - 11);
                    return;
                }
            }
        }

        /// <summary>
        /// Updates layout after changing localized captions.
        /// </summary>
        private void AdjustLocalizedLayout() {
            PerformLayout();
        }

    }
}
