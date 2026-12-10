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

using FortSoft.Tools;
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace FSInfo {

    /// <summary>
    /// Starts FS Info, enforces single-instance execution, and manages application-wide window and error
    /// handling.
    /// </summary>
    internal static class Program {

        /// <summary>
        /// Contains the complete built-in English Help text.
        /// </summary>
        internal const string HelpText = "USING FSINFO\r\n\r\n"
            + "Place FSInfo.rtf in the same folder as FSInfo.exe. FSInfo opens the document when it starts."
            + "\r\n\r\nFINDING TEXT\r\n\r\n"
            + "Ctrl+F opens Find. F3 repeats the search. Hold Shift with F3 to reverse the search direction."
            + "\r\n\r\nVIEWER SHORTCUTS\r\n\r\n"
            + "Ctrl+A selects all text.\r\nCtrl+C copies the selection.\r\nCtrl+P prints the document.\r\n"
            + "Ctrl+W toggles word wrap.\r\nEsc closes the viewer.\r\n";

        /// <summary>
        /// Caches the embedded application icon.
        /// </summary>
        private static Icon applicationIcon;

        /// <summary>
        /// Caches the embedded Find icon.
        /// </summary>
        private static Icon findIcon;

        /// <summary>
        /// Remembers the About window placement during the current process.
        /// </summary>
        internal static readonly PersistWindowState AboutPlacement = CreateInformationPlacement();

        /// <summary>
        /// Remembers the Help window placement during the current process.
        /// </summary>
        internal static readonly PersistWindowState HelpPlacement = CreateInformationPlacement();

        /// <summary>
        /// Remembers the Find window placement during the current process.
        /// </summary>
        internal static readonly PersistWindowState FindPlacement = CreateInformationPlacement();

        /// <summary>
        /// Gets the embedded application icon.
        /// </summary>
        internal static Icon ApplicationIcon {
            get {
                if (applicationIcon == null) {
                    applicationIcon = LoadEmbeddedIcon(9);
                }
                return applicationIcon;
            }
        }

        /// <summary>
        /// Gets the embedded Find icon.
        /// </summary>
        internal static Icon FindIcon {
            get {
                if (findIcon == null) {
                    findIcon = LoadEmbeddedIcon(8);
                }
                return findIcon;
            }
        }

        /// <summary>
        /// Creates an icon from the corresponding embedded resource.
        /// </summary>
        /// <param name="index">The number used in the embedded icon resource name.</param>
        /// <returns>An independent icon that the caller can dispose.</returns>
        private static Icon LoadEmbeddedIcon(int index) {
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream(
                    "FSInfo.Icons." + index + ".ico")) {
                using (Icon icon = new Icon(stream)) {
                    return (Icon)icon.Clone();
                }
            }
        }

        /// <summary>
        /// Loads and scales an embedded icon for the message dialog.
        /// </summary>
        /// <param name="resource">The identifier of the dialog icon to load.</param>
        /// <param name="size">The requested output size.</param>
        /// <returns>A scaled icon owned by the caller.</returns>
        private static Icon LoadMessageIcon(MessageForm.IconResource resource, Size size) {
            using (Icon icon = LoadEmbeddedIcon((int)resource - 1)) {
                return new Icon(icon, size);
            }
        }

        /// <summary>
        /// Starts the single-instance WinForms session and releases the information windows and placement
        /// state on exit.
        /// </summary>
        [STAThread]
        private static void Main() {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) {
                MessageBox.Show(Properties.Resources.MessageApplicationCannotRun, Application.ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

#if NET48
            AppContext.SetSwitch("Switch.System.Windows.Forms.DoNotLoadLatestRichEditControl", true);
#endif
            MessageForm.IconProvider = new MessageForm.IconLoader(LoadMessageIcon);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += new ThreadExceptionEventHandler(OnThreadException);
            AboutForm.ModelessException += new ThreadExceptionEventHandler(OnThreadException);
            HelpForm.ModelessException += new ThreadExceptionEventHandler(OnThreadException);
            FindForm.ModelessException += new ThreadExceptionEventHandler(OnThreadException);
            try {
                SingleInstance.Run(Application.ExecutablePath, CreateMainForm);
            } catch (Exception exception) {
                ShowError(null, exception);
            } finally {
                HelpForm.CloseModeless();
                FindForm.CloseModeless();
                AboutPlacement.Dispose();
                HelpPlacement.Dispose();
                FindPlacement.Dispose();
            }
        }

        /// <summary>
        /// Creates a placement tracker that remembers window state without writing to persistent storage.
        /// </summary>
        /// <returns>
        /// A tracker configured to keep window placement in memory for the current process.
        /// </returns>
        private static PersistWindowState CreateInformationPlacement() {
            PersistWindowState placement = new PersistWindowState {
                SavingOptions = PersistWindowState.PersistWindowStateSavingOptions.None,
                RegistryPath = string.Empty,
                DetectionOptions = PersistWindowState.WindowDetectionOptions.NoDetection
            };
            placement.Error += new EventHandler<PersistWindowStateEventArgs>((sender, e) => {
                System.Diagnostics.Trace.TraceError("FS Info window placement failed: {0}", e.Exception);
            });
            return placement;
        }

        /// <summary>
        /// Configures placement tracking to respect a window's fixed dimensions and maximization settings.
        /// </summary>
        /// <param name="form">The information window whose placement should be remembered.</param>
        /// <param name="placement">The tracker associated with this kind of information window.</param>
        internal static void RememberInformationWindow(Form form, PersistWindowState placement) {
            bool resizable = form.FormBorderStyle == FormBorderStyle.Sizable
                || form.FormBorderStyle == FormBorderStyle.SizableToolWindow;
            placement.DisableSaveWindowState = !form.MaximizeBox;
            placement.FixWidth = !resizable
                || form.MinimumSize.Width > 0 && form.MinimumSize.Width == form.MaximumSize.Width;
            placement.FixHeight = !resizable
                || form.MinimumSize.Height > 0 && form.MinimumSize.Height == form.MaximumSize.Height;
            placement.Parent = form;
        }

        /// <summary>
        /// Creates the document viewer for the single-instance application host.
        /// </summary>
        /// <returns>A new document viewer ready for the single-instance application host.</returns>
        private static Form CreateMainForm() {
            return new MainForm();
        }

        /// <summary>
        /// Displays errors reported by the main or modeless WinForms message loops.
        /// </summary>
        /// <param name="sender">The source of the UI-thread exception notification.</param>
        /// <param name="e">The event data containing the exception to display.</param>
        private static void OnThreadException(object sender, ThreadExceptionEventArgs e) {
            ShowError(null, e.Exception);
        }

        /// <summary>
        /// Shows the exception message in an error dialog owned by the supplied window.
        /// </summary>
        /// <param name="owner">
        /// The window that owns the error dialog, or null if no owner is available.
        /// </param>
        /// <param name="exception">The exception whose message is shown to the user.</param>
        internal static void ShowError(IWin32Window owner, Exception exception) {
            MessageBox.Show(owner, exception.Message, Application.ProductName + " - "
                + Properties.Resources.CaptionError, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        /// <summary>
        /// Reads an embedded text resource by its name within the FS Info assembly.
        /// </summary>
        /// <param name="name">
        /// The resource name relative to the FSInfo manifest prefix, such as License.txt.
        /// </param>
        /// <returns>The complete text stored in the named resource.</returns>
        internal static string ReadEmbeddedText(string name) {
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream("FSInfo." + name)) {
                using (StreamReader reader = new StreamReader(stream)) {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
