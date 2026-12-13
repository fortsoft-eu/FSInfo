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
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FortSoft.Controls {

    /// <summary>
    /// Attaches the standard edit commands and accepts additional commands in either WinForms menu style.
    /// </summary>
    public sealed class ContextMenu {

        /// <summary>
        /// Supplies a localized caption for a menu command.
        /// </summary>
        public delegate string CaptionProvider(string name, string defaultCaption);

        /// <summary>
        /// Evaluates a command's current menu state.
        /// </summary>
        public delegate bool CommandState();

        /// <summary>
        /// Retrieves the current native handle of the edit control targeted by a menu command.
        /// </summary>
        /// <returns>The current native edit-control window handle.</returns>
        private delegate IntPtr EditHandle();

        /// <summary>
        /// Represents a native RECT used to describe combo-box item and button bounds.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle {

            /// <summary>
            /// Stores the four edge coordinates of a native rectangle.
            /// </summary>
            public int Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Represents the COMBOBOXINFO data returned by the native combo-box API.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ComboInfo {

            /// <summary>
            /// Stores the structure size required by GetComboBoxInfo.
            /// </summary>
            public int Size;

            /// <summary>
            /// Stores the editable-item and dropdown-button rectangles.
            /// </summary>
            public NativeRectangle Item, Button;

            /// <summary>
            /// Stores the accessibility state of the dropdown button.
            /// </summary>
            public int State;

            /// <summary>
            /// Stores the native handles of the combo box, edit control, and dropdown list.
            /// </summary>
            public IntPtr Combo, Edit, List;
        }

        /// <summary>
        /// Identifies the Windows clipboard format for null-terminated Unicode text.
        /// </summary>
        private const uint CF_UNICODETEXT = 13;

        /// <summary>
        /// Identifies the native messages used to query and execute an edit control's Undo command.
        /// </summary>
        private const int EM_CANUNDO = 0x00C6, EM_UNDO = 0x00C7;

        /// <summary>
        /// Identifies the native messages used for clipboard editing and deletion.
        /// </summary>
        private const int WM_CUT = 0x0300, WM_COPY = 0x0301, WM_PASTE = 0x0302, WM_CLEAR = 0x0303;

        /// <summary>
        /// Supplies localized captions for the menu commands.
        /// </summary>
        private readonly CaptionProvider captionProvider;

        /// <summary>
        /// Stores the classic WinForms context menu when that menu style is selected.
        /// </summary>
        private readonly System.Windows.Forms.ContextMenu nativeMenu;

        /// <summary>
        /// Stores the ContextMenuStrip used when the modern menu style is selected.
        /// </summary>
        private readonly ContextMenuStrip strip;

        /// <summary>
        /// Stores the callbacks that refresh menu-command availability before display.
        /// </summary>
        private readonly List<MethodInvoker> refreshCommands = new List<MethodInvoker>();

        /// <summary>
        /// Checks whether the clipboard contains data in the requested native format.
        /// </summary>
        /// <param name="format">The native clipboard-format identifier to test.</param>
        /// <returns>True when data in the requested clipboard format is available.</returns>
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool IsClipboardFormatAvailable(uint format);

        /// <summary>
        /// Obtains the native child handles and item bounds of a combo box.
        /// </summary>
        /// <param name="window">The native edit or combo-box window handle.</param>
        /// <param name="info">Receives the combo-box bounds, button state, and child window handles.</param>
        /// <returns>True when the native combo-box information was obtained successfully.</returns>
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool GetComboBoxInfo(IntPtr window, ref ComboInfo info);

        /// <summary>
        /// Sends a Unicode window message to the native edit or combo-box control.
        /// </summary>
        /// <param name="window">The native edit or combo-box window handle.</param>
        /// <param name="message">The native window-message identifier.</param>
        /// <param name="wParam">The message-specific first parameter.</param>
        /// <param name="lParam">The message-specific second parameter.</param>
        /// <returns>The result returned by the target window's message handler.</returns>
        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Gets or sets whether to show the full menu for a read-only control.
        /// </summary>
        public bool ForceFullMenu { get; set; }

        /// <summary>
        /// Attaches the standard editing menu to a text box.
        /// </summary>
        public ContextMenu(TextBoxBase edit, IContainer components, bool useContextMenuStrip = true,
                CaptionProvider captionProvider = null, EventHandler undo = null, CommandState canUndo = null,
                EventHandler copy = null, CommandState canCopy = null)
            : this((Control)edit, components, useContextMenuStrip, captionProvider) {
            AddEditCommands(() => edit.Handle, () => !edit.ReadOnly, () => edit.SelectionLength > 0,
                () => edit.SelectionLength < edit.TextLength, new MethodInvoker(edit.SelectAll),
                () => CanCopyText(edit) && (canCopy == null || canCopy()), undo, canUndo, copy);
        }

        /// <summary>
        /// Attaches the standard editing menu to the edit control inside a combo box.
        /// </summary>
        public ContextMenu(System.Windows.Forms.ComboBox comboBox, IContainer components,
                bool useContextMenuStrip = true, CaptionProvider captionProvider = null)
            : this((Control)comboBox, components, useContextMenuStrip, captionProvider) {
            CommandState editable = () => comboBox.DropDownStyle != ComboBoxStyle.DropDownList;
            AddEditCommands(() => GetComboEdit(comboBox), editable,
                () => editable() && comboBox.SelectionLength > 0,
                () => editable() && comboBox.SelectionLength < comboBox.Text.Length,
                new MethodInvoker(comboBox.SelectAll));
        }

        /// <summary>
        /// Creates the configured menu and lets its container own its lifetime.
        /// </summary>
        private ContextMenu(Control target, IContainer components, bool useContextMenuStrip,
                CaptionProvider captionProvider) {
            if (target == null) {
                throw new ArgumentNullException(nameof(target));
            }
            if (components == null) {
                throw new ArgumentNullException(nameof(components));
            }
            this.captionProvider = captionProvider;
            if (useContextMenuStrip) {
                strip = new ContextMenuStrip(components);
                strip.Cursor = Cursors.Arrow;
                strip.Opening += new CancelEventHandler(UpdateCommands);
                target.ContextMenuStrip = strip;
            } else {
                nativeMenu = new System.Windows.Forms.ContextMenu();
                components.Add(nativeMenu);
                nativeMenu.Popup += new EventHandler(UpdateCommands);
                target.ContextMenu = nativeMenu;
            }
        }

        /// <summary>
        /// Appends a separator below the existing commands.
        /// </summary>
        public void AddSeparator() {
            AddSeparator(null);
        }

        /// <summary>
        /// Appends a command whose caption and state can be updated each time the menu opens.
        /// </summary>
        public void AddCommand(string name, string caption, EventHandler handler,
                Shortcut shortcut = Shortcut.None, CommandState enabled = null, CommandState isChecked = null,
                bool showShortcut = true) {
            AddCommand(null, name, caption, handler, shortcut, enabled, isChecked, showShortcut);
        }

        /// <summary>
        /// Appends a separator with optional visibility that follows the edit state.
        /// </summary>
        private void AddSeparator(CommandState visible) {
            if (strip != null) {
                ToolStripSeparator separator = new ToolStripSeparator();
                if (visible != null) {
                    separator.Available = visible();
                    refreshCommands.Add(new MethodInvoker(() => separator.Available = visible()));
                }
                strip.Items.Add(separator);
            } else {
                MenuItem separator = new MenuItem("-");
                if (visible != null) {
                    separator.Visible = visible();
                    refreshCommands.Add(new MethodInvoker(() => separator.Visible = visible()));
                }
                nativeMenu.MenuItems.Add(separator);
            }
        }

        /// <summary>
        /// Appends a command with optional visibility that follows the edit state.
        /// </summary>
        private void AddCommand(CommandState visible, string name, string caption, EventHandler handler,
                Shortcut shortcut = Shortcut.None, CommandState enabled = null, CommandState isChecked = null,
                bool showShortcut = true) {
            string text = ResolveCaption(name, caption);
            if (strip != null) {
                ToolStripMenuItem item = new ToolStripMenuItem(text, null, handler, (Keys)shortcut) {
                    Name = name,
                    ShowShortcutKeys = showShortcut,
                    Available = visible == null || visible()
                };
                strip.Items.Add(item);
                refreshCommands.Add(new MethodInvoker(() => {
                    if (visible != null) {
                        item.Available = visible();
                    }
                    if (captionProvider != null) {
                        item.Text = ResolveCaption(name, caption);
                    }
                    item.Enabled = enabled == null || enabled();
                    item.Checked = isChecked != null && isChecked();
                }));
            } else {
                MenuItem item = new MenuItem(text, handler, shortcut) {
                    Name = name,
                    ShowShortcut = showShortcut,
                    Visible = visible == null || visible()
                };
                nativeMenu.MenuItems.Add(item);
                refreshCommands.Add(new MethodInvoker(() => {
                    if (visible != null) {
                        item.Visible = visible();
                    }
                    if (captionProvider != null) {
                        item.Text = ResolveCaption(name, caption);
                    }
                    item.Enabled = enabled == null || enabled();
                    item.Checked = isChecked != null && isChecked();
                }));
            }
        }

        /// <summary>
        /// Adds the Windows edit commands in their standard order.
        /// </summary>
        private void AddEditCommands(EditHandle edit, CommandState editable, CommandState selected,
                CommandState canSelectAll, MethodInvoker selectAll, CommandState canCopyText = null,
                EventHandler undo = null, CommandState canUndo = null, EventHandler copy = null) {
            CommandState showEdit = () => ForceFullMenu || editable();
            CommandState canRemove = () => editable() && selected();
            CommandState canCopy = () => selected() && (canCopyText == null || canCopyText());
            CommandState hasUndo = canUndo ?? (() => SendMessage(edit(), EM_CANUNDO, IntPtr.Zero, IntPtr.Zero)
                != IntPtr.Zero);
            AddCommand(showEdit, "MenuItemUndo", "&Undo", undo ?? EditCommand(edit, EM_UNDO), Shortcut.CtrlZ,
                () => editable() && hasUndo(), showShortcut: false);
            AddSeparator(showEdit);
            AddCommand(showEdit, "MenuItemCut", "Cu&t", EditCommand(edit, WM_CUT), Shortcut.CtrlX,
                () => editable() && canCopy(), showShortcut: false);
            AddCommand("MenuItemCopy", "&Copy", copy ?? EditCommand(edit, WM_COPY), Shortcut.CtrlC, canCopy,
                showShortcut: false);
            AddCommand(showEdit, "MenuItemPaste", "&Paste", EditCommand(edit, WM_PASTE), Shortcut.CtrlV,
                () => editable() && IsClipboardFormatAvailable(CF_UNICODETEXT), showShortcut: false);
            AddCommand(showEdit, "MenuItemDelete", "&Delete", EditCommand(edit, WM_CLEAR),
                enabled: canRemove);
            AddSeparator();
            AddCommand("MenuItemSelectAll", "Select &All", new EventHandler((sender, e) => selectAll()),
                Shortcut.CtrlA, canSelectAll, showShortcut: false);
        }

        /// <summary>
        /// Checks whether the text box allows its contents to be copied.
        /// </summary>
        private static bool CanCopyText(TextBoxBase edit) {
            System.Windows.Forms.TextBox textBox = edit as System.Windows.Forms.TextBox;
            if (textBox != null) {
                return !textBox.UseSystemPasswordChar && textBox.PasswordChar == '\0';
            }
            MaskedTextBox maskedTextBox = edit as MaskedTextBox;
            return maskedTextBox == null
                || !maskedTextBox.UseSystemPasswordChar && maskedTextBox.PasswordChar == '\0';
        }

        /// <summary>
        /// Sends a standard editing message to the current native edit window.
        /// </summary>
        private static EventHandler EditCommand(EditHandle edit, int message) {
            return new EventHandler((sender, e) => SendMessage(edit(), message, IntPtr.Zero, IntPtr.Zero));
        }

        /// <summary>
        /// Resolves the edit child of a combo box using its current window handle.
        /// </summary>
        private static IntPtr GetComboEdit(System.Windows.Forms.ComboBox comboBox) {
            ComboInfo info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
            return GetComboBoxInfo(comboBox.Handle, ref info) ? info.Edit : IntPtr.Zero;
        }

        /// <summary>
        /// Chooses the supplied localization or the command's default caption.
        /// </summary>
        private string ResolveCaption(string name, string caption) {
            return captionProvider?.Invoke(name, caption) ?? caption;
        }

        /// <summary>
        /// Refreshes the command captions and enabled states immediately before showing the menu.
        /// </summary>
        private void UpdateCommands(object sender, EventArgs e) {
            foreach (MethodInvoker refresh in refreshCommands) {
                refresh();
            }
        }
    }
}
