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
using System.Threading;
using System.Windows.Forms;

namespace FortSoft.Tools {

    /// <summary>
    /// Displays application help and lets the user navigate or search its text.
    /// </summary>
    public partial class HelpForm : Form {
        /// <summary>
        /// Own invariant resources containing every supported language.
        /// </summary>
        private static readonly ComponentResourceManager languageResources =
            new ComponentResourceManager(typeof(HelpForm));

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
        /// Creates a configured Help form on the thread that will display it.
        /// </summary>
        public delegate HelpForm FormFactory();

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
        private static HelpForm modelessWindow;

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
        /// Print configuration associated with the help text.
        /// </summary>
        private Print printSettings;
#endif

        /// <summary>
        /// Window state to restore after Help was minimized.
        /// </summary>
        private FormWindowState restoredWindowState;

        /// <summary>
        /// Occurs when the dedicated Help UI thread reports an exception.
        /// </summary>
        public static event ThreadExceptionEventHandler ModelessException;

        /// <summary>
        /// Occurs when the F7 shortcut is pressed in the dialog.
        /// </summary>
        public event EventHandler F7Pressed;

        /// <summary>
        /// Creates the Help window and initializes the help viewer and its commands.
        /// </summary>
        public HelpForm() : this(true, true) { }

        /// <summary>
        /// Creates the Help window and initializes the help viewer and its commands.
        /// </summary>
        public HelpForm(bool useContextMenuStrip) : this(useContextMenuStrip, true) { }

        /// <summary>
        /// Creates the Help window and initializes the help viewer and its commands.
        /// </summary>
        public HelpForm(bool useContextMenuStrip, bool useCustomMenu) {
            InitializeComponent();
            components = components ?? new Container();
            this.useContextMenuStrip = useContextMenuStrip;
            this.useCustomMenu = useCustomMenu;
            InitializeMenu();
            FortSoft.Tools.FindForm.Attach(this, textBox);
#if NET48
            Print.Attach(this, textBox);
#endif
            ActiveControl = button;
            InitializeLocalization();
        }

#if NET48

        /// <summary>
        /// Gets or sets the print settings used for the help text.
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
        /// Gets whether Help provides its own context menu.
        /// </summary>
        [DefaultValue(true)]
        public bool UseCustomMenu => useCustomMenu;

        /// <summary>
        /// Gets whether Help uses a managed context menu strip.
        /// </summary>
        [DefaultValue(true)]
        public bool UseContextMenuStrip => useContextMenuStrip;

        /// <summary>
        /// Gets or sets the text displayed in the Help viewer.
        /// </summary>
        [DefaultValue("")]
        public string HelpText {
            get {
                return textBox.Text;
            }
            set {
                textBox.Text = (value ?? string.Empty).Replace("\r\n", "\n")
                    .Replace('\r', '\n').Replace("\n", Environment.NewLine);
            }
        }

        /// <summary>
        /// Displays the Help form modally or reuses its modeless window.
        /// </summary>
        /// <param name="owner">Window that owns the modal help dialog.</param>
        /// <param name="modalDialog">Whether to display Help modally.</param>
        /// <param name="createForm">Factory that configures the Help window.</param>
        /// <returns>The modal dialog result, or None after requesting modeless display.</returns>
        public static DialogResult Display(IWin32Window owner, bool modalDialog,
                FormFactory createForm) {
            if (createForm == null) {
                throw new ArgumentNullException(nameof(createForm));
            }
            if (modalDialog) {
                using (HelpForm form = createForm()) {
                    return form.ShowDialog(owner);
                }
            }
            lock (modelessSync) {
                if (modelessThread == null) {
                    modelessStopping = false;
                    Thread thread = new Thread(() => RunModeless(createForm)) {
                        IsBackground = true,
                        Name = "HelpForm"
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
        /// Requests closure of the standalone Help window and its UI thread.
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
        /// Creates the modeless Help window and runs its message loop.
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
        /// Shows or restores the existing Help window.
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
                modelessWindow.WindowState = modelessWindow.restoredWindowState;
            }
            if (modelessWindow.Visible) {
                modelessWindow.Activate();
            } else {
                modelessWindow.Show();
            }
        }

        /// <summary>
        /// Closes the Help window and exits its dedicated message loop.
        /// </summary>
        private static void StopModeless(object state) {
            modelessWindow?.Close();
            Application.ExitThread();
        }

        /// <summary>
        /// Traces a modeless Help failure and forwards it to the registered handlers.
        /// </summary>
        private static void OnModelessException(object sender, ThreadExceptionEventArgs e) {
            Trace.TraceError("HelpForm modeless UI thread failed: {0}", e.Exception);
            ModelessException?.Invoke(sender, e);
        }


        /// <summary>
        /// Builds the Help viewer's search and clipboard menu commands.
        /// </summary>
        private void InitializeMenu() {
            if (!useCustomMenu) {
                return;
            }
            ComponentResourceManager resources = new ComponentResourceManager(typeof(HelpForm));
            string copy = resources.GetString("Copy") ?? "&Copy";
            string selectAll = resources.GetString("SelectAll") ?? "Select &all";
            if (useContextMenuStrip) {
                ContextMenuStrip menu = new ContextMenuStrip(components);
                ToolStripMenuItem copyItem = new ToolStripMenuItem(copy, null, new EventHandler(CopyText),
                    Keys.Control | Keys.C);
                menu.Items.Add(copyItem);
                menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem selectAllItem = new ToolStripMenuItem(selectAll, null,
                    new EventHandler(SelectText),
                    Keys.Control | Keys.A);
                menu.Items.Add(selectAllItem);
                menu.Opening += new CancelEventHandler((sender, e) => {
                    copyItem.Enabled = textBox.SelectionLength > 0;
                    selectAllItem.Enabled = textBox.SelectionLength < textBox.TextLength;
                });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem("&Find...", null,
                    new EventHandler(FindText), Keys.Control | Keys.F));
                menu.Items.Add(new ToolStripMenuItem("Find &next", null,
                    new EventHandler(FindNextText), Keys.F3));
                menu.Items.Add(new ToolStripMenuItem("Find &previous", null,
                    new EventHandler(FindPreviousText),
                    Keys.Shift | Keys.F3));
                textBox.ContextMenuStrip = menu;
            } else {
                ContextMenu menu = new ContextMenu();
                components.Add(menu);
                MenuItem copyItem = new MenuItem(copy, new EventHandler(CopyText), Shortcut.CtrlC);
                menu.MenuItems.Add(copyItem);
                menu.MenuItems.Add(new MenuItem("-"));
                MenuItem selectAllItem = new MenuItem(selectAll,
                    new EventHandler(SelectText), Shortcut.CtrlA);
                menu.MenuItems.Add(selectAllItem);
                menu.Popup += new EventHandler((sender, e) => {
                    copyItem.Enabled = textBox.SelectionLength > 0;
                    selectAllItem.Enabled = textBox.SelectionLength < textBox.TextLength;
                });
                menu.MenuItems.Add(new MenuItem("-"));
                menu.MenuItems.Add(new MenuItem("&Find...", new EventHandler(FindText), Shortcut.CtrlF));
                menu.MenuItems.Add(new MenuItem("Find &next", new EventHandler(FindNextText), Shortcut.F3));
                menu.MenuItems.Add(new MenuItem("Find &previous",
                    new EventHandler(FindPreviousText), Shortcut.ShiftF3));
                textBox.ContextMenu = menu;
            }
        }

        /// <summary>
        /// Opens Find with the help text as its current target.
        /// </summary>
        private void FindText(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.ShowFor(textBox);
        }

        /// <summary>
        /// Repeats the search forward in the help text.
        /// </summary>
        private void FindNextText(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.FindNextFor(textBox, false);
        }

        /// <summary>
        /// Repeats the search backward in the help text.
        /// </summary>
        private void FindPreviousText(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.FindNextFor(textBox, true);
        }

        /// <summary>
        /// Copies the selected help text to the clipboard.
        /// </summary>
        private void CopyText(object sender, EventArgs e) {
            try {
                if (textBox.SelectionLength > 0) {
                    Clipboard.SetText(textBox.SelectedText);
                }
            } catch (Exception exception) {
                Trace.TraceError("Help text copy failed: {0}", exception);
                MessageBox.Show(this, exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Selects the entire help text.
        /// </summary>
        private void SelectText(object sender, EventArgs e) {
            textBox.SelectAll();
        }

        /// <summary>
        /// Closes the Help form through its Close button.
        /// </summary>
        private void OnCloseClick(object sender, EventArgs e) {
            Close();
        }

        /// <summary>
        /// Routes supported keyboard commands in the Help viewer.
        /// </summary>
        private void OnKeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.F7) {
                F7Pressed?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        /// <summary>
        /// Records the state to restore after the Help window is minimized.
        /// </summary>
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (WindowState != FormWindowState.Minimized) {
                restoredWindowState = WindowState;
            }
        }

        /// <summary>
        /// Routes search and other supported shortcuts to the help text control.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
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
            if (keyData == Keys.Enter || keyData == Keys.Escape) {
                button.PerformClick();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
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
