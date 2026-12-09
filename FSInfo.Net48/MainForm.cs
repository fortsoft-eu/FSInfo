/**
 * This is open-source software licensed under the terms of the MIT License.
 *
 * Copyright (c) 2020-2023 Petr Červinka - FortSoft <cervinka@fortsoft.eu>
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
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using FortSoft.Tools;

namespace FSInfo {

    /// <summary>
    /// Displays the RTF document and coordinates the viewer's find, print, About, and Help commands.
    /// </summary>
    public partial class MainForm : Form {

        /// <summary>
        /// Specifies the initial width and height in pixels before the form is fitted to the document.
        /// </summary>
        private const int DefaultWindowSize = 300;

        /// <summary>
        /// Identifies the .NET target and process architecture shown in About.
        /// </summary>
        private const string TargetFramework =
#if NET48
            ".NET Framework 4.8 (x86)";
#elif NET35_CLIENT
            ".NET Framework 3.5 Client (x86)";
#elif NET20
            ".NET Framework 2.0 (x86)";
#else
            ".NET Framework 4.0 Client (x86)";
#endif

        /// <summary>
        /// Copies the document selection and is enabled when the trimmed selection contains text.
        /// </summary>
        private MenuItem copyItem;

        /// <summary>
        /// Selects the entire document and is enabled when part of it remains unselected.
        /// </summary>
        private MenuItem selectAllItem;

        /// <summary>
        /// Repeats the document search forward from the current match.
        /// </summary>
        private MenuItem findNextItem;

        /// <summary>
        /// Repeats the document search backward from the current match.
        /// </summary>
        private MenuItem findPreviousItem;

        /// <summary>
        /// Opens the print dialog for the document.
        /// </summary>
        private MenuItem printItem;

        /// <summary>
        /// Stores the About window for reuse until the main form closes.
        /// </summary>
        private AboutForm aboutForm;

#if NET48
        /// <summary>
        /// Stores print settings shared by the document viewer and information windows.
        /// </summary>
        private readonly Print printSettings = new Print();
#endif

        /// <summary>
        /// Finds a top-level window by its native class name or caption.
        /// </summary>
        /// <param name="className">The native window class to match, or null to match any class.</param>
        /// <param name="title">The window caption to match, or null to match any caption.</param>
        /// <returns>The handle of a matching top-level window, or zero when none is found.</returns>
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string className, string title);

        /// <summary>
        /// Finds a child window by its native class name or caption.
        /// </summary>
        /// <param name="parent">Handle of the window whose children are searched.</param>
        /// <param name="after">
        /// Handle of the child after which to start, or zero to start with the first child.
        /// </param>
        /// <param name="className">The native class of the child window to find.</param>
        /// <param name="title">The child window caption to match, or null to match any caption.</param>
        /// <returns>The handle of a matching child window, or zero when none is found.</returns>
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className,
            string title);

        /// <summary>
        /// Initializes the viewer, attaches document search and printing, and creates the context menus.
        /// </summary>
        public MainForm() {
            InitializeComponent();
            Icon = Program.ApplicationIcon;
            Text = Properties.Resources.CaptionInfo;
            FortSoft.Tools.FindForm.Attach(this, richTextBox);
            TrackFindOwner(this);
#if NET48
            Print.Attach(this, richTextBox);
            Print.SetSettings(richTextBox, printSettings);
#endif
            CreateMenus();
        }

        /// <summary>
        /// Loads the RTF beside the executable and sizes the window to the document when it can be opened.
        /// </summary>
        /// <param name="e">
        /// The WinForms event data forwarded after the startup document opens successfully.
        /// </param>
        protected override void OnLoad(EventArgs e) {
            Size = new Size(DefaultWindowSize, DefaultWindowSize);
            string fileName = Application.ProductName + ".rtf";
            string path = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), fileName);
            try {
                if (!File.Exists(path)) {
                    string message = string.Format(Properties.Resources.MessageCannotOpen, fileName);
                    MessageBox.Show(message, Properties.Resources.CaptionInformation, MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    Close();
                    return;
                }
                richTextBox.LoadFile(path);
                FitStartupDocument();
            } catch (Exception exception) {
                Program.ShowError(this, exception);
                Close();
                return;
            }
            base.OnLoad(e);
        }

        /// <summary>
        /// Fits the form to the document within the monitor's work area and remeasures wrapped content as
        /// needed.
        /// </summary>
        private void FitStartupDocument() {
            Rectangle work = Screen.FromHandle(Handle).WorkingArea;
            int extraWidth = Width - richTextBox.Width;
            int extraHeight = Height - richTextBox.Height;
            Size content;
            int width;
            int height;
            richTextBox.SetNativeWordWrap(false);
            try {
                content = richTextBox.MeasureContents();
                width = Math.Min(Math.Max(Width, content.Width + extraWidth), work.Width);
                height = Math.Min(Math.Max(Height, content.Height + extraHeight), work.Height);
                SetBounds(Left, Top, width, height);
                if (content.Height > 0 && content.Height + extraHeight <= height
                        && content.Width + extraWidth <= width) {
                    richTextBox.HideScrollBarsForFit();
                }
            } finally {
                richTextBox.SetNativeWordWrap(richTextBox.WordWrap);
            }
            if (content.Width + extraWidth > width) {
                content = richTextBox.MeasureContents();
                height = Math.Min(Math.Max(Height, content.Height + extraHeight), work.Height);
            }
            int x = Math.Max(work.Left, Math.Min(Left, work.Right - width));
            int y = Math.Max(work.Top, Math.Min(Top, work.Bottom - height));
            SetBounds(x, y, width, height);
        }

        /// <summary>
        /// Updates the sizing grip for a restored window when the taskbar notification area is available.
        /// </summary>
        /// <param name="e">The WinForms event data forwarded before the sizing grip is updated.</param>
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            bool hasGrip = taskbar != IntPtr.Zero
                && FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null) != IntPtr.Zero;
            SizeGripStyle = hasGrip && WindowState == FormWindowState.Normal
                ? SizeGripStyle.Show
                : SizeGripStyle.Hide;
        }

        /// <summary>
        /// Creates the form and document context menus and binds their commands.
        /// </summary>
        private void CreateMenus() {
            ContextMenu = new ContextMenu(new MenuItem[] {
                new MenuItem("&About...", new EventHandler(ShowAbout))
            });
            copyItem = new MenuItem("&Copy", new EventHandler(CopySelection), Shortcut.CtrlC);
            selectAllItem = new MenuItem("Select &all", new EventHandler(SelectDocument), Shortcut.CtrlA);
            findNextItem = new MenuItem("Find &next", new EventHandler(FindNext), Shortcut.F3);
            findPreviousItem = new MenuItem("Find &previous",
                new EventHandler(FindPrevious), Shortcut.ShiftF3);
            printItem = new MenuItem("&Print...", new EventHandler(PrintDocument), Shortcut.CtrlP);
            ContextMenu viewerMenu = new ContextMenu(new MenuItem[] {
                copyItem,
                new MenuItem("-"),
                selectAllItem,
                new MenuItem("-"),
                new MenuItem("&Find...", new EventHandler(ShowFind), Shortcut.CtrlF),
                findNextItem,
                findPreviousItem,
                new MenuItem("-"),
                printItem,
                new MenuItem("-"),
                new MenuItem("&About...", new EventHandler(ShowAbout))
            });
            viewerMenu.Popup += new EventHandler(UpdateMenu);
            richTextBox.ContextMenu = viewerMenu;
        }

        /// <summary>
        /// Enables the document commands according to the amount of text and the current selection.
        /// </summary>
        /// <param name="sender">The document context menu about to open.</param>
        /// <param name="e">The popup event data.</param>
        private void UpdateMenu(object sender, EventArgs e) {
            int length = richTextBox.TextLength;
            copyItem.Enabled = richTextBox.SelectedText.Trim().Length != 0;
            selectAllItem.Enabled = richTextBox.SelectionLength < length;
            findNextItem.Enabled = length != 0;
            findPreviousItem.Enabled = length != 0;
            printItem.Enabled = length != 0;
        }

        /// <summary>
        /// Handles the viewer shortcuts and delegates unused keys to WinForms.
        /// </summary>
        /// <param name="message">
        /// The WinForms key message passed to the base form if the shortcut is unhandled.
        /// </param>
        /// <param name="keyData">The pressed key and its modifier flags.</param>
        /// <returns>True if the viewer or the base form handled the shortcut.</returns>
        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
            switch (keyData) {
                case Keys.Escape:
                    Close();
                    return true;
                case Keys.F1:
                    ShowHelp();
                    return true;
                case Keys.Control | Keys.A:
                    SelectDocument(this, EventArgs.Empty);
                    return true;
                case Keys.Control | Keys.C:
                    CopySelection(this, EventArgs.Empty);
                    return true;
                case Keys.Control | Keys.F:
                    ShowFind(this, EventArgs.Empty);
                    return true;
                case Keys.F3:
                    FindNext(this, EventArgs.Empty);
                    return true;
                case Keys.Shift | Keys.F3:
                    FindPrevious(this, EventArgs.Empty);
                    return true;
                case Keys.Control | Keys.P:
                    PrintDocument(this, EventArgs.Empty);
                    return true;
                case Keys.Control | Keys.W:
                    richTextBox.WordWrap = !richTextBox.WordWrap;
                    return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        /// <summary>
        /// Copies nonempty trimmed text from the current selection to the clipboard.
        /// </summary>
        /// <param name="sender">The command source used for copying.</param>
        /// <param name="e">The event data supplied by the menu or keyboard command.</param>
        private void CopySelection(object sender, EventArgs e) {
            string selection = richTextBox.SelectedText.Trim();
            if (selection.Length != 0) {
                Clipboard.SetText(selection);
            }
        }

        /// <summary>
        /// Selects all text in the document viewer.
        /// </summary>
        /// <param name="sender">The command source used to select all document text.</param>
        /// <param name="e">The event data supplied by the menu or keyboard command.</param>
        private void SelectDocument(object sender, EventArgs e) {
            richTextBox.SelectAll();
        }

        /// <summary>
        /// Updates Find window placement when a document window activates, moves, or changes size.
        /// </summary>
        /// <param name="owner">
        /// The document or information window that can determine the initial Find placement.
        /// </param>
        private void TrackFindOwner(Form owner) {
            owner.Activated += new EventHandler(UpdateFindOwner);
            owner.LocationChanged += new EventHandler(UpdateFindOwner);
            owner.SizeChanged += new EventHandler(UpdateFindOwner);
        }

        /// <summary>
        /// Sets up the modeless Find window to open within the active document window's monitor work area.
        /// </summary>
        /// <param name="sender">The tracked window that activated, moved, or changed size.</param>
        /// <param name="e">The window event data.</param>
        private void UpdateFindOwner(object sender, EventArgs e) {
            Form owner = (Form)sender;
            if (Form.ActiveForm != owner || owner.WindowState == FormWindowState.Minimized) {
                return;
            }
            Rectangle bounds = owner.Bounds;
            FortSoft.Tools.FindForm.ModelessFactory = delegate {
                FortSoft.Tools.FindForm find = new FortSoft.Tools.FindForm();
                find.Text = Application.ProductName + " - Find";
                find.Icon = Program.FindIcon;
                find.StartPosition = FormStartPosition.Manual;
                Rectangle work = Screen.FromRectangle(bounds).WorkingArea;
                int x = bounds.Left + (bounds.Width - find.Width) / 2;
                int y = bounds.Top + (bounds.Height - find.Height) / 2;
                find.Location = new Point(Math.Max(work.Left, Math.Min(x, work.Right - find.Width)),
                    Math.Max(work.Top, Math.Min(y, work.Bottom - find.Height)));
                find.HelpRequested += new HelpEventHandler((helpSender, helpEvent) => {
                    ShowHelp();
                    helpEvent.Handled = true;
                });
                Program.RememberInformationWindow(find, Program.FindPlacement);
                return find;
            };
        }

        /// <summary>
        /// Opens the Find window for the main document viewer.
        /// </summary>
        /// <param name="sender">The command source that requested the Find window.</param>
        /// <param name="e">The event data supplied by the menu or keyboard command.</param>
        private void ShowFind(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.ShowFor(richTextBox);
        }

        /// <summary>
        /// Searches forward using the current Find criteria.
        /// </summary>
        /// <param name="sender">The command source that requested the next match.</param>
        /// <param name="e">The event data supplied by the menu or keyboard command.</param>
        private void FindNext(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.FindNextFor(richTextBox, false);
        }

        /// <summary>
        /// Searches backward using the current Find criteria.
        /// </summary>
        /// <param name="sender">The command source that requested the previous match.</param>
        /// <param name="e">The event data supplied by the menu or keyboard command.</param>
        private void FindPrevious(object sender, EventArgs e) {
            FortSoft.Tools.FindForm.FindNextFor(richTextBox, true);
        }

        /// <summary>
        /// Opens the print dialog for the entire document while preserving the viewer's selection.
        /// </summary>
        /// <param name="sender">The command source that requested document printing.</param>
        /// <param name="e">The event data supplied by the menu or keyboard command.</param>
        private void PrintDocument(object sender, EventArgs e) {
#if NET48
            int start = richTextBox.SelectionStart;
            int length = richTextBox.SelectionLength;
            if (length == 0) {
                Print.Show(richTextBox);
                return;
            }
            richTextBox.Select(start, 0);
            try {
                Print.Show(richTextBox);
            } finally {
                richTextBox.Select(start, length);
            }
#else
            Print.Show(this, richTextBox.Text, richTextBox.Font, Text,
                exception => Program.ShowError(this, exception));
#endif
        }

        /// <summary>
        /// Creates the About window on demand and shows it modally over the document viewer.
        /// </summary>
        /// <param name="sender">The menu item that requested the About window.</param>
        /// <param name="e">The click event data.</param>
        private void ShowAbout(object sender, EventArgs e) {
            if (aboutForm == null) {
                aboutForm = new AboutForm(false, false);
                aboutForm.Icon = Program.ApplicationIcon;
                aboutForm.StartPosition = FormStartPosition.WindowsDefaultLocation;
                TrackFindOwner(aboutForm);
                aboutForm.Text = "About " + Application.ProductName;
                aboutForm.ProductImage = Program.ApplicationIcon.ToBitmap();
                aboutForm.ProductInformation = Application.ProductName + Environment.NewLine
                    + Properties.Resources.Description + Environment.NewLine + Environment.NewLine
                    + "Version: " + Application.ProductVersion + Environment.NewLine
                    + ApplicationCopyright() + Environment.NewLine + "Target platform: " + TargetFramework;
                aboutForm.WebsiteUrl = Properties.Resources.Website.TrimEnd('/') + "/fsinfo/";
                aboutForm.LicenseText = Program.ReadEmbeddedText("License.txt");
#if NET48
                aboutForm.PrintSettings = printSettings;
#else
                Print.Attach(aboutForm, (TextBoxBase)aboutForm.Controls["textBox"],
                    exception => Program.ShowError(aboutForm, exception));
#endif
            }
            Program.RememberInformationWindow(aboutForm, Program.AboutPlacement);
            aboutForm.ShowDialog(this);
            aboutForm.StartPosition = FormStartPosition.Manual;
        }

        /// <summary>
        /// Reads the copyright notice from the application assembly metadata.
        /// </summary>
        /// <returns>The copyright text stored in the assembly's copyright attribute.</returns>
        private static string ApplicationCopyright() {
            AssemblyCopyrightAttribute attribute = (AssemblyCopyrightAttribute)Attribute.GetCustomAttribute(
                typeof(MainForm).Assembly, typeof(AssemblyCopyrightAttribute));
            return attribute.Copyright;
        }

        /// <summary>
        /// Displays FS Info Help for the current viewer.
        /// </summary>
        private void ShowHelp() {
            HelpForm.Display(this, false, CreateHelp);
        }

        /// <summary>
        /// Configures the Help window with the built-in text, printing, and placement tracking.
        /// </summary>
        /// <returns>
        /// A Help window initialized with the built-in text and the target's print support.
        /// </returns>
        private HelpForm CreateHelp() {
            HelpForm help = new HelpForm(false, false);
            TrackFindOwner(help);
            help.Text = Application.ProductName + " - Help";
            help.Icon = Program.ApplicationIcon;
            help.HelpText = Program.HelpText;
#if NET48
            help.PrintSettings = printSettings;
#else
            Print.Attach(help, (TextBoxBase)help.Controls["textBox"],
                exception => Program.ShowError(help, exception));
#endif
            Program.RememberInformationWindow(help, Program.HelpPlacement);
            return help;
        }

        /// <summary>
        /// Disposes the cached About window and its product image when the viewer closes.
        /// </summary>
        /// <param name="e">The closure reason and event data forwarded to the base form.</param>
        protected override void OnFormClosed(FormClosedEventArgs e) {
            if (aboutForm != null) {
                Image image = aboutForm.ProductImage;
                aboutForm.Dispose();
                if (image != null) {
                    image.Dispose();
                }
            }
            base.OnFormClosed(e);
        }
    }
}
