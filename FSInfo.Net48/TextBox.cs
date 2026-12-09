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
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FortSoft.Controls {

    /// <summary>
    /// Extends the Windows Forms edit control with word and line selection and overwrite mode.
    /// </summary>
    public class TextBox : System.Windows.Forms.TextBox {

        /// <summary>
        /// Implements multi-click text selection through the native edit window.
        /// </summary>
        internal sealed class SelectionWindow : NativeWindow, IDisposable {

            /// <summary>
            /// Identifies which boundaries a selection gesture should use.
            /// </summary>
            private enum SelectionUnit {

                /// <summary>
                /// No selection gesture is active.
                /// </summary>
                None,

                /// <summary>
                /// The underlying edit control handles selection.
                /// </summary>
                Native,

                /// <summary>
                /// Extends the selection to whole character groups.
                /// </summary>
                Word,

                /// <summary>
                /// Extends the selection to whole logical lines.
                /// </summary>
                Line
            }

            /// <summary>
            /// Groups characters for word and punctuation selection.
            /// </summary>
            private enum CharacterType {

                /// <summary>
                /// A character belonging to a word.
                /// </summary>
                Word,

                /// <summary>
                /// Whitespace other than a line break.
                /// </summary>
                Space,

                /// <summary>
                /// A character treated as punctuation for selection.
                /// </summary>
                Punctuation,

                /// <summary>
                /// A carriage return or line feed.
                /// </summary>
                LineBreak
            }

            /// <summary>
            /// Holds the native formatting rectangle of the edit control.
            /// </summary>
            [StructLayout(LayoutKind.Sequential)]
            private struct NativeRectangle {

                /// <summary>
                /// Edge coordinates of the native rectangle.
                /// </summary>
                public int Left, Top, Right, Bottom;
            }

            /// <summary>
            /// Stores the native message used to interpret dialog key input.
            /// </summary>
            [StructLayout(LayoutKind.Sequential)]
            private struct NativeMessage {

                /// <summary>
                /// Window handle receiving the native message.
                /// </summary>
                public IntPtr Window;

                /// <summary>
                /// Identifier of the native message.
                /// </summary>
                public uint Message;

                /// <summary>
                /// Native parameters attached to the message.
                /// </summary>
                public IntPtr WParam, LParam;

                /// <summary>
                /// System timestamp associated with the native message.
                /// </summary>
                public uint Time;

                /// <summary>
                /// Screen position reported in the native message.
                /// </summary>
                public Point Position;
            }

            /// <summary>
            /// Last native message before the edit window is destroyed.
            /// </summary>
            private const int WmNonClientDestroy = 0x0082;

            /// <summary>
            /// Native messages that invalidate the current selection gesture.
            /// </summary>
            private const int WmKillFocus = 0x0008, WmSetText = 0x000C, WmCancelMode = 0x001F;

            /// <summary>
            /// Native messages for key handling and vertical scrolling.
            /// </summary>
            private const int WmGetDialogCode = 0x0087, WmKeyDown = 0x0100, WmChar = 0x0102,
                WmVerticalScroll = 0x0115;

            /// <summary>
            /// Native mouse messages used for selection gestures.
            /// </summary>
            private const int WmMouseMove = 0x0200, WmLeftDown = 0x0201, WmLeftUp = 0x0202,
                WmLeftDoubleClick = 0x0203;

            /// <summary>
            /// Native notification that the edit no longer owns mouse capture.
            /// </summary>
            private const int WmCaptureChanged = 0x0215;

            /// <summary>
            /// Native edit commands for selection, format bounds, and line offsets.
            /// </summary>
            private const int EmSetSelection = 0x00B1, EmGetRectangle = 0x00B2, EmLineIndex = 0x00BB;

            /// <summary>
            /// Native edit commands for replacing or locating text.
            /// </summary>
            private const int EmReplaceSelection = 0x00C2, EmFirstVisibleLine = 0x00CE,
                EmCharFromPosition = 0x00D7;

            /// <summary>
            /// Text box attached to the native selection window.
            /// </summary>
            private readonly System.Windows.Forms.TextBox textBox;

            /// <summary>
            /// Repeats a vertical scroll while a selection is dragged beyond the text area.
            /// </summary>
            private readonly Timer scrollTimer;

            /// <summary>
            /// Snapshot of the edit text at the beginning of a selection gesture.
            /// </summary>
            private string selectionText;

            /// <summary>
            /// Consecutive click count and bounds of the original selection anchor.
            /// </summary>
            private int clickCount, anchorStart, anchorEnd;

            /// <summary>
            /// Time of the previous qualifying click.
            /// </summary>
            private uint clickTime;

            /// <summary>
            /// Position of the previous qualifying click and the current selection pointer.
            /// </summary>
            private Point clickPoint, mousePoint;

            /// <summary>
            /// Selection boundary currently used for dragging.
            /// </summary>
            private SelectionUnit unit;

            /// <summary>
            /// Indicates that the component's owned resources have been released.
            /// </summary>
            private bool disposed;

            /// <summary>
            /// Sends a native message to a window and returns its result.
            /// </summary>
            [DllImport("user32.dll", EntryPoint = "SendMessageW")]
            private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam,
                IntPtr lParam);

            /// <summary>
            /// Sends a native message to a window and returns its result.
            /// </summary>
            [DllImport("user32.dll", EntryPoint = "SendMessageW")]
            private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam,
                ref NativeRectangle rectangle);

            /// <summary>
            /// Reads the requested Windows character classification for Unicode text.
            /// </summary>
            [DllImport("kernel32.dll", ExactSpelling = true)]
            private static extern bool GetStringTypeW(uint type, ref ushort character, int count,
                out ushort classification);

            /// <summary>
            /// Hooks the edit window to support multi-click and drag selection.
            /// </summary>
            internal SelectionWindow(System.Windows.Forms.TextBox textBox) {
                if (textBox == null) {
                    throw new ArgumentNullException(nameof(textBox));
                }
                this.textBox = textBox;
                scrollTimer = new Timer {
                    Interval = 50
                };
                scrollTimer.Tick += new EventHandler(delegate {
                    if (unit == SelectionUnit.Word || unit == SelectionUnit.Line) {
                        UpdateSelection(mousePoint, true);
                    }
                });
                textBox.HandleCreated += new EventHandler(OnHandleCreated);
                textBox.HandleDestroyed += new EventHandler(OnHandleDestroyed);
                textBox.TextChanged += new EventHandler(OnTextChanged);
                textBox.Disposed += new EventHandler(OnDisposed);
                if (textBox.IsHandleCreated) {
                    AssignHandle(textBox.Handle);
                }
            }

            /// <summary>
            /// Gets whether the attached edit currently has a valid native handle.
            /// </summary>
            private bool IsHandleCreated => textBox.IsHandleCreated;

            /// <summary>
            /// Gets the text read by the native selection window.
            /// </summary>
            private string Text => textBox.Text;

            /// <summary>
            /// Gets the length of the text in the attached edit.
            /// </summary>
            private int TextLength => textBox.TextLength;

            /// <summary>
            /// Gets the number of characters currently selected in the edit.
            /// </summary>
            private int SelectionLength => textBox.SelectionLength;

            /// <summary>
            /// Gets whether the attached edit displays multiple lines.
            /// </summary>
            private bool Multiline => textBox.Multiline;

            /// <summary>
            /// Gets the edit's client area in control coordinates.
            /// </summary>
            private Rectangle ClientRectangle => textBox.ClientRectangle;

            /// <summary>
            /// Gets the modifier keys active during selection.
            /// </summary>
            private static Keys ModifierKeys => Control.ModifierKeys;

            /// <summary>
            /// Gets or sets whether the edit captures mouse input during a selection gesture.
            /// </summary>
            private bool Capture {
                get {
                    return textBox.Capture;
                }
                set {
                    textBox.Capture = value;
                }
            }

            /// <summary>
            /// Gives input focus to the attached edit control.
            /// </summary>
            private bool Focus() {
                return textBox.Focus();
            }

            /// <summary>
            /// Unpacks signed client coordinates from the native mouse message.
            /// </summary>
            private static Point MousePoint(IntPtr position) {
                long packed = position.ToInt64();
                return new Point(unchecked((short)packed), unchecked((short)(packed >> 16)));
            }

            /// <summary>
            /// Packs signed client coordinates for use in a native edit message.
            /// </summary>
            private static IntPtr PackMousePoint(Point point) {
                return new IntPtr(unchecked((int)((uint)(ushort)point.Y << 16 | (ushort)point.X)));
            }

            /// <summary>
            /// Stops auto-scrolling and releases mouse capture for the current gesture.
            /// </summary>
            private void EndSelection() {
                unit = SelectionUnit.None;
                selectionText = null;
                if (!disposed) {
                    scrollTimer?.Stop();
                }
                if (IsHandleCreated && Capture) {
                    Capture = false;
                }
            }

            /// <summary>
            /// Resets the click sequence and ends the current selection gesture.
            /// </summary>
            private void CancelSelectionGesture() {
                clickCount = 0;
                EndSelection();
            }

            /// <summary>
            /// Checks whether the click falls within the system's double-click time and area.
            /// </summary>
            private bool ContinuesClickSequence(Point point, uint time) {
                if (clickCount == 0 || unchecked(time - clickTime) > SystemInformation.DoubleClickTime) {
                    return false;
                }
                Size size = SystemInformation.DoubleClickSize;
                int width = Math.Max(1, size.Width), height = Math.Max(1, size.Height);
                Rectangle area = new Rectangle(clickPoint.X - width / 2, clickPoint.Y - height / 2,
                    width, height);
                return area.Contains(point);
            }

            /// <summary>
            /// Reads the area in which Windows lays out the edit text.
            /// </summary>
            private Rectangle FormattingRectangle() {
                NativeRectangle area = new NativeRectangle();
                SendMessage(Handle, EmGetRectangle, IntPtr.Zero, ref area);
                if (area.Right > area.Left && area.Bottom > area.Top) {
                    return Rectangle.FromLTRB(area.Left, area.Top, area.Right, area.Bottom);
                }
                return ClientRectangle;
            }

            /// <summary>
            /// Maps a client point to a full character offset in the edit text.
            /// </summary>
            private int SelectionPosition(Point point) {
                Rectangle area = FormattingRectangle();
                point.X = Math.Max(area.Left, Math.Min(point.X, Math.Max(area.Left, area.Right - 1)));
                point.Y = Math.Max(area.Top, Math.Min(point.Y, Math.Max(area.Top, area.Bottom - 1)));
                uint hit = unchecked((uint)SendMessage(Handle, EmCharFromPosition,
                    IntPtr.Zero, PackMousePoint(point)).ToInt64());
                int reference = Multiline
                    ? SendMessage(Handle, EmLineIndex, new IntPtr(hit >> 16), IntPtr.Zero).ToInt32()
                    : SendMessage(Handle, EmFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if (reference < 0) {
                    return 0;
                }
                int position = reference + unchecked((ushort)((ushort)hit - (ushort)reference));
                return Math.Min(position, TextLength);
            }

            /// <summary>
            /// Classifies a character for selecting words, spaces, punctuation, or line breaks.
            /// </summary>
            private static CharacterType SelectionCharacterType(char character) {
                if (character == '\r' || character == '\n') {
                    return CharacterType.LineBreak;
                }
                ushort value = character, basic, extended;
                GetStringTypeW(1, ref value, 1, out basic);
                GetStringTypeW(4, ref value, 1, out extended);
                if (character == '_'
                        || character >= 0x0300 && character <= 0x036F
                        || character >= 0x1AB0 && character <= 0x1AFF
                        || character >= 0x1DC0 && character <= 0x1DFF
                        || character >= 0x20D0 && character <= 0x20FF
                        || character >= 0xFE20 && character <= 0xFE2F
                        || (basic & 0x0104) != 0 || (extended & 0x0007) != 0) {
                    return CharacterType.Word;
                }
                if ((basic & 0x0008) == 0) {
                    return CharacterType.Punctuation;
                }
                return CharacterType.Space;
            }

            /// <summary>
            /// Finds both boundaries of the character group that contains the specified offset.
            /// </summary>
            private void SelectionWordBounds(int position, out int start, out int end) {
                start = end = position;
                if (selectionText.Length == 0) {
                    return;
                }
                if (position == selectionText.Length) {
                    position--;
                }
                CharacterType type = SelectionCharacterType(selectionText[position]);
                if (type == CharacterType.LineBreak) {
                    return;
                }
                start = position;
                end = position + 1;
                while (start > 0 && SelectionCharacterType(selectionText[start - 1]) == type) {
                    start--;
                }
                while (end < selectionText.Length && SelectionCharacterType(selectionText[end]) == type) {
                    end++;
                }
            }

            /// <summary>
            /// Finds the beginning and end of the logical line containing the offset.
            /// </summary>
            private void SelectionLineBounds(int position, out int start, out int end) {
                if (position > 0
                        && position < selectionText.Length
                        && selectionText[position] == '\n'
                        && selectionText[position - 1] == '\r') {
                    position--;
                }
                start = position;
                while (start > 0
                        && selectionText[start - 1] != '\r'
                        && selectionText[start - 1] != '\n') {
                    start--;
                }
                end = position;
                while (end < selectionText.Length
                        && selectionText[end] != '\r'
                        && selectionText[end] != '\n') {
                    end++;
                }
            }

            /// <summary>
            /// Scrolls the edit vertically while the pointer is outside its text area.
            /// </summary>
            private void ScrollSelection(Point point) {
                Rectangle area = FormattingRectangle();
                scrollTimer.Stop();
                if (point.Y < area.Top || point.Y >= area.Bottom) {
                    SendMessage(Handle, WmVerticalScroll,
                        new IntPtr(point.Y < area.Top ? 0 : 1), IntPtr.Zero);
                    scrollTimer.Start();
                }
            }

            /// <summary>
            /// Extends the selected word or line range from the original anchor to the pointer.
            /// </summary>
            private void UpdateSelection(Point point, bool scroll) {
                mousePoint = point;
                if (scroll) {
                    ScrollSelection(point);
                }
                int position = SelectionPosition(point);
                if (position >= anchorStart && position <= anchorEnd) {
                    SendMessage(Handle, EmSetSelection, new IntPtr(anchorStart), new IntPtr(anchorEnd));
                    return;
                }
                int start, end;
                if (unit == SelectionUnit.Line) {
                    SelectionLineBounds(position, out start, out end);
                } else {
                    SelectionWordBounds(position, out start, out end);
                }
                clickCount = 0;
                SendMessage(Handle, EmSetSelection,
                    new IntPtr(position < anchorStart ? anchorEnd : anchorStart),
                    new IntPtr(position < anchorStart ? start : end));
            }

            /// <summary>
            /// Captures the initial word or line range and starts a multi-click selection gesture.
            /// </summary>
            private void BeginSelection(Point point) {
                selectionText = Text;
                int position = SelectionPosition(point);
                unit = clickCount == 3 ? SelectionUnit.Line : SelectionUnit.Word;
                if (unit == SelectionUnit.Line) {
                    SelectionLineBounds(position, out anchorStart, out anchorEnd);
                } else {
                    SelectionWordBounds(position, out anchorStart, out anchorEnd);
                }
                mousePoint = point;
                Capture = true;
                SendMessage(Handle, EmSetSelection, new IntPtr(anchorStart), new IntPtr(anchorEnd));
            }

            /// <summary>
            /// Tracks consecutive left clicks and begins word or line selection when appropriate.
            /// </summary>
            private void LeftButtonDown(ref Message message) {
                EndSelection();
                if ((message.WParam.ToInt64() & 0x000C) != 0) {
                    clickCount = 0;
                    base.WndProc(ref message);
                    return;
                }
                Focus();
                if (disposed || !IsHandleCreated) {
                    return;
                }
                Point point = MousePoint(message.LParam);
                uint time = unchecked((uint)Environment.TickCount);
                if (!ContinuesClickSequence(point, time)) {
                    clickCount = 1;
                } else if (clickCount == 2) {
                    clickCount = 3;
                } else {
                    clickCount = 2;
                }
                clickPoint = point;
                clickTime = time;
                if (clickCount >= 2) {
                    BeginSelection(point);
                    message.Result = IntPtr.Zero;
                    return;
                }
                unit = SelectionUnit.Native;
                message.Msg = WmLeftDown;
                base.WndProc(ref message);
            }

            /// <summary>
            /// Handles the Select All shortcut in the native edit control.
            /// </summary>
            internal void SelectAllForShortcut() {
                CancelSelectionGesture();
                SendMessage(Handle, EmSetSelection, IntPtr.Zero, new IntPtr(-1));
            }

            /// <summary>
            /// Lets the edit receive Select All while preserving standard Tab navigation.
            /// </summary>
            private void GetDialogCode(ref Message message) {
                base.WndProc(ref message);
                long result = message.Result.ToInt64();
                if (message.WParam.ToInt64() == (int)Keys.Tab) {
                    result &= ~0x0006;
                }
                if (message.LParam != IntPtr.Zero) {
                    NativeMessage key = (NativeMessage)Marshal.PtrToStructure(message.LParam,
                        typeof(NativeMessage));
                    if (key.Message == WmKeyDown
                        && key.WParam.ToInt64() == (int)Keys.A
                        && (ModifierKeys & Keys.Control) != 0
                            || key.Message == WmChar && key.WParam.ToInt64() == 1) {
                        result |= 0x0004;
                    }
                }
                message.Result = new IntPtr(result);
            }

            /// <summary>
            /// Routes native input messages for the edit selection behavior.
            /// </summary>
            protected override void WndProc(ref Message message) {
                switch (message.Msg) {
                    case WmGetDialogCode:
                        GetDialogCode(ref message);
                        return;
                    case WmLeftDown:
                    case WmLeftDoubleClick:
                        LeftButtonDown(ref message);
                        return;
                    case WmMouseMove:
                        if (unit == SelectionUnit.Word || unit == SelectionUnit.Line) {
                            if ((message.WParam.ToInt64() & 1) != 0) {
                                UpdateSelection(MousePoint(message.LParam), true);
                            } else {
                                CancelSelectionGesture();
                            }
                            message.Result = IntPtr.Zero;
                            return;
                        }
                        break;
                    case WmLeftUp:
                        if (unit == SelectionUnit.Word || unit == SelectionUnit.Line) {
                            UpdateSelection(MousePoint(message.LParam), false);
                            EndSelection();
                            message.Result = IntPtr.Zero;
                            return;
                        }
                        if (unit == SelectionUnit.Native) {
                            unit = SelectionUnit.None;
                            base.WndProc(ref message);
                            if (SelectionLength != 0) {
                                clickCount = 0;
                            }
                            return;
                        }
                        break;
                    case WmCaptureChanged:
                        if (message.LParam != Handle && unit != SelectionUnit.None) {
                            CancelSelectionGesture();
                        }
                        break;
                    case WmKeyDown:
                        CancelSelectionGesture();
                        if (message.WParam.ToInt64() == (int)Keys.A && (ModifierKeys & Keys.Control) != 0) {
                            SelectAllForShortcut();
                            message.Result = IntPtr.Zero;
                            return;
                        }
                        break;
                    case WmChar:
                        if (message.WParam.ToInt64() == 1) {
                            SelectAllForShortcut();
                            message.Result = IntPtr.Zero;
                            return;
                        }
                        break;
                    case WmNonClientDestroy:
                    case WmCancelMode:
                    case WmKillFocus:
                    case WmSetText:
                    case EmReplaceSelection:
                    case 0x0204:
                    case 0x0206:
                    case 0x0207:
                    case 0x0209:
                    case 0x020B:
                    case 0x020D:
                        CancelSelectionGesture();
                        break;
                }
                base.WndProc(ref message);
            }

            /// <summary>
            /// Attaches the selection window when the edit receives a native handle.
            /// </summary>
            private void OnHandleCreated(object sender, EventArgs e) {
                AssignHandle(textBox.Handle);
            }

            /// <summary>
            /// Releases the selection hook when the edit handle is destroyed.
            /// </summary>
            private void OnHandleDestroyed(object sender, EventArgs e) {
                CancelSelectionGesture();
                ReleaseHandle();
            }

            /// <summary>
            /// Cancels multi-click selection when the underlying text changes.
            /// </summary>
            private void OnTextChanged(object sender, EventArgs e) {
                CancelSelectionGesture();
            }

            /// <summary>
            /// Releases resources when the attached edit control is disposed.
            /// </summary>
            private void OnDisposed(object sender, EventArgs e) {
                Dispose();
            }

            /// <summary>
            /// Unsubscribes from the edit and releases the selection hook and timer.
            /// </summary>
            public void Dispose() {
                if (!disposed) {
                    CancelSelectionGesture();
                    disposed = true;
                    scrollTimer.Dispose();
                    textBox.HandleCreated -= new EventHandler(OnHandleCreated);
                    textBox.HandleDestroyed -= new EventHandler(OnHandleDestroyed);
                    textBox.TextChanged -= new EventHandler(OnTextChanged);
                    textBox.Disposed -= new EventHandler(OnDisposed);
                    ReleaseHandle();
                }
            }
        }

        /// <summary>
        /// Native selection hook owned by this text box.
        /// </summary>
        private readonly SelectionWindow selection;

        /// <summary>
        /// Creates an edit control with native selection tracking and overwrite support.
        /// </summary>
        public TextBox() {
            selection = new SelectionWindow(this);
        }

        /// <summary>
        /// Gets whether typed characters can overwrite existing text.
        /// </summary>
        protected virtual bool IsOverwriteMode {
            get {
                return IsKeyLocked(Keys.Insert);
            }
        }

        /// <summary>
        /// Adds Insert-key overwrite behavior to an ordinary Windows Forms text box.
        /// </summary>
        /// <param name="textBox">The standard Windows Forms edit to configure.</param>
        public static void EnableOverwrite(System.Windows.Forms.TextBox textBox) {
            if (textBox == null) {
                throw new ArgumentNullException(nameof(textBox));
            }
            if (!(textBox is TextBox)) {
                textBox.KeyPress -= new KeyPressEventHandler(OnAttachedKeyPress);
                textBox.KeyPress += new KeyPressEventHandler(OnAttachedKeyPress);
            }
        }

        /// <summary>
        /// Applies overwrite behavior to a regular text box that opted in.
        /// </summary>
        private static void OnAttachedKeyPress(object sender, KeyPressEventArgs e) {
            PrepareOverwrite((System.Windows.Forms.TextBox)sender, e, IsKeyLocked(Keys.Insert));
        }

        /// <summary>
        /// Selects the character to replace when the edit accepts an overwrite keystroke.
        /// </summary>
        private static void PrepareOverwrite(System.Windows.Forms.TextBox textBox, KeyPressEventArgs e,
                bool overwrite) {
            if (!overwrite
                    || e.Handled
                    || char.IsControl(e.KeyChar)
                    || textBox.ReadOnly
                    || textBox.SelectionLength != 0) {
                return;
            }
            System.Windows.Forms.NumericUpDown numeric =
                textBox.Parent as System.Windows.Forms.NumericUpDown;
            if (numeric != null
                    && (numeric.ReadOnly || !char.IsDigit(e.KeyChar))) {
                return;
            }
            int start = textBox.SelectionStart;
            string text = textBox.Text;
            if (start >= text.Length || text[start] == '\r' || text[start] == '\n') {
                return;
            }
            if (char.IsLowSurrogate(e.KeyChar) && start > 0 && char.IsHighSurrogate(text[start - 1])) {
                return;
            }
            if (char.IsLowSurrogate(text[start]) && start > 0 && char.IsHighSurrogate(text[start - 1])) {
                start--;
            }
            int length = 1;
            if (char.IsHighSurrogate(text[start])
                    && start + 1 < text.Length
                    && char.IsLowSurrogate(text[start + 1])) {
                length = 2;
            }
            textBox.Select(start, length);
        }

        /// <summary>
        /// Prepares the overwrite selection before the key is processed normally.
        /// </summary>
        protected override void OnKeyPress(KeyPressEventArgs e) {
            base.OnKeyPress(e);
            PrepareOverwrite(this, e, IsOverwriteMode);
        }

        /// <summary>
        /// Routes edit shortcuts before passing other commands to Windows Forms.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
            if ((keyData & Keys.KeyCode) == Keys.A && (keyData & Keys.Control) != 0) {
                selection.SelectAllForShortcut();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        /// <summary>
        /// Releases the native selection window and the inherited edit resources.
        /// </summary>
        protected override void Dispose(bool disposing) {
            if (disposing) {
                selection?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
