using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Vega
{
    // One scoped connection per store operation. Statements are disposed before the connection.
    internal sealed class HistoryDatabase : IDisposable
    {
        internal enum Access { ReadOnly = 1, ReadWrite = 2, Create = 2 | 4 }

        private const int Row = 100;
        private const int Done = 101;
        private const int BlobType = 4;
        private const string Library = "winsqlite3.dll";
        private static readonly IntPtr Transient = new IntPtr(-1);
        private IntPtr handle;

        internal HistoryDatabase(string path, Access access)
        {
            try
            {
                Check(sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out handle, (int)access, IntPtr.Zero), 0);
                if (access != Access.ReadOnly) Execute("PRAGMA foreign_keys = ON");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal Statement Prepare(string sql)
        {
            IntPtr statement;
            Check(sqlite3_prepare_v2(handle, sql, -1, out statement, IntPtr.Zero), 0);
            return new Statement(statement);
        }

        internal void Execute(string sql)
        {
            using (var statement = Prepare(sql)) statement.Execute();
        }

        internal bool Changed { get { return sqlite3_changes(handle) != 0; } }

        public void Dispose()
        {
            // SQLite rolls back any uncommitted transaction when its connection closes.
            if (handle == IntPtr.Zero) return;
            sqlite3_close_v2(handle);
            handle = IntPtr.Zero;
        }

        internal sealed class ContentionException : IOException
        {
            internal ContentionException(string message) : base(message) { }
        }

        private static void Check(int result, int expected)
        {
            if (result == expected) return;
            string message = "No se pudo acceder al historial de Vega (SQLite " + result + ").";
            int primary = result & 0xff; // SQLite extended results retain their primary code here.
            if (primary == 5 || primary == 6) throw new ContentionException(message); // BUSY or LOCKED
            throw new IOException(message);
        }

        internal sealed class Statement : IDisposable
        {
            private IntPtr handle;

            internal Statement(IntPtr handle) { this.handle = handle; }

            internal void Bind(int index, byte[] value)
            {
                Check(sqlite3_bind_blob(handle, index, value, value.Length, Transient), 0);
            }

            internal void Bind(int index, long value)
            {
                Check(sqlite3_bind_int64(handle, index, value), 0);
            }

            internal bool Read()
            {
                int result = sqlite3_step(handle);
                if (result == Row) return true;
                Check(result, Done);
                return false;
            }

            internal void Execute() { Check(sqlite3_step(handle), Done); }

            internal byte[] Blob(int column)
            {
                if (sqlite3_column_type(handle, column) != BlobType)
                    throw new IOException("El historial no es válido.");
                IntPtr value = sqlite3_column_blob(handle, column);
                int length = sqlite3_column_bytes(handle, column);
                if (value == IntPtr.Zero || length == 0) throw new IOException("El historial no es válido.");
                var bytes = new byte[length];
                Marshal.Copy(value, bytes, 0, length);
                return bytes;
            }

            internal long Integer(int column) { return sqlite3_column_int64(handle, column); }

            public void Dispose()
            {
                if (handle == IntPtr.Zero) return;
                sqlite3_finalize(handle);
                handle = IntPtr.Zero;
            }
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_open_v2(byte[] path, out IntPtr database, int flags, IntPtr vfs);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_close_v2(IntPtr database);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_prepare_v2(IntPtr database, string sql, int length,
            out IntPtr statement, IntPtr tail);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_step(IntPtr statement);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_finalize(IntPtr statement);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_bind_blob(IntPtr statement, int index, byte[] value, int length, IntPtr destroy);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_column_type(IntPtr statement, int column);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr sqlite3_column_blob(IntPtr statement, int column);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_column_bytes(IntPtr statement, int column);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern long sqlite3_column_int64(IntPtr statement, int column);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int sqlite3_changes(IntPtr database);
    }
}
