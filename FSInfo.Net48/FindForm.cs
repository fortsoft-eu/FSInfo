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

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Resources;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

namespace FortSoft.Tools {

    /// <summary>
    /// Presents the user interface for finding text.
    /// </summary>
    public partial class FindForm : Form {

        /// <summary>
        /// Own invariant resources containing every supported language.
        /// </summary>
        private static readonly ComponentResourceManager languageResources =
            new ComponentResourceManager(typeof(FindForm));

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
        /// Stores native rectangle edges used for the combo box edit area.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle {

            /// <summary>
            /// Edge coordinates of the native rectangle.
            /// </summary>
            public int Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Describes the native combo box and its edit and list child windows.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ComboInfo {

            /// <summary>
            /// Size of the native information structure in bytes.
            /// </summary>
            public int Size;

            /// <summary>
            /// Rectangles of the editable portion and dropdown button.
            /// </summary>
            public NativeRectangle Item, Button;

            /// <summary>
            /// Native state of the combo box dropdown button.
            /// </summary>
            public int State;

            /// <summary>
            /// Handles of the combo box, edit, and list windows.
            /// </summary>
            public IntPtr Combo, Edit, List;
        }

        /// <summary>
        /// Carries native font measurements used to align dialog text.
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TextMetrics {

            /// <summary>
            /// Vertical font measurements from the device context.
            /// </summary>
            public int Height, Ascent, Descent, InternalLeading, ExternalLeading;

            /// <summary>
            /// Horizontal font metrics, weight, and device aspect.
            /// </summary>
            public int AverageWidth, MaximumWidth, Weight, Overhang, AspectX, AspectY;

            /// <summary>
            /// Character codes reported in the native font metrics.
            /// </summary>
            public char First, Last, Default, Break;

            /// <summary>
            /// Style, pitch, and character set reported for the selected font.
            /// </summary>
            public byte Italic, Underlined, StruckOut, Pitch, Charset;
        }

        /// <summary>
        /// Reads native combo box information, including child window handles.
        /// </summary>
        [DllImport("user32.dll")]
        private static extern bool GetComboBoxInfo(IntPtr window, ref ComboInfo info);

        /// <summary>
        /// Sends a native message to a window and returns its result.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam,
            ref NativeRectangle rectangle);

        /// <summary>
        /// Translates coordinates between the specified windows.
        /// </summary>
        [DllImport("user32.dll")]
        private static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Point point, int count);

        /// <summary>
        /// Reads metrics for the font currently selected into the device context.
        /// </summary>
        [DllImport("gdi32.dll", EntryPoint = "GetTextMetricsW")]
        private static extern bool GetTextMetrics(IntPtr dc, out TextMetrics metrics);

        /// <summary>
        /// Selects a GDI object into the device context and returns the previous object.
        /// </summary>
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);

        /// <summary>
        /// Releases the specified GDI object.
        /// </summary>
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr value);

        /// <summary>
        /// Creates a configured Find window on its owning UI thread.
        /// </summary>
        public delegate FindForm FormFactory();

        /// <summary>
        /// Performs a search in a custom target using the supplied options and direction.
        /// </summary>
        public delegate void SearchCallback(TextSearch options, bool keepFocus);

        /// <summary>
        /// Synchronizes access to the shared modeless window and its UI thread.
        /// </summary>
        private static readonly object modelessSync = new object();

        /// <summary>
        /// Holds requests received before the modeless Find UI thread is ready.
        /// </summary>
        private static readonly List<Action<FindForm>> pending = new List<Action<FindForm>>();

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
        private static FindForm modelessWindow;

        /// <summary>
        /// Indicates that the modeless window and its thread are shutting down.
        /// </summary>
        private static volatile bool modelessStopping;

        /// <summary>
        /// Control currently attached to the shared Find window.
        /// </summary>
        private static Control target;

        /// <summary>
        /// Search handler supplied by a target that performs its own matching.
        /// </summary>
        private static SearchCallback externalSearch;

        /// <summary>
        /// Optional print command supplied by the active search target.
        /// </summary>
        private static MethodInvoker externalPrint;

        /// <summary>
        /// Indicates whether the active target can be searched.
        /// </summary>
        private static bool targetHasText;

        /// <summary>
        /// Changes when the target changes so queued searches can detect stale requests.
        /// </summary>
        private static int targetGeneration;

        /// <summary>
        /// Text control that received the most recent matched selection.
        /// </summary>
        private static TextBoxBase lastTarget;

        /// <summary>
        /// Starting offset of the previous match.
        /// </summary>
        private static int lastMatchStart = -1;

        /// <summary>
        /// Length of the previous match.
        /// </summary>
        private static int lastMatchLength;

        /// <summary>
        /// Most recently accepted query and matching options.
        /// </summary>
        private TextSearch currentSearch;

        /// <summary>
        /// Suppresses selection notifications while the search history is updated.
        /// </summary>
        private bool changingHistory;

        /// <summary>
        /// Guards against recursive baseline alignment.
        /// </summary>
        private bool aligning;

        /// <summary>
        /// Occurs when the dedicated Find UI thread reports an exception.
        /// </summary>
        public static event ThreadExceptionEventHandler ModelessException;

        /// <summary>
        /// Gets or sets the factory used to create the shared modeless Find window.
        /// </summary>
        public static FormFactory ModelessFactory { get; set; }

        /// <summary>
        /// Gets or sets whether Insert enables character overwrite in the search field.
        /// </summary>
        [DefaultValue(false)]
        public bool OverwriteEnabled {
            get {
                return comboBoxFind.OverwriteEnabled;
            }
            set {
                comboBoxFind.OverwriteEnabled = value;
            }
        }

        /// <summary>
        /// Creates the search dialog and initializes its controls.
        /// </summary>
        public FindForm() : this(null) { }

        /// <summary>
        /// Creates the search dialog with optional captions for its edit menu.
        /// </summary>
        public FindForm(FortSoft.Controls.ContextMenu.CaptionProvider captionProvider) {
            InitializeComponent();
            components = components ?? new Container();
            if (LicenseManager.UsageMode != LicenseUsageMode.Designtime) {
                new FortSoft.Controls.ContextMenu(comboBoxFind, components, captionProvider: captionProvider);
            }
            UpdateFindButton();
            InitializeLocalization();
        }

        /// <summary>
        /// Connects the host and text control to the shared Find commands.
        /// </summary>
        public static void Attach(Form form, TextBoxBase textBox) {
            form.Activated += new EventHandler((sender, e) => SetTarget(textBox));
            textBox.Enter += new EventHandler((sender, e) => SetTarget(textBox));
            textBox.TextChanged += new EventHandler((sender, e) => {
                lock (modelessSync) {
                    if (target == textBox) {
                        targetHasText = textBox.TextLength > 0;
                    }
                }
                RefreshTarget();
            });
            form.Disposed += new EventHandler((sender, e) => {
                lock (modelessSync) {
                    if (target == textBox) {
                        target = null;
                        targetHasText = false;
                        targetGeneration++;
                        lastTarget = null;
                    }
                }
                RefreshTarget();
            });
        }

        /// <summary>
        /// Shows Find with the specified control as the current search target.
        /// </summary>
        public static void ShowFor(TextBoxBase textBox) {
            SetTarget(textBox);
            Display(form => form.ShowSearch());
        }

        /// <summary>
        /// Repeats the saved search against the specified target in the requested direction.
        /// </summary>
        /// <param name="textBox">Text control to search.</param>
        /// <param name="reverse">Whether to invert the saved search direction.</param>
        public static void FindNextFor(TextBoxBase textBox, bool reverse) {
            SetTarget(textBox);
            Display(form => form.Search(reverse, false));
        }

        /// <summary>
        /// Shows Find with the specified control as the current search target.
        /// </summary>
        public static void ShowFor(Control control, SearchCallback search,
                MethodInvoker print = null) {
            SetTarget(control, search, print);
            Display(form => form.ShowSearch());
        }

        /// <summary>
        /// Repeats the saved search against the specified target in the requested direction.
        /// </summary>
        /// <param name="control">The custom search target.</param>
        /// <param name="search">Callback used to search the target.</param>
        /// <param name="reverse">Whether to invert the saved search direction.</param>
        /// <param name="print">Optional operation for printing from the search target.</param>
        public static void FindNextFor(Control control, SearchCallback search,
                bool reverse, MethodInvoker print = null) {
            SetTarget(control, search, print);
            Display(form => form.Search(reverse, false));
        }

        /// <summary>
        /// Sets the active search target and resets the match when the target changes.
        /// </summary>
        private static void SetTarget(Control control, SearchCallback search, MethodInvoker print) {
            if (control == null) {
                throw new ArgumentNullException(nameof(control));
            }
            if (search == null) {
                throw new ArgumentNullException(nameof(search));
            }
            lock (modelessSync) {
                if (target != control || externalSearch != search) {
                    targetGeneration++;
                    lastTarget = null;
                    lastMatchStart = -1;
                }
                target = control;
                externalSearch = search;
                externalPrint = print;
                targetHasText = !control.IsDisposed;
            }
            RefreshTarget();
        }

        /// <summary>
        /// Dispatches an action to the modeless Find window, creating its UI thread when needed.
        /// </summary>
        /// <param name="action">Operation to run on the Find window.</param>
        /// <param name="createForm">Optional factory used only when a new Find window is needed.</param>
        public static void Display(Action<FindForm> action, FormFactory createForm = null) {
            if (action == null) {
                throw new ArgumentNullException(nameof(action));
            }
            lock (modelessSync) {
                if (modelessStopping && modelessThread != null) {
                    return;
                }
                modelessStopping = false;
                if (modelessContext != null) {
                    modelessContext.Post(state => action(modelessWindow), null);
                } else {
                    pending.Add(action);
                    if (modelessThread == null) {
                        FormFactory factory = createForm ?? ModelessFactory ?? (() => new FindForm());
                        Thread thread = new Thread(() => RunModeless(factory)) {
                            IsBackground = true,
                            Name = "FindForm"
                        };
                        thread.SetApartmentState(ApartmentState.STA);
                        thread.Start();
                        modelessThread = thread;
                    }
                }
            }
        }

        /// <summary>
        /// Closes the shared Find window and requests shutdown of its UI thread.
        /// </summary>
        public static void CloseModeless() {
            Thread running;
            lock (modelessSync) {
                modelessStopping = true;
                running = modelessThread;
                modelessContext?.Post(state => {
                    modelessWindow.Close();
                    Application.ExitThread();
                }, null);
            }
            if (running != null && running != Thread.CurrentThread) {
                running.Join();
            }
        }

        /// <summary>
        /// Creates Find, posts requests queued during startup, and runs its message loop.
        /// </summary>
        private static void RunModeless(FormFactory createForm) {
            WindowsFormsSynchronizationContext context = null;
            Application.ThreadException += new ThreadExceptionEventHandler(OnModelessException);
            try {
                modelessWindow = createForm();
                IntPtr handle = modelessWindow.Handle;
                context = new WindowsFormsSynchronizationContext();
                lock (modelessSync) {
                    if (modelessStopping) {
                        return;
                    }
                    modelessContext = context;
                    foreach (Action<FindForm> action in pending) {
                        context.Post(state => action(modelessWindow), null);
                    }
                    pending.Clear();
                }
                Application.Run();
            } catch (Exception exception) {
                OnModelessException(null, new ThreadExceptionEventArgs(exception));
            } finally {
                modelessWindow?.Dispose();
                Application.ThreadException -= new ThreadExceptionEventHandler(OnModelessException);
                lock (modelessSync) {
                    modelessWindow = null;
                    modelessThread = null;
                    modelessContext = null;
                    pending.Clear();
                }
                context?.Dispose();
            }
        }

        /// <summary>
        /// Traces a Find UI thread failure and forwards it to the error handlers.
        /// </summary>
        private static void OnModelessException(object sender, ThreadExceptionEventArgs e) {
            Trace.TraceError("FindForm modeless UI thread failed: {0}", e.Exception);
            ModelessException?.Invoke(sender, e);
        }

        /// <summary>
        /// Sets the active search target and resets the match when the target changes.
        /// </summary>
        private static void SetTarget(TextBoxBase textBox) {
            lock (modelessSync) {
                if (target != textBox) {
                    targetGeneration++;
                    lastTarget = null;
                    lastMatchStart = -1;
                }
                target = textBox;
                externalSearch = null;
                externalPrint = null;
                targetHasText = !textBox.IsDisposed && textBox.TextLength > 0;
            }
            RefreshTarget();
        }

        /// <summary>
        /// Schedules a refresh of the Find controls after the search target changes.
        /// </summary>
        private static void RefreshTarget() {
            lock (modelessSync) {
                if (!modelessStopping) {
                    modelessContext?.Post(state => modelessWindow.UpdateFindButton(), null);
                }
            }
        }

        /// <summary>
        /// Enables Find when both a usable target and a search query are available.
        /// </summary>
        private void UpdateFindButton() {
            lock (modelessSync) {
                buttonFind.Enabled = targetHasText && comboBoxFind.Text.Length > 0;
            }
        }

        /// <summary>
        /// Shows the Find dialog and selects the current query for editing.
        /// </summary>
        private void ShowSearch() {
            lock (modelessSync) {
                if (!targetHasText) {
                    return;
                }
            }
            if (WindowState == FormWindowState.Minimized) {
                WindowState = FormWindowState.Normal;
            }
            Show();
            Activate();
            comboBoxFind.Focus();
            comboBoxFind.SelectAll();
        }

        /// <summary>
        /// Reads the current query, direction, and matching options from the dialog.
        /// </summary>
        private TextSearch ReadOptions() {
            return new TextSearch {
                Text = comboBoxFind.Text,
                MatchCase = checkBoxCaseSensitive.Checked,
                Backward = checkBoxBackward.Checked,
                WholeWords = checkBoxWholeWords.Checked,
                StartsWith = checkBoxStartsWith.Checked,
                EndsWith = checkBoxEndsWith.Checked,
                RegularExpression = checkBoxRegEx.Checked
            };
        }

        /// <summary>
        /// Runs the requested search or forwards it to the attached target.
        /// </summary>
        private void Search(bool reverse, bool keepFocus) {
            TextSearch options = keepFocus ? ReadOptions() : currentSearch;
            if (options == null || options.Text.Length == 0) {
                ShowSearch();
                return;
            }
            currentSearch = options;
            if (keepFocus) {
                RememberSearch(options);
            }
            Control edit;
            SearchCallback search;
            int generation;
            lock (modelessSync) {
                edit = target;
                search = externalSearch;
                generation = targetGeneration;
            }
            if (edit == null) {
                return;
            }
            try {
                edit.BeginInvoke(new MethodInvoker(() => {
                    lock (modelessSync) {
                        if (modelessStopping
                                || edit.IsDisposed
                                || target != edit
                                || generation != targetGeneration) {
                            return;
                        }
                    }
                    if (search != null) {
                        TextSearch request = options.Copy();
                        request.Backward = options.Backward != reverse;
                        search(request, keepFocus);
                    } else {
                        SelectMatch((TextBoxBase)edit, generation, options, reverse, keepFocus);
                    }
                }));
            } catch (InvalidOperationException exception) {
                Trace.TraceError("Posting text search failed: {0}", exception);
            }
            if (keepFocus) {
                comboBoxFind.Focus();
                comboBoxFind.SelectAll();
            }
        }

        /// <summary>
        /// Selects the next match if the original target is still active.
        /// </summary>
        private static void SelectMatch(TextBoxBase edit, int generation,
                TextSearch options, bool reverse, bool keepFocus) {
            if (edit.IsDisposed) {
                return;
            }
            try {
                lock (modelessSync) {
                    if (modelessStopping || target != edit || generation != targetGeneration) {
                        return;
                    }
                }
                List<TextSearch.Match> matches = TextSearch.Find(edit.Text, options);
                if (matches.Count == 0) {
                    ReportSearchMessage(edit, generation, GetSearchText("MessageNotFound"),
                        MessageBoxIcon.Information, keepFocus);
                    return;
                }
                TextSearch.Match match;
                lock (modelessSync) {
                    if (modelessStopping || target != edit || generation != targetGeneration) {
                        return;
                    }
                    bool repeatEmpty = lastTarget == edit
                        && lastMatchLength == 0
                        && edit.SelectionLength == 0
                        && edit.SelectionStart == lastMatchStart;
                    match = TextSearch.Select(matches, edit.SelectionStart, edit.SelectionLength,
                        options.Backward != reverse, repeatEmpty, lastMatchStart);
                    lastTarget = edit;
                    lastMatchStart = match.Start;
                    lastMatchLength = match.Length;
                }
                if (!keepFocus) {
                    edit.FindForm().Activate();
                    edit.Focus();
                }
                edit.Select(match.Start, match.Length);
                edit.ScrollToCaret();
            } catch (Exception exception) {
                Trace.TraceError("Text search failed: {0}", exception);
                ReportSearchMessage(edit, generation, exception.Message, MessageBoxIcon.Error, keepFocus);
            }
        }

        /// <summary>
        /// Gets search notifications in the explicit language of the active search window.
        /// </summary>
        private static string GetSearchText(string name) {
            string code = modelessWindow == null ? DefaultLanguage : modelessWindow.Language;
            return languageResources.GetString(code + "." + name + ".Text", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Shows a search result or error only for the target that issued the search.
        /// </summary>
        private static void ReportSearchMessage(TextBoxBase edit, int generation,
                string message, MessageBoxIcon icon, bool keepFocus) {
            lock (modelessSync) {
                if (modelessStopping || target != edit || generation != targetGeneration) {
                    return;
                }
                if (keepFocus && modelessContext != null) {
                    modelessContext.Post(state => MessageBox.Show(modelessWindow, message,
                        modelessWindow.Text, MessageBoxButtons.OK, icon), null);
                    return;
                }
            }
            string code = modelessWindow == null ? DefaultLanguage : modelessWindow.Language;
            MessageForm.BoxIcon boxIcon = icon == MessageBoxIcon.Error
                ? MessageForm.BoxIcon.Error
                : MessageForm.BoxIcon.Information;
            string caption = GetSearchText("SearchTitle");
            using (MessageForm dialog = new MessageForm(edit.FindForm(), message, caption,
                    MessageForm.Buttons.OK, boxIcon)) {
                dialog.Language = code;
                dialog.ShowDialog(edit.FindForm());
            }
        }

        /// <summary>
        /// Stores the query and options in the recent search history.
        /// </summary>
        private void RememberSearch(TextSearch options) {
            changingHistory = true;
            for (int index = comboBoxFind.Items.Count - 1; index >= 0; index--) {
                if (((TextSearch)comboBoxFind.Items[index]).Text == options.Text) {
                    comboBoxFind.Items.RemoveAt(index);
                }
            }
            comboBoxFind.Items.Insert(0, options);
            if (comboBoxFind.Items.Count > 30) {
                comboBoxFind.Items.RemoveAt(30);
            }
            comboBoxFind.Text = options.Text;
            changingHistory = false;
        }

        /// <summary>
        /// Restores the saved matching options for a selected search history entry.
        /// </summary>
        private void OnCommitted(object sender, EventArgs e) {
            if (changingHistory) {
                return;
            }
            TextSearch recentSearch = comboBoxFind.SelectedItem as TextSearch;
            if (recentSearch == null) {
                return;
            }
            checkBoxCaseSensitive.Checked = recentSearch.MatchCase;
            checkBoxBackward.Checked = recentSearch.Backward;
            checkBoxWholeWords.Checked = recentSearch.WholeWords;
            checkBoxStartsWith.Checked = recentSearch.StartsWith;
            checkBoxEndsWith.Checked = recentSearch.EndsWith;
            checkBoxRegEx.Checked = recentSearch.RegularExpression;
        }

        /// <summary>
        /// Focuses the query and selects its text after a history entry is chosen.
        /// </summary>
        private void OnSelectedIndexChanged(object sender, EventArgs e) {
            OnCommitted(sender, e);
        }

        /// <summary>
        /// Refreshes command availability after an edit to the query.
        /// </summary>
        private void OnQueryChanged(object sender, EventArgs e) {
            UpdateFindButton();
        }

        /// <summary>
        /// Searches using the current query and the active direction.
        /// </summary>
        private void OnFindButtonClick(object sender, EventArgs e) {
            Search((ModifierKeys & Keys.Shift) != 0, true);
        }

        /// <summary>
        /// Adjusts the matching options when regular expression mode changes.
        /// </summary>
        private void OnRegExCheckedChanged(object sender, EventArgs e) {
            bool regex = checkBoxRegEx.Checked;
            if (regex) {
                checkBoxWholeWords.Checked = false;
                checkBoxStartsWith.Checked = false;
                checkBoxEndsWith.Checked = false;
            }
            checkBoxWholeWords.Enabled = !regex;
            checkBoxStartsWith.Enabled = !regex;
            checkBoxEndsWith.Enabled = !regex;
        }

        /// <summary>
        /// Focuses and selects the current query when Find becomes active.
        /// </summary>
        private void OnActivated(object sender, EventArgs e) {
            comboBoxFind.Focus();
            comboBoxFind.SelectAll();
        }

        /// <summary>
        /// Releases timers used for tracking search and mouse input.
        /// </summary>
        private void OnFormClosing(object sender, FormClosingEventArgs e) {
            if (!modelessStopping && e.CloseReason == CloseReason.UserClosing) {
                e.Cancel = true;
                Hide();
            }
        }

        /// <summary>
        /// Closes or hides the Find dialog through its Close button.
        /// </summary>
        private void OnCloseClick(object sender, EventArgs e) {
            Close();
        }

        /// <summary>
        /// Realigns the search controls after their layout changes.
        /// </summary>
        protected override void OnLayout(LayoutEventArgs e) {
            base.OnLayout(e);
            if (aligning || !IsHandleCreated || comboBoxFind == null) {
                return;
            }
            aligning = true;
            try {
                int buttonRight = buttonFind.Right;
                int buttonWidth = Math.Max(buttonFind.GetPreferredSize(Size.Empty).Width,
                    buttonClose.GetPreferredSize(Size.Empty).Width);
                buttonFind.Width = buttonWidth;
                buttonClose.Width = buttonWidth;
                buttonFind.Left = buttonRight - buttonWidth;
                buttonClose.Left = buttonRight - buttonWidth;
                int inputRight = comboBoxFind.Right;
                int inputLeft = labelFind.Left + labelFind.PreferredSize.Width
                    + labelFind.Margin.Right + comboBoxFind.Margin.Left;
                comboBoxFind.SetBounds(inputLeft, comboBoxFind.Top, Math.Max(1, inputRight - inputLeft),
                    comboBoxFind.Height);
                Align(labelFind, comboBoxFind);
                Align(buttonFind, comboBoxFind);
                Align(buttonClose, checkBoxWholeWords);
                float dpi;
                using (Graphics graphics = CreateGraphics()) {
                    dpi = graphics.DpiX;
                }
                int margin = (int)Math.Round(12.0 * dpi / 96);
                int gap = (int)Math.Round(6.0 * dpi / 96);
                int firstWidth = Math.Max(checkBoxCaseSensitive.PreferredSize.Width,
                    Math.Max(checkBoxBackward.PreferredSize.Width, checkBoxWholeWords.PreferredSize.Width));
                int secondLeft = Math.Max((int)Math.Round(140.0 * dpi / 96),
                    checkBoxCaseSensitive.Left + firstWidth + gap);
                checkBoxStartsWith.Left = secondLeft;
                checkBoxEndsWith.Left = secondLeft;
                checkBoxRegEx.Left = secondLeft;
                int secondWidth = Math.Max(checkBoxStartsWith.PreferredSize.Width,
                    Math.Max(checkBoxEndsWith.PreferredSize.Width, checkBoxRegEx.PreferredSize.Width));
                int width = secondLeft + secondWidth + gap + buttonFind.Width + margin;
                int height = Math.Max(checkBoxRegEx.Bottom, buttonClose.Bottom) + margin;
                Size minimum = SizeFromClientSize(new Size(width, height));
                MinimumSize = minimum;
                MaximumSize = new Size(SystemInformation.MaxWindowTrackSize.Width, minimum.Height);
            } finally {
                aligning = false;
            }
        }

        /// <summary>
        /// Realigns the search controls using the updated font.
        /// </summary>
        protected override void OnFontChanged(EventArgs e) {
            base.OnFontChanged(e);
            PerformLayout();
        }

        /// <summary>
        /// Updates the search controls after a system appearance change.
        /// </summary>
        protected override void OnSystemColorsChanged(EventArgs e) {
            base.OnSystemColorsChanged(e);
            PerformLayout();
        }

        /// <summary>
        /// Routes search, help, closing, and other supported dialog shortcuts.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
            if (keyData == Keys.F1) {
                OnHelpRequested(new HelpEventArgs(MousePosition));
                return true;
            }
            if (keyData == (Keys.Control | Keys.F)) {
                comboBoxFind.Focus();
                comboBoxFind.SelectAll();
                return true;
            }
            if (keyData == Keys.F3 || keyData == (Keys.Shift | Keys.F3)) {
                Search((keyData & Keys.Shift) != 0, true);
                return true;
            }
#if NET48
            if (keyData == (Keys.Control | Keys.P)) {
                Control edit;
                MethodInvoker print;
                lock (modelessSync) {
                    edit = target;
                    print = externalPrint;
                }
                if (edit != null && !edit.IsDisposed) {
                    try {
                        edit.BeginInvoke(new MethodInvoker(() => {
                            if (!edit.IsDisposed) {
                                if (print != null) {
                                    print();
                                } else {
                                    TextBoxBase textBox = edit as TextBoxBase;
                                    if (textBox != null) {
                                        Print.Show(textBox);
                                    }
                                }
                            }
                        }));
                    } catch (InvalidOperationException exception) {
                        Trace.TraceError("Posting text printing failed: {0}", exception);
                    }
                }
                return true;
            }
#endif
            if (keyData == (Keys.Control | Keys.A) && comboBoxFind.ContainsFocus) {
                comboBoxFind.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        /// <summary>
        /// Moves a control so its text baseline matches the reference control.
        /// </summary>
        private static void Align(Control control, Control reference) {
            control.Top = reference.Top + Baseline(reference) - Baseline(control);
        }

        /// <summary>
        /// Calculates the rendered text baseline for a dialog control.
        /// </summary>
        private static int Baseline(Control control) {
            using (Graphics graphics = control.CreateGraphics()) {
                TextMetrics metrics = Metrics(graphics, control.Font);
                if (control is System.Windows.Forms.ComboBox) {
                    ComboInfo info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
                    if (!GetComboBoxInfo(control.Handle, ref info)) {
                        throw new InvalidOperationException("Reading the combo box text rectangle failed.");
                    }
                    NativeRectangle format = new NativeRectangle();
                    SendMessage(info.Edit, 0x00B2, IntPtr.Zero, ref format);
                    Point origin = new Point(format.Left, format.Top);
                    MapWindowPoints(info.Edit, control.Handle, ref origin, 1);
                    return origin.Y + metrics.Ascent;
                }
                Rectangle content = control.ClientRectangle;
                if (control is Button && Application.RenderWithVisualStyles) {
                    VisualStyleElement element = VisualStyleElement.Button.PushButton.Normal;
                    VisualStyleRenderer renderer = new VisualStyleRenderer(element);
                    content = renderer.GetBackgroundContentRectangle(graphics, content);
                }
                content = new Rectangle(content.Left + control.Padding.Left,
                    content.Top + control.Padding.Top, content.Width - control.Padding.Horizontal,
                    content.Height - control.Padding.Vertical);
                if (control is Label) {
                    return content.Top + metrics.Ascent;
                }
                return content.Top + (content.Height - metrics.Height) / 2 + metrics.Ascent;
            }
        }

        /// <summary>
        /// Measures the specified font using the graphics device context.
        /// </summary>
        private static TextMetrics Metrics(Graphics graphics, Font font) {
            IntPtr dc = graphics.GetHdc();
            IntPtr nativeFont = font.ToHfont();
            IntPtr previous = SelectObject(dc, nativeFont);
            try {
                TextMetrics metrics;
                if (!GetTextMetrics(dc, out metrics)) {
                    throw new InvalidOperationException("Reading the control font metrics failed.");
                }
                return metrics;
            } finally {
                SelectObject(dc, previous);
                DeleteObject(nativeFont);
                graphics.ReleaseHdc(dc);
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
