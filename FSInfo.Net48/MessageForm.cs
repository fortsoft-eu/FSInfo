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
using System.Collections;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FortSoft.Tools {

    /// <summary>
    /// Displays a configurable WinForms message dialog.
    /// </summary>
    public partial class MessageForm : Form {
        /// <summary>
        /// Own invariant resources containing every supported language.
        /// </summary>
        private static readonly ComponentResourceManager languageResources =
            new ComponentResourceManager(typeof(MessageForm));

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
        /// Selects the icon displayed beside the message text.
        /// </summary>
        public enum BoxIcon {
            /// <summary>
            /// Displays no icon.
            /// </summary>
            None,
            /// <summary>
            /// Displays the system error icon under its Hand name.
            /// </summary>
            Hand,
            /// <summary>
            /// Displays the system error icon under its Stop name.
            /// </summary>
            Stop,
            /// <summary>
            /// Displays the system error icon.
            /// </summary>
            Error,
            /// <summary>
            /// Displays the system question icon.
            /// </summary>
            Question,
            /// <summary>
            /// Displays the system warning icon under its Exclamation name.
            /// </summary>
            Exclamation,
            /// <summary>
            /// Displays the system warning icon.
            /// </summary>
            Warning,
            /// <summary>
            /// Displays the system information icon under its Asterisk name.
            /// </summary>
            Asterisk,
            /// <summary>
            /// Displays the system information icon.
            /// </summary>
            Information,
            /// <summary>
            /// Displays the application's confirmation icon.
            /// </summary>
            OK,
            /// <summary>
            /// Displays the system security shield.
            /// </summary>
            Shield,
            /// <summary>
            /// Displays the shield with an error symbol.
            /// </summary>
            ShieldError,
            /// <summary>
            /// Displays the shield with a question symbol.
            /// </summary>
            ShieldQuestion,
            /// <summary>
            /// Displays the shield with a red question symbol.
            /// </summary>
            ShieldQuestionRed,
            /// <summary>
            /// Displays the shield with a warning symbol.
            /// </summary>
            ShieldWarning,
            /// <summary>
            /// Displays the shield with a confirmation symbol.
            /// </summary>
            ShieldOK,
            /// <summary>
            /// Displays the Windows logo icon.
            /// </summary>
            WinLogo,
            /// <summary>
            /// Displays the standard system application icon.
            /// </summary>
            Application,
            /// <summary>
            /// Displays the application's blue confirmation icon.
            /// </summary>
            OKBlue
        }

        /// <summary>
        /// Selects the combination of action buttons in the message dialog.
        /// </summary>
        public enum Buttons {
            /// <summary>
            /// Shows the OK button.
            /// </summary>
            OK,
            /// <summary>
            /// Shows OK and Cancel.
            /// </summary>
            OKCancel,
            /// <summary>
            /// Shows Abort, Retry, and Ignore.
            /// </summary>
            AbortRetryIgnore,
            /// <summary>
            /// Shows Yes, No, and Cancel.
            /// </summary>
            YesNoCancel,
            /// <summary>
            /// Shows Yes and No.
            /// </summary>
            YesNo,
            /// <summary>
            /// Shows Retry and Cancel.
            /// </summary>
            RetryCancel,
            /// <summary>
            /// Shows Yes, Yes to All, No, and Cancel.
            /// </summary>
            YesAllNoCancel,
            /// <summary>
            /// Shows Delete, Delete All, Skip, and Cancel.
            /// </summary>
            DeleteAllSkipCancel,
            /// <summary>
            /// Shows Yes, Yes to All, No, and No to All.
            /// </summary>
            YesAllNoAll
        }

        /// <summary>
        /// Identifies the action button that receives initial keyboard focus.
        /// </summary>
        public enum DefaultButton {
            /// <summary>
            /// The first action button.
            /// </summary>
            Button1,
            /// <summary>
            /// The second action button.
            /// </summary>
            Button2,
            /// <summary>
            /// The third action button.
            /// </summary>
            Button3,
            /// <summary>
            /// The fourth action button.
            /// </summary>
            Button4
        }

        /// <summary>
        /// Identifies the action button selected by the user.
        /// </summary>
        public enum ClickedButton {
            /// <summary>
            /// The first action button.
            /// </summary>
            Button1,
            /// <summary>
            /// The second action button.
            /// </summary>
            Button2,
            /// <summary>
            /// The third action button.
            /// </summary>
            Button3,
            /// <summary>
            /// The fourth action button.
            /// </summary>
            Button4
        }

        /// <summary>
        /// Identifies a message icon stored in the application's icon library.
        /// </summary>
        public enum IconResource {
            /// <summary>
            /// Resource identifier of the confirmation icon.
            /// </summary>
            OK = 1,
            /// <summary>
            /// Resource identifier of the blue confirmation icon.
            /// </summary>
            OKBlue = 2,
            /// <summary>
            /// Resource identifier of the error shield.
            /// </summary>
            ShieldError = 3,
            /// <summary>
            /// Resource identifier of the question shield.
            /// </summary>
            ShieldQuestion = 4,
            /// <summary>
            /// Resource identifier of the red question shield.
            /// </summary>
            ShieldQuestionRed = 5,
            /// <summary>
            /// Resource identifier of the warning shield.
            /// </summary>
            ShieldWarning = 6,
            /// <summary>
            /// Resource identifier of the confirmation shield.
            /// </summary>
            ShieldOK = 7
        }

        /// <summary>
        /// Supplies a caller-owned icon source, including icons embedded directly in an executable.
        /// </summary>
        /// <param name="resource">The identifier of the icon to load.</param>
        /// <param name="size">The requested icon size in pixels.</param>
        /// <returns>An icon that the dialog may dispose after creating its bitmap.</returns>
        public delegate Icon IconLoader(IconResource resource, Size size);

        /// <summary>
        /// Default maximum dialog width in logical pixels.
        /// </summary>
        public const int defaultWidth = 420;
        /// <summary>
        /// Windows system menu command for closing the dialog.
        /// </summary>
        private const uint CloseCommand = 0xF060;
        /// <summary>
        /// First resource identifier used for application-specific icons.
        /// </summary>
        public const int FirstApplicationIconResourceId = 8;
        /// <summary>
        /// Resource manager used to obtain localized dialog captions.
        /// </summary>
        private static readonly ComponentResourceManager resources =
            new ComponentResourceManager(typeof(MessageForm));

        /// <summary>
        /// Records whether the dialog provides a custom context menu for the message.
        /// </summary>
        private readonly bool useCustomMenu;
        /// <summary>
        /// Determines whether the custom menu uses the managed menu strip.
        /// </summary>
        private readonly bool useContextMenuStrip;
        /// <summary>
        /// Determines whether the message text wraps.
        /// </summary>
        private readonly bool noWrap;
        /// <summary>
        /// Indicates whether initial dialog layout has been completed.
        /// </summary>
        private bool initialized;
        /// <summary>
        /// Image that the dialog releases when replaced or disposed.
        /// </summary>
        private Bitmap ownedImage;
        /// <summary>
        /// Maximum number of message lines available before scrolling.
        /// </summary>
        private int maximumLines = DefaultMaximumLines;
        /// <summary>
        /// Icon selected for display beside the message.
        /// </summary>
        private readonly BoxIcon icon;
        /// <summary>
        /// Configured combination of dialog buttons.
        /// </summary>
        private readonly Buttons buttons;
        /// <summary>
        /// Position of the action button selected by the user.
        /// </summary>
        private ClickedButton clickedButton;
        /// <summary>
        /// Position of the initial default action button.
        /// </summary>
        private readonly DefaultButton defaultButton;
        /// <summary>
        /// Window supplied as the owner of the message dialog.
        /// </summary>
        private readonly Form parent;
        /// <summary>
        /// Maximum width available to the message layout.
        /// </summary>
        private readonly int maxWidth;
        /// <summary>
        /// Caption currently displayed in the message dialog.
        /// </summary>
        private readonly string caption;
        /// <summary>
        /// Message text currently displayed in the dialog.
        /// </summary>
        private readonly string text;

        /// <summary>
        /// Occurs when copying message text to the clipboard fails.
        /// </summary>
        public static event EventHandler<ErrorEventArgs> Error;

        /// <summary>
        /// Occurs when the F7 shortcut is pressed in the dialog.
        /// </summary>
        public event EventHandler F7Pressed;

        /// <summary>
        /// Maps the configured library so its icon resources can be loaded.
        /// </summary>
        /// <param name="path">The path to the executable or native library.</param>
        /// <param name="file">The reserved file handle argument.</param>
        /// <param name="flags">The Win32 options used to map the library.</param>
        /// <returns>The native module handle, or a zero handle on failure.</returns>
        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode,
            SetLastError = true)]
        private static extern IntPtr LoadIconLibrary(string path, IntPtr file, uint flags);

        /// <summary>
        /// Releases the mapped icon library handle.
        /// </summary>
        /// <param name="module">The native module handle.</param>
        /// <returns>True if Windows released the module reference.</returns>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr module);

        /// <summary>
        /// Loads a native icon resource at the requested size.
        /// </summary>
        /// <param name="module">The native module handle.</param>
        /// <param name="resource">The native icon resource identifier.</param>
        /// <param name="type">The Win32 image type requested.</param>
        /// <param name="width">The requested image width in pixels.</param>
        /// <param name="height">The requested image height in pixels.</param>
        /// <param name="flags">The Win32 flags that control image loading.</param>
        /// <returns>The native image handle, or a zero handle on failure.</returns>
        [DllImport("user32.dll", EntryPoint = "LoadImageW", SetLastError = true)]
        private static extern IntPtr LoadIconImage(IntPtr module, IntPtr resource, uint type,
                int width, int height, uint flags);

        /// <summary>
        /// Releases a native icon handle after the icon has been copied.
        /// </summary>
        /// <param name="icon">The native icon handle to release.</param>
        /// <returns>True if the icon handle was released.</returns>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr icon);

        /// <summary>
        /// Gets a window's system menu or reverts it to its original state.
        /// </summary>
        /// <param name="window">The dialog window handle.</param>
        /// <param name="revert">Whether to restore the default system menu.</param>
        /// <returns>The system menu handle, or a null handle if the call returns no menu.</returns>
        [DllImport("user32.dll")]
        private static extern IntPtr GetSystemMenu(IntPtr window, bool revert);

        /// <summary>
        /// Enables or disables the specified native menu command.
        /// </summary>
        /// <param name="menu">The system menu handle.</param>
        /// <param name="command">The identifier of the command.</param>
        /// <param name="flags">
        /// The flags that specify the command selection and desired enabled state.
        /// </param>
        /// <returns>The prior command state, or an error value if the command is missing.</returns>
        [DllImport("user32.dll")]
        private static extern uint EnableMenuItem(IntPtr menu, uint command, uint flags);

        /// <summary>
        /// Gets or sets the path from which application-specific message icons are loaded.
        /// </summary>
        /// <value>The native library path used when no icon provider is configured.</value>
        public static string IconLibraryPath { get; set; }

        /// <summary>
        /// Gets or sets the icon loader whose returned icons are disposed after conversion to a bitmap.
        /// </summary>
        /// <value>The host-provided icon loader, or null to use the configured native library.</value>
        public static IconLoader IconProvider { get; set; }
        /// <summary>
        /// Gets or sets the caption used when a dialog has no explicit title.
        /// </summary>
        /// <value>The fallback title, or null to use the application product name.</value>
        public static string DefaultCaption { get; set; }
        /// <summary>
        /// Gets or sets the initial maximum number of visible message lines.
        /// </summary>
        /// <value>The initial line limit. Zero displays all lines.</value>
        public static int DefaultMaximumLines { get; set; }

        /// <summary>
        /// Creates a message dialog with the selected caption, controls, and buttons.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="useContextMenuStrip">Whether the custom menu uses a context menu strip.</param>
        /// <param name="useCustomMenu">Whether to add a Copy menu to the message text.</param>
        public MessageForm(string text, bool useContextMenuStrip, bool useCustomMenu = true)
            : this(null, text, null, Buttons.OK, BoxIcon.None, DefaultButton.Button1,
                false, false, 0, false, useContextMenuStrip, useCustomMenu) { }

        /// <summary>
        /// Creates a message dialog with the selected caption, controls, and buttons.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="useContextMenuStrip">Whether the custom menu uses a context menu strip.</param>
        /// <param name="useCustomMenu">Whether to add a Copy menu to the message text.</param>
        public MessageForm(Form parent, string text, bool useContextMenuStrip, bool useCustomMenu = true)
            : this(parent, text, null, Buttons.OK, BoxIcon.None, DefaultButton.Button1,
                false, false, 0, false, useContextMenuStrip, useCustomMenu) { }

        /// <summary>
        /// Creates a message dialog with the selected caption, controls, and buttons.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="useContextMenuStrip">Whether the custom menu uses a context menu strip.</param>
        /// <param name="useCustomMenu">Whether to add a Copy menu to the message text.</param>
        public MessageForm(string text, string caption, Buttons buttons, BoxIcon icon,
                bool useContextMenuStrip, bool useCustomMenu = true)
            : this(null, text, caption, buttons, icon, DefaultButton.Button1,
                false, false, 0, false, useContextMenuStrip, useCustomMenu) { }

        /// <summary>
        /// Creates a message dialog with the selected caption, controls, and buttons.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="useContextMenuStrip">Whether the custom menu uses a context menu strip.</param>
        /// <param name="useCustomMenu">Whether to add a Copy menu to the message text.</param>
        public MessageForm(Form parent, string text, string caption, Buttons buttons, BoxIcon icon,
                bool useContextMenuStrip, bool useCustomMenu = true)
            : this(parent, text, caption, buttons, icon, DefaultButton.Button1,
                false, false, 0, false, useContextMenuStrip, useCustomMenu) { }

        /// <summary>
        /// Creates a message dialog with the selected caption, controls, and buttons.
        /// </summary>
        public MessageForm()
            : this(null, string.Empty, null, Buttons.OK, BoxIcon.None,
                DefaultButton.Button1, false, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        public MessageForm(string text)

            : this(null, text, null, Buttons.OK, BoxIcon.None, DefaultButton.Button1, false, false, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        public MessageForm(
                Form parent,
                string text)

            : this(parent, text, null, Buttons.OK, BoxIcon.None, DefaultButton.Button1, false, false, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        public MessageForm(
                string text,
                string caption)

            : this(null, text, caption, Buttons.OK, BoxIcon.None, DefaultButton.Button1, false, false, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        public MessageForm(
                Form parent,
                string text,
                string caption)

            : this(parent, text, caption, Buttons.OK, BoxIcon.None, DefaultButton.Button1, false, false, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        public MessageForm(
                string text,
                string caption,
                Buttons buttons)

            : this(null, text, caption, buttons, BoxIcon.None, DefaultButton.Button1, false, false, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        public MessageForm(
                Form parent,
                string text,
                string caption,
                Buttons buttons)

            : this(parent, text, caption, buttons, BoxIcon.None, DefaultButton.Button1, false, false, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        public MessageForm(
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon)

            : this(null, text, caption, buttons, icon, DefaultButton.Button1, false, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        public MessageForm(
                Form parent,
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon)

            : this(parent, text, caption, buttons, icon, DefaultButton.Button1, false, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        public MessageForm(
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton)

            : this(null, text, caption, buttons, icon, defaultButton, false, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        public MessageForm(
                Form parent,
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton)

            : this(parent, text, caption, buttons, icon, defaultButton, false, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        public MessageForm(
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton,
                bool centerScreen)

            : this(null, text, caption, buttons, icon, defaultButton, centerScreen, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        public MessageForm(
                Form parent,
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton,
                bool centerScreen)

            : this(parent, text, caption, buttons, icon, defaultButton, centerScreen, false, 0, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        /// <param name="displayHelpButton">Whether to show the title bar Help button.</param>
        public MessageForm(
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton,
                bool centerScreen,
                bool displayHelpButton)

            : this(null, text, caption, buttons, icon, defaultButton, centerScreen, displayHelpButton, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        /// <param name="displayHelpButton">Whether to show the title bar Help button.</param>
        public MessageForm(
                Form parent,
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton,
                bool centerScreen,
                bool displayHelpButton)

            : this(parent, text, caption, buttons, icon, defaultButton, centerScreen, displayHelpButton, 0,
                    false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        /// <param name="displayHelpButton">Whether to show the title bar Help button.</param>
        /// <param name="maxWidth">
        /// The maximum layout width in logical pixels, or a nonpositive value for the default.
        /// </param>
        public MessageForm(
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton,
                bool centerScreen,
                bool displayHelpButton,
                int maxWidth)

            : this(null, text, caption, buttons, icon, defaultButton, centerScreen, displayHelpButton,
                    maxWidth, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        /// <param name="displayHelpButton">Whether to show the title bar Help button.</param>
        /// <param name="maxWidth">
        /// The maximum layout width in logical pixels, or a nonpositive value for the default.
        /// </param>
        public MessageForm(Form parent,
                string text,
                string caption,
                Buttons buttons,
                BoxIcon icon,
                DefaultButton defaultButton,
                bool centerScreen,
                bool displayHelpButton,
                int maxWidth)

            : this(parent, text, caption, buttons, icon, defaultButton, centerScreen, displayHelpButton,
                    maxWidth, false) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        /// <param name="displayHelpButton">Whether to show the title bar Help button.</param>
        /// <param name="maxWidth">
        /// The maximum layout width in logical pixels, or a nonpositive value for the default.
        /// </param>
        /// <param name="noWrap">Whether to truncate long lines instead of wrapping them.</param>
        /// <param name="useContextMenuStrip">Whether the custom menu uses a context menu strip.</param>
        /// <param name="useCustomMenu">Whether to add a Copy menu to the message text.</param>
        public MessageForm(string text, string caption, Buttons buttons, BoxIcon icon,
                DefaultButton defaultButton, bool centerScreen, bool displayHelpButton, int maxWidth,
                bool noWrap, bool useContextMenuStrip = true, bool useCustomMenu = true)

            : this(null, text, caption, buttons, icon, defaultButton, centerScreen, displayHelpButton,
                    maxWidth, noWrap, useContextMenuStrip, useCustomMenu) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageForm"/> class.
        /// </summary>
        /// <param name="parent">The owner used for placement, or no owner for an independent dialog.</param>
        /// <param name="text">The message shown in the dialog.</param>
        /// <param name="caption">The title bar text, or the default title when omitted or blank.</param>
        /// <param name="buttons">The action buttons to display.</param>
        /// <param name="icon">The icon displayed beside the message.</param>
        /// <param name="defaultButton">The action button that receives initial keyboard focus.</param>
        /// <param name="centerScreen">
        /// Whether to center on the screen instead of the owner when available.
        /// </param>
        /// <param name="displayHelpButton">Whether to show the title bar Help button.</param>
        /// <param name="maxWidth">
        /// The maximum layout width in logical pixels, or a nonpositive value for the default.
        /// </param>
        /// <param name="noWrap">Whether to truncate long lines instead of wrapping them.</param>
        /// <param name="useContextMenuStrip">Whether the custom menu uses a context menu strip.</param>
        /// <param name="useCustomMenu">Whether to add a Copy menu to the message text.</param>
        public MessageForm(Form parent, string text, string caption, Buttons buttons, BoxIcon icon,
                DefaultButton defaultButton, bool centerScreen, bool displayHelpButton, int maxWidth,
                bool noWrap, bool useContextMenuStrip = true, bool useCustomMenu = true) {

            InitializeComponent();
            components = components ?? new Container();
            this.useContextMenuStrip = useContextMenuStrip;
            this.useCustomMenu = useCustomMenu;
            this.parent = parent;
            this.text = text;
            this.caption = caption;
            this.buttons = buttons;
            this.icon = icon;
            this.defaultButton = defaultButton;
            StartPosition = centerScreen ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            HelpButton = displayHelpButton;
            this.maxWidth = Math.Max(1, (maxWidth > 0 ? maxWidth : defaultWidth) - 20);
            this.noWrap = noWrap;

            try {
                initialized = true;
                SetCaption();
                SetButtons();
                SetIcon();
                SetText();

                InitializeContextMenu();
                pictureBox.SizeChanged += new EventHandler(OnIconSizeChanged);
                InitializeLocalization();
            } catch {
                Dispose();
                throw;
            }
        }

        /// <summary>
        /// Gets whether the message text has a custom context menu.
        /// </summary>
        /// <value>True when the dialog adds its own Copy menu.</value>
        [DefaultValue(true)]
        public bool UseCustomMenu => useCustomMenu;

        /// <summary>
        /// Gets whether the message context menu uses a managed menu strip.
        /// </summary>
        /// <value>True when the enabled custom menu uses a context menu strip.</value>
        [DefaultValue(true)]
        public bool UseContextMenuStrip => useContextMenuStrip;

        /// <summary>
        /// Gets the localized text or the default used when the form resource has no entry.
        /// </summary>
        /// <param name="name">The locale-independent resource key.</param>
        /// <param name="defaultText">The fallback displayed for an absent or empty resource.</param>
        /// <returns>The resource string or the supplied fallback.</returns>
        private string GetResourceText(string name, string defaultText) {
            string text = languageResources.GetString(language + "." + name + ".Text",
                CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(text) ? defaultText : text;
        }

        /// <summary>
        /// Creates the context menu for copying the message text.
        /// </summary>
        private void InitializeContextMenu() {
            if (!useCustomMenu) {
                return;
            }
            string copyText = GetResourceText("MenuItemCopy", "&Copy");
            if (useContextMenuStrip) {
                ContextMenuStrip menu = new ContextMenuStrip(components);
                ToolStripMenuItem copy = new ToolStripMenuItem(copyText, null, new EventHandler(Copy));
                menu.Items.Add(copy);
                menu.Opening += new CancelEventHandler(
                    (sender, e) => copy.Enabled = !string.IsNullOrEmpty(text));
                label.ContextMenuStrip = menu;
            } else {
                ContextMenu menu = new ContextMenu();
                components.Add(menu);
                MenuItem copy = new MenuItem(copyText, new EventHandler(Copy));
                menu.MenuItems.Add(copy);
                menu.Popup += new EventHandler((sender, e) => copy.Enabled = !string.IsNullOrEmpty(text));
                label.ContextMenu = menu;
            }
        }

        /// <summary>
        /// Raises the dialog event for the F7 shortcut.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The key and modifier state.</param>
        private void OnKeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode.Equals(Keys.F7)) {
                F7Pressed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Gets or sets how many lines the message preview can display.
        /// </summary>
        /// <value>The preview line limit. Zero displays all lines.</value>
        /// <exception cref="ArgumentOutOfRangeException">The line limit is negative.</exception>
        [DefaultValue(0)]
        public int MaximumLines {
            get {
                return maximumLines;
            }
            set {
                if (value < 0) {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }
                maximumLines = value;
                if (initialized) {
                    SetText();
                }
            }
        }

        /// <summary>
        /// Sets the title displayed in the message dialog.
        /// </summary>
        private void SetCaption() {
            string fallback = DefaultCaption ?? Application.ProductName;
            Text = caption == null || caption.Trim().Length == 0 ? fallback : caption.Trim();
        }

        /// <summary>
        /// Gets the window supplied as the owner of the message dialog.
        /// </summary>
        /// <value>The supplied owner window, or null.</value>
        internal Form DialogParent => parent;

        /// <summary>
        /// Updates the displayed message and its wrapping and sizing.
        /// </summary>
        private void SetText() {
            int logicalWidth = icon == BoxIcon.None ? maxWidth : maxWidth - 50;
            int width;
            using (Graphics graphics = CreateGraphics()) {
                width = Math.Max(1, (int)Math.Round(logicalWidth * graphics.DpiX / 96.0));
            }
            string[] lines = PreviewLines(text, label.Font, width, noWrap, maximumLines);
            label.Text = string.Join(Environment.NewLine, lines);
            int top = Math.Max(0, pictureBox.Top - pictureBox.Height / 8);
            label.Top = Math.Max(top, pictureBox.Top + (pictureBox.Height - label.PreferredHeight) / 2);
        }

        /// <summary>
        /// Recalculates text layout when the message dialog's font changes.
        /// </summary>
        /// <param name="e">The event data.</param>
        protected override void OnFontChanged(EventArgs e) {
            base.OnFontChanged(e);
            if (initialized) {
                AdjustLocalizedLayout();
            }
        }

        /// <summary>
        /// Processes native messages used to keep the dialog layout and state current.
        /// </summary>
        /// <param name="message">The native window message to process.</param>
        protected override void WndProc(ref Message message) {
            base.WndProc(ref message);
            if ((message.Msg == 0x02E0 || message.Msg == 0x031A) && initialized) {
                AdjustLocalizedLayout();
            }
        }

        /// <summary>
        /// Configures the button captions, results, and default action.
        /// </summary>
        private void SetButtons() {
            switch (buttons) {
                case Buttons.OKCancel:
                    MinimumSize = new Size(196, 136);
                    button1.Visible = false;
                    button2.Visible = false;
                    LocalizeButton(button3, "ButtonOK");
                    LocalizeButton(button4, "ButtonCancel");
                    button3.DialogResult = DialogResult.OK;
                    button4.DialogResult = DialogResult.Cancel;
                    CancelButton = button4;
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.OK)) {
                            clickedButton = ClickedButton.Button1;
                        } else {
                            clickedButton = ClickedButton.Button2;
                        }
                    });
                    break;
                case Buttons.AbortRetryIgnore:
                    MinimumSize = new Size(277, 136);
                    button1.Visible = false;
                    LocalizeButton(button2, "ButtonAbort");
                    LocalizeButton(button3, "ButtonRetry");
                    LocalizeButton(button4, "ButtonIgnore");
                    button2.DialogResult = DialogResult.Abort;
                    button3.DialogResult = DialogResult.Retry;
                    button4.DialogResult = DialogResult.Ignore;
                    DisableCloseButton();
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.Abort)) {
                            clickedButton = ClickedButton.Button1;
                        } else if (DialogResult.Equals(DialogResult.Retry)) {
                            clickedButton = ClickedButton.Button2;
                        } else if (DialogResult.Equals(DialogResult.Ignore)) {
                            clickedButton = ClickedButton.Button3;
                        }
                    });
                    break;
                case Buttons.YesNoCancel:
                    MinimumSize = new Size(277, 136);
                    button1.Visible = false;
                    LocalizeButton(button2, "ButtonYes");
                    LocalizeButton(button3, "ButtonNo");
                    LocalizeButton(button4, "ButtonCancel");
                    button2.DialogResult = DialogResult.Yes;
                    button3.DialogResult = DialogResult.No;
                    button4.DialogResult = DialogResult.Cancel;
                    CancelButton = button4;
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.Yes)) {
                            clickedButton = ClickedButton.Button1;
                        } else if (DialogResult.Equals(DialogResult.No)) {
                            clickedButton = ClickedButton.Button2;
                        } else {
                            clickedButton = ClickedButton.Button3;
                        }
                    });
                    break;
                case Buttons.YesNo:
                    MinimumSize = new Size(196, 136);
                    button1.Visible = false;
                    button2.Visible = false;
                    LocalizeButton(button3, "ButtonYes");
                    LocalizeButton(button4, "ButtonNo");
                    button3.DialogResult = DialogResult.Yes;
                    button4.DialogResult = DialogResult.No;
                    DisableCloseButton();
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.Yes)) {
                            clickedButton = ClickedButton.Button1;
                        } else if (DialogResult.Equals(DialogResult.No)) {
                            clickedButton = ClickedButton.Button2;
                        }
                    });
                    break;
                case Buttons.RetryCancel:
                    MinimumSize = new Size(196, 136);
                    button1.Visible = false;
                    button2.Visible = false;
                    LocalizeButton(button3, "ButtonRetry");
                    LocalizeButton(button4, "ButtonCancel");
                    button3.DialogResult = DialogResult.Retry;
                    button4.DialogResult = DialogResult.Cancel;
                    CancelButton = button4;
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.Retry)) {
                            clickedButton = ClickedButton.Button1;
                        } else {
                            clickedButton = ClickedButton.Button2;
                        }
                    });
                    break;
                case Buttons.YesAllNoCancel:
                    MinimumSize = new Size(358, 136);
                    LocalizeButton(button1, "ButtonYes");
                    LocalizeButton(button2, "ButtonYesAll");
                    LocalizeButton(button3, "ButtonNo");
                    LocalizeButton(button4, "ButtonCancel");
                    button1.DialogResult = DialogResult.Yes;
                    button2.DialogResult = DialogResult.Yes;
                    button3.DialogResult = DialogResult.No;
                    button4.DialogResult = DialogResult.Cancel;
                    CancelButton = button4;
                    button1.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button1);
                    button2.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button2);
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.No)) {
                            clickedButton = ClickedButton.Button3;
                        } else if (DialogResult.Equals(DialogResult.Cancel)) {
                            clickedButton = ClickedButton.Button4;
                        }
                    });
                    break;
                case Buttons.DeleteAllSkipCancel:
                    MinimumSize = new Size(358, 136);
                    LocalizeButton(button1, "ButtonDelete");
                    LocalizeButton(button2, "ButtonAll");
                    LocalizeButton(button3, "ButtonSkip");
                    LocalizeButton(button4, "ButtonCancel");
                    button1.DialogResult = DialogResult.Yes;
                    button2.DialogResult = DialogResult.Yes;
                    button3.DialogResult = DialogResult.No;
                    button4.DialogResult = DialogResult.Cancel;
                    CancelButton = button4;
                    button1.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button1);
                    button2.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button2);
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        if (DialogResult.Equals(DialogResult.No)) {
                            clickedButton = ClickedButton.Button3;
                        } else if (DialogResult.Equals(DialogResult.Cancel)) {
                            clickedButton = ClickedButton.Button4;
                        }
                    });
                    break;
                case Buttons.YesAllNoAll:
                    MinimumSize = new Size(358, 136);
                    LocalizeButton(button1, "ButtonYes");
                    LocalizeButton(button2, "ButtonYesAll");
                    LocalizeButton(button3, "ButtonNo");
                    LocalizeButton(button4, "ButtonNoAll");
                    button1.DialogResult = DialogResult.Yes;
                    button2.DialogResult = DialogResult.Yes;
                    button3.DialogResult = DialogResult.No;
                    button4.DialogResult = DialogResult.No;
                    DisableCloseButton();
                    button1.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button1);
                    button2.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button2);
                    button3.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button3);
                    button4.Click += new EventHandler((sender, e) => clickedButton = ClickedButton.Button4);
                    break;
                default:
                    MinimumSize = new Size(146, 136);
                    button1.Visible = false;
                    button2.Visible = false;
                    button3.Visible = false;
                    LocalizeButton(button4, "ButtonOK");
                    button4.DialogResult = DialogResult.OK;
                    button4.KeyDown += new KeyEventHandler((sender, e) => {
                        if (e.KeyCode.Equals(Keys.Escape)) {
                            Close();
                        }
                    });
                    FormClosed += new FormClosedEventHandler((sender, e) => {
                        DialogResult = DialogResult.OK;
                        clickedButton = ClickedButton.Button1;
                    });
                    break;
            }
        }

        /// <summary>
        /// Recalculates message layout when the displayed icon changes size.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The event data.</param>
        private void OnIconSizeChanged(object sender, EventArgs e) {
            if (initialized) {
                SetIcon();
            }
        }

        /// <summary>
        /// Selects and updates the standard or application icon for the message.
        /// </summary>
        private void SetIcon() {
            Icon source;
            switch (icon) {
                case BoxIcon.Hand:
                case BoxIcon.Stop:
                case BoxIcon.Error:
                    source = SystemIcons.Error;
                    break;
                case BoxIcon.Question:
                    source = SystemIcons.Question;
                    break;
                case BoxIcon.Exclamation:
                case BoxIcon.Warning:
                    source = SystemIcons.Warning;
                    break;
                case BoxIcon.Asterisk:
                case BoxIcon.Information:
                    source = SystemIcons.Information;
                    break;
                case BoxIcon.Shield:
                    source = SystemIcons.Shield;
                    break;
                case BoxIcon.WinLogo:
                    source = SystemIcons.WinLogo;
                    break;
                case BoxIcon.Application:
                    source = SystemIcons.Application;
                    break;
                case BoxIcon.OK:
                    SetCustomIcon(IconResource.OK);
                    return;
                case BoxIcon.OKBlue:
                    SetCustomIcon(IconResource.OKBlue);
                    return;
                case BoxIcon.ShieldError:
                    SetCustomIcon(IconResource.ShieldError);
                    return;
                case BoxIcon.ShieldQuestion:
                    SetCustomIcon(IconResource.ShieldQuestion);
                    return;
                case BoxIcon.ShieldQuestionRed:
                    SetCustomIcon(IconResource.ShieldQuestionRed);
                    return;
                case BoxIcon.ShieldWarning:
                    SetCustomIcon(IconResource.ShieldWarning);
                    return;
                case BoxIcon.ShieldOK:
                    SetCustomIcon(IconResource.ShieldOK);
                    return;
                default:
                    pictureBox.Visible = false;
                    return;
            }
            using (Icon sized = new Icon(source, pictureBox.ClientSize)) {
                SetImage(sized.ToBitmap());
            }
        }

        /// <summary>
        /// Loads an icon from the explicitly configured native icon library.
        /// </summary>
        /// <param name="resource">The icon resource identifier.</param>
        /// <returns>An independent managed icon owned by the caller.</returns>
        /// <exception cref="InvalidOperationException">The native icon library path is missing.</exception>
        private Icon LoadLibraryIcon(IconResource resource) {
            if (string.IsNullOrEmpty(IconLibraryPath)) {
                throw new InvalidOperationException("Set MessageForm.IconProvider or IconLibraryPath first.");
            }
            IntPtr module = LoadIconLibrary(IconLibraryPath, IntPtr.Zero, 0x22);
            if (module == IntPtr.Zero) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Loading the icon library failed.");
            }
            try {
                IntPtr handle = LoadIconImage(module, new IntPtr((int)resource), 1,
                    pictureBox.ClientSize.Width, pictureBox.ClientSize.Height, 0);
                if (handle == IntPtr.Zero) {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "Loading the icon resource failed.");
                }
                try {
                    using (Icon borrowed = Icon.FromHandle(handle)) {
                        return (Icon)borrowed.Clone();
                    }
                } finally {
                    if (!DestroyIcon(handle)) {
                        System.Diagnostics.Trace.TraceError("DestroyIcon failed: {0}",
                            new Win32Exception(Marshal.GetLastWin32Error()));
                    }
                }
            } finally {
                if (!FreeLibrary(module)) {
                    System.Diagnostics.Trace.TraceError("FreeLibrary failed: {0}",
                        new Win32Exception(Marshal.GetLastWin32Error()));
                }
            }
        }

        /// <summary>
        /// Displays an icon supplied by the host or loaded from the configured native library.
        /// </summary>
        /// <param name="resource">The application icon resource identifier.</param>
        private void SetCustomIcon(IconResource resource) {
            if (IconProvider != null) {
                using (Icon loaded = IconProvider(resource, pictureBox.ClientSize)) {
                    SetImage(loaded.ToBitmap());
                }
            } else {
                using (Icon loaded = LoadLibraryIcon(resource)) {
                    SetImage(loaded.ToBitmap());
                }
            }
        }

        /// <summary>
        /// Changes the displayed image and releases the previous image when owned.
        /// </summary>
        /// <param name="image">The bitmap whose ownership is transferred to the dialog.</param>
        private void SetImage(Bitmap image) {
            Bitmap previous = ownedImage;
            ownedImage = image;
            pictureBox.Image = image;
            pictureBox.Visible = true;
            label.Left = pictureBox.Right + pictureBox.Width * 3 / 8;
            previous?.Dispose();
        }

        /// <summary>
        /// Disposes the current image if the dialog owns it.
        /// </summary>
        private void DisposeImage() {
            initialized = false;
            pictureBox.Image = null;
            ownedImage?.Dispose();
            ownedImage = null;
        }

        /// <summary>
        /// Gets the action button selected when the dialog was dismissed.
        /// </summary>
        /// <value>The action button position recorded when the dialog closes.</value>
        public ClickedButton MessageBoxClickedButton => clickedButton;

        /// <summary>
        /// Applies the initial message layout and default button before display.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The event data.</param>
        private void OnFormLoad(object sender, EventArgs e) {
            if (Location.IsEmpty && (parent == null || !parent.Visible)) {
                Location = new Point(
                    (SystemInformation.PrimaryMonitorSize.Width - Width) / 2,
                    (SystemInformation.PrimaryMonitorSize.Height - Height) / 2);
            }
            List<Button> buttons = new List<Button>();
            foreach (Control control in Controls) {
                Button button = control as Button;
                if (button?.Visible == true) {
                    buttons.Add(button);
                }
            }
            int index = buttons.Count - 1 - (int)defaultButton;
            if (index < 0 || index > buttons.Count - 1) {
                index = buttons.Count - 1;
            }
            AcceptButton = buttons[index];
            buttons[index].Select();
            buttons[index].Focus();
        }

        /// <summary>
        /// Copies the message body to the clipboard from the context menu.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The event data.</param>
        private void Copy(object sender, EventArgs e) {
            CopyText(text);
        }

        /// <summary>
        /// Copies nonempty text to the clipboard and reports any failure.
        /// </summary>
        /// <param name="value">The text to place on the clipboard, if nonempty.</param>
        private void CopyText(string value) {
            if (string.IsNullOrEmpty(value)) {
                return;
            }
            try {
                Clipboard.SetText(value);
            } catch (Exception exception) {
                Trace.TraceError("Message text copy failed: {0}", exception);
                Error?.Invoke(this, new ErrorEventArgs(exception));
            }
        }

        /// <summary>
        /// Builds the clipboard representation of the caption, message, and buttons.
        /// </summary>
        /// <returns>
        /// The caption, full message, and visible button captions separated by divider lines.
        /// </returns>
        private string ClipboardMessage() {
            const string separator = "---------------------------";
            List<string> captions = new List<string>();
            Button[] ordered = { button1, button2, button3, button4 };
            foreach (Button button in ordered) {
                if (button.Visible) {
                    captions.Add(ButtonCaption(button.Text));
                }
            }
            return separator + Environment.NewLine + Text + Environment.NewLine + separator
                + Environment.NewLine + text + Environment.NewLine + separator + Environment.NewLine
                + string.Join("   ", captions.ToArray()) + Environment.NewLine + separator;
        }

        /// <summary>
        /// Gets the visible button caption for use in copied text.
        /// </summary>
        /// <param name="value">The button text, including any mnemonic markers.</param>
        /// <returns>
        /// The displayed text with mnemonic markers removed and escaped ampersands retained.
        /// </returns>
        private static string ButtonCaption(string value) {
            StringBuilder result = new StringBuilder();
            for (int index = 0; index < value.Length; index++) {
                if (value[index] == '&') {
                    if (index + 1 >= value.Length || value[index + 1] != '&') {
                        continue;
                    }
                    index++;
                }
                result.Append(value[index]);
            }
            return result.ToString();
        }

        /// <summary>
        /// Handles the dialog's keyboard shortcuts before standard processing.
        /// </summary>
        /// <param name="message">The keyboard message.</param>
        /// <param name="keyData">The key code and modifier flags.</param>
        /// <returns>True if the command was handled.</returns>
        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
            if (keyData == (Keys.Control | Keys.C)) {
                CopyText(ClipboardMessage());
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        /// <summary>
        /// Disables the Close command in the message dialog's system menu.
        /// </summary>
        private void DisableCloseButton() {
            EnableMenuItem(GetSystemMenu(Handle, false), CloseCommand, 1);
        }

        /// <summary>
        /// Enables the Close command in the message dialog's system menu.
        /// </summary>
        private void EnableCloseButton() {
            EnableMenuItem(GetSystemMenu(Handle, false), CloseCommand, 0);
        }


        /// <summary>
        /// Wraps and measures message text to estimate the visible line count.
        /// </summary>
        /// <param name="text">The message to measure.</param>
        /// <param name="font">The font used to measure the text.</param>
        /// <param name="width">The available width in pixels.</param>
        /// <param name="noWrap">Whether to truncate long lines instead of wrapping.</param>
        /// <param name="maximumLines">The line limit, or zero to include all lines.</param>
        /// <returns>The displayed lines, including an ellipsis if the line limit was exceeded.</returns>
        private static string[] PreviewLines(string text, Font font, int width, bool noWrap,
                int maximumLines) {
            int limit = maximumLines > 0 ? maximumLines : int.MaxValue;
            List<string> lines = new List<string>();
            using (StringReader reader = new StringReader(text ?? string.Empty)) {
                string line;
                while (lines.Count <= limit && (line = reader.ReadLine()) != null) {
                    AddLine(lines, line, font, width, noWrap, limit);
                }
            }
            if (lines.Count > limit) {
                lines.RemoveRange(limit - 1, lines.Count - limit + 1);
                lines.Add("…");
            }
            return lines.ToArray();
        }

        /// <summary>
        /// Adds a line to the measured message layout.
        /// </summary>
        /// <param name="lines">The list to which displayed lines are appended.</param>
        /// <param name="text">The input line to measure.</param>
        /// <param name="font">The message font.</param>
        /// <param name="width">The available width in pixels.</param>
        /// <param name="noWrap">Whether to truncate the line instead of wrapping.</param>
        /// <param name="limit">The limit used to detect when the preview needs an ellipsis.</param>
        private static void AddLine(List<string> lines, string text, Font font, int width,
                bool noWrap, int limit) {
            if (text.Length == 0) {
                lines.Add(string.Empty);
                return;
            }
            int offset = 0;
            while (offset < text.Length && lines.Count <= limit) {
                string remaining = text.Substring(offset);
                int length = FittingLength(remaining, font, width, string.Empty);
                if (length < remaining.Length && noWrap) {
                    length = FittingLength(remaining, font, width, "…");
                    lines.Add(remaining.Substring(0, length) + "…");
                    return;
                }
                if (length == 0) {
                    length = StringInfo.GetNextTextElement(remaining).Length;
                }
                if (length < remaining.Length) {
                    int space = text.LastIndexOf(' ', offset + length - 1, length);
                    if (space > offset) {
                        length = space - offset;
                    }
                }
                lines.Add(text.Substring(offset, length));
                offset += length;
                while (offset < text.Length && text[offset] == ' ') {
                    offset++;
                }
            }
        }

        /// <summary>
        /// Finds how much of a line fits within the available width.
        /// </summary>
        /// <param name="text">The input line.</param>
        /// <param name="font">The message font.</param>
        /// <param name="width">The available width in pixels.</param>
        /// <param name="suffix">The additional text to reserve space for.</param>
        /// <returns>The length in UTF-16 code units, ending on a complete text element.</returns>
        private static int FittingLength(string text, Font font, int width, string suffix) {
            int[] elements = StringInfo.ParseCombiningCharacters(text);
            int first = 0;
            int last = elements.Length;
            while (first < last) {
                int middle = first + (last - first + 1) / 2;
                int length = middle == elements.Length ? text.Length : elements[middle];
                int measured = TextRenderer.MeasureText(text.Substring(0, length) + suffix,
                    font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                if (measured <= width) {
                    first = middle;
                } else {
                    last = middle - 1;
                }
            }
            if (first == elements.Length) {
                return text.Length;
            }
            return elements[first];
        }
        /// <summary>
        /// Gets or sets the language used by newly created instances.
        /// </summary>
        /// <value>A supported language code. The initial setting is en-US.</value>
        public static string DefaultLanguage { get; set; } = "en-US";

        /// <summary>
        /// Gets or sets the explicit language without changing Windows or thread culture settings.
        /// </summary>
        /// <value>The supported language code currently applied to the dialog.</value>
        /// <exception cref="ArgumentException">The supplied language code is unsupported.</exception>
        [DefaultValue("en-US")]
        public string Language {
            get {
                return language;
            }
            set {
                if (Array.IndexOf(GetSupportedLanguages(), value) < 0) {
                    throw new ArgumentException("Unsupported component language.", nameof(value));
                }
                language = value;
                ApplyLanguage();
            }
        }

        /// <summary>
        /// Returns language codes in the component's defined display order.
        /// </summary>
        /// <returns>The supported language codes in display order.</returns>
        public static string[] GetSupportedLanguages() {
            return languageResources.GetString("Languages", CultureInfo.InvariantCulture).Split(';');
        }

        /// <summary>
        /// Returns a language's native display name from this component's resources.
        /// </summary>
        /// <param name="code">The language code stored in the dialog resources.</param>
        /// <returns>The native display name, or null if the code has no resource.</returns>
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
                    if (classicItem?.Text.IndexOf('&') == -1) {
                        classicItem.Text = "&" + classicItem.Text;
                    }
                    ToolStripMenuItem stripItem = binding.Key as ToolStripMenuItem;
                    if (stripItem?.Text.IndexOf('&') == -1) {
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
        /// <param name="control">The control whose resource properties are applied.</param>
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
        /// <param name="control">The control whose menus and child controls are inspected.</param>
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
        /// <param name="items">The classic menu items to associate with resource keys.</param>
        private void BindClassicMenu(Menu.MenuItemCollection items) {
            foreach (MenuItem item in items) {
                BindLocalizedCaption(item, item.Text);
                BindClassicMenu(item.MenuItems);
            }
        }

        /// <summary>
        /// Records the semantic resource keys for strip menu items.
        /// </summary>
        /// <param name="items">The managed menu items to associate with resource keys.</param>
        private void BindStripMenu(ToolStripItemCollection items) {
            foreach (ToolStripItem item in items) {
                BindLocalizedCaption(item, item.Text);
                ToolStripItemCollection children = (item as ToolStripMenuItem)?.DropDownItems;
                if (children != null) {
                    BindStripMenu(children);
                }
            }
        }

        /// <summary>
        /// Matches an initial component-owned caption to its invariant resource key.
        /// </summary>
        /// <param name="component">The existing control or menu item.</param>
        /// <param name="caption">Its current caption, which identifies the resource key.</param>
        private void BindLocalizedCaption(Component component, string caption) {
            ResourceSet texts = languageResources.GetResourceSet(CultureInfo.InvariantCulture, true, false);
            foreach (DictionaryEntry entry in texts) {
                string key = (string)entry.Key;
                if (!key.StartsWith("en-US.", StringComparison.Ordinal)
                        || !key.EndsWith(".Text", StringComparison.Ordinal)) {
                    continue;
                }
                string resourceCaption = (entry.Value as string)?.Replace("&", string.Empty);
                if (resourceCaption != null && resourceCaption == caption.Replace("&", string.Empty)) {
                    localizedComponents[component] = key.Substring(6, key.Length - 11);
                    return;
                }
            }
        }

        /// <summary>
        /// Binds an action button to its semantic resource key.
        /// </summary>
        /// <param name="button">The action button to update.</param>
        /// <param name="name">The resource key for the button.</param>
        private void LocalizeButton(Button button, string name) {
            localizedComponents[button] = name;
            languageResources.ApplyResources(button, language + "." + name, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Measures translated action captions and keeps all buttons in their existing row.
        /// </summary>
        private void AdjustLocalizedLayout() {
            int required = button4.Margin.Horizontal * 4;
            Button[] actionButtons = {
                button4,
                button3,
                button2,
                button1
            };
            foreach (Button button in actionButtons) {
                if (!localizedComponents.ContainsKey(button)) {
                    continue;
                }
                Size preferred = button.GetPreferredSize(Size.Empty);
                button.Width = Math.Max(preferred.Width, button.Height * 3);
                required += button.Width + button.Margin.Horizontal;
            }
            if (ClientSize.Width < required) {
                ClientSize = new Size(required, ClientSize.Height);
            }
            int right = ClientSize.Width - button4.Margin.Right * 4;
            foreach (Button button in actionButtons) {
                if (localizedComponents.ContainsKey(button)) {
                    button.Left = right - button.Width;
                    right = button.Left - button.Margin.Horizontal;
                }
            }
            SetText();
        }

    }
}
