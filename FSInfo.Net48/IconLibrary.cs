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
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace FortSoft.Tools {

    /// <summary>
    /// Loads Win32 icon resources as managed icons or exports them as ICO files.
    /// </summary>
    public static class IconLibrary {

        /// <summary>
        /// Receives one resource name during native icon group enumeration.
        /// </summary>
        private delegate bool ResourceNameCallback(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);

        /// <summary>
        /// Enumerates resource names of the requested type in the mapped Windows module.
        /// </summary>
        [DllImport("kernel32.dll", EntryPoint = "EnumResourceNamesW", SetLastError = true)]
        private static extern bool EnumResourceNames(IntPtr module, IntPtr type,
            ResourceNameCallback callback, IntPtr parameter);

        /// <summary>
        /// Calls the native LoadLibrary function from kernel32.dll.
        /// </summary>
        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode,
            SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path, IntPtr file, uint flags);

        /// <summary>
        /// Releases the mapped Windows module.
        /// </summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr module);

        /// <summary>
        /// Loads an image resource of the requested type and size from a native module.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "LoadImageW", SetLastError = true)]
        private static extern IntPtr LoadImage(IntPtr module, IntPtr resource, uint type,
            int width, int height, uint flags);

        /// <summary>
        /// Releases the native icon handle.
        /// </summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr icon);

        /// <summary>
        /// Finds a resource by name and type in the mapped Windows module.
        /// </summary>
        [DllImport("kernel32.dll", EntryPoint = "FindResourceW", SetLastError = true)]
        private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

        /// <summary>
        /// Retrieves the handle of a located Windows resource.
        /// </summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

        /// <summary>
        /// Returns the address of the resource bytes within the mapped module.
        /// </summary>
        [DllImport("kernel32.dll")]
        private static extern IntPtr LockResource(IntPtr resource);

        /// <summary>
        /// Returns the size of the located Windows resource in bytes.
        /// </summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SizeofResource(IntPtr module, IntPtr resource);

        /// <summary>
        /// Exports an icon group identified by its numeric resource identifier to an ICO file.
        /// </summary>
        public static void ExportIcon(string path, int resourceId, string outputPath) {
            if (resourceId < 1 || resourceId > ushort.MaxValue) {
                throw new ArgumentOutOfRangeException("resourceId");
            }
            IntPtr module = LoadLibrary(path, IntPtr.Zero, 0x22);
            if (module == IntPtr.Zero) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Loading icon library failed: " + path);
            }
            try {
                byte[] output = ReadIcon(module, resourceId);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
                File.WriteAllBytes(outputPath, output);
            } finally {
                if (!FreeLibrary(module)) {
                    System.Diagnostics.Trace.TraceError("FreeLibrary for '{0}' failed: {1}", path,
                        new Win32Exception(Marshal.GetLastWin32Error()));
                }
            }
        }

        /// <summary>
        /// Combines an icon group and its individual frames into a complete ICO byte stream.
        /// </summary>
        private static byte[] ReadIcon(IntPtr module, int resourceId) {
            return ReadIcon(module, new IntPtr(resourceId));
        }

        /// <summary>
        /// Combines an icon group and its individual frames into a complete ICO byte stream.
        /// </summary>
        private static byte[] ReadIcon(IntPtr module, IntPtr resourceName) {
            byte[] group = ReadResource(module, resourceName, 14);
            if (group.Length < 6) {
                throw new InvalidDataException("Invalid icon group header: " + resourceName);
            }
            ushort count = BitConverter.ToUInt16(group, 4);
            if (group.Length < 6 + count * 14 || count == 0) {
                throw new InvalidDataException("Invalid icon group resource: " + resourceName);
            }
            byte[][] frames = new byte[count][];
            using (MemoryStream stream = new MemoryStream()) {
                using (BinaryWriter writer = new BinaryWriter(stream)) {
                    writer.Write(group, 0, 6);
                    int offset = 6 + count * 16;
                    for (int index = 0; index < count; index++) {
                        int entry = 6 + index * 14;
                        int frameId = BitConverter.ToUInt16(group, entry + 12);
                        frames[index] = ReadResource(module, frameId, 3);
                        writer.Write(group, entry, 8);
                        writer.Write(frames[index].Length);
                        writer.Write(offset);
                        offset = checked(offset + frames[index].Length);
                    }
                    foreach (byte[] frame in frames) {
                        writer.Write(frame);
                    }
                    return stream.ToArray();
                }
            }
        }

        /// <summary>
        /// Copies the requested Windows resource from the mapped module into managed memory.
        /// </summary>
        private static byte[] ReadResource(IntPtr module, int resourceId, int type) {
            return ReadResource(module, new IntPtr(resourceId), type);
        }

        /// <summary>
        /// Copies the requested Windows resource from the mapped module into managed memory.
        /// </summary>
        private static byte[] ReadResource(IntPtr module, IntPtr resourceName, int type) {
            IntPtr resource = FindResource(module, resourceName, new IntPtr(type));
            uint size = resource == IntPtr.Zero ? 0 : SizeofResource(module, resource);
            if (size == 0) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Reading icon resource failed: " + resourceName);
            }
            IntPtr loaded = LoadResource(module, resource);
            IntPtr data = loaded == IntPtr.Zero ? IntPtr.Zero : LockResource(loaded);
            if (data == IntPtr.Zero) {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Loading icon resource data failed: " + resourceName);
            }
            byte[] bytes = new byte[checked((int)size)];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return bytes;
        }

        /// <summary>
        /// Exports the icon group at the given zero-based resource index to an ICO file.
        /// </summary>
        public static void ExportIconAtIndex(string path, int iconIndex, string outputPath) {
            byte[] output = ReadIconAtIndex(path, iconIndex);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
            File.WriteAllBytes(outputPath, output);
        }

        /// <summary>
        /// Loads the icon group at the given zero-based resource index as a managed icon.
        /// </summary>
        public static Icon LoadIconAtIndex(string path, int iconIndex) {
            using (MemoryStream stream = new MemoryStream(ReadIconAtIndex(path, iconIndex))) {
                return new Icon(stream);
            }
        }

        /// <summary>
        /// Reads the selected icon group and its image frames into an ICO byte stream.
        /// </summary>
        private static byte[] ReadIconAtIndex(string path, int iconIndex) {
            if (iconIndex < 0) {
                throw new ArgumentOutOfRangeException("iconIndex");
            }
            IntPtr module = LoadLibrary(path, IntPtr.Zero, 0x22);
            if (module == IntPtr.Zero) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Loading icon library failed: " + path);
            }
            IntPtr allocatedName = IntPtr.Zero;
            try {
                int current = 0;
                bool found = false;
                IntPtr resourceId = IntPtr.Zero;
                string resourceName = null;
                ResourceNameCallback callback = (library, type, name, parameter) => {
                    if (current++ != iconIndex) {
                        return true;
                    }
                    found = true;
                    if ((name.ToInt64() & ~0xFFFFL) == 0) {
                        resourceId = name;
                    } else {
                        resourceName = Marshal.PtrToStringUni(name);
                    }
                    return false;
                };
                bool success = EnumResourceNames(module, new IntPtr(14), callback, IntPtr.Zero);
                if (!success && !found) {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "Enumerating icons failed: " + path);
                }
                if (!found) {
                    throw new ArgumentOutOfRangeException("iconIndex");
                }
                if (resourceName != null) {
                    allocatedName = Marshal.StringToHGlobalUni(resourceName);
                    resourceId = allocatedName;
                }
                return ReadIcon(module, resourceId);
            } finally {
                if (allocatedName != IntPtr.Zero) {
                    Marshal.FreeHGlobal(allocatedName);
                }
                if (!FreeLibrary(module)) {
                    System.Diagnostics.Trace.TraceError("FreeLibrary for '{0}' failed: {1}", path,
                        new Win32Exception(Marshal.GetLastWin32Error()));
                }
            }
        }

        /// <summary>
        /// Loads an icon group identified by its numeric resource identifier.
        /// </summary>
        public static Icon LoadIcon(string path, int resourceId) {
            if (resourceId < 1 || resourceId > ushort.MaxValue) {
                throw new ArgumentOutOfRangeException("resourceId");
            }
            IntPtr module = LoadLibrary(path, IntPtr.Zero, 0x22);
            if (module == IntPtr.Zero) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Loading icon library failed: " + path);
            }
            try {
                using (MemoryStream stream = new MemoryStream(ReadIcon(module, resourceId))) {
                    return new Icon(stream);
                }
            } finally {
                if (!FreeLibrary(module)) {
                    System.Diagnostics.Trace.TraceError("FreeLibrary for '{0}' failed: {1}", path,
                        new Win32Exception(Marshal.GetLastWin32Error()));
                }
            }
        }

        /// <summary>
        /// Loads an icon group identified by its numeric resource identifier.
        /// </summary>
        public static Icon LoadIcon(string path, int resourceId, Size size) {
            if (path == null || path.Trim().Length == 0) {
                throw new ArgumentException("An icon library path is required.", "path");
            }
            if (resourceId < 1 || resourceId > ushort.MaxValue) {
                throw new ArgumentOutOfRangeException("resourceId");
            }
            if (size.Width < 1 || size.Height < 1) {
                throw new ArgumentOutOfRangeException("size");
            }
            IntPtr module = LoadLibrary(path, IntPtr.Zero, 0x22);
            if (module == IntPtr.Zero) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Loading icon library failed: " + path);
            }
            try {
                IntPtr handle = LoadImage(module, new IntPtr(resourceId), 1, size.Width, size.Height, 0);
                if (handle == IntPtr.Zero) {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "Loading icon resource " + resourceId + " failed: " + path);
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
                    System.Diagnostics.Trace.TraceError("FreeLibrary for '{0}' failed: {1}", path,
                        new Win32Exception(Marshal.GetLastWin32Error()));
                }
            }
        }
    }
}
