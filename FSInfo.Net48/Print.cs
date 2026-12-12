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
#if NET48
using System.Collections.Generic;
using System.Diagnostics;
#endif
using System.Drawing;
using System.Drawing.Printing;
#if NET48
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
#endif
using System.Windows.Forms;

namespace FortSoft.Tools {

    /// <summary>
    /// Coordinates classic and modern Windows printing for text, images, and data grids.
    /// </summary>
#if NET48
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
#endif
    public sealed class Print
#if NET48
            : PrintDocument,
            Print.INativeDocumentSource,
            Print.INativeDocumentPageSource,
            Print.INativePreviewPageCollection,
            Print.INativeRequestedHandler,
            Print.INativeSourceHandler,
            Print.INativeCompletedHandler,
            Print.INativeUiCompletedHandler,
            Print.INativeAgileObject {

        /// <summary>
        /// Captures the content and settings retained for a print job.
        /// </summary>
        private struct JobSnapshot {

            /// <summary>
            /// Stores the captured text and the document title.
            /// </summary>
            public string Text, Title;

            /// <summary>
            /// Requests printing only the last page of the captured text.
            /// </summary>
            public bool LastPage;

            /// <summary>
            /// Stores the font for the job snapshot.
            /// </summary>
            public Font Font;

            /// <summary>
            /// Stores the rendered image for an image print job.
            /// </summary>
            public Bitmap Image;

            /// <summary>
            /// Stores the page settings for the job snapshot.
            /// </summary>
            public PageSettings PageSettings;

            /// <summary>
            /// Stores the captured table rows and cells for a grid print job.
            /// </summary>
            public string[][] Cells;
        }

        /// <summary>
        /// Tracks the text range assigned to one printed page.
        /// </summary>
        private struct PageRange {

            /// <summary>
            /// Stores the start and length values.
            /// </summary>
            public int Start, Length;
        }

        /// <summary>
        /// Tracks the portion of a table row assigned to a page.
        /// </summary>
        private struct TableSlice {

            /// <summary>
            /// Identifies the source row and the first line and number of lines on this page.
            /// </summary>
            public int Row, FirstLine, Lines;
        }

        /// <summary>
        /// Identifies the columns, header lines, and row slices rendered on one page.
        /// </summary>
        private struct TablePage {

            /// <summary>
            /// Identifies the visible columns and the header lines allocated to the page.
            /// </summary>
            public int FirstColumn, Columns, HeaderLines;

            /// <summary>
            /// Stores the rows for the table page.
            /// </summary>
            public TableSlice[] Rows;
        }

        /// <summary>
        /// Represents a two-dimensional point in the native drawing interfaces.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativePoint {

            /// <summary>
            /// Stores the horizontal and vertical coordinates of the point.
            /// </summary>
            public float X, Y;
        }

        /// <summary>
        /// Represents a width and height in the native graphics interfaces.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeSize {

            /// <summary>
            /// Stores the width and height values.
            /// </summary>
            public float Width, Height;
        }

        /// <summary>
        /// Represents the four edges of a rectangle passed to Windows.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeRectangle {

            /// <summary>
            /// Stores the left, top, right and bottom values.
            /// </summary>
            public float Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Describes the page dimensions, printable area, and resolution returned by the print system.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativePageDescription {

            /// <summary>
            /// Stores the size for the native page description.
            /// </summary>
            public NativeSize Size;

            /// <summary>
            /// Stores the origin and dimensions of the printable page area.
            /// </summary>
            public float ImageX, ImageY, ImageWidth, ImageHeight;

            /// <summary>
            /// Stores the horizontal and vertical resolutions in dots per inch.
            /// </summary>
            public uint DpiX, DpiY;
        }

        /// <summary>
        /// Specifies a native color using red, green, blue, and alpha channels.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeColor {

            /// <summary>
            /// Stores the red, green, blue, and alpha channels of the color.
            /// </summary>
            public float R, G, B, A;
        }

        /// <summary>
        /// Represents a two-dimensional transform for the drawing context.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeMatrix {

            /// <summary>
            /// Stores the linear and translation coefficients of the drawing transform.
            /// </summary>
            public float M11, M12, M21, M22, X, Y;
        }

        /// <summary>
        /// Identifies a text range for a native layout operation.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeTextRange {

            /// <summary>
            /// Stores the start and length values.
            /// </summary>
            public uint Start, Length;
        }

        /// <summary>
        /// Stores DirectWrite's measurements and text ranges for one laid-out line.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeLineMetrics {

            /// <summary>
            /// Stores the total, trailing whitespace, and newline lengths of a line.
            /// </summary>
            public uint Length, WhitespaceLength, NewlineLength;

            /// <summary>
            /// Stores the line height and baseline offset.
            /// </summary>
            public float Height, Baseline;

            /// <summary>
            /// Indicates whether the laid-out line was trimmed.
            /// </summary>
            public int Trimmed;
        }

        /// <summary>
        /// Stores the measured text bounds and line counts returned by DirectWrite.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeTextMetrics {

            /// <summary>
            /// Stores the left, top, width, width including trailing whitespace and height values.
            /// </summary>
            public float Left, Top, Width, WidthIncludingTrailingWhitespace, Height;

            /// <summary>
            /// Stores the layout width and layout height values.
            /// </summary>
            public float LayoutWidth, LayoutHeight;

            /// <summary>
            /// Stores the maximum depth and line count values.
            /// </summary>
            public uint MaximumDepth, LineCount;
        }

        /// <summary>
        /// Specifies the size, format, and usage of a Direct3D texture.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeTextureDescription {

            /// <summary>
            /// Stores the width, height, mip levels, array size, format, sample count and sample quality
            /// values.
            /// </summary>
            public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality;

            /// <summary>
            /// Stores the usage, bind flags, CPU access flags and miscellaneous flags values.
            /// </summary>
            public uint Usage, BindFlags, CpuAccessFlags, MiscellaneousFlags;
        }

        /// <summary>
        /// Represents the dimensions of a bitmap in pixels.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativePixelSize {

            /// <summary>
            /// Stores the bitmap width and height in pixels.
            /// </summary>
            public uint Width, Height;
        }

        /// <summary>
        /// Specifies the pixel format, DPI, and color context of a Direct2D bitmap.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeBitmapProperties {

            /// <summary>
            /// Stores the format and alpha values.
            /// </summary>
            public uint Format, Alpha;

            /// <summary>
            /// Stores the horizontal and vertical resolutions in dots per inch.
            /// </summary>
            public float DpiX, DpiY;

            /// <summary>
            /// Stores the options for the native bitmap properties.
            /// </summary>
            public uint Options;

            /// <summary>
            /// Stores the native color context used by the bitmap.
            /// </summary>
            public IntPtr ColorContext;
        }

        /// <summary>
        /// Specifies font subsetting, raster resolution, and color space for a Direct2D print job.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativePrintProperties {

            /// <summary>
            /// Specifies how the print pipeline subsets fonts.
            /// </summary>
            public uint FontSubset;

            /// <summary>
            /// Specifies the resolution for rasterizing the printed content.
            /// </summary>
            public float RasterDpi;

            /// <summary>
            /// Specifies the color space passed to the print pipeline.
            /// </summary>
            public uint ColorSpace;
        }

        /// <summary>
        /// Receives version information from the native operating system query.
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NativeVersionInfo {

            /// <summary>
            /// Stores the size, major, minor, build and platform values.
            /// </summary>
            public uint Size, Major, Minor, Build, Platform;

            /// <summary>
            /// Stores the service pack for the native version info.
            /// </summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string ServicePack;
        }

        /// <summary>
        /// Declares the marker interface identifying a Windows print document source.
        /// </summary>
        [ComVisible(true), Guid("DEDC0C30-F1EB-47DF-AAE6-ED5427511F01")]
        [InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        public interface INativeDocumentSource { }

        /// <summary>
        /// Declares the marker interface identifying a COM object usable from multiple apartments.
        /// </summary>
        [ComVisible(true), Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativeAgileObject { }

        /// <summary>
        /// Defines the native callbacks that supply print preview and document pages.
        /// </summary>
        [ComVisible(true), Guid("A96BB1DB-172E-4667-82B5-AD97A252318F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativeDocumentPageSource {

            /// <summary>
            /// Provides the page collection used by the native print preview.
            /// </summary>
            [PreserveSig]
            int GetPreviewPageCollection(IntPtr target, out IntPtr collection);

            /// <summary>
            /// Builds the paginated document for the requested native print target.
            /// </summary>
            [PreserveSig]
            int MakeDocument(IntPtr options, IntPtr target);
        }

        /// <summary>
        /// Defines the native callbacks for paginating and rendering preview pages.
        /// </summary>
        [ComVisible(true), Guid("0B31CC62-D7EC-4747-9D6E-F2537D870F2B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativePreviewPageCollection {

            /// <summary>
            /// Calculates the print preview page count for the selected print options.
            /// </summary>
            [PreserveSig]
            int Paginate(uint currentPage, IntPtr options);

            /// <summary>
            /// Renders the requested page for the native print preview.
            /// </summary>
            [PreserveSig]
            int MakePage(uint page, float width, float height);
        }

        /// <summary>
        /// Defines the callback invoked when Windows requests a print task.
        /// </summary>
        [ComVisible(true), Guid("8A8CB877-70C5-54CE-8B42-D790E2914859")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativeRequestedHandler {

            /// <summary>
            /// Processes the corresponding Windows print callback and returns its HRESULT.
            /// </summary>
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        /// <summary>
        /// Defines the callback invoked when the print task needs its document source.
        /// </summary>
        [ComVisible(true), Guid("6C109FA8-5CB6-4B3A-8663-F39CB02DC9B4")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativeSourceHandler {

            /// <summary>
            /// Processes the corresponding Windows print callback and returns its HRESULT.
            /// </summary>
            [PreserveSig]
            int Invoke(IntPtr args);
        }

        /// <summary>
        /// Defines the callback invoked when the print task completes.
        /// </summary>
        [ComVisible(true), Guid("B0B02549-B9AD-5226-898A-7B563B46640C")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativeCompletedHandler {

            /// <summary>
            /// Processes the corresponding Windows print callback and returns its HRESULT.
            /// </summary>
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        /// <summary>
        /// Defines the callback invoked when the asynchronous print UI operation completes.
        /// </summary>
        [ComVisible(true), Guid("C1D3D1A2-AE17-5A5F-B5A2-BDCC8844889A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INativeUiCompletedHandler {

            /// <summary>
            /// Processes the corresponding Windows print callback and returns its HRESULT.
            /// </summary>
            [PreserveSig]
            int Invoke(IntPtr operation, int status);
        }

        /// <summary>
        /// Declares the native delegate for drawing a rectangle outline.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void NativeDrawRectangle(IntPtr self, ref NativeRectangle rectangle,
            IntPtr brush, float width, IntPtr style);

        /// <summary>
        /// Declares the native delegate for setting DirectWrite line spacing and baseline.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NativeSetLineSpacing(IntPtr self, uint method, float height, float baseline);

        /// <summary>
        /// Declares the native delegate for retrieving a COM object pointer.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeGetObject(IntPtr self, out IntPtr result);

        /// <summary>
        /// Declares the native delegate for retrieving a signed integer value.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeGetInteger(IntPtr self, out int result);

        /// <summary>
        /// Declares the native delegate for retrieving a Windows Runtime Boolean value.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeGetBoolean(IntPtr self, out byte result);

        /// <summary>
        /// Declares an HRESULT-returning COM method that has no additional arguments.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCall(IntPtr self);

        /// <summary>
        /// Declares the native delegate for assigning a COM object pointer.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeSetObject(IntPtr self, IntPtr value);

        /// <summary>
        /// Declares the native delegate for assigning a signed integer value.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeSetInteger(IntPtr self, int value);

        /// <summary>
        /// Declares the native delegate for registering an event and receiving its token.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeAddEvent(IntPtr self, IntPtr handler, out long token);

        /// <summary>
        /// Declares the native delegate for unregistering an event by token.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeRemoveEvent(IntPtr self, long token);

        /// <summary>
        /// Declares the native delegate for obtaining a print object for an owner window.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeWindowObject(IntPtr self, IntPtr window, ref Guid id, out IntPtr result);

        /// <summary>
        /// Declares the native delegate for creating a print task and binding its source callback.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateTask(IntPtr self, IntPtr title, IntPtr handler, out IntPtr task);

        /// <summary>
        /// Declares the native delegate for retrieving the print system's page description.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeGetPage(IntPtr self, uint page, out NativePageDescription description);

        /// <summary>
        /// Declares the native delegate for obtaining the requested print package target interface.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativePackageTarget(IntPtr self, ref Guid type, ref Guid id, out IntPtr target);

        /// <summary>
        /// Declares the native delegate for reporting the native print preview page count.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativePageCount(IntPtr self, int kind, uint count);

        /// <summary>
        /// Declares the native delegate for supplying a rendered surface to the native preview.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeDrawPage(IntPtr self, uint page, IntPtr surface, float dpiX, float dpiY);

        /// <summary>
        /// Declares the native delegate for creating a Direct2D device from a DXGI device.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateDevice(IntPtr self, IntPtr dxgi, out IntPtr device);

        /// <summary>
        /// Declares the native delegate for creating a Direct2D device context.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateContext(IntPtr self, uint options, out IntPtr context);

        /// <summary>
        /// Declares the native delegate for creating a solid-color brush.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateBrush(IntPtr self, ref NativeColor color, IntPtr properties,
            out IntPtr brush);

        /// <summary>
        /// Declares the native delegate for creating a DirectWrite text format.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateFormat(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string family,
            IntPtr collection, uint weight, uint style, uint stretch, float size,
            [MarshalAs(UnmanagedType.LPWStr)] string locale, out IntPtr format);

        /// <summary>
        /// Declares the native delegate for laying out text within the given dimensions.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateLayout(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string text,
            uint length, IntPtr format, float width, float height, out IntPtr layout);

        /// <summary>
        /// Declares the native delegate for retrieving line measurements from a native text layout.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeGetLines(IntPtr self, IntPtr lines, uint capacity, out uint count);

        /// <summary>
        /// Declares the native delegate for retrieving the bounds and counts of laid-out text.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeGetTextMetrics(IntPtr self, out NativeTextMetrics metrics);

        /// <summary>
        /// Declares the native delegate for setting a floating-point drawing or text value.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeSetFloat(IntPtr self, float value);

        /// <summary>
        /// Declares the native delegate for applying an on or off text attribute over a range.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeSetRange(IntPtr self, int enabled, NativeTextRange range);

        /// <summary>
        /// Declares the native delegate for setting the Direct2D drawing destination.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeSetTarget(IntPtr self, IntPtr target);

        /// <summary>
        /// Declares the native delegate for setting the drawing context's horizontal and vertical DPI.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeSetDpi(IntPtr self, float x, float y);

        /// <summary>
        /// Declares the native delegate for setting the drawing transform.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeSetMatrix(IntPtr self, ref NativeMatrix matrix);

        /// <summary>
        /// Declares the native delegate for setting a Direct2D rendering or DirectWrite layout mode.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeSetMode(IntPtr self, uint mode);

        /// <summary>
        /// Declares a native drawing method that takes no additional arguments.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeDraw(IntPtr self);

        /// <summary>
        /// Declares the native delegate for clearing the drawing target with a solid color.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeClear(IntPtr self, ref NativeColor color);

        /// <summary>
        /// Declares the native delegate for clipping drawing to a rectangle.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeClip(IntPtr self, ref NativeRectangle rectangle, uint mode);

        /// <summary>
        /// Declares the native delegate for drawing a prepared text layout.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeDrawText(IntPtr self, NativePoint position, IntPtr layout, IntPtr brush,
            uint options);

        /// <summary>
        /// Declares the native delegate for ending drawing and returning status and diagnostic tags.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeEndDraw(IntPtr self, out ulong first, out ulong second);

        /// <summary>
        /// Declares the native delegate for creating a Direct3D texture.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateTexture(IntPtr self, ref NativeTextureDescription description,
            IntPtr initial, out IntPtr texture);

        /// <summary>
        /// Declares the native delegate for creating a Direct2D bitmap from a DXGI surface.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreateBitmap(IntPtr self, IntPtr surface,
            ref NativeBitmapProperties properties, out IntPtr bitmap);

        /// <summary>
        /// Declares the Direct2D bitmap upload from premultiplied pixel data.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NativeUploadBitmap(IntPtr self, NativePixelSize size, IntPtr data,
            uint pitch, ref NativeBitmapProperties properties, out IntPtr bitmap);

        /// <summary>
        /// Declares the Direct2D bitmap drawing operation.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void NativeDrawBitmap(IntPtr self, IntPtr bitmap, ref NativeRectangle destination,
            float opacity, uint interpolation, IntPtr source);

        /// <summary>
        /// Declares the native delegate for drawing an image with the selected interpolation and compositing.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void NativeDrawImage(IntPtr self, IntPtr image, IntPtr position, IntPtr area,
            uint interpolation, uint composite);

        /// <summary>
        /// Declares the native delegate for creating a Direct2D print control.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeCreatePrintControl(IntPtr self, IntPtr imaging, IntPtr target,
            ref NativePrintProperties properties, out IntPtr control);

        /// <summary>
        /// Declares the native delegate for adding a rendered page to a print control.
        /// </summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int NativeAddPage(IntPtr self, IntPtr commands, NativeSize size, IntPtr ticket,
            IntPtr firstTag, IntPtr secondTag);

        /// <summary>
        /// Maps WinForms paper kinds to the media size identifiers understood by Windows printing.
        /// </summary>
        private static readonly Dictionary<int, int> mediaSizes = new Dictionary<int, int> {
            { 1, 113 },
            { 2, 113 },
            { 3, 130 },
            { 4, 130 },
            { 5, 111 },
            { 6, 127 },
            { 7, 108 },
            { 8, 9 },
            { 9, 12 },
            { 10, 12 },
            { 11, 15 },
            { 12, 81 },
            { 13, 83 },
            { 14, 134 },
            { 15, 126 },
            { 16, 92 },
            { 17, 93 },
            { 18, 113 },
            { 19, 124 },
            { 20, 119 },
            { 21, 121 },
            { 22, 122 },
            { 23, 123 },
            { 24, 105 },
            { 25, 106 },
            { 26, 107 },
            { 27, 51 },
            { 28, 44 },
            { 29, 40 },
            { 30, 42 },
            { 31, 47 },
            { 32, 46 },
            { 33, 29 },
            { 34, 30 },
            { 36, 136 },
            { 37, 117 },
            { 38, 125 },
            { 40, 110 },
            { 41, 109 },
            { 42, 28 },
            { 43, 61 },
            { 44, 99 },
            { 45, 90 },
            { 50, 114 },
            { 51, 112 },
            { 52, 131 },
            { 53, 13 },
            { 59, 115 },
            { 60, 133 },
            { 64, 16 },
            { 65, 31 },
            { 63, 10 },
            { 69, 59 },
            { 70, 18 },
            { 71, 63 },
            { 72, 65 },
            { 73, 55 },
            { 74, 57 },
            { 75, 116 },
            { 76, 11 },
            { 77, 14 },
            { 78, 17 },
            { 79, 82 },
            { 80, 84 },
            { 81, 62 },
            { 82, 60 },
            { 83, 19 },
            { 84, 64 },
            { 85, 66 },
            { 86, 56 },
            { 87, 58 },
            { 88, 85 },
            { 89, 86 },
            { 91, 72 },
            { 92, 73 },
            { 93, 139 },
            { 94, 145 },
            { 95, 146 },
            { 106, 140 },
            { 107, 147 },
            { 96, 141 },
            { 109, 142 },
            { 97, 143 },
            { 110, 144 },
            { 98, 148 },
            { 111, 149 },
            { 99, 150 },
            { 112, 151 },
            { 100, 152 },
            { 113, 153 },
            { 101, 154 },
            { 114, 155 },
            { 102, 156 },
            { 115, 157 },
            { 103, 158 },
            { 116, 159 },
            { 104, 160 },
            { 117, 161 },
            { 105, 137 },
            { 118, 138 }
        };

        /// <summary>
        /// Identifies the HRESULT returned when an operation is cancelled.
        /// </summary>
        private const int Canceled = unchecked((int)0x800704C7);

        /// <summary>
        /// Identifies the HRESULT returned when an operation is aborted.
        /// </summary>
        private const int Aborted = unchecked((int)0x80004004);

        /// <summary>
        /// Serializes access to the print handlers attached to controls.
        /// </summary>
        private static readonly object instancesSync = new object();

        /// <summary>
        /// Tracks the print handlers attached to text and grid controls.
        /// </summary>
        private static readonly Dictionary<Control, Print> instances =
            new Dictionary<Control, Print>();

        /// <summary>
        /// Serializes access to the shared printer and page settings.
        /// </summary>
        private readonly object settingsSync = new object();

        /// <summary>
        /// Protects the state shared by the Windows print callbacks and the owning form.
        /// </summary>
        private readonly object modernSync = new object();

        /// <summary>
        /// Stores the owner for the print.
        /// </summary>
        private readonly Form owner;

        /// <summary>
        /// Stores the text box for the print.
        /// </summary>
        private readonly TextBoxBase textBox;

        /// <summary>
        /// Stores the grid for the print.
        /// </summary>
        private readonly DataGridView grid;

        /// <summary>
        /// Indicates whether explicit page setup was applied and should be carried to the modern dialog.
        /// </summary>
        private readonly bool applyPageSettings;

        /// <summary>
        /// Stores the calculated text ranges for the printable pages.
        /// </summary>
        private readonly List<PageRange> pages = new List<PageRange>();

        /// <summary>
        /// Stores calculated pages covering every column group and row slice.
        /// </summary>
        private readonly List<TablePage> tablePages = new List<TablePage>();

        /// <summary>
        /// Stores wrapped text lines for each cell in the captured table.
        /// </summary>
        private string[][][] tableLines;

        /// <summary>
        /// Stores the measured widths of the printed table columns.
        /// </summary>
        private float[] tableWidths;

        /// <summary>
        /// Stores the line height, baseline, and padding used to draw table cells.
        /// </summary>
        private float tableLineHeight, tableBaseline, tablePadding;

        /// <summary>
        /// Stores the printer for the print.
        /// </summary>
        private PrinterSettings printer = new PrinterSettings();

        /// <summary>
        /// Stores the page for the print.
        /// </summary>
        private PageSettings page;

        /// <summary>
        /// References shared print settings and the active modern job.
        /// </summary>
        private Print settings, modern;

        /// <summary>
        /// Stores native media size, media type, orientation, quality, color, duplex, collation, stapling,
        /// hole punching, binding, and copy count in IPrintTaskOptionsCoreProperties order.
        /// </summary>
        private int[] modernOptions;

        /// <summary>
        /// Cancels the classic print job when its owner is disposed.
        /// </summary>
        private CancellationTokenSource cancellation;

        /// <summary>
        /// Carries the cancellation request to the classic print job.
        /// </summary>
        private CancellationToken classicCancellation;

        /// <summary>
        /// Tracks the background task running a classic print job.
        /// </summary>
        private Task<Exception> classicTask;

        /// <summary>
        /// Stores the captured content used by pagination and page rendering.
        /// </summary>
        private JobSnapshot job;

        /// <summary>
        /// Stores the text layout settings used while drawing classic print pages.
        /// </summary>
        private readonly StringFormat classicFormat;

        /// <summary>
        /// Stores the printable content rectangle for modern page rendering.
        /// </summary>
        private NativeRectangle content;

        /// <summary>
        /// Stores the native page dimensions, printable area, and DPI.
        /// </summary>
        private NativePageDescription description;

        /// <summary>
        /// Stores the COM objects owned by the active modern print job.
        /// </summary>
        private IntPtr manager, task, operation, preview, packageDocument;

        /// <summary>
        /// Stores the native graphics and text resources used for modern rendering.
        /// </summary>
        private IntPtr factory, graphics, device, context, ink, textFactory, textFormat;

        /// <summary>
        /// Holds the uploaded Direct2D bitmap for an image print job.
        /// </summary>
        private IntPtr imageBitmap;

        /// <summary>
        /// Stores the tokens needed to unsubscribe from the native print events.
        /// </summary>
        private long requestedToken, completedToken;

        /// <summary>
        /// Tracks the next page or text position to render through the classic print controller.
        /// </summary>
        private int classicPosition, classicPage;

        /// <summary>
        /// Tracks configuration, lifetime, and graphics initialization.
        /// </summary>
        private bool configured, dialogOpen, disposed, graphicsInitialized;

        /// <summary>
        /// Indicates whether this print instance owns the captured job.
        /// </summary>
        private readonly bool ownsJob;

        /// <summary>
        /// Tracks the modern print task, COM initialization, cancellation, and completion notification.
        /// </summary>
        private bool requested, completed, apartment, canceled, notified;

        /// <summary>
        /// Indicates whether the classic renderer is drawing onto the full preview page.
        /// </summary>
        private bool previewing;

        /// <summary>
        /// Occurs when the modern print job reports completion to the owning form.
        /// </summary>
        public event EventHandler Completed;

        /// <summary>
        /// Occurs when the shared printer, page, or native print settings change.
        /// </summary>
        public event EventHandler SettingsChanged;

        /// <summary>
        /// Gets the exception reported by the print job.
        /// </summary>
        public Exception Error { get; private set; }

        /// <summary>
        /// Gets the page count of the current text or table layout.
        /// </summary>
        private int PageCount {
            get {
                if (job.Image != null) {
                    return 1;
                }
                return job.Cells == null ? pages.Count : tablePages.Count;
            }
        }

        /// <summary>
        /// Gets whether a print dialog or print job is still active.
        /// </summary>
        private bool Busy => dialogOpen || modern != null || classicTask != null;

        /// <summary>
        /// Calls the native IsWindowEnabled function from user32.dll.
        /// </summary>
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowEnabled(IntPtr window);

        /// <summary>
        /// Calls the native RtlGetVersion function from ntdll.dll.
        /// </summary>
        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        private static extern int RtlGetVersion(ref NativeVersionInfo version);

        /// <summary>
        /// Calls the native RoInitialize function from combase.dll.
        /// </summary>
        [DllImport("combase.dll")]
        internal static extern int RoInitialize(uint type);

        /// <summary>
        /// Calls the native RoUninitialize function from combase.dll.
        /// </summary>
        [DllImport("combase.dll")]
        internal static extern void RoUninitialize();

        /// <summary>
        /// Calls the native WindowsCreateString function from combase.dll.
        /// </summary>
        [DllImport("combase.dll", CharSet = CharSet.Unicode)]
        internal static extern int WindowsCreateString(string text, uint length, out IntPtr value);

        /// <summary>
        /// Calls the native WindowsDeleteString function from combase.dll.
        /// </summary>
        [DllImport("combase.dll")]
        internal static extern int WindowsDeleteString(IntPtr value);

        /// <summary>
        /// Calls the native RoGetActivationFactory function from combase.dll.
        /// </summary>
        [DllImport("combase.dll")]
        internal static extern int RoGetActivationFactory(IntPtr name, ref Guid id, out IntPtr factory);

        /// <summary>
        /// Calls the native D2D1CreateFactory function from d2d1.dll.
        /// </summary>
        [DllImport("d2d1.dll")]
        internal static extern int D2D1CreateFactory(uint type, ref Guid id, IntPtr options,
            out IntPtr factory);

        /// <summary>
        /// Calls the native DWriteCreateFactory function from dwrite.dll.
        /// </summary>
        [DllImport("dwrite.dll")]
        internal static extern int DWriteCreateFactory(uint type, ref Guid id, out IntPtr factory);

        /// <summary>
        /// Calls the native D3D11CreateDevice function from d3d11.dll.
        /// </summary>
        [DllImport("d3d11.dll")]
        internal static extern int D3D11CreateDevice(IntPtr adapter, uint type, IntPtr software, uint flags,
            IntPtr levels, uint count, uint sdk, out IntPtr device, out uint level, out IntPtr context);

        /// <summary>
        /// Calls the native CoCreateInstance function from ole32.dll.
        /// </summary>
        [DllImport("ole32.dll")]
        internal static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context,
            ref Guid id, out IntPtr value);

        /// <summary>
        /// Initializes a new <c>Print</c> instance.
        /// </summary>
        public Print() {
            page = new PageSettings(printer) { Margins = new Margins(50, 50, 50, 50) };
        }

        /// <summary>
        /// Initializes a new <c>Print</c> instance.
        /// </summary>
        private Print(Form owner, JobSnapshot job, bool applyPageSettings) {
            this.owner = owner;
            this.job = job;
            this.applyPageSettings = applyPageSettings;
            ownsJob = true;
        }

        /// <summary>
        /// Initializes a new <c>Print</c> instance.
        /// </summary>
        private Print(JobSnapshot job, PrinterSettings settings, CancellationToken cancellation) {
            this.job = job;
            classicCancellation = cancellation;
            DocumentName = job.Title;
            PrinterSettings = (PrinterSettings)settings.Clone();
            if (job.Image != null || job.LastPage) {
                PrinterSettings.PrintRange = PrintRange.AllPages;
            }
            DefaultPageSettings = (PageSettings)job.PageSettings.Clone();
            DefaultPageSettings.PrinterSettings = PrinterSettings;
            PrintController = new StandardPrintController();
            classicFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
            classicFormat.FormatFlags |= StringFormatFlags.LineLimit
                | StringFormatFlags.MeasureTrailingSpaces;
        }

        /// <summary>
        /// Initializes a new <c>Print</c> instance.
        /// </summary>
        private Print(Form owner, TextBoxBase textBox) : this(owner) {
            this.textBox = textBox;
            if (textBox.ContextMenuStrip != null) {
                ContextMenuStrip menu = textBox.ContextMenuStrip;
                menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem print = new ToolStripMenuItem("&Print...", null, new EventHandler(OnPrint),
                    Keys.Control | Keys.P);
                menu.Items.Add(print);
                menu.Opening += new System.ComponentModel.CancelEventHandler((sender, e) => {
                    print.Enabled = CanPrint();
                });
            } else if (textBox.ContextMenu != null) {
                ContextMenu menu = textBox.ContextMenu;
                menu.MenuItems.Add(new MenuItem("-"));
                MenuItem print = new MenuItem("&Print...", new EventHandler(OnPrint), Shortcut.CtrlP);
                menu.MenuItems.Add(print);
                menu.Popup += new EventHandler((sender, e) => {
                    print.Enabled = CanPrint();
                });
            }
        }

        /// <summary>
        /// Determines whether Windows supports the modern print dialog used by this class.
        /// </summary>
        internal static bool UseModernDialog() {
            NativeVersionInfo version = new NativeVersionInfo {
                Size = (uint)Marshal.SizeOf(typeof(NativeVersionInfo))
            };
            return RtlGetVersion(ref version) == 0 && version.Major >= 10 && version.Build >= 22000;
        }

        /// <summary>
        /// Throws a managed exception for a failed HRESULT.
        /// </summary>
        internal static void Check(int result) {
            if (result < 0) {
                Marshal.ThrowExceptionForHR(result);
            }
        }

        /// <summary>
        /// Gets the native interface pointer for the managed object and requested interface type.
        /// </summary>
        internal static IntPtr Interface(object instance, Type type) {
            return Marshal.GetComInterfaceForObject(instance, type);
        }

        /// <summary>
        /// Looks up the Windows media size identifier for the supplied paper kind.
        /// </summary>
        private static bool TryGetMediaSize(int paperKind, out int mediaSize) {
            return mediaSizes.TryGetValue(paperKind, out mediaSize);
        }

        /// <summary>
        /// Captures the text control content, font, and page settings for printing.
        /// </summary>
        private static JobSnapshot CaptureJob(TextBoxBase textBox, PageSettings settings) {
            return new JobSnapshot {
                Text = textBox.Text,
                Title = textBox.FindForm().Text,
                Font = (Font)textBox.Font.Clone(),
                PageSettings = (PageSettings)settings.Clone()
            };
        }

        /// <summary>
        /// Releases the resources retained in the captured job.
        /// </summary>
        private static void DisposeJob(ref JobSnapshot snapshot) {
            snapshot.Font?.Dispose();
            snapshot.Font = null;
            snapshot.Image?.Dispose();
            snapshot.Image = null;
        }

        /// <summary>
        /// Binds a delegate to the specified slot in a COM interface's vtable.
        /// </summary>
        private static T ComMethod<T>(IntPtr pointer, int slot) where T : class {
            IntPtr table = Marshal.ReadIntPtr(pointer);
            IntPtr method = Marshal.ReadIntPtr(table, slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(method, typeof(T));
        }

        /// <summary>
        /// Requests a COM interface by identifier and returns the acquired pointer.
        /// </summary>
        private static IntPtr QueryInterface(IntPtr pointer, Guid id) {
            IntPtr result;
            Check(Marshal.QueryInterface(pointer, ref id, out result));
            return result;
        }

        /// <summary>
        /// Increments an interface pointer's reference count and returns the pointer.
        /// </summary>
        private static IntPtr RetainInterface(IntPtr pointer) {
            Marshal.AddRef(pointer);
            return pointer;
        }

        /// <summary>
        /// Releases the COM interface and clears the stored pointer.
        /// </summary>
        private static void ReleaseInterface(ref IntPtr pointer) {
            if (pointer != IntPtr.Zero) {
                Marshal.Release(pointer);
                pointer = IntPtr.Zero;
            }
        }

        /// <summary>
        /// Copies the shared printer and page settings for use by a new print job.
        /// </summary>
        public void GetSettings(out PrinterSettings printerSettings, out PageSettings pageSettings,
                out bool pageSetupApplied) {
            int[] nativeOptions;
            GetSettings(out printerSettings, out pageSettings, out pageSetupApplied, out nativeOptions);
        }

        /// <summary>
        /// Copies all shared print settings so an optional persistence handler can save them.
        /// </summary>
        /// <param name="printerSettings">Receives an independent copy of the printer settings.</param>
        /// <param name="pageSettings">Receives an independent copy of the page settings.</param>
        /// <param name="pageSetupApplied">Receives whether the shared settings have been configured.</param>
        /// <param name="nativeOptions">Receives a copy of native options, or null if unset.</param>
        public void GetSettings(out PrinterSettings printerSettings, out PageSettings pageSettings,
                out bool pageSetupApplied, out int[] nativeOptions) {
            lock (settingsSync) {
                printerSettings = (PrinterSettings)printer.Clone();
                pageSettings = (PageSettings)page.Clone();
                pageSettings.PrinterSettings = printerSettings;
                pageSetupApplied = configured;
                nativeOptions = modernOptions == null ? null : (int[])modernOptions.Clone();
            }
        }

        /// <summary>
        /// Updates the printer and page settings shared by print commands.
        /// </summary>
        public void SetSettings(PrinterSettings printerSettings, PageSettings pageSettings) {
            SetSettings(printerSettings, pageSettings, null);
        }

        /// <summary>
        /// Applies printer and page settings with optional native options restored by the application.
        /// </summary>
        /// <param name="printerSettings">The printer settings to copy.</param>
        /// <param name="pageSettings">The page settings to copy.</param>
        /// <param name="nativeOptions">Native options to restore, or null to update existing choices.</param>
        public void SetSettings(PrinterSettings printerSettings, PageSettings pageSettings,
                int[] nativeOptions) {
            if (printerSettings == null) {
                throw new ArgumentNullException(nameof(printerSettings));
            }
            if (pageSettings == null) {
                throw new ArgumentNullException(nameof(pageSettings));
            }
            if (nativeOptions != null && nativeOptions.Length != 11) {
                throw new ArgumentException("Native print settings must contain 11 options.",
                    nameof(nativeOptions));
            }
            lock (settingsSync) {
                if (nativeOptions == null) {
                    UpdateModernOptions(printerSettings, pageSettings);
                } else {
                    modernOptions = (int[])nativeOptions.Clone();
                }
                printer = (PrinterSettings)printerSettings.Clone();
                page = (PageSettings)pageSettings.Clone();
                page.PrinterSettings = printer;
                configured = true;
            }
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Synchronizes cached native print options with confirmed printer and page settings.
        /// </summary>
        private void UpdateModernOptions(PrinterSettings selectedPrinter, PageSettings selectedPage) {
            if (modernOptions == null) {
                return;
            }
            bool samePrinter = printer.PrinterName.Equals(selectedPrinter.PrinterName,
                StringComparison.OrdinalIgnoreCase);
            if (!samePrinter) {
                modernOptions = null;
                return;
            }
            bool paperChanged = page.PaperSize.RawKind != selectedPage.PaperSize.RawKind
                || page.PaperSize.Width != selectedPage.PaperSize.Width
                || page.PaperSize.Height != selectedPage.PaperSize.Height;
            if (paperChanged) {
                int media;
                modernOptions[0] = TryGetMediaSize(selectedPage.PaperSize.RawKind, out media) ? media : 2;
            }
            if (paperChanged || page.Landscape != selectedPage.Landscape) {
                bool landscape = selectedPage.Landscape;
                if (selectedPage.PaperSize.RawKind == (int)PaperKind.Ledger) {
                    landscape = !landscape;
                }
                modernOptions[2] = landscape ? 2 : 1;
            }
            if (page.Color != selectedPage.Color) {
                modernOptions[4] = selectedPage.Color ? 2 : 3;
            }
            if (printer.Duplex != selectedPrinter.Duplex) {
                switch (selectedPrinter.Duplex) {
                    case Duplex.Simplex:
                        modernOptions[5] = 2;
                        break;
                    case Duplex.Horizontal:
                        modernOptions[5] = 3;
                        break;
                    case Duplex.Vertical:
                        modernOptions[5] = 4;
                        break;
                    default:
                        modernOptions[5] = 0;
                        break;
                }
            }
            if (printer.Collate != selectedPrinter.Collate) {
                modernOptions[6] = selectedPrinter.Collate ? 2 : 3;
            }
            modernOptions[10] = selectedPrinter.Copies;
        }

        /// <summary>
        /// Shows Page Setup for the supplied owner and records any confirmed settings.
        /// </summary>
        public DialogResult ShowPageSetupDialog(IWin32Window owner) {
            PrinterSettings printerSettings;
            PageSettings pageSettings;
            bool pageSetupApplied;
            GetSettings(out printerSettings, out pageSettings, out pageSetupApplied);
            PageSettings selected = SelectPageSettings(owner, pageSettings);
            if (selected == null) {
                return DialogResult.Cancel;
            }
            SetSettings(selected.PrinterSettings, selected);
            return DialogResult.OK;
        }

        /// <summary>
        /// Associates a text control with its print handler.
        /// </summary>
        public static void Attach(Form owner, TextBoxBase textBox) {
            Print printing = new Print(owner, textBox);
            lock (instancesSync) {
                instances.Add(textBox, printing);
            }
        }

        /// <summary>
        /// Updates the printer and page settings shared by print commands.
        /// </summary>
        public static void SetSettings(TextBoxBase textBox, Print settings) {
            lock (instancesSync) {
                Print printing;
                if (instances.TryGetValue(textBox, out printing)) {
                    printing.settings = settings;
                }
            }
        }

        /// <summary>
        /// Starts printing the supplied control with the available print settings.
        /// </summary>
        public static void Show(TextBoxBase textBox) {
            Print printing;
            lock (instancesSync) {
                instances.TryGetValue(textBox, out printing);
            }
            printing?.OnPrint(null, EventArgs.Empty);
        }

        /// <summary>
        /// Determines whether the source has printable content and can start the requested action.
        /// </summary>
        private bool CanPrint() {
            return CanStartPrint() && (textBox != null ? textBox.TextLength > 0 : CanPrint(grid));
        }

        /// <summary>
        /// Checks whether the window has a print session available for a new job.
        /// </summary>
        private bool CanStartPrint() {
            if (disposed || settings == null) {
                return false;
            }
            CloseCompletedDialog();
            return !Busy;
        }

        /// <summary>
        /// Captures the current content and starts the modern or classic print path.
        /// </summary>
        private void OnPrint(object sender, EventArgs e) {
            if (!CanPrint()) {
                return;
            }
            StartPrint(pageSettings => textBox == null
                ? CaptureTable(grid, pageSettings)
                : CaptureJob(textBox, pageSettings));
        }

        /// <summary>
        /// Uses the current page settings to start a classic or modern print job.
        /// </summary>
        private void StartPrint(Func<PageSettings, JobSnapshot> capture) {
            JobSnapshot job = new JobSnapshot();
            try {
                Print shared = settings;
                PrinterSettings printerSettings;
                PageSettings pageSettings;
                bool pageSetupApplied;
                shared.GetSettings(out printerSettings, out pageSettings, out pageSetupApplied);
                job = capture(pageSettings);
                if (UseModernDialog()) {
                    modern = new Print(owner, job, pageSetupApplied);
                    modern.settings = shared;
                    lock (shared.settingsSync) {
                        modern.modernOptions = shared.modernOptions == null
                            ? null
                            : (int[])shared.modernOptions.Clone();
                    }
                    job = new JobSnapshot();
                    modern.Completed += new EventHandler(OnModernCompleted);
                    modern.ShowModern(owner.Handle);
                } else {
                    StartClassic(job, printerSettings, shared);
                    job = new JobSnapshot();
                }
            } catch (Exception exception) {
                modern?.Dispose();
                modern = null;
                DisposeJob(ref job);
                if (exception.HResult != Canceled) {
                    ReportError(exception);
                }
            }
        }

        /// <summary>
        /// Releases the completed modern job and reports any print error.
        /// </summary>
        private void OnModernCompleted(object sender, EventArgs e) {
            Print finished = (Print)sender;
            finished.Completed -= new EventHandler(OnModernCompleted);
            if (modern != finished) {
                finished.Dispose();
                return;
            }
            modern = null;
            Exception error = finished.Error;
            finished.Dispose();
            if (error != null && !disposed) {
                ReportError(error);
            }
        }

        /// <summary>
        /// Shows the classic print dialog and starts the confirmed job on a background task.
        /// </summary>
        private async void StartClassic(JobSnapshot job, PrinterSettings printerSettings, Print shared) {
            Print document = null;
            CancellationTokenSource tokenSource = new CancellationTokenSource();
            try {
                document = new Print(job, printerSettings, tokenSource.Token);
                bool allowPages = job.Image == null && !job.LastPage;
                using (PrintDialog dialog = new PrintDialog {
                    Document = document,
                    AllowSelection = false,
                    AllowSomePages = allowPages,
                    UseEXDialog = false
                }) {
                    dialogOpen = true;
                    try {
                        if (dialog.ShowDialog(owner) != DialogResult.OK) {
                            return;
                        }
                    } finally {
                        dialogOpen = false;
                    }
                }
                document.DefaultPageSettings.PrinterSettings = document.PrinterSettings;
                shared.SetSettings(document.PrinterSettings, document.DefaultPageSettings);
                cancellation = tokenSource;
                Print printing = document;
                JobSnapshot snapshot = job;
                classicTask = Task.Run(() => RunClassic(printing, snapshot));
                document = null;
                job = new JobSnapshot();
                Exception error = await classicTask;
                if (error != null && !disposed) {
                    ReportError(error);
                }
            } catch (Exception exception) {
                if (!disposed) {
                    ReportError(exception);
                } else {
                    Trace.TraceError("Classic printing failed while closing: {0}", exception);
                }
            } finally {
                classicTask = null;
                cancellation = null;
                document?.Dispose();
                DisposeJob(ref job);
                tokenSource.Dispose();
            }
        }

        /// <summary>
        /// Runs the classic print job and returns any exception to its caller.
        /// </summary>
        private static Exception RunClassic(Print document, JobSnapshot job) {
            try {
                document.Print();
                return null;
            } catch (Exception exception) {
                Trace.TraceError("Classic printing failed: {0}", exception);
                return exception;
            } finally {
                document.Dispose();
                DisposeJob(ref job);
            }
        }

        /// <summary>
        /// Determines whether a grid column should be included in the printed table.
        /// </summary>
        private static bool IsTableColumn(DataGridViewColumn column) {
            return column.Visible
                && !(column is DataGridViewButtonColumn)
                && !(column is DataGridViewImageColumn);
        }

        /// <summary>
        /// Determines whether the source has printable content and can start the requested action.
        /// </summary>
        public static bool CanPrint(DataGridView grid) {
            return grid != null
                && !grid.IsDisposed
                && grid.Columns.Cast<DataGridViewColumn>().Any(IsTableColumn)
                && grid.Rows.Cast<DataGridViewRow>().Any(row => row.Visible && !row.IsNewRow);
        }

        /// <summary>
        /// Starts printing the supplied control with the available print settings.
        /// </summary>
        public static void Show(DataGridView grid, Print settings) {
            if (!CanPrint(grid)) {
                return;
            }
            Print printing;
            lock (instancesSync) {
                if (!instances.TryGetValue(grid, out printing)) {
                    Form owner = grid.FindForm();
                    if (owner == null) {
                        throw new ArgumentException("The table must belong to a form.", nameof(grid));
                    }
                    printing = new Print(owner, grid);
                    instances.Add(grid, printing);
                }
                printing.settings = settings;
            }
            printing.OnPrint(null, EventArgs.Empty);
        }

        /// <summary>
        /// Prints an image using the same native dialog and page setup as other jobs.
        /// </summary>
        public static void Show(Form owner, Bitmap image, string caption, Print settings) {
            Print printing = OwnerSession(owner, settings);
            if (printing.CanStartPrint()) {
                printing.StartPrint(pageSettings => CaptureImage(image, caption, pageSettings));
            }
        }

        /// <summary>
        /// Returns the owner's print session and associates it with the supplied settings.
        /// </summary>
        private static Print OwnerSession(Form owner, Print settings) {
            Print printing;
            lock (instancesSync) {
                if (!instances.TryGetValue(owner, out printing)) {
                    printing = new Print(owner);
                    instances.Add(owner, printing);
                }
                printing.settings = settings;
            }
            return printing;
        }

        /// <summary>
        /// Starts a modern or classic print job for the supplied text using the owner's session.
        /// </summary>
        /// <param name="owner">The window that owns the print dialog and print session.</param>
        /// <param name="text">The plain text to paginate and print.</param>
        /// <param name="font">The font used to measure and draw the text.</param>
        /// <param name="caption">The document name shown in the print queue.</param>
        /// <param name="settings">The shared printer and page settings for this command.</param>
        /// <param name="lastPage">Whether to print only the final page of the text.</param>
        public static void Show(Form owner, string text, Font font, string caption, Print settings,
                bool lastPage = false) {
            if (text.Length == 0) {
                return;
            }
            Print printing = OwnerSession(owner, settings);
            if (printing.CanStartPrint()) {
                printing.StartPrint(pageSettings => CaptureText(text, font, caption, pageSettings, lastPage));
            }
        }

        /// <summary>
        /// Captures supplied text and clones its font and page settings for an independent print job.
        /// </summary>
        private static JobSnapshot CaptureText(string text, Font font, string caption, PageSettings settings,
                bool lastPage) {
            return new JobSnapshot {
                Text = text,
                Title = caption,
                Font = (Font)font.Clone(),
                PageSettings = (PageSettings)settings.Clone(),
                LastPage = lastPage
            };
        }

        /// <summary>
        /// Previews the supplied text and routes its Print command through the shared print path.
        /// </summary>
        /// <param name="owner">The window that owns the preview and subsequent print dialog.</param>
        /// <param name="text">The plain text to paginate and preview.</param>
        /// <param name="font">The font used to measure and draw the text.</param>
        /// <param name="settings">The printer and page settings shared by preview and printing.</param>
        /// <param name="caption">The title of the preview window.</param>
        /// <param name="helpRequested">Optional handler for help requested from the preview.</param>
        /// <param name="lastPage">Whether to preview and print only the final page of the text.</param>
        public static void ShowPreview(Form owner, string text, Font font, Print settings, string caption,
                HelpEventHandler helpRequested = null, bool lastPage = false) {
            if (text.Length == 0) {
                return;
            }
            PrinterSettings printerSettings;
            PageSettings pageSettings;
            bool pageSetupApplied;
            settings.GetSettings(out printerSettings, out pageSettings, out pageSetupApplied);
            JobSnapshot snapshot = CaptureText(text, font, owner.Text, pageSettings, lastPage);
            try {
                using (Print document = new Print(snapshot, printerSettings, CancellationToken.None)) {
                    MethodInvoker print = new MethodInvoker(() =>
                        Show(owner, text, font, snapshot.Title, settings, lastPage));
                    ShowPreview(owner, document, caption, helpRequested, print);
                }
            } finally {
                DisposeJob(ref snapshot);
            }
        }

        /// <summary>
        /// Copies the pixels before the caller can release the rendered image.
        /// </summary>
        private static JobSnapshot CaptureImage(Bitmap image, string caption, PageSettings settings) {
            Bitmap copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppPArgb);
            try {
                using (Graphics graphics = Graphics.FromImage(copy)) {
                    graphics.DrawImageUnscaled(image, 0, 0);
                }
                return new JobSnapshot { Image = copy, Title = caption, PageSettings = settings };
            } catch {
                copy.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Previews the active table using the same snapshot and layout as classic printing.
        /// </summary>
        public static void ShowPreview(DataGridView grid, Print settings, string caption) {
            if (!CanPrint(grid)) {
                return;
            }
            PrinterSettings printerSettings;
            PageSettings pageSettings;
            bool pageSetupApplied;
            settings.GetSettings(out printerSettings, out pageSettings, out pageSetupApplied);
            JobSnapshot snapshot = CaptureTable(grid, pageSettings);
            try {
                using (Print document = new Print(snapshot, printerSettings, CancellationToken.None)) {
                    MethodInvoker print = new MethodInvoker(() => Show(grid, settings));
                    ShowPreview(grid.FindForm(), document, caption, null, print);
                }
            } finally {
                DisposeJob(ref snapshot);
            }
        }

        /// <summary>
        /// Rechecks whether a previously opened print dialog has finished.
        /// </summary>
        private void OnOwnerReady(object sender, EventArgs e) {
            CloseCompletedDialog();
        }

        /// <summary>
        /// Finishes tracking a closed modern dialog so a new print can start.
        /// </summary>
        private void CloseCompletedDialog() {
            Print previous = modern;
            if (previous == null || !IsWindowEnabled(owner.Handle) || !previous.IsDialogCompleted()) {
                return;
            }
            OnModernCompleted(previous, EventArgs.Empty);
        }

        /// <summary>
        /// Determines whether the current native print operation has finished.
        /// </summary>
        private bool IsDialogCompleted() {
            lock (modernSync) {
                if (operation == IntPtr.Zero || packageDocument != IntPtr.Zero) {
                    return false;
                }
                Guid id = new Guid("00000036-0000-0000-C000-000000000046");
                IntPtr info = QueryInterface(operation, id);
                try {
                    int status;
                    Check(ComMethod<NativeGetInteger>(info, 7)(info, out status));
                    return status != 0;
                } finally {
                    ReleaseInterface(ref info);
                }
            }
        }

        /// <summary>
        /// Initializes a new <c>Print</c> instance.
        /// </summary>
        private Print(Form owner, DataGridView grid) : this(owner) {
            this.grid = grid;
        }

        /// <summary>
        /// Tracks the active print session for a window.
        /// </summary>
        private Print(Form owner) {
            this.owner = owner;
            owner.Activated += new EventHandler(OnOwnerReady);
            owner.EnabledChanged += new EventHandler(OnOwnerReady);
            owner.Disposed += new EventHandler(OnOwnerDisposed);
        }

        /// <summary>
        /// Releases the active print session with its owner.
        /// </summary>
        private void OnOwnerDisposed(object sender, EventArgs e) => Dispose();

        /// <summary>
        /// Converts a grid cell value to the text printed in the table.
        /// </summary>
        private static string TableText(object value) {
            return Convert.ToString(value, CultureInfo.CurrentCulture).Replace("\r\n", "\n")
                .Replace('\r', '\n');
        }

        /// <summary>
        /// Captures the printable headers and cell text currently displayed in the grid.
        /// </summary>
        private static JobSnapshot CaptureTable(DataGridView grid, PageSettings settings) {
            DataGridViewColumn[] columns = grid.Columns.Cast<DataGridViewColumn>()
                .Where(IsTableColumn).OrderBy(column => column.DisplayIndex).ToArray();
            List<string[]> cells = new List<string[]> {
                columns.Select(column => TableText(string.IsNullOrEmpty(column.HeaderText)
                    ? column.Name
                    : column.HeaderText)).ToArray()
            };
            foreach (DataGridViewRow row in grid.Rows) {
                if (row.Visible && !row.IsNewRow) {
                    cells.Add(columns.Select(column => TableText(row.Cells[column.Index].FormattedValue))
                        .ToArray());
                }
            }
            return new JobSnapshot {
                Title = grid.FindForm().Text + " — " + grid.Parent.Text,
                Font = new Font(grid.Font.FontFamily, Math.Max(1, grid.Font.SizeInPoints - 1),
                    grid.Font.Style, GraphicsUnit.Point),
                PageSettings = (PageSettings)settings.Clone(),
                Cells = cells.ToArray()
            };
        }

        /// <summary>
        /// Calculates the minimum and preferred widths of a printed table column.
        /// </summary>
        private void MeasureTableColumn(int column, Func<string, float> measure, out float minimum,
                out float preferred) {
            minimum = tableLineHeight;
            preferred = tableLineHeight;
            foreach (string[] row in job.Cells) {
                foreach (string line in row[column].Split('\n')) {
                    preferred = Math.Max(preferred, measure(line));
                    foreach (string word in line.Split(new[] { ' ', '\t' },
                            StringSplitOptions.RemoveEmptyEntries)) {
                        minimum = Math.Max(minimum, measure(word));
                    }
                }
            }
            minimum = (float)Math.Ceiling(minimum) + 2 * tablePadding;
            preferred = (float)Math.Ceiling(preferred) + 2 * tablePadding;
        }

        /// <summary>
        /// Sizes table columns, groups them by page width, wraps the cells, and paginates the rows.
        /// </summary>
        private void PrepareTable(float width, float height, Func<string, float> measure,
                Func<string, float, string[]> wrap) {
            tablePadding = tableLineHeight / 4;
            int columns = job.Cells[0].Length;
            float[] minimum = new float[columns];
            float[] preferred = new float[columns];
            tableWidths = new float[columns];
            for (int column = 0; column < columns; column++) {
                MeasureTableColumn(column, measure, out minimum[column], out preferred[column]);
                minimum[column] = Math.Min(width, minimum[column]);
                preferred[column] = Math.Min(width, preferred[column]);
                if (minimum[column] <= 2 * tablePadding) {
                    throw new InvalidOperationException("The page is too narrow for the table font.");
                }
            }
            List<int> bands = new List<int> { 0 };
            int first = 0;
            while (first < columns) {
                int end = first + 1;
                float used = minimum[first];
                while (end < columns && used + minimum[end] <= width) {
                    used += minimum[end];
                    end++;
                }
                float extra = 0;
                for (int column = first; column < end; column++) {
                    extra += preferred[column] - minimum[column];
                }
                float fraction = extra > 0 ? Math.Min(1, (width - used) / extra) : 0;
                for (int column = first; column < end; column++) {
                    tableWidths[column] = minimum[column] + (preferred[column] - minimum[column]) * fraction;
                }
                bands.Add(end);
                first = end;
            }
            tableLines = new string[job.Cells.Length][][];
            for (int row = 0; row < job.Cells.Length; row++) {
                tableLines[row] = new string[columns][];
                for (int column = 0; column < columns; column++) {
                    tableLines[row][column] = wrap(job.Cells[row][column],
                        tableWidths[column] - 2 * tablePadding);
                }
            }
            tablePages.Clear();
            for (int band = 0; band < bands.Count - 1; band++) {
                PaginateTable(bands[band], bands[band + 1] - bands[band], height);
            }
        }

        /// <summary>
        /// Splits the rows for one column group into pages using the available page height.
        /// </summary>
        private void PaginateTable(int first, int columns, float height) {
            int[] lineCounts = new int[job.Cells.Length];
            for (int row = 0; row < lineCounts.Length; row++) {
                for (int column = first; column < first + columns; column++) {
                    lineCounts[row] = Math.Max(lineCounts[row], tableLines[row][column].Length);
                }
            }
            int header = lineCounts[0];
            float body = height - header * tableLineHeight - 2 * tablePadding;
            if (body < tableLineHeight + 2 * tablePadding) {
                throw new InvalidOperationException("The page must fit the table header and a text line.");
            }
            int current = 1;
            int offset = 0;
            while (current < job.Cells.Length) {
                List<TableSlice> slices = new List<TableSlice>();
                float remaining = body;
                while (current < job.Cells.Length) {
                    int count = lineCounts[current] - offset;
                    float rowHeight = count * tableLineHeight + 2 * tablePadding;
                    if (offset == 0 && rowHeight > remaining && rowHeight <= body) {
                        break;
                    }
                    int fits = (int)Math.Floor((remaining - 2 * tablePadding) / tableLineHeight);
                    if (fits < 1) {
                        break;
                    }
                    int take = Math.Min(count, fits);
                    slices.Add(new TableSlice { Row = current, FirstLine = offset, Lines = take });
                    remaining -= take * tableLineHeight + 2 * tablePadding;
                    offset += take;
                    if (offset == lineCounts[current]) {
                        current++;
                        offset = 0;
                    } else {
                        break;
                    }
                }
                if (slices.Count == 0) {
                    throw new InvalidOperationException("The page is too short for a table row.");
                }
                tablePages.Add(new TablePage {
                    FirstColumn = first,
                    Columns = columns,
                    HeaderLines = header,
                    Rows = slices.ToArray()
                });
            }
        }

        /// <summary>
        /// Wraps one cell's text using the measurements provided by the classic graphics context.
        /// </summary>
        private string[] WrapClassicCell(Graphics graphics, string text, float width) {
            List<string> lines = new List<string>();
            int position = 0;
            while (position < text.Length) {
                int characters;
                int linesFitted;
                graphics.MeasureString(text.Substring(position), job.Font,
                    new SizeF(width, tableLineHeight + 0.01f), classicFormat, out characters,
                    out linesFitted);
                if (characters == 0) {
                    throw new InvalidOperationException("The table font does not fit in a cell.");
                }
                lines.Add(text.Substring(position, characters).TrimEnd('\r', '\n'));
                position += characters;
            }
            if (text.Length == 0 || text.EndsWith("\n", StringComparison.Ordinal)) {
                lines.Add(string.Empty);
            }
            return lines.ToArray();
        }

        /// <summary>
        /// Calculates the table layout for the printable area of a classic print job.
        /// </summary>
        private void PrepareClassicTable(Graphics graphics, RectangleF area) {
            graphics.PageUnit = GraphicsUnit.Point;
            tableLineHeight = graphics.MeasureString("Mg", job.Font, new SizeF(10000, 10000), classicFormat)
                .Height;
            PrepareTable(area.Width, area.Height,
                text => graphics.MeasureString(text, job.Font, PointF.Empty, classicFormat).Width,
                (text, width) => WrapClassicCell(graphics, text, width));
        }

        /// <summary>
        /// Draws the table slice assigned to a page using the classic graphics context.
        /// </summary>
        private void DrawClassicTable(Graphics graphics, int page, RectangleF area) {
            graphics.PageUnit = GraphicsUnit.Point;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            TablePage tile = tablePages[page];
            float top = area.Top;
            DrawClassicRow(graphics, tile, 0, 0, tile.HeaderLines, area.Left, top);
            top += tile.HeaderLines * tableLineHeight + 2 * tablePadding;
            foreach (TableSlice row in tile.Rows) {
                DrawClassicRow(graphics, tile, row.Row, row.FirstLine, row.Lines, area.Left, top);
                top += row.Lines * tableLineHeight + 2 * tablePadding;
            }
        }

        /// <summary>
        /// Draws the borders and text for the specified slice of a classic table row.
        /// </summary>
        private void DrawClassicRow(Graphics graphics, TablePage page, int row, int firstLine, int count,
                float left, float top) {
            using (Pen border = new Pen(Color.Black, 0.5f)) {
                float height = count * tableLineHeight + 2 * tablePadding;
                for (int column = page.FirstColumn; column < page.FirstColumn + page.Columns; column++) {
                    float width = tableWidths[column];
                    RectangleF cell = new RectangleF(left, top, width, height);
                    System.Drawing.Drawing2D.GraphicsState state = graphics.Save();
                    graphics.SetClip(cell, System.Drawing.Drawing2D.CombineMode.Intersect);
                    try {
                        string[] lines = tableLines[row][column];
                        for (int line = firstLine; line < Math.Min(firstLine + count, lines.Length); line++) {
                            PointF position = new PointF(left + tablePadding,
                                top + tablePadding + (line - firstLine) * tableLineHeight);
                            graphics.DrawString(lines[line], job.Font, Brushes.Black, position,
                                classicFormat);
                        }
                    } finally {
                        graphics.Restore(state);
                    }
                    graphics.DrawRectangle(border, cell.X, cell.Y, cell.Width, cell.Height);
                    left += width;
                }
            }
        }

        /// <summary>
        /// Wraps one cell's text using a DirectWrite layout.
        /// </summary>
        private string[] WrapModernCell(string text, float width) {
            IntPtr layout = CreateLayout(text, width, float.MaxValue);
            try {
                uint count;
                int result = ComMethod<NativeGetLines>(layout, 59)(layout, IntPtr.Zero, 0, out count);
                if (result != unchecked((int)0x8007007A)) {
                    Check(result);
                }
                int stride = Marshal.SizeOf(typeof(NativeLineMetrics));
                IntPtr buffer = Marshal.AllocHGlobal(checked((int)count * stride));
                try {
                    Check(ComMethod<NativeGetLines>(layout, 59)(layout, buffer, count, out count));
                    string[] lines = new string[count];
                    int position = 0;
                    for (int index = 0; index < count; index++) {
                        NativeLineMetrics line = Marshal.PtrToStructure<NativeLineMetrics>(
                            IntPtr.Add(buffer, index * stride));
                        lines[index] = text.Substring(position, (int)line.Length).TrimEnd('\r', '\n');
                        position += (int)line.Length;
                        tableLineHeight = Math.Max(tableLineHeight, line.Height);
                        tableBaseline = Math.Max(tableBaseline, line.Baseline);
                    }
                    return lines;
                } finally {
                    Marshal.FreeHGlobal(buffer);
                }
            } finally {
                ReleaseInterface(ref layout);
            }
        }

        /// <summary>
        /// Measures the width of one cell's text using DirectWrite.
        /// </summary>
        private float MeasureModernCell(string text) {
            IntPtr layout = CreateLayout(text, float.MaxValue, float.MaxValue);
            try {
                NativeTextMetrics metrics;
                Check(ComMethod<NativeGetTextMetrics>(layout, 60)(layout, out metrics));
                return metrics.WidthIncludingTrailingWhitespace;
            } finally {
                ReleaseInterface(ref layout);
            }
        }

        /// <summary>
        /// Calculates the table layout for the printable area of a modern print job.
        /// </summary>
        private void PrepareModernTable() {
            Check(ComMethod<NativeSetLineSpacing>(textFormat, 10)(textFormat, 0, 0, 0));
            tableLineHeight = 0;
            tableBaseline = 0;
            WrapModernCell("Mg", 10000);
            PrepareTable(content.Right - content.Left, content.Bottom - content.Top,
                MeasureModernCell, WrapModernCell);
            Check(ComMethod<NativeSetLineSpacing>(textFormat, 10)(textFormat, 1,
                tableLineHeight, tableBaseline));
        }

        /// <summary>
        /// Draws the table slice assigned to a page using Direct2D.
        /// </summary>
        private void DrawModernTable(int page) {
            TablePage tile = tablePages[page];
            float top = content.Top;
            DrawModernRow(tile, 0, 0, tile.HeaderLines, content.Left, top);
            top += tile.HeaderLines * tableLineHeight + 2 * tablePadding;
            foreach (TableSlice row in tile.Rows) {
                DrawModernRow(tile, row.Row, row.FirstLine, row.Lines, content.Left, top);
                top += row.Lines * tableLineHeight + 2 * tablePadding;
            }
        }

        /// <summary>
        /// Draws the borders and text for the specified slice of a modern table row.
        /// </summary>
        private void DrawModernRow(TablePage page, int row, int firstLine, int count, float left, float top) {
            float height = count * tableLineHeight + 2 * tablePadding;
            for (int column = page.FirstColumn; column < page.FirstColumn + page.Columns; column++) {
                NativeRectangle cell = new NativeRectangle {
                    Left = left,
                    Top = top,
                    Right = left + tableWidths[column],
                    Bottom = top + height
                };
                ComMethod<NativeClip>(context, 45)(context, ref cell, 1);
                try {
                    string[] lines = tableLines[row][column];
                    for (int line = firstLine; line < Math.Min(firstLine + count, lines.Length); line++) {
                        IntPtr layout = CreateLayout(lines[line], tableWidths[column] - 2 * tablePadding,
                            tableLineHeight);
                        try {
                            NativePoint position = new NativePoint {
                                X = left + tablePadding,
                                Y = top + tablePadding + (line - firstLine) * tableLineHeight
                            };
                            ComMethod<NativeDrawText>(context, 28)(context, position, layout, ink, 1);
                        } finally {
                            ReleaseInterface(ref layout);
                        }
                    }
                } finally {
                    ComMethod<NativeDraw>(context, 46)(context);
                }
                ComMethod<NativeDrawRectangle>(context, 16)(context, ref cell, ink, 2.0f / 3, IntPtr.Zero);
                left = cell.Right;
            }
        }

        /// <summary>
        /// Reports a printing failure to the owner.
        /// </summary>
        private void ReportError(Exception exception) {
            Trace.TraceError("Printing failed: {0}", exception);
            MessageBox.Show(owner, exception.Message, owner.Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        /// <summary>
        /// Prepares page tracking for a classic print job.
        /// </summary>
        protected override void OnBeginPrint(PrintEventArgs e) {
            classicPosition = 0;
            classicPage = 1;
            previewing = e.PrintAction == PrintAction.PrintToPreview;
            e.Cancel = classicCancellation.IsCancellationRequested;
            base.OnBeginPrint(e);
        }

        /// <summary>
        /// Renders the next classic print page and reports whether any pages remain.
        /// </summary>
        protected override void OnPrintPage(PrintPageEventArgs e) {
            if (classicCancellation.IsCancellationRequested) {
                e.Cancel = true;
                return;
            }
            if (job.Image != null) {
                DrawImagePage(job.Image, e, previewing);
                base.OnPrintPage(e);
                return;
            }
            Graphics graphics = e.Graphics;
            if (job.Cells != null) {
                RectangleF bounds = GetPageContentBounds(e, previewing);
                bounds = new RectangleF(
                    bounds.X * 0.72f, bounds.Y * 0.72f, bounds.Width * 0.72f, bounds.Height * 0.72f);
                if (classicPosition == 0) {
                    PrepareClassicTable(graphics, bounds);
                    if (PrinterSettings.PrintRange == PrintRange.SomePages) {
                        classicPosition = Math.Max(0, PrinterSettings.FromPage - 1);
                    }
                }
                if (classicPosition >= tablePages.Count) {
                    e.Cancel = true;
                    return;
                }
                DrawClassicTable(graphics, classicPosition++, bounds);
                e.HasMorePages = classicPosition < tablePages.Count
                    && (PrinterSettings.PrintRange != PrintRange.SomePages
                        || classicPosition < PrinterSettings.ToPage);
                base.OnPrintPage(e);
                return;
            }
            graphics.PageUnit = GraphicsUnit.Display;
            RectangleF printable = e.PageSettings.PrintableArea;
            RectangleF area = new RectangleF(e.MarginBounds.Left - e.PageSettings.HardMarginX,
                e.MarginBounds.Top - e.PageSettings.HardMarginY, e.MarginBounds.Width, e.MarginBounds.Height);
            area.Intersect(new RectangleF(0, 0, printable.Width, printable.Height));
            if (area.Width <= 0 || area.Height <= 0) {
                throw new InvalidOperationException("The page margins leave no printable area.");
            }
            float space = graphics.MeasureString(" ", job.Font, PointF.Empty, classicFormat).Width;
            classicFormat.SetTabStops(0, new[] { space * 8 });
            if (job.LastPage && classicPosition == 0) {
                classicPosition = LastClassicPageStart(graphics, area);
            }
            while (PrinterSettings.PrintRange == PrintRange.SomePages
                    && classicPage < PrinterSettings.FromPage
                    && classicPosition < job.Text.Length) {
                classicPosition += ClassicPageLength(graphics, job.Text.Substring(classicPosition), area);
                classicPage++;
            }
            if (classicPosition >= job.Text.Length) {
                e.Cancel = true;
                return;
            }
            string remaining = job.Text.Substring(classicPosition);
            int characters = ClassicPageLength(graphics, remaining, area);
            graphics.DrawString(remaining.Substring(0, characters), job.Font, Brushes.Black, area,
                classicFormat);
            classicPosition += characters;
            e.HasMorePages = classicPosition < job.Text.Length
                && (PrinterSettings.PrintRange != PrintRange.SomePages
                    || classicPage < PrinterSettings.ToPage);
            classicPage++;
            base.OnPrintPage(e);
        }

        /// <summary>
        /// Finds the text offset of the last page using the current classic text layout.
        /// </summary>
        private int LastClassicPageStart(Graphics graphics, RectangleF area) {
            int position = 0;
            while (position < job.Text.Length) {
                string remaining = job.Text.Substring(position);
                int characters = ClassicPageLength(graphics, remaining, area);
                if (characters == remaining.Length) {
                    return position;
                }
                position += characters;
            }
            return position;
        }

        /// <summary>
        /// Measures how many characters fit on a classic text page and rejects a layout that fits none.
        /// </summary>
        private int ClassicPageLength(Graphics graphics, string text, RectangleF area) {
            int characters;
            int lines;
            graphics.MeasureString(text, job.Font, area.Size, classicFormat, out characters, out lines);
            if (characters == 0 && text.Length > 0) {
                throw new InvalidOperationException("The font does not fit inside the page margins.");
            }
            return characters;
        }

        /// <summary>
        /// Shows the native Windows print UI for the owner window and attaches its callbacks.
        /// </summary>
        private void ShowModern(IntPtr owner) {
            try {
                int result = RoInitialize(0);
                apartment = result >= 0;
                if (result != unchecked((int)0x80010106)) {
                    Check(result);
                }
                const string name = "Windows.Graphics.Printing.PrintManager";
                IntPtr text;
                Check(WindowsCreateString(name, (uint)name.Length, out text));
                IntPtr factoryPointer;
                try {
                    Guid id = new Guid("C5435A42-8D43-4E7B-A68A-EF311E392087");
                    Check(RoGetActivationFactory(text, ref id, out factoryPointer));
                } finally {
                    WindowsDeleteString(text);
                }
                IntPtr factory = factoryPointer;
                try {
                    Guid managerId = new Guid("FF2A9694-8C99-44FD-AE4A-19D9AA9A0F0A");
                    IntPtr pointer;
                    Check(ComMethod<NativeWindowObject>(factory, 6)(factory, owner, ref managerId,
                        out pointer));
                    manager = pointer;
                    IntPtr handler = Interface(this, typeof(INativeRequestedHandler));
                    try {
                        Check(ComMethod<NativeAddEvent>(manager, 6)(manager, handler, out requestedToken));
                        requested = true;
                    } finally {
                        Marshal.Release(handler);
                    }
                    Guid operationId = new Guid("CDB5EFB3-5788-509D-9BE1-71CCB8A3362A");
                    Check(ComMethod<NativeWindowObject>(factory, 7)(factory, owner,
                        ref operationId, out pointer));
                    operation = pointer;
                    handler = Interface(this, typeof(INativeUiCompletedHandler));
                    try {
                        Check(ComMethod<NativeSetObject>(operation, 6)(operation, handler));
                    } finally {
                        Marshal.Release(handler);
                    }
                } finally {
                    ReleaseInterface(ref factory);
                }
            } finally {
                if (canceled) {
                    DisposeModern();
                }
            }
        }

        /// <summary>
        /// Processes the corresponding Windows print callback and returns its HRESULT.
        /// </summary>
        int INativeRequestedHandler.Invoke(IntPtr sender, IntPtr args) {
            try {
                lock (modernSync) {
                    if (canceled) {
                        return Aborted;
                    }
                    IntPtr arguments = RetainInterface(args);
                    try {
                        IntPtr pointer;
                        Check(ComMethod<NativeGetObject>(arguments, 6)(arguments, out pointer));
                        IntPtr request = pointer;
                        try {
                            IntPtr title;
                            Check(WindowsCreateString(job.Title, (uint)job.Title.Length, out title));
                            IntPtr handler = Interface(this, typeof(INativeSourceHandler));
                            try {
                                Check(ComMethod<NativeCreateTask>(request, 7)(request, title, handler,
                                    out pointer));
                                task = pointer;
                            } finally {
                                Marshal.Release(handler);
                                WindowsDeleteString(title);
                            }
                        } finally {
                            ReleaseInterface(ref request);
                        }
                    } finally {
                        ReleaseInterface(ref arguments);
                    }
                    IntPtr completion = Interface(this, typeof(INativeCompletedHandler));
                    try {
                        Check(ComMethod<NativeAddEvent>(task, 15)(task, completion, out completedToken));
                        completed = true;
                    } finally {
                        Marshal.Release(completion);
                    }
                    ApplySettings();
                }
                return 0;
            } catch (Exception exception) {
                Finish(exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Applies the selected page settings to the modern print task.
        /// </summary>
        private void ApplySettings() {
            if (!applyPageSettings) {
                return;
            }
            IntPtr options;
            Check(ComMethod<NativeGetObject>(task, 8)(task, out options));
            try {
                Guid id = new Guid("C1B71832-9E93-4E55-814B-3326A59EFCE1");
                IntPtr properties = QueryInterface(options, id);
                try {
                    if (modernOptions != null) {
                        for (int index = 0; index < modernOptions.Length; index++) {
                            int slot = index == 10 ? 28 : 6 + index * 2;
                            int result = ComMethod<NativeSetInteger>(properties, slot)(properties,
                                modernOptions[index]);
                            if (result < 0) {
                                Trace.TraceError("Restoring native print option {0} failed: 0x{1:X8}",
                                    index, result);
                            }
                        }
                        return;
                    }
                    PageSettings settings = job.PageSettings;
                    bool landscape = settings.Landscape;
                    if (settings.PaperSize.RawKind == (int)PaperKind.Ledger) {
                        landscape = !landscape;
                    }
                    Check(ComMethod<NativeSetInteger>(properties, 10)(properties, landscape ? 2 : 1));
                    int media;
                    if (TryGetMediaSize(settings.PaperSize.RawKind, out media)) {
                        Check(ComMethod<NativeSetInteger>(properties, 6)(properties, media));
                    }
                } finally {
                    ReleaseInterface(ref properties);
                }
            } finally {
                ReleaseInterface(ref options);
            }
        }

        /// <summary>
        /// Processes the corresponding Windows print callback and returns its HRESULT.
        /// </summary>
        int INativeSourceHandler.Invoke(IntPtr args) {
            try {
                lock (modernSync) {
                    if (canceled) {
                        return Aborted;
                    }
                    IntPtr arguments = RetainInterface(args);
                    try {
                        IntPtr source = Interface(this, typeof(INativeDocumentSource));
                        try {
                            Check(ComMethod<NativeSetObject>(arguments, 7)(arguments, source));
                        } finally {
                            Marshal.Release(source);
                        }
                    } finally {
                        ReleaseInterface(ref arguments);
                    }
                }
                return 0;
            } catch (Exception exception) {
                Finish(exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Processes the corresponding Windows print callback and returns its HRESULT.
        /// </summary>
        int INativeCompletedHandler.Invoke(IntPtr sender, IntPtr args) {
            try {
                IntPtr arguments = RetainInterface(args);
                try {
                    int completion;
                    Check(ComMethod<NativeGetInteger>(arguments, 6)(arguments, out completion));
                    Finish(completion == 2 ? new InvalidOperationException("Printing failed.") : null);
                } finally {
                    ReleaseInterface(ref arguments);
                }
                return 0;
            } catch (Exception exception) {
                Finish(exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Processes the corresponding Windows print callback and returns its HRESULT.
        /// </summary>
        int INativeUiCompletedHandler.Invoke(IntPtr sender, int status) {
            try {
                byte shown = 0;
                if (status == 1) {
                    IntPtr result = RetainInterface(sender);
                    try {
                        Check(ComMethod<NativeGetBoolean>(result, 8)(result, out shown));
                    } finally {
                        ReleaseInterface(ref result);
                    }
                }
                if (shown == 0) {
                    Exception error;
                    if (status == 3) {
                        error = new InvalidOperationException("Opening the print window failed.");
                    } else {
                        error = null;
                    }
                    Finish(error);
                }
                return 0;
            } catch (Exception exception) {
                Finish(exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Provides the page collection used by the native print preview.
        /// </summary>
        public int GetPreviewPageCollection(IntPtr target, out IntPtr collection) {
            collection = IntPtr.Zero;
            try {
                lock (modernSync) {
                    if (canceled) {
                        return Aborted;
                    }
                    IntPtr package = RetainInterface(target);
                    try {
                        Guid id = new Guid("1A6DD0AD-1E2A-4E99-A5BA-91F17818290E");
                        Guid kind = id;
                        IntPtr pointer;
                        Check(ComMethod<NativePackageTarget>(package, 4)(package, ref kind, ref id,
                            out pointer));
                        ReleaseInterface(ref preview);
                        preview = pointer;
                    } finally {
                        ReleaseInterface(ref package);
                    }
                    collection = Interface(this, typeof(INativePreviewPageCollection));
                }
                return 0;
            } catch (Exception exception) {
                Trace.TraceError("Connecting the print preview failed: {0}", exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Obtains the page description and prepares native graphics for those dimensions.
        /// </summary>
        private void Prepare(IntPtr options) {
            IntPtr parameters = RetainInterface(options);
            try {
                Guid id = new Guid("1BDBB474-4ED1-41EB-BE3C-72D18ED67337");
                IntPtr core = QueryInterface(parameters, id);
                try {
                    NativePageDescription description;
                    Check(ComMethod<NativeGetPage>(core, 6)(core, 0, out description));
                    if (!graphicsInitialized) {
                        InitializeGraphics();
                        graphicsInitialized = true;
                    }
                    PrepareGraphics(description);
                    if (settings != null) {
                        CaptureModernSettings(parameters, description);
                    }
                } finally {
                    ReleaseInterface(ref core);
                }
            } finally {
                ReleaseInterface(ref parameters);
            }
        }

        /// <summary>
        /// Reads the selected native print options and passes them to the shared settings profile.
        /// </summary>
        private void CaptureModernSettings(IntPtr options, NativePageDescription description) {
            IntPtr properties = QueryInterface(options, new Guid("C1B71832-9E93-4E55-814B-3326A59EFCE1"));
            int[] values = new int[11];
            try {
                for (int index = 0; index < values.Length; index++) {
                    int slot = index == 10 ? 29 : 7 + index * 2;
                    Check(ComMethod<NativeGetInteger>(properties, slot)(properties, out values[index]));
                }
            } finally {
                ReleaseInterface(ref properties);
            }
            settings.StoreModernSettings(values, description);
        }

        /// <summary>
        /// Updates shared settings from native choices and notifies optional settings listeners.
        /// </summary>
        private void StoreModernSettings(int[] values, NativePageDescription description) {
            lock (settingsSync) {
                bool landscape = values[2] == 2 || values[2] == 4;
                int width = (int)Math.Round(description.Size.Width * 100 / 96);
                int height = (int)Math.Round(description.Size.Height * 100 / 96);
                if (landscape) {
                    int swap = width;
                    width = height;
                    height = swap;
                }
                if (modernOptions != null
                        && modernOptions.SequenceEqual(values)
                        && page.PaperSize.Width == width
                        && page.PaperSize.Height == height) {
                    return;
                }
                int kind = (int)PaperKind.Custom;
                foreach (KeyValuePair<int, int> size in mediaSizes) {
                    if (size.Value == values[0]) {
                        kind = size.Key;
                        break;
                    }
                }
                page.PaperSize = new PaperSize(((PaperKind)kind).ToString(), width, height) {
                    RawKind = kind
                };
                page.Landscape = kind == (int)PaperKind.Ledger ? !landscape : landscape;
                if (values[4] > 1) {
                    page.Color = values[4] == 2;
                }
                if (values[5] == 2) {
                    printer.Duplex = Duplex.Simplex;
                } else if (values[5] == 3) {
                    printer.Duplex = Duplex.Horizontal;
                } else if (values[5] == 4) {
                    printer.Duplex = Duplex.Vertical;
                }
                if (values[6] > 1) {
                    printer.Collate = values[6] == 2;
                }
                if (values[10] > 0) {
                    printer.Copies = (short)Math.Min(short.MaxValue, values[10]);
                }
                modernOptions = values;
                configured = true;
            }
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Calculates the print preview page count for the selected print options.
        /// </summary>
        public int Paginate(uint currentPage, IntPtr options) {
            try {
                lock (modernSync) {
                    if (canceled) {
                        return Aborted;
                    }
                    Prepare(options);
                    if (preview != IntPtr.Zero) {
                        Check(ComMethod<NativePageCount>(preview, 3)(preview, 1, (uint)PageCount));
                    }
                }
                return 0;
            } catch (Exception exception) {
                Trace.TraceError("Print pagination failed: {0}", exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Renders the requested page for the native print preview.
        /// </summary>
        public int MakePage(uint page, float width, float height) {
            try {
                lock (modernSync) {
                    if (canceled) {
                        return Aborted;
                    }
                    if (page == uint.MaxValue) {
                        page = 1;
                    }
                    if (preview == IntPtr.Zero || !graphicsInitialized || page == 0 || page > PageCount) {
                        return unchecked((int)0x80070057);
                    }
                    MakePreview(preview, page, width, height);
                }
                return 0;
            } catch (Exception exception) {
                Trace.TraceError("Rendering the print preview failed: {0}", exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Builds the paginated document for the requested native print target.
        /// </summary>
        public int MakeDocument(IntPtr options, IntPtr target) {
            try {
                lock (modernSync) {
                    if (canceled) {
                        return Aborted;
                    }
                    packageDocument = RetainInterface(target);
                    try {
                        Prepare(options);
                        MakeGraphicsDocument(packageDocument);
                    } catch {
                        CancelPackage(packageDocument);
                        throw;
                    } finally {
                        ReleaseInterface(ref packageDocument);
                        packageDocument = IntPtr.Zero;
                    }
                }
                return 0;
            } catch (Exception exception) {
                Finish(exception);
                return exception.HResult;
            }
        }

        /// <summary>
        /// Records the job's final error, if any, and posts completion to the owner thread.
        /// </summary>
        private void Finish(Exception error) {
            lock (modernSync) {
                if (error != null) {
                    Error = error;
                    Trace.TraceError("Modern printing failed: {0}", error);
                }
                if (notified || canceled) {
                    return;
                }
                notified = true;
                try {
                    owner.BeginInvoke(new MethodInvoker(NotifyCompleted));
                } catch (InvalidOperationException exception) {
                    Trace.TraceError("Posting print completion to its owner failed: {0}", exception);
                }
            }
        }

        /// <summary>
        /// Notifies subscribers about completion unless the job was cancelled.
        /// </summary>
        private void NotifyCompleted() {
            lock (modernSync) {
                if (canceled) {
                    return;
                }
            }
            Completed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Unregisters a native event handler and records any failure.
        /// </summary>
        private static void RemoveEvent(IntPtr source, int slot, long token) {
            try {
                Check(ComMethod<NativeRemoveEvent>(source, slot)(source, token));
            } catch (Exception exception) {
                Trace.TraceError("Removing a print event handler failed: {0}", exception);
            }
        }

        /// <summary>
        /// Requests cancellation of the native document package and records any failure.
        /// </summary>
        private static void CancelPackage(IntPtr package) {
            try {
                Check(ComMethod<NativeCall>(package, 5)(package));
            } catch (Exception exception) {
                Trace.TraceError("Canceling the print package failed: {0}", exception);
            }
        }

        /// <summary>
        /// Unsubscribes native callbacks and releases the active modern print session.
        /// </summary>
        private void DisposeModern() {
            IntPtr oldManager, oldTask, oldOperation, oldPreview, oldDocument;
            bool hadRequested, hadCompleted, hadApartment;
            lock (modernSync) {
                canceled = true;
                oldManager = manager;
                oldTask = task;
                oldOperation = operation;
                oldPreview = preview;
                oldDocument = packageDocument;
                hadRequested = requested;
                hadCompleted = completed;
                hadApartment = apartment;
                manager = IntPtr.Zero;
                task = IntPtr.Zero;
                operation = IntPtr.Zero;
                preview = IntPtr.Zero;
                packageDocument = IntPtr.Zero;
                requested = false;
                completed = false;
                apartment = false;
            }
            if (oldDocument != IntPtr.Zero) {
                CancelPackage(oldDocument);
            }
            if (hadCompleted) {
                RemoveEvent(oldTask, 16, completedToken);
            }
            if (hadRequested) {
                RemoveEvent(oldManager, 7, requestedToken);
            }
            if (oldOperation != IntPtr.Zero) {
                try {
                    Guid id = new Guid("00000036-0000-0000-C000-000000000046");
                    IntPtr info = QueryInterface(oldOperation, id);
                    try {
                        Check(ComMethod<NativeCall>(info, 9)(info));
                        Check(ComMethod<NativeCall>(info, 10)(info));
                    } finally {
                        ReleaseInterface(ref info);
                    }
                } catch (Exception exception) {
                    Trace.TraceError("Closing the print operation failed: {0}", exception);
                }
            }
            ReleaseInterface(ref oldDocument);
            ReleaseInterface(ref oldOperation);
            ReleaseInterface(ref oldTask);
            ReleaseInterface(ref oldManager);
            ReleaseInterface(ref oldPreview);
            DisposeGraphics();
            if (ownsJob) {
                DisposeJob(ref job);
            }
            if (hadApartment) {
                RoUninitialize();
            }
        }

        /// <summary>
        /// Creates the Direct3D, Direct2D, and DirectWrite objects needed for print rendering.
        /// </summary>
        private void InitializeGraphics() {
            try {
                Guid factoryId = new Guid("BB12D362-DAEE-4B9A-AA1D-14BA401CFA1F");
                IntPtr pointer;
                Check(D2D1CreateFactory(1, ref factoryId, IntPtr.Zero, out pointer));
                factory = pointer;
                uint featureLevel;
                IntPtr immediate;
                Check(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out pointer,
                    out featureLevel, out immediate));
                graphics = pointer;
                if (immediate != IntPtr.Zero) {
                    Marshal.Release(immediate);
                }
                IntPtr dxgi = QueryInterface(graphics, new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C"));
                try {
                    Check(ComMethod<NativeCreateDevice>(factory, 17)(factory, dxgi, out pointer));
                } finally {
                    ReleaseInterface(ref dxgi);
                }
                device = pointer;
                Check(ComMethod<NativeCreateContext>(device, 4)(device, 0, out pointer));
                context = pointer;
                if (job.Image != null) {
                    UploadImage();
                    return;
                }
                NativeColor black = new NativeColor { A = 1 };
                Check(ComMethod<NativeCreateBrush>(context, 8)(context, ref black, IntPtr.Zero,
                    out pointer));
                ink = pointer;
                Guid writeId = new Guid("B859EE5A-D838-4B5B-A2E8-1ADC7D93DB48");
                Check(DWriteCreateFactory(0, ref writeId, out pointer));
                textFactory = pointer;
                uint weight = job.Font.Bold ? 700U : 400U;
                uint style = job.Font.Italic ? 2U : 0U;
                float size = job.Font.SizeInPoints * 96 / 72;
                Check(ComMethod<NativeCreateFormat>(textFactory, 15)(textFactory, job.Font.FontFamily.Name,
                    IntPtr.Zero, weight, style, 5, size, CultureInfo.CurrentCulture.Name, out pointer));
                textFormat = pointer;
                IntPtr space = CreateLayout(" ", 10000, 10000);
                try {
                    NativeTextMetrics metrics;
                    Check(ComMethod<NativeGetTextMetrics>(space, 60)(space, out metrics));
                    Check(ComMethod<NativeSetFloat>(textFormat, 8)(textFormat,
                        metrics.WidthIncludingTrailingWhitespace * 8));
                } finally {
                    ReleaseInterface(ref space);
                }
            } catch {
                DisposeGraphics();
                throw;
            }
        }

        /// <summary>
        /// Uploads the captured image to the native graphics context.
        /// </summary>
        private void UploadImage() {
            Bitmap bitmap = job.Image;
            Rectangle area = new Rectangle(Point.Empty, bitmap.Size);
            BitmapData pixels = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try {
                NativePixelSize size = new NativePixelSize {
                    Width = (uint)bitmap.Width,
                    Height = (uint)bitmap.Height
                };
                NativeBitmapProperties properties = new NativeBitmapProperties {
                    Format = 87,
                    Alpha = 1,
                    DpiX = 96,
                    DpiY = 96
                };
                Check(ComMethod<NativeUploadBitmap>(context, 57)(context, size, pixels.Scan0,
                    checked((uint)pixels.Stride), ref properties, out imageBitmap));
            } finally {
                bitmap.UnlockBits(pixels);
            }
        }

        /// <summary>
        /// Draws the image within the configured printable area.
        /// </summary>
        private void DrawModernImage() {
            const float unitsPerPixel = 96.0f / 100;
            SizeF image = new SizeF(job.Image.Width * unitsPerPixel, job.Image.Height * unitsPerPixel);
            SizeF area = new SizeF(content.Right - content.Left, content.Bottom - content.Top);
            bool rotated;
            SizeF size = FitImage(image, area, out rotated);
            NativeRectangle destination;
            if (rotated) {
                NativeMatrix rotation = new NativeMatrix {
                    M12 = 1,
                    M21 = -1,
                    X = content.Left + size.Height,
                    Y = content.Top
                };
                ComMethod<NativeSetMatrix>(context, 30)(context, ref rotation);
                destination = new NativeRectangle { Right = size.Width, Bottom = size.Height };
            } else {
                destination = new NativeRectangle {
                    Left = content.Left,
                    Top = content.Top,
                    Right = content.Left + size.Width,
                    Bottom = content.Top + size.Height
                };
            }
            ComMethod<NativeDrawBitmap>(context, 26)(
                context, imageBitmap, ref destination, 1, 1, IntPtr.Zero);
            if (rotated) {
                NativeMatrix identity = new NativeMatrix { M11 = 1, M22 = 1 };
                ComMethod<NativeSetMatrix>(context, 30)(context, ref identity);
            }
        }

        /// <summary>
        /// Creates a DirectWrite text layout for the supplied text and bounds.
        /// </summary>
        private IntPtr CreateLayout(string text, float width, float height) {
            IntPtr pointer;
            Check(ComMethod<NativeCreateLayout>(textFactory, 18)(textFactory, text,
                (uint)text.Length, textFormat, width, height, out pointer));
            return pointer;
        }

        /// <summary>
        /// Prepares text and table measurements for the current page description.
        /// </summary>
        private void PrepareGraphics(NativePageDescription page) {
            description = page;
            System.Drawing.Printing.Margins margins = job.PageSettings.Margins;
            content = new NativeRectangle {
                Left = Math.Max(page.ImageX, margins.Left * 96.0f / 100),
                Top = Math.Max(page.ImageY, margins.Top * 96.0f / 100),
                Right = Math.Min(page.ImageX + page.ImageWidth,
                    page.Size.Width - margins.Right * 96.0f / 100),
                Bottom = Math.Min(page.ImageY + page.ImageHeight,
                    page.Size.Height - margins.Bottom * 96.0f / 100)
            };
            if (content.Right <= content.Left || content.Bottom <= content.Top) {
                throw new InvalidOperationException("The page margins leave no printable area.");
            }
            if (job.Image != null) {
                return;
            }
            if (job.Cells != null) {
                PrepareModernTable();
                return;
            }
            pages.Clear();
            IntPtr layout = CreateLayout(job.Text,
                    content.Right - content.Left, content.Bottom - content.Top);
            try {
                uint count;
                int result = ComMethod<NativeGetLines>(layout, 59)(layout, IntPtr.Zero, 0, out count);
                if (result != unchecked((int)0x8007007A)) {
                    Check(result);
                }
                int stride = Marshal.SizeOf(typeof(NativeLineMetrics));
                IntPtr lines = Marshal.AllocHGlobal(checked((int)count * stride));
                try {
                    Check(ComMethod<NativeGetLines>(layout, 59)(layout, lines, count, out count));
                    PageRange range = new PageRange();
                    float used = 0;
                    for (uint index = 0; index < count; index++) {
                        IntPtr address = IntPtr.Add(lines, checked((int)index * stride));
                        NativeLineMetrics line = Marshal.PtrToStructure<NativeLineMetrics>(address);
                        if (line.Length == 0 && index > 0) {
                            break;
                        }
                        if (line.Height > content.Bottom - content.Top) {
                            throw new InvalidOperationException(
                                "The font does not fit inside the page margins.");
                        }
                        if (used > 0 && used + line.Height > content.Bottom - content.Top) {
                            pages.Add(range);
                            range = new PageRange { Start = range.Start + range.Length };
                            used = 0;
                        }
                        range.Length += checked((int)line.Length);
                        used += line.Height;
                    }
                    pages.Add(range);
                    if (job.LastPage && pages.Count > 1) {
                        range = pages[pages.Count - 1];
                        pages.Clear();
                        pages.Add(range);
                    }
                } finally {
                    Marshal.FreeHGlobal(lines);
                }
            } finally {
                ReleaseInterface(ref layout);
            }
        }

        /// <summary>
        /// Renders a page into a native drawing command list.
        /// </summary>
        private IntPtr CreatePage(int page) {
            IntPtr layout = IntPtr.Zero;
            try {
                if (job.Image == null && job.Cells == null) {
                    PageRange range = pages[page];
                    layout = CreateLayout(job.Text.Substring(range.Start, range.Length),
                        content.Right - content.Left, content.Bottom - content.Top);
                    NativeTextRange text = new NativeTextRange { Length = (uint)range.Length };
                    if (job.Font.Underline) {
                        Check(ComMethod<NativeSetRange>(layout, 36)(layout, 1, text));
                    }
                    if (job.Font.Strikeout) {
                        Check(ComMethod<NativeSetRange>(layout, 37)(layout, 1, text));
                    }
                }
                IntPtr commands;
                Check(ComMethod<NativeGetObject>(context, 67)(context, out commands));
                try {
                    ComMethod<NativeSetTarget>(context, 74)(context, commands);
                    ComMethod<NativeSetDpi>(context, 51)(context, 96, 96);
                    NativeMatrix identity = new NativeMatrix { M11 = 1, M22 = 1 };
                    ComMethod<NativeSetMatrix>(context, 30)(context, ref identity);
                    ComMethod<NativeSetMode>(context, 34)(context, 2);
                    ComMethod<NativeDraw>(context, 48)(context);
                    NativeColor white = new NativeColor { R = 1, G = 1, B = 1, A = 1 };
                    ComMethod<NativeClear>(context, 47)(context, ref white);
                    ComMethod<NativeClip>(context, 45)(context, ref content, 1);
                    if (job.Image != null) {
                        DrawModernImage();
                    } else if (job.Cells != null) {
                        DrawModernTable(page);
                    } else {
                        NativePoint position = new NativePoint { X = content.Left, Y = content.Top };
                        ComMethod<NativeDrawText>(context, 28)(context, position, layout, ink, 1);
                    }
                    ComMethod<NativeDraw>(context, 46)(context);
                    EndDrawing();
                    Check(ComMethod<NativeCall>(commands, 5)(commands));
                    return commands;
                } catch {
                    ReleaseInterface(ref commands);
                    throw;
                }
            } finally {
                ReleaseInterface(ref layout);
            }
        }

        /// <summary>
        /// Ends drawing on the active Direct2D context and checks the result.
        /// </summary>
        private void EndDrawing() {
            ulong firstTag;
            ulong secondTag;
            int result = ComMethod<NativeEndDraw>(context, 49)(context, out firstTag, out secondTag);
            ComMethod<NativeSetTarget>(context, 74)(context, IntPtr.Zero);
            Check(result);
        }

        /// <summary>
        /// Renders a page and passes its surface to the native preview target.
        /// </summary>
        public void MakePreview(IntPtr preview, uint page, float width, float height) {
            IntPtr commands = CreatePage(checked((int)page - 1));
            try {
                NativeTextureDescription texture = new NativeTextureDescription {
                    Width = checked((uint)(width + 0.5f)),
                    Height = checked((uint)(height + 0.5f)),
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = 87,
                    SampleCount = 1,
                    BindFlags = 0x28
                };
                IntPtr pointer;
                Check(ComMethod<NativeCreateTexture>(graphics, 5)(graphics, ref texture, IntPtr.Zero,
                    out pointer));
                IntPtr bitmapTexture = pointer;
                try {
                    Guid surfaceId = new Guid("CAFCB56C-6AC3-4889-BF47-9E23BBD260EC");
                    IntPtr surface = QueryInterface(bitmapTexture, surfaceId);
                    try {
                        NativeBitmapProperties properties = new NativeBitmapProperties {
                            Format = 87,
                            Alpha = 3,
                            DpiX = 96,
                            DpiY = 96,
                            Options = 1
                        };
                        Check(ComMethod<NativeCreateBitmap>(context, 62)(context, surface, ref properties,
                            out pointer));
                        IntPtr bitmap = pointer;
                        try {
                            float dpiX = width * 96 / description.Size.Width;
                            float dpiY = height * 96 / description.Size.Height;
                            ComMethod<NativeSetTarget>(context, 74)(context, bitmap);
                            ComMethod<NativeSetDpi>(context, 51)(context, dpiX, dpiY);
                            ComMethod<NativeDraw>(context, 48)(context);
                            NativeColor white = new NativeColor { R = 1, G = 1, B = 1, A = 1 };
                            ComMethod<NativeClear>(context, 47)(context, ref white);
                            ComMethod<NativeDrawImage>(context, 83)(context, commands, IntPtr.Zero,
                                IntPtr.Zero, 1, 0);
                            EndDrawing();
                            Check(ComMethod<NativeDrawPage>(preview, 4)(preview, page, surface, dpiX, dpiY));
                        } finally {
                            ReleaseInterface(ref bitmap);
                        }
                    } finally {
                        ReleaseInterface(ref surface);
                    }
                } finally {
                    ReleaseInterface(ref bitmapTexture);
                }
            } finally {
                ReleaseInterface(ref commands);
            }
        }

        /// <summary>
        /// Renders and submits the completed pages to the specified print target.
        /// </summary>
        private void MakeGraphicsDocument(IntPtr target) {
            Guid clsid = new Guid("CACAF262-9370-4615-A13B-9F5539DA4C0A");
            Guid iid = new Guid("EC5EC8A9-C395-4314-9C77-54D7A935FF70");
            IntPtr pointer;
            Check(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out pointer));
            IntPtr imaging = pointer;
            try {
                NativePrintProperties properties = new NativePrintProperties {
                    RasterDpi = 300,
                    ColorSpace = 1
                };
                Check(ComMethod<NativeCreatePrintControl>(device, 5)(device, imaging, target, ref properties,
                    out pointer));
                IntPtr printing = pointer;
                try {
                    for (int page = 0; page < PageCount; page++) {
                        IntPtr commands = CreatePage(page);
                        try {
                            Check(ComMethod<NativeAddPage>(printing, 3)(printing, commands, description.Size,
                                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
                        } finally {
                            ReleaseInterface(ref commands);
                        }
                    }
                    Check(ComMethod<NativeCall>(printing, 4)(printing));
                } finally {
                    ReleaseInterface(ref printing);
                }
            } finally {
                ReleaseInterface(ref imaging);
            }
        }

        /// <summary>
        /// Releases the native graphics interfaces retained for printing.
        /// </summary>
        private void DisposeGraphics() {
            ReleaseInterface(ref imageBitmap);
            ReleaseInterface(ref textFormat);
            ReleaseInterface(ref textFactory);
            ReleaseInterface(ref ink);
            ReleaseInterface(ref context);
            ReleaseInterface(ref device);
            ReleaseInterface(ref graphics);
            ReleaseInterface(ref factory);
        }

        /// <summary>
        /// Detaches control handlers and releases resources held by the print instance.
        /// </summary>
        protected override void Dispose(bool disposing) {
            if (disposing && !disposed) {
                disposed = true;
                if (owner != null) {
                    owner.Activated -= new EventHandler(OnOwnerReady);
                    owner.EnabledChanged -= new EventHandler(OnOwnerReady);
                    owner.Disposed -= new EventHandler(OnOwnerDisposed);
                }
                modern?.Dispose();
                modern = null;
                cancellation?.Cancel();
                if (classicTask != null) {
                    try {
                        classicTask.GetAwaiter().GetResult();
                    } catch (Exception exception) {
                        Trace.TraceError("Waiting for classic printing to stop failed: {0}", exception);
                    }
                }
                cancellation?.Dispose();
                DisposeModern();
                classicFormat?.Dispose();
                lock (instancesSync) {
                    Print session;
                    if (textBox != null) {
                        instances.Remove(textBox);
                    } else if (grid != null) {
                        instances.Remove(grid);
                    } else if (owner != null
                            && instances.TryGetValue(owner, out session)
                            && session == this) {
                        instances.Remove(owner);
                    }
                }
            }
            base.Dispose(disposing);
        }
#else
            : PrintDocument {

        /// <summary>
        /// Initializes a document for classic text printing on legacy .NET targets.
        /// </summary>
        private Print() { }

        /// <summary>
        /// Registers Ctrl+P to print the text control's selection or its full contents.
        /// </summary>
        /// <param name="owner">The window that receives the shortcut and owns the print dialog.</param>
        /// <param name="textBox">The control whose text is printed.</param>
        /// <param name="showError">Optional handler for a print failure.</param>
        public static void Attach(Form owner, TextBoxBase textBox, Action<Exception> showError = null) {
            owner.KeyDown += new KeyEventHandler((sender, e) => {
                if (e.KeyData == (Keys.Control | Keys.P)) {
                    string text = textBox.SelectionLength > 0 ? textBox.SelectedText : textBox.Text;
                    e.SuppressKeyPress = true;
                    Show(owner, text, textBox.Font, owner.Text, showError);
                }
            });
        }

        /// <summary>
        /// Opens a print dialog and paginates the supplied text within the selected page margins.
        /// </summary>
        /// <param name="owner">The form that owns the print and error dialogs.</param>
        /// <param name="text">Plain text to lay out across the selected printer pages.</param>
        /// <param name="font">The font used to measure and draw the text.</param>
        /// <param name="title">The document name shown in the print queue.</param>
        /// <param name="showError">Optional handler for a print failure.</param>
        public static void Show(Form owner, string text, Font font, string title,
                Action<Exception> showError = null) {
            if (text.Length == 0) {
                return;
            }
            try {
                using (Print document = new Print())
                using (PrintDialog dialog = new PrintDialog())
                using (StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone()) {
                    document.DocumentName = title;
                    document.DefaultPageSettings.Margins = new Margins(50, 50, 50, 50);
                    document.PrintController = new StandardPrintController();
                    format.FormatFlags |= StringFormatFlags.LineLimit
                        | StringFormatFlags.MeasureTrailingSpaces;
                    dialog.Document = document;
                    if (dialog.ShowDialog(owner) != DialogResult.OK) {
                        return;
                    }

                    int offset = 0;
                    document.PrintPage += new PrintPageEventHandler(delegate(object sender,
                            PrintPageEventArgs e) {
                        RectangleF bounds = e.MarginBounds;
                        string remaining = text.Substring(offset);
                        int drawn, lines;
                        e.Graphics.MeasureString(remaining, font, bounds.Size, format, out drawn, out lines);
                        if (drawn == 0) {
                            e.Cancel = true;
                            return;
                        }
                        e.Graphics.DrawString(remaining.Substring(0, drawn), font, Brushes.Black,
                            bounds, format);
                        offset += drawn;
                        e.HasMorePages = offset < text.Length;
                    });
                    document.Print();
                }
            } catch (Exception exception) {
                if (showError != null) {
                    showError(exception);
                } else {
                    MessageBox.Show(owner, exception.Message, title, MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }
#endif

        /// <summary>
        /// Opens Page Setup with a copy of the current settings and returns the confirmed page.
        /// </summary>
        public static PageSettings SelectPageSettings(IWin32Window owner, PageSettings settings) {
            PageSettings copy = (PageSettings)settings.Clone();
            copy.PrinterSettings = (PrinterSettings)settings.PrinterSettings.Clone();
            using (PageSetupDialog dialog = new PageSetupDialog {
                PrinterSettings = copy.PrinterSettings,
                PageSettings = copy,
                EnableMetric = true
            }) {
                if (dialog.ShowDialog(owner) == DialogResult.OK) {
                    dialog.PageSettings.PrinterSettings = dialog.PrinterSettings;
                    return dialog.PageSettings;
                }
            }
            return null;
        }

        /// <summary>
        /// Shows the page preview for the supplied print document.
        /// </summary>
        public static void ShowPreview(Form owner, PrintDocument document, string caption,
                HelpEventHandler helpRequested = null, MethodInvoker printRequested = null) {
            FormWindowState state = FormWindowState.Normal;
            if (owner != null && owner.WindowState == FormWindowState.Maximized) {
                state = FormWindowState.Maximized;
            }
            DialogResult result;
            using (PrintPreviewDialog preview = new PrintPreviewDialog {
                Document = document,
                Name = "PrintPreviewDialog",
                ShowIcon = false,
                StartPosition = FormStartPosition.WindowsDefaultBounds,
                Text = caption,
                UseAntiAlias = true,
                WindowState = state
            })
            using (PersistWindowState placement = new PersistWindowState {
                AllowSaveTopMost = false,
                DetectionOptions = PersistWindowState.WindowDetectionOptions.NoDetection,
                Parent = preview
            }) {
                if (helpRequested != null) {
                    preview.HelpRequested += new HelpEventHandler(helpRequested.Invoke);
                }
                if (printRequested == null) {
                    preview.ShowDialog(owner);
                    return;
                }
                PrintEventHandler request = new PrintEventHandler((sender, e) => {
                    if (e.PrintAction != PrintAction.PrintToPreview) {
                        e.Cancel = true;
                        preview.DialogResult = DialogResult.OK;
                    }
                });
                document.BeginPrint += new PrintEventHandler(request.Invoke);
                try {
                    result = preview.ShowDialog(owner);
                } finally {
                    document.BeginPrint -= new PrintEventHandler(request.Invoke);
                }
            }
            if (result == DialogResult.OK) {
                printRequested();
            }
        }

        /// <summary>
        /// Draws the rendered dialog in a Windows Forms preview or classic print job.
        /// </summary>
        public static void DrawImagePage(Bitmap image, PrintPageEventArgs e, bool preview) {
            RectangleF bounds = GetPageContentBounds(e, preview);
            bool rotated;
            SizeF size = FitImage(image.Size, bounds.Size, out rotated);
            Graphics graphics = e.Graphics;
            graphics.PageUnit = GraphicsUnit.Display;
            graphics.TranslateTransform(bounds.Left, bounds.Top);
            if (rotated) {
                graphics.TranslateTransform(size.Height, 0);
                graphics.RotateTransform(90);
            }
            graphics.DrawImage(image, 0, 0, size.Width, size.Height);
        }

        /// <summary>
        /// Fits the image without enlarging it and rotates oversized images to match the page.
        /// </summary>
        private static SizeF FitImage(SizeF image, SizeF area, out bool rotated) {
            bool oversized = image.Width >= area.Width || image.Height >= area.Height;
            rotated = oversized
                && (image.Width > image.Height && area.Width < area.Height
                    || image.Width < image.Height && area.Width > area.Height);
            float width = rotated ? area.Height : area.Width;
            float height = rotated ? area.Width : area.Height;
            float scale = Math.Min(1, Math.Min(width / image.Width, height / image.Height));
            return new SizeF(image.Width * scale, image.Height * scale);
        }

        /// <summary>
        /// Intersects the user margins with the printable area, in hundredths of an inch.
        /// </summary>
        public static RectangleF GetPageContentBounds(PrintPageEventArgs e, bool preview) {
            RectangleF printable = e.PageSettings.PrintableArea;
            RectangleF bounds = RectangleF.Intersect(e.MarginBounds, printable);
            if (bounds.Width <= 0 || bounds.Height <= 0) {
                throw new InvalidOperationException("The page margins leave no printable area.");
            }
            if (!preview) {
                bounds.Offset(-printable.X, -printable.Y);
            }
            return bounds;
        }
    }
}
