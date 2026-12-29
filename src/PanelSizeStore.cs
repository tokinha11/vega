using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows;

namespace Vega
{
    internal sealed class PanelSizeStore
    {
        private static readonly CultureInfo Format = CultureInfo.InvariantCulture;
        private readonly string path;

        internal PanelSizeStore(string path) { this.path = path; }

        internal static string CurrentUserPath()
        {
            try
            {
                var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "Vega", "panel-size.txt");
            }
            catch (Exception error) { if (!IsFileError(error)) throw; return null; }
        }

        internal Size? Load()
        {
            if (path == null) return null;
            try
            {
                using (var stream = File.OpenRead(path))
                using (var reader = new StreamReader(stream))
                {
                    var buffer = new char[129];
                    if (stream.Length > 128) return null;
                    int count = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (count > 128) return null;
                    var parts = new string(buffer, 0, count).Split('|');
                    double width, height;
                    if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, Format, out width) &&
                        double.TryParse(parts[1], NumberStyles.Float, Format, out height) && Valid(width) && Valid(height))
                        return new Size(width, height);
                }
            }
            catch (Exception error) { if (!IsFileError(error)) throw; }
            return null;
        }

        internal bool TrySave(Size size)
        {
            if (path == null || !Valid(size.Width) || !Valid(size.Height)) return false;
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary, size.Width.ToString("R", Format) + "|" + size.Height.ToString("R", Format));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return true;
            }
            catch (Exception error) { if (!IsFileError(error)) throw; return false; }
            finally { TryDelete(temporary); }
        }

        internal bool TryReset() { return path != null && TryDelete(path); }

        private static bool TryDelete(string file)
        {
            try { File.Delete(file); return true; }
            catch (DirectoryNotFoundException) { return true; } // Already absent.
            catch (Exception error) { if (!IsFileError(error)) throw; return false; }
        }

        private static bool Valid(double dimension) { return dimension >= 1 && dimension <= int.MaxValue; }

        private static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException;
        }
    }
}
