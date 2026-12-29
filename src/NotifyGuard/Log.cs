using System;
using System.IO;
using System.Text;

namespace NotifyGuard
{
    /// <summary>极简文件日志：UTF-8，超过 1MB 自动轮转为 .old，写失败不影响主功能。</summary>
    internal static class Log
    {
        private static string _path;
        private static readonly object _lock = new object();
        private const long MaxBytes = 1024 * 1024;

        public static string FilePath { get { return _path; } }

        public static void Init(string path)
        {
            _path = path;
        }

        public static void Info(string message)
        {
            if (_path == null) return;
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message;
            lock (_lock)
            {
                try
                {
                    FileInfo fi = new FileInfo(_path);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        string old = _path + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(_path, old);
                    }
                    File.AppendAllText(_path, line + "\r\n", Encoding.UTF8);
                }
                catch
                {
                    // 忽略日志写入失败，不能因为日志影响主功能
                }
            }
        }
    }
}
