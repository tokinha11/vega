using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows;

namespace Vega
{
    internal sealed class OrbPositionStore
    {
        private readonly string path;
        private static readonly CultureInfo Format = CultureInfo.InvariantCulture;

        internal OrbPositionStore(string path) { this.path = path; }

        internal static string CurrentUserPath()
        {
            try
            {
                var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "Vega", "orb-position.txt");
            }
            catch (Exception error)
            {
                if (!IsFileError(error)) throw;
                return null;
            }
        }

        internal Point? Load()
        {
            if (path == null) return null;
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Length > 128) return null;
                    using (var reader = new StreamReader(stream))
                    {
                        var buffer = new char[129];
                        int count = reader.ReadBlock(buffer, 0, buffer.Length);
                        if (count > 128) return null;
                        var parts = new string(buffer, 0, count).Split('|');
                        double x, y;
                        if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, Format, out x) &&
                            double.TryParse(parts[1], NumberStyles.Float, Format, out y) && Valid(x) && Valid(y))
                            return new Point(x, y);
                    }
                }
            }
            catch (Exception error) { if (!IsFileError(error)) throw; }
            return null;
        }

        internal void Save(Point origin)
        {
            if (path == null || !Valid(origin.X) || !Valid(origin.Y)) return;
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary, origin.X.ToString("R", Format) + "|" + origin.Y.ToString("R", Format));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (Exception error) { if (!IsFileError(error)) throw; }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception error) { if (!IsFileError(error)) throw; }
            }
        }

        // Desktop coordinates originate in signed Win32 pixels. Also rejects NaN and infinity.
        private static bool Valid(double coordinate) { return coordinate >= int.MinValue && coordinate <= int.MaxValue; }

        private static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException;
        }
    }
}
