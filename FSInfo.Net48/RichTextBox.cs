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
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FSInfo {

    /// <summary>
    /// Displays the RTF document and uses native Rich Edit messages to measure and scroll its contents.
    /// </summary>
    public sealed class RichTextBox : System.Windows.Forms.RichTextBox {

        /// <summary>
        /// Represents a Win32 RECT passed to the Rich Edit and window APIs.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle {

            /// <summary>
            /// Stores the four edge coordinates of the native rectangle.
            /// </summary>
            public int Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Specifies the window style that clips painting at sibling windows.
        /// </summary>
        private const int ClipSiblings = 0x04000000;

        /// <summary>
        /// Specifies the window styles for the vertical and horizontal scroll bars.
        /// </summary>
        private const int VerticalScroll = 0x00200000, HorizontalScroll = 0x00100000;

        /// <summary>
        /// Identifies the indices used to retrieve the standard and extended window styles.
        /// </summary>
        private const int WindowStyle = -16, ExtendedStyle = -20;

        /// <summary>
        /// Identifies the Rich Edit messages for the format rectangle and line or page scrolling.
        /// </summary>
        private const int EmGetRectangle = 0x00B2, EmLineScroll = 0x00B6, EmScroll = 0x00B5;

        /// <summary>
        /// Defines the Rich Edit messages and event flag for enabling resize notifications.
        /// </summary>
        private const int EmGetEventMask = 0x043B, EmSetEventMask = 0x0445, EnmRequestResize = 0x00040000;

        /// <summary>
        /// Identifies the Rich Edit messages that request a measurement or set the native wrapping mode.
        /// </summary>
        private const int EmRequestResize = 0x0441, EmSetTargetDevice = 0x0448;

        /// <summary>
        /// Defines the wheel message, the Ctrl and Shift modifier mask, and the units per wheel detent.
        /// </summary>
        private const int WmMouseWheel = 0x020A, ControlOrShift = 0x000C, WheelDelta = 120;

        /// <summary>
        /// Defines the system query for wheel scrolling and the Rich Edit page-scroll commands.
        /// </summary>
        private const int SpiGetWheelScrollLines = 0x0068, PageUp = 2, PageDown = 3;

        /// <summary>
        /// Identifies the horizontal scroll bar and the pair of scroll bars for the native visibility call.
        /// </summary>
        private const int HorizontalBar = 0, BothBars = 3;

        /// <summary>
        /// Stores the last content size reported by the Rich Edit resize notification.
        /// </summary>
        private Size requestedSize;

        /// <summary>
        /// Carries wheel movement smaller than one detent over to the next message.
        /// </summary>
        private int wheelRemainder;

        /// <summary>
        /// Sends a window message whose parameters are passed as native integers.
        /// </summary>
        /// <param name="window">Handle of the window receiving the message.</param>
        /// <param name="message">Native message identifier.</param>
        /// <param name="wParam">First message parameter.</param>
        /// <param name="lParam">Second message parameter, passed as a native integer.</param>
        /// <returns>The message result returned by the receiving window.</returns>
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Sends a window message that reads or updates a native rectangle.
        /// </summary>
        /// <param name="window">Handle of the window receiving the message.</param>
        /// <param name="message">Native message identifier.</param>
        /// <param name="wParam">First message parameter.</param>
        /// <param name="rectangle">Rectangle passed by reference as the second message parameter.</param>
        /// <returns>The message result returned by the receiving window.</returns>
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam,
                ref NativeRectangle rectangle);

        /// <summary>
        /// Reads the native window data at the given index.
        /// </summary>
        /// <param name="window">Handle of the window to query.</param>
        /// <param name="index">Native index of the window value to retrieve.</param>
        /// <returns>The value stored at the specified index.</returns>
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowLong(IntPtr window, int index);

        /// <summary>
        /// Expands a client rectangle to include the nonclient area for the specified window styles.
        /// </summary>
        /// <param name="rectangle">The client rectangle to expand to the full window bounds.</param>
        /// <param name="style">Standard window style flags.</param>
        /// <param name="hasMenu">Whether the window has a menu bar.</param>
        /// <param name="extendedStyle">Extended window style flags.</param>
        /// <returns>True if Windows computed the adjusted rectangle.</returns>
        [DllImport("user32.dll")]
        private static extern bool AdjustWindowRectEx(ref NativeRectangle rectangle, int style, bool hasMenu,
                int extendedStyle);

        /// <summary>
        /// Sets the visibility of the specified native scroll bar or pair of scroll bars.
        /// </summary>
        /// <param name="window">Handle of the window that owns the scroll bar.</param>
        /// <param name="bar">Native identifier of the scroll bar or pair of scroll bars.</param>
        /// <param name="show">True to show the specified bars or false to hide them.</param>
        /// <returns>True if Windows successfully applied the requested visibility.</returns>
        [DllImport("user32.dll")]
        private static extern bool ShowScrollBar(IntPtr window, int bar, bool show);

        /// <summary>
        /// Reads a numeric Windows setting, including the configured lines per wheel detent.
        /// </summary>
        /// <param name="action">Native identifier of the system setting to query.</param>
        /// <param name="parameter">Additional argument for the selected action.</param>
        /// <param name="value">Receives the numeric setting when the query succeeds.</param>
        /// <param name="flags">Additional flags for the selected action.</param>
        /// <returns>True if Windows successfully read the setting.</returns>
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool SystemParametersInfo(int action, int parameter, out uint value, int flags);

        /// <summary>
        /// Gets the window creation parameters with sibling clipping enabled.
        /// </summary>
        protected override CreateParams CreateParams {
            get {
                CreateParams parameters = base.CreateParams;
                parameters.Style |= ClipSiblings;
                return parameters;
            }
        }

        /// <summary>
        /// Enables native resize notifications and restores word wrapping when the Rich Edit handle is
        /// created.
        /// </summary>
        /// <param name="e">Event data supplied when the native handle is created.</param>
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            int events = SendMessage(Handle, EmGetEventMask, IntPtr.Zero, IntPtr.Zero).ToInt32();
            SendMessage(Handle, EmSetEventMask, IntPtr.Zero, new IntPtr(events | EnmRequestResize));
            SetNativeWordWrap(WordWrap);
        }

        /// <summary>
        /// Records the dimensions reported by the native control before raising the contents-resized event.
        /// </summary>
        /// <param name="e">Contains the new content rectangle reported by the native control.</param>
        protected override void OnContentsResized(ContentsResizedEventArgs e) {
            requestedSize = e.NewRectangle.Size;
            base.OnContentsResized(e);
        }

        /// <summary>
        /// Updates the native wrap mode and hides the horizontal scroll bar when wrapping is enabled.
        /// </summary>
        /// <param name="wrap">
        /// True to wrap text at the control's width or false to keep lines unwrapped.
        /// </param>
        internal void SetNativeWordWrap(bool wrap) {
            SendMessage(Handle, EmSetTargetDevice, IntPtr.Zero, new IntPtr(wrap ? 0 : 1));
            if (wrap) {
                ShowScrollBar(Handle, HorizontalBar, false);
            }
        }

        /// <summary>
        /// Hides both native scroll bars after the caller has fitted the window to the document.
        /// </summary>
        internal void HideScrollBarsForFit() {
            ShowScrollBar(Handle, BothBars, false);
        }

        /// <summary>
        /// Returns the document size with the formatting insets and window frame, excluding scroll bars.
        /// </summary>
        /// <returns>
        /// The required control size, or an empty size if Rich Edit reports no content height.
        /// </returns>
        internal Size MeasureContents() {
            requestedSize = Size.Empty;
            SendMessage(Handle, EmRequestResize, IntPtr.Zero, IntPtr.Zero);
            if (requestedSize.Height == 0) {
                return Size.Empty;
            }
            NativeRectangle format = new NativeRectangle();
            SendMessage(Handle, EmGetRectangle, IntPtr.Zero, ref format);
            NativeRectangle frame = new NativeRectangle();
            int style = GetWindowLong(Handle, WindowStyle) & ~(HorizontalScroll | VerticalScroll);
            AdjustWindowRectEx(ref frame, style, false, GetWindowLong(Handle, ExtendedStyle));
            return new Size(requestedSize.Width + ClientSize.Width - (format.Right - format.Left)
                    + frame.Right - frame.Left,
                requestedSize.Height + ClientSize.Height - (format.Bottom - format.Top)
                    + frame.Bottom - frame.Top + 1);
        }

        /// <summary>
        /// Handles wheel scrolling without Ctrl or Shift and forwards other messages to the base control.
        /// </summary>
        /// <param name="message">
        /// The native message to process. The result is set for a handled wheel message.
        /// </param>
        protected override void WndProc(ref Message message) {
            if (message.Msg == WmMouseWheel && (message.WParam.ToInt32() & ControlOrShift) == 0) {
                ScrollWheel(unchecked((short)(message.WParam.ToInt32() >> 16)));
                message.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref message);
        }

        /// <summary>
        /// Accumulates wheel movement and scrolls by lines or pages according to the Windows setting.
        /// </summary>
        /// <param name="delta">
        /// Signed wheel movement in native units, which may represent part of a detent.
        /// </param>
        private void ScrollWheel(int delta) {
            wheelRemainder += delta;
            int steps = wheelRemainder / WheelDelta;
            wheelRemainder %= WheelDelta;
            if (steps == 0) {
                return;
            }
            uint lines;
            if (!SystemParametersInfo(SpiGetWheelScrollLines, 0, out lines, 0)) {
                lines = 3;
            }
            if (lines == uint.MaxValue) {
                int command = steps < 0 ? PageDown : PageUp;
                for (int step = 0; step < Math.Abs(steps); step++) {
                    SendMessage(Handle, EmScroll, new IntPtr(command), IntPtr.Zero);
                }
            } else if (lines != 0) {
                SendMessage(Handle, EmLineScroll, IntPtr.Zero, new IntPtr(-steps * (int)lines));
            }
        }
    }
}
