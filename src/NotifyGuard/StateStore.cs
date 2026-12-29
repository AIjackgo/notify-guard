using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace NotifyGuard
{
    /// <summary>NotifyGuard.state：今日/累计关闭条数与最近一次巡检时间。</summary>
    internal class StateStore
    {
        public string Date = "";
        public int ClosedToday;
        public int ClosedTotal;
        public DateTime LastSweep = DateTime.MinValue;

        private readonly string _path;
        private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

        public StateStore(string path)
        {
            _path = path;
            Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Load();
        }

        public void RollDateIfNeeded()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (today != Date)
            {
                Date = today;
                ClosedToday = 0;
            }
        }

        public void AddClosed(int count, DateTime when)
        {
            RollDateIfNeeded();
            ClosedToday += count;
            ClosedTotal += count;
            if (when > LastSweep) LastSweep = when;
            Save();
        }

        public void Touch(DateTime when, bool persist)
        {
            if (when > LastSweep) LastSweep = when;
            if (persist) Save();
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                string[] lines = File.ReadAllLines(_path, Encoding.UTF8);
                string date = null;
                int today = 0;
                int total = 0;
                string last = null;
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = lines[i].Substring(0, eq).Trim();
                    string v = lines[i].Substring(eq + 1).Trim();
                    if (k == "date") date = v;
                    else if (k == "closed_today") int.TryParse(v, out today);
                    else if (k == "closed_total") int.TryParse(v, out total);
                    else if (k == "last_sweep") last = v;
                }
                ClosedTotal = total;
                if (date == Date) ClosedToday = today;
                DateTime dt;
                if (last != null && DateTime.TryParseExact(last, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                {
                    LastSweep = dt;
                }
            }
            catch (Exception ex)
            {
                Log.Info("STATE load error: " + ex.Message);
            }
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("date=" + Date);
                sb.AppendLine("closed_today=" + ClosedToday);
                sb.AppendLine("closed_total=" + ClosedTotal);
                if (LastSweep != DateTime.MinValue)
                {
                    sb.AppendLine("last_sweep=" + LastSweep.ToString(TimeFormat, CultureInfo.InvariantCulture));
                }
                File.WriteAllText(_path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log.Info("STATE save error: " + ex.Message);
            }
        }
    }
}
