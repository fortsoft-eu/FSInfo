/**
 * This is open-source software licensed under the terms of the MIT License.
 *
 * Copyright (c) 2026 Petr Červinka - FortSoft <cervinka@fortsoft.eu>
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
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FortSoft.Controls {

    /// <summary>
    /// Extends the WinForms combo box with a dropdown sized to fit its item text.
    /// </summary>
    public class ComboBox : System.Windows.Forms.ComboBox {

        /// <summary>
        /// Defines the default maximum number of visible items in the dropdown list.
        /// </summary>
        private const int DefaultMaxDropDownItems = 13;

        /// <summary>
        /// Represents the four edges of a rectangle passed to Windows.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle {

            /// <summary>
            /// Stores the left, top, right and bottom values.
            /// </summary>
            public int Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Represents the native combo box information returned by Windows.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ComboInfo {

            /// <summary>
            /// Stores the size for the combo info.
            /// </summary>
            public int Size;

            /// <summary>
            /// Stores the item for the combo info.
            /// </summary>
            public NativeRectangle Item;

            /// <summary>
            /// Stores the button for the combo info.
            /// </summary>
            public NativeRectangle Button;

            /// <summary>
            /// Stores the state for the combo info.
            /// </summary>
            public int State;

            /// <summary>
            /// Stores the combo, edit and list values.
            /// </summary>
            public IntPtr Combo, Edit, List;
        }

        /// <summary>
        /// Retrieves the native rectangles and child handles for the combo box.
        /// </summary>
        [DllImport("user32.dll")]
        private static extern bool GetComboBoxInfo(IntPtr window, ref ComboInfo info);

        /// <summary>
        /// Retrieves a Windows system metric scaled for the specified DPI.
        /// </summary>
        [DllImport("user32.dll")]
        private static extern int GetSystemMetricsForDpi(int index, uint dpi);

        /// <summary>
        /// Initializes a combo box with a dropdown limited to thirteen items.
        /// </summary>
        public ComboBox() {
            IntegralHeight = false;
            MaxDropDownItems = DefaultMaxDropDownItems;
        }

        /// <summary>
        /// Gets or sets the maximum number of items visible in the dropdown.
        /// </summary>
        [DefaultValue(DefaultMaxDropDownItems)]
        public new int MaxDropDownItems {
            get {
                return base.MaxDropDownItems;
            }
            set {
                base.MaxDropDownItems = value;
            }
        }

        /// <summary>
        /// Gets or sets whether Insert enables character overwrite in the editable portion.
        /// </summary>
        [DefaultValue(false)]
        public bool OverwriteEnabled { get; set; }

        /// <summary>
        /// Prepares the overwrite selection before the key is processed normally.
        /// </summary>
        protected override void OnKeyPress(KeyPressEventArgs e) {
            base.OnKeyPress(e);
            if (!OverwriteEnabled
                    || !IsKeyLocked(Keys.Insert)
                    || e.Handled
                    || char.IsControl(e.KeyChar)
                    || DropDownStyle == ComboBoxStyle.DropDownList
                    || SelectionLength != 0) {
                return;
            }
            int start = SelectionStart;
            string text = Text;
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
            Select(start, length);
        }

        /// <summary>
        /// Handles the drop down event.
        /// </summary>
        protected override void OnDropDown(EventArgs e) {
            UpdateDropDownWidth();
            base.OnDropDown(e);
        }

        /// <summary>
        /// Responds when the font changes.
        /// </summary>
        protected override void OnFontChanged(EventArgs e) {
            base.OnFontChanged(e);
            if (IsHandleCreated) {
                UpdateDropDownWidth();
            }
        }

        /// <summary>
        /// Responds when the data source changes.
        /// </summary>
        protected override void OnDataSourceChanged(EventArgs e) {
            base.OnDataSourceChanged(e);
            if (IsHandleCreated) {
                UpdateDropDownWidth();
            }
        }

#if NET48
        /// <summary>
        /// Recalculates the dropdown width after the parent DPI changes.
        /// </summary>
        protected override void OnDpiChangedAfterParent(EventArgs e) {
            base.OnDpiChangedAfterParent(e);
            if (IsHandleCreated) {
                UpdateDropDownWidth();
            }
        }
#endif

        /// <summary>
        /// Updates the drop down width.
        /// </summary>
        private void UpdateDropDownWidth() {
            ComboInfo info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
            int border = SystemInformation.Border3DSize.Width * 2;
            if (GetComboBoxInfo(Handle, ref info)) {
                border = Math.Max(border, info.Item.Left * 2);
            }
            int scrollbar;
            try {
                using (Graphics graphics = CreateGraphics()) {
                    scrollbar = GetSystemMetricsForDpi(2, (uint)Math.Round(graphics.DpiX));
                }
            } catch (EntryPointNotFoundException exception) {
                Trace.TraceWarning("Reading DPI-aware scrollbar metrics failed: {0}", exception);
                scrollbar = SystemInformation.VerticalScrollBarWidth;
            }
            if (Items.Count <= MaxDropDownItems) {
                scrollbar = 0;
            }
            int width = Width;
            foreach (object item in Items) {
                width = Math.Max(width, TextRenderer.MeasureText(GetItemText(item), Font, Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + border + scrollbar);
            }
            DropDownWidth = width;
        }
    }
}
